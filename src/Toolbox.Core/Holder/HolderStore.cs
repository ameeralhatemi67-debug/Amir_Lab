using System.Text.Json;
using System.Text.Json.Serialization;
using Toolbox.Core.Diagnostics;

namespace Toolbox.Core.Holder;

/// <summary>
/// The Holder's sets and the files they keep, in holder.json under the app data folder. Saved with a
/// temp file then a replace, so a crash never leaves half a file; a file that cannot be read is kept
/// as holder.json.bad and the Holder starts empty.
/// </summary>
public sealed class HolderStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;

    public HolderStore(string path, IFileIdentity identity)
    {
        _path = path;
        Resolver = new HolderResolver(identity);
    }

    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "holder.json");

    public HolderResolver Resolver { get; }

    public HolderData Data { get; private set; } = new();

    /// <summary>True when holder.json could not be read and was set aside as holder.json.bad.</summary>
    public bool RecoveredFromCorruption { get; private set; }

    public string FilePath => _path;

    public event Action? Changed;

    public static HolderStore Load(string path, IFileIdentity identity)
    {
        var store = new HolderStore(path, identity);
        store.Reload();
        return store;
    }

    public void Reload()
    {
        RecoveredFromCorruption = false;
        Data = new HolderData();
        if (File.Exists(_path))
        {
            try
            {
                var data = JsonSerializer.Deserialize<HolderData>(File.ReadAllText(_path), Json);
                if (data is null) throw new JsonException("empty");
                data.Sets ??= [];
                foreach (var set in data.Sets)
                {
                    set.Items ??= [];
                    foreach (var item in set.Items) item.Tags ??= [];
                }
                Data = data;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                Log.Warn($"Holder: holder.json could not be read ({ex.Message}); starting empty.");
                RecoveredFromCorruption = true;
                try { File.Copy(_path, _path + ".bad", overwrite: true); }
                catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            }
        }
        if (Data.Current is null || Data.Sets.All(s => s.Id != Data.Current)) Data.Current = Data.Sets.FirstOrDefault()?.Id;
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Data, Json));
            if (File.Exists(_path)) File.Replace(temp, _path, null);
            else File.Move(temp, _path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Holder: could not save holder.json: {ex.Message}");
        }
        Changed?.Invoke();
    }

    public IReadOnlyList<HolderSet> Sets => Data.Sets;

    /// <summary>The set shown now, or null when there are none.</summary>
    public HolderSet? Current => Data.Sets.FirstOrDefault(s => s.Id == Data.Current);

    public void SetCurrent(HolderSet set)
    {
        if (Data.Current == set.Id) return;
        Data.Current = set.Id;
        Save();
    }

    /// <summary>The current set; the first use makes one called <paramref name="defaultName"/>.</summary>
    public HolderSet EnsureCurrent(string defaultName = "My files")
    {
        if (Current is { } set) return set;
        return CreateSet(defaultName);
    }

    public HolderSet CreateSet(string name)
    {
        var set = new HolderSet { Name = CleanName(name) };
        Data.Sets.Add(set);
        Data.Current = set.Id;
        Save();
        return set;
    }

    public void RenameSet(HolderSet set, string name)
    {
        var clean = CleanName(name);
        if (clean == set.Name) return;
        set.Name = clean;
        Save();
    }

    public void DeleteSet(HolderSet set)
    {
        int index = Data.Sets.IndexOf(set);
        if (index < 0) return;
        Data.Sets.RemoveAt(index);
        if (Data.Current == set.Id) Data.Current = Data.Sets.Count == 0 ? null : Data.Sets[Math.Min(index, Data.Sets.Count - 1)].Id;
        Save();
    }

    private static string CleanName(string name)
    {
        var clean = (name ?? "").Trim();
        return clean.Length == 0 ? "New set" : clean.Length > 60 ? clean[..60] : clean;
    }

    /// <summary>Keeps references to files and folders in a set. Already-kept (same file) and missing paths are skipped. Returns how many were added.</summary>
    public int Add(HolderSet set, IEnumerable<string> paths)
    {
        int added = 0;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !(File.Exists(path) || Directory.Exists(path))) continue;
            HolderItem item;
            try { item = Resolver.Describe(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { continue; }
            if (set.Items.Any(i => Same(i, item))) continue;
            set.Items.Add(item);
            added++;
        }
        if (added > 0) Save();
        return added;
    }

    /// <summary>The same file: the same identity, or (without one) the same path.</summary>
    private static bool Same(HolderItem a, HolderItem b)
    {
        if (a.HasIdentity && b.HasIdentity) return a.VolumeSerial == b.VolumeSerial && a.FileId == b.FileId;
        return string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Removes references only; the files are not touched.</summary>
    public int TakeOut(HolderSet set, IEnumerable<HolderItem> items)
    {
        var gone = items.ToHashSet();
        int removed = set.Items.RemoveAll(gone.Contains);
        if (removed > 0) Save();
        return removed;
    }

    /// <summary>Resolves every item of a set (path first, then identity); saves when something moved. Returns each item's state.</summary>
    public IReadOnlyDictionary<HolderItem, HolderState> ResolveAll(HolderSet set)
    {
        var states = new Dictionary<HolderItem, HolderState>();
        bool edited = false;
        foreach (var item in set.Items)
        {
            var state = Resolver.Resolve(item);
            states[item] = state;
            edited |= state.PathChanged;
        }
        if (edited) Save();
        return states;
    }
}
