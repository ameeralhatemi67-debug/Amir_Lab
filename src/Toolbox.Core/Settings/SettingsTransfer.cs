using System.Text.Json;
using System.Text.Json.Nodes;

namespace Toolbox.Core.Settings;

/// <summary>Why a settings file could not be used.</summary>
public enum TransferProblem
{
    /// <summary>Not JSON, or damaged.</summary>
    Unreadable,

    /// <summary>JSON, but not a file Imp Lab exported.</summary>
    NotOurs,

    /// <summary>Exported by a newer Imp Lab than this one.</summary>
    TooNew,
}

/// <summary>A settings file that cannot be imported; <see cref="Exception.Message"/> says why in plain English.</summary>
public sealed class SettingsTransferException(TransferProblem problem, string message) : Exception(message)
{
    public TransferProblem Problem { get; } = problem;
}

/// <summary>What importing a file would change, by area (for the confirmation).</summary>
public sealed record TransferPreview(int SettingsChanged, int RecipesNew, int RecipesReplaced, int BrandStylesNew, int BrandStylesReplaced)
{
    public int Recipes => RecipesNew + RecipesReplaced;
    public int BrandStyles => BrandStylesNew + BrandStylesReplaced;
    public bool IsEmpty => SettingsChanged == 0 && Recipes == 0 && BrandStyles == 0;
}

/// <summary>A settings file that was read and checked, ready to preview and apply.</summary>
public sealed class TransferPackage
{
    internal TransferPackage(int version, DateTimeOffset? exported, AppSettings settings, Dictionary<string, JsonElement> recipes, Dictionary<string, JsonElement> brands)
    {
        Version = version;
        Exported = exported;
        Settings = settings;
        Recipes = recipes;
        BrandStyles = brands;
    }

    public int Version { get; }
    public DateTimeOffset? Exported { get; }
    public AppSettings Settings { get; }

    /// <summary>Recipe files by file name (including the built-in recipes' pin state).</summary>
    internal Dictionary<string, JsonElement> Recipes { get; }

    /// <summary>Brand style files by file name.</summary>
    internal Dictionary<string, JsonElement> BrandStyles { get; }
}

/// <summary>
/// Export and import of the user's settings, recipes and brand styles as one .json file. History,
/// chat logs, Holder data and logs are never part of it. Importing keeps a backup of what was
/// there first (itself a file that can be imported again).
/// </summary>
public static class SettingsTransfer
{
    public const int CurrentVersion = 1;
    public const string Kind = "imp-lab-settings";
    private const string PinsFile = "_builtin-pins.state";
    private const int BackupsKept = 5;

    // ---- export ------------------------------------------------------------------------------

    /// <summary>The file's text for these settings and the recipe and brand style folders.</summary>
    public static string Export(AppSettings settings, string recipesDir, string presetsDir)
    {
        var portable = settings.Clone();
        portable.HomeWindow = new HomeWindowSettings(); // window position belongs to this screen
        var root = new JsonObject
        {
            ["kind"] = Kind,
            ["version"] = CurrentVersion,
            ["exported"] = DateTimeOffset.Now.ToString("O"),
            ["settings"] = JsonSerializer.SerializeToNode(portable, SettingsStore.JsonOptions),
            ["recipes"] = ReadFiles(recipesDir, IsRecipeFile),
            ["brandStyles"] = ReadFiles(presetsDir, IsBrandFile),
        };
        return root.ToJsonString(SettingsStore.JsonOptions);
    }

    public static void ExportToFile(string path, AppSettings settings, string recipesDir, string presetsDir)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Export(settings, recipesDir, presetsDir));
        File.Move(tmp, path, overwrite: true);
    }

    // ---- import ------------------------------------------------------------------------------

    /// <summary>Reads and checks a file. Throws <see cref="SettingsTransferException"/> when it cannot be used.</summary>
    public static TransferPackage Read(string text)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(text); }
        catch (JsonException) { throw new SettingsTransferException(TransferProblem.Unreadable, "This file is damaged or is not a settings file."); }
        if (node is not JsonObject root || root["kind"]?.GetValue<string>() != Kind || root["settings"] is not JsonObject)
            throw new SettingsTransferException(TransferProblem.NotOurs, "This is not a file exported from Imp Lab.");

        int version = root["version"] is JsonValue v && v.TryGetValue<int>(out int n) ? n : 0;
        if (version > CurrentVersion)
            throw new SettingsTransferException(TransferProblem.TooNew, $"This file was made by a newer Imp Lab (file version {version}, this one reads up to {CurrentVersion}). Update Imp Lab to import it.");
        if (version < 1)
            throw new SettingsTransferException(TransferProblem.NotOurs, "This is not a file exported from Imp Lab.");

        AppSettings settings;
        try { settings = root["settings"].Deserialize<AppSettings>(SettingsStore.JsonOptions) ?? new AppSettings(); }
        catch (JsonException) { throw new SettingsTransferException(TransferProblem.Unreadable, "The settings in this file are damaged."); }

        DateTimeOffset? exported = root["exported"] is JsonValue e && e.TryGetValue<string>(out var s) && DateTimeOffset.TryParse(s, out var when) ? when : null;
        return new TransferPackage(version, exported, settings, ParseFiles(root["recipes"], IsRecipeFile), ParseFiles(root["brandStyles"], IsBrandFile));
    }

    /// <summary>Counts what importing would change against what is there now.</summary>
    public static TransferPreview Preview(TransferPackage package, AppSettings current, string recipesDir, string presetsDir)
    {
        var incoming = Merge(package.Settings, current);
        int changed = CountDifferences(
            JsonSerializer.SerializeToNode(current, SettingsStore.JsonOptions),
            JsonSerializer.SerializeToNode(incoming, SettingsStore.JsonOptions));
        var (recipesNew, recipesReplaced) = CountFiles(package.Recipes, recipesDir, name => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
        var (brandsNew, brandsReplaced) = CountFiles(package.BrandStyles, presetsDir, _ => true);
        return new TransferPreview(changed, recipesNew, recipesReplaced, brandsNew, brandsReplaced);
    }

    /// <summary>
    /// Backs up what is there, writes the recipes and brand styles, then saves the settings (which
    /// makes the running app pick them up). Returns the backup file.
    /// </summary>
    public static string Apply(TransferPackage package, SettingsStore store, string recipesDir, string presetsDir)
    {
        var current = store.Current;
        var backup = WriteBackup(store.Path, current, recipesDir, presetsDir);
        WriteFiles(package.Recipes, recipesDir);
        WriteFiles(package.BrandStyles, presetsDir);
        store.Save(Merge(package.Settings, current));
        return backup;
    }

    /// <summary>
    /// The imported settings, except what belongs to this computer: the window's place, and the
    /// two switches that are really Windows' own state (start with Windows, the Explorer menu).
    /// </summary>
    private static AppSettings Merge(AppSettings imported, AppSettings current)
    {
        var next = imported.Clone();
        next.HomeWindow = current.HomeWindow;
        next.StartWithWindows = current.StartWithWindows;
        next.ExplorerContextMenu = current.ExplorerContextMenu;
        return next;
    }

    private static string WriteBackup(string settingsPath, AppSettings current, string recipesDir, string presetsDir)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(settingsPath))!;
        Directory.CreateDirectory(dir);
        var stem = Path.GetFileNameWithoutExtension(settingsPath);
        var path = Path.Combine(dir, $"{stem}.backup-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{stem}.backup-{DateTime.Now:yyyyMMdd-HHmmss}-{i}.json");
        ExportToFile(path, current, recipesDir, presetsDir);

        // Keep the last few only.
        var old = new DirectoryInfo(dir).EnumerateFiles($"{stem}.backup-*.json").OrderByDescending(f => f.Name).Skip(BackupsKept);
        foreach (var f in old)
        {
            try { f.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return path;
    }

    // ---- files -------------------------------------------------------------------------------

    private static bool IsRecipeFile(string name) =>
        IsPlainName(name) && (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name == PinsFile);

    private static bool IsBrandFile(string name) =>
        IsPlainName(name) && name.StartsWith("brand-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>A bare file name: nothing that could reach outside the folder it is written into.</summary>
    private static bool IsPlainName(string name) =>
        name.Length is > 0 and <= 120 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') && !name.StartsWith('.') && !name.Contains("..");

    private static JsonObject ReadFiles(string dir, Func<string, bool> accept)
    {
        var files = new JsonObject();
        if (!Directory.Exists(dir)) return files;
        foreach (var file in Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(file);
            if (!accept(name)) continue;
            try { files[name] = JsonNode.Parse(File.ReadAllText(file)); }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { } // an unreadable file is left out, as the app itself skips it
        }
        return files;
    }

    private static Dictionary<string, JsonElement> ParseFiles(JsonNode? node, Func<string, bool> accept)
    {
        var files = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (node is not JsonObject obj) return files;
        foreach (var (name, value) in obj)
            if (value is not null && accept(name)) files[name] = JsonSerializer.SerializeToElement(value);
        return files;
    }

    private static (int New, int Replaced) CountFiles(Dictionary<string, JsonElement> incoming, string dir, Func<string, bool> counts)
    {
        int added = 0, replaced = 0;
        foreach (var name in incoming.Keys.Where(counts))
        {
            if (File.Exists(Path.Combine(dir, name))) replaced++;
            else added++;
        }
        return (added, replaced);
    }

    private static void WriteFiles(Dictionary<string, JsonElement> files, string dir)
    {
        if (files.Count == 0) return;
        Directory.CreateDirectory(dir);
        foreach (var (name, content) in files)
        {
            var path = Path.Combine(dir, name);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(content, SettingsStore.JsonOptions));
            File.Move(tmp, path, overwrite: true);
        }
    }

    /// <summary>How many values differ (a changed shortcut, a switched tool, a new colour each count once).</summary>
    private static int CountDifferences(JsonNode? a, JsonNode? b)
    {
        if (a is JsonObject oa && b is JsonObject ob)
        {
            int n = 0;
            foreach (var key in oa.Select(p => p.Key).Concat(ob.Select(p => p.Key)).Distinct())
                n += CountDifferences(oa[key], ob[key]);
            return n;
        }
        return JsonNode.DeepEquals(a, b) ? 0 : 1;
    }
}
