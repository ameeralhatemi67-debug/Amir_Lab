using System.IO.Enumeration;

namespace Toolbox.Core.Holder;

/// <summary>
/// Works out where a kept file is now. Order: the path first (if the file is there, its identity is
/// refreshed, so a "save to a temp file and rename" does not lose it), then its identity on the same
/// volume (moved or renamed: the path is updated), else it is missing. No watcher: this runs when the
/// panel opens and before each action.
/// </summary>
public sealed class HolderResolver(IFileIdentity identity)
{
    /// <summary>Allowed difference between two modified times (some file systems keep 2 s).</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);

    public IFileIdentity Identity => identity;

    /// <summary>Describes an existing file or folder as it is added.</summary>
    public HolderItem Describe(string path)
    {
        var full = Path.GetFullPath(path);
        var item = new HolderItem { Path = full, AddedAt = DateTimeOffset.Now, IsFolder = Directory.Exists(full) };
        if (item.IsFolder)
        {
            item.ModifiedAtAdd = Directory.GetLastWriteTimeUtc(full);
        }
        else
        {
            var info = new FileInfo(full);
            item.SizeAtAdd = info.Length;
            item.ModifiedAtAdd = info.LastWriteTimeUtc;
        }
        Refresh(item);
        return item;
    }

    private bool Refresh(HolderItem item)
    {
        if (identity.Read(item.Path) is not { } id) return false;
        bool changed = item.VolumeSerial != id.VolumeSerial || item.FileId != id.FileId;
        item.VolumeSerial = id.VolumeSerial;
        item.FileId = id.FileId;
        return changed;
    }

    public static bool Exists(HolderItem item) => item.IsFolder ? Directory.Exists(item.Path) : File.Exists(item.Path);

    /// <summary>
    /// Finds the item and updates its path and identity when they changed. <see cref="HolderState.PathChanged"/>
    /// says the item was edited, so the caller saves the store.
    /// </summary>
    public HolderState Resolve(HolderItem item)
    {
        bool edited;
        if (Exists(item))
        {
            edited = Refresh(item);
        }
        else
        {
            string? found = null;
            if (item.HasIdentity)
            {
                try { found = identity.PathFor(new FileIdentity(item.VolumeSerial, item.FileId), item.Path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { found = null; }
            }
            if (found is null || !(item.IsFolder ? Directory.Exists(found) : File.Exists(found)))
                return new HolderState(HolderStatus.Missing, false, 0, default);
            item.Path = found;
            edited = true;
        }
        return Describe(item, edited);
    }

    /// <summary>The user pointed at the file (or "Find it" found it): follow it there and take its identity.</summary>
    public HolderState Relink(HolderItem item, string newPath)
    {
        item.Path = Path.GetFullPath(newPath);
        item.IsFolder = Directory.Exists(item.Path);
        Refresh(item);
        return Describe(item, true);
    }

    private static HolderState Describe(HolderItem item, bool edited)
    {
        try
        {
            long size = item.IsFolder ? 0 : new FileInfo(item.Path).Length;
            var modified = item.IsFolder ? Directory.GetLastWriteTimeUtc(item.Path) : File.GetLastWriteTimeUtc(item.Path);
            bool changed = !item.IsFolder && (size != item.SizeAtAdd || (modified - item.ModifiedAtAdd).Duration() > Slack);
            return new HolderState(changed ? HolderStatus.Changed : HolderStatus.Ok, edited, size, modified);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new HolderState(HolderStatus.Missing, edited, 0, default);
        }
    }
}

/// <summary>"Find it": looks for a missing file by name and size, in a bounded way.</summary>
public static class HolderFinder
{
    public const int MaxEntries = 300_000;

    public static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(10);

    /// <summary>The item's old folder (or its nearest folder that still exists, never a drive root), then Documents, Downloads, Desktop.</summary>
    public static IReadOnlyList<string> DefaultRoots(HolderItem item)
    {
        var roots = new List<string>();
        var dir = Path.GetDirectoryName(item.Path.TrimEnd('\\', '/'));
        while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) dir = Path.GetDirectoryName(dir);
        if (!string.IsNullOrEmpty(dir) && Path.GetPathRoot(dir) is { } root
            && !string.Equals(root.TrimEnd('\\', '/'), dir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            roots.Add(dir);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var r in new[] { Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) })
            if (r.Length > 0 && Directory.Exists(r) && !roots.Contains(r, StringComparer.OrdinalIgnoreCase)) roots.Add(r);
        return roots;
    }

    /// <summary>The first file (or folder) with the same name (and size, for a file) found under <paramref name="roots"/>, or null.</summary>
    public static string? Find(HolderItem item, IEnumerable<string> roots, CancellationToken cancel = default, int maxEntries = MaxEntries, TimeSpan? limit = null)
    {
        var name = Path.GetFileName(item.Path.TrimEnd('\\', '/'));
        if (name.Length == 0) return null;
        var until = DateTime.UtcNow + (limit ?? MaxTime);
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        int seen = 0;
        bool folder = item.IsFolder;
        long size = item.SizeAtAdd;
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var found = new FileSystemEnumerable<string>(root, (ref FileSystemEntry e) => e.ToFullPath(), options)
                {
                    ShouldIncludePredicate = (ref FileSystemEntry e) =>
                    {
                        if (++seen > maxEntries || cancel.IsCancellationRequested || DateTime.UtcNow > until) throw new TimeoutException();
                        return e.FileName.Equals(name, StringComparison.OrdinalIgnoreCase) && e.IsDirectory == folder && (folder || e.Length == size);
                    },
                };
                foreach (var path in found) return path;
            }
            catch (TimeoutException) { return null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }
}
