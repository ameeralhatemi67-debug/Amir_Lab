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

    // ---- ways in -------------------------------------------------------------------------------------

    public readonly record struct KeepResult(HolderSet Set, int Added, int Skipped);

    /// <summary>A set by its name (ignoring case), or null.</summary>
    public HolderSet? FindSet(string name)
    {
        var clean = CleanName(name);
        return Data.Sets.FirstOrDefault(s => string.Equals(s.Name, clean, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Keeps files in the named set (made when there is none of that name) or, without a name, in the
    /// current set (the first use makes <paramref name="defaultName"/>). The set becomes the current one.
    /// </summary>
    public KeepResult Keep(IEnumerable<string> paths, string? setName = null, string defaultName = "My files")
    {
        var list = paths.ToList();
        HolderSet set;
        if (string.IsNullOrWhiteSpace(setName)) set = EnsureCurrent(defaultName);
        else
        {
            set = FindSet(setName) ?? CreateSet(setName);
            SetCurrent(set);
        }
        int added = Add(set, list);
        return new KeepResult(set, added, list.Count - added);
    }

    // ---- order ---------------------------------------------------------------------------------------

    /// <summary>
    /// Moves items (kept in their current relative order) so they sit just before <paramref name="before"/>,
    /// or at the end when it is null. Returns false when nothing changed.
    /// </summary>
    public bool MoveBefore(HolderSet set, IEnumerable<HolderItem> items, HolderItem? before)
    {
        var chosen = items.ToHashSet();
        var moving = set.Items.Where(chosen.Contains).ToList();
        if (moving.Count == 0 || (before is not null && moving.Contains(before))) return false;
        var original = set.Items.ToList();
        set.Items.RemoveAll(moving.Contains);
        int at = before is null ? set.Items.Count : set.Items.IndexOf(before);
        if (at < 0) at = set.Items.Count;
        set.Items.InsertRange(at, moving);
        if (set.Items.SequenceEqual(original)) return false;
        Save();
        return true;
    }

    /// <summary>Moves items one place up (-1) or down (+1); a block at the edge stays. Returns false when nothing changed.</summary>
    public bool MoveBy(HolderSet set, IEnumerable<HolderItem> items, int delta)
    {
        var chosen = items.ToHashSet();
        var list = set.Items;
        bool moved = false;
        if (delta < 0)
        {
            for (int i = 1; i < list.Count; i++)
                if (chosen.Contains(list[i]) && !chosen.Contains(list[i - 1])) { (list[i], list[i - 1]) = (list[i - 1], list[i]); moved = true; }
        }
        else
        {
            for (int i = list.Count - 2; i >= 0; i--)
                if (chosen.Contains(list[i]) && !chosen.Contains(list[i + 1])) { (list[i], list[i + 1]) = (list[i + 1], list[i]); moved = true; }
        }
        if (moved) Save();
        return moved;
    }

    // ---- notes, colours, dates -----------------------------------------------------------------------

    public void SetNote(IEnumerable<HolderItem> items, string? note)
    {
        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        foreach (var item in items) item.Note = clean;
        Save();
    }

    /// <summary>Adds the colour to all the items; when they all have it already, takes it off instead.</summary>
    public void ToggleTag(IReadOnlyCollection<HolderItem> items, string colour)
    {
        if (items.Count == 0 || !HolderTagColours.IsKnown(colour)) return;
        bool all = items.All(i => i.Tags.Contains(colour));
        foreach (var item in items)
        {
            if (all) item.Tags.Remove(colour);
            else if (!item.Tags.Contains(colour)) item.Tags.Add(colour);
            item.Tags = [.. HolderTagColours.Keys.Where(item.Tags.Contains)];
        }
        Save();
    }

    public void SetExpires(IEnumerable<HolderItem> items, DateOnly? date)
    {
        foreach (var item in items)
        {
            item.Expires = date;
            item.RemindedOn = null;
        }
        Save();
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
