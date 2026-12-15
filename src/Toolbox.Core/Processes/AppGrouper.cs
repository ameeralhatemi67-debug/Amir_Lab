namespace Toolbox.Core.Processes;

public enum AppSort { Cpu, Memory, Disk }

/// <summary>
/// A program as people know it ("Google Chrome · 14"): all the processes started from the same
/// program file (or the same Store app package), with their usage added up.
/// </summary>
public sealed record AppGroup(string Key, string Name, string? ExePath, bool IsWindows, IReadOnlyList<ProcessUsage> Processes)
{
    public int Count => Processes.Count;
    public double Cpu => Math.Min(100, Processes.Sum(p => p.Cpu));
    public long Memory => Processes.Sum(p => p.Process.PrivateBytes);
    public double Disk => Processes.Sum(p => p.DiskBytesPerSecond);

    /// <summary>True when one of its processes has a visible window of its own.</summary>
    public bool HasWindow { get; init; }

    /// <summary>File Explorer: the one Windows program that is also an app people use.</summary>
    public bool IsExplorer => string.Equals(ExeFile, "explorer.exe", StringComparison.OrdinalIgnoreCase);

    public string ExeFile => ExePath is { Length: > 0 } path ? Path.GetFileName(path) : Processes.FirstOrDefault()?.Process.ImageName ?? "";
}

public static class AppGrouper
{
    /// <summary>
    /// Groups processes into apps. <paramref name="pathOf"/> gives a process's program file (null
    /// when Windows won't say, as for protected processes); <paramref name="nameOf"/> names a
    /// program file. A process is Windows' own when it is in session 0 (services), is one of the
    /// first few PIDs, or runs from the Windows folder without a window of its own (File Explorer
    /// excepted). An app is Windows' when all its processes are.
    /// </summary>
    public static IReadOnlyList<AppGroup> Group(
        IReadOnlyList<ProcessUsage> processes,
        Func<ProcessSample, string?> pathOf,
        Func<string, string> nameOf,
        IReadOnlySet<int> withWindows,
        string windowsFolder)
    {
        var groups = new Dictionary<string, (string? Path, List<ProcessUsage> List, bool AllWindows)>(StringComparer.OrdinalIgnoreCase);
        foreach (var usage in processes)
        {
            var path = pathOf(usage.Process);
            var key = KeyOf(path, usage.Process.ImageName);
            bool windows = IsWindowsProcess(usage.Process, path, withWindows, windowsFolder);
            if (groups.TryGetValue(key, out var g))
            {
                g.List.Add(usage);
                groups[key] = (g.Path ?? path, g.List, g.AllWindows && windows);
            }
            else
            {
                groups[key] = (path, [usage], windows);
            }
        }
        return groups.Select(kv => new AppGroup(kv.Key, kv.Value.Path is { } p ? nameOf(p) : FileName(kv.Value.List[0].Process.ImageName), kv.Value.Path, kv.Value.AllWindows, kv.Value.List)
        {
            HasWindow = kv.Value.List.Any(u => withWindows.Contains(u.Process.Pid)),
        }).ToList();
    }

    /// <summary>Busiest first by <paramref name="by"/>; ties by name, so rows don't swap places for nothing.</summary>
    public static IReadOnlyList<AppGroup> Sort(IEnumerable<AppGroup> apps, AppSort by) => by switch
    {
        AppSort.Memory => apps.OrderByDescending(a => a.Memory).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        AppSort.Disk => apps.OrderByDescending(a => a.Disk).ThenByDescending(a => a.Cpu).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        _ => apps.OrderByDescending(a => Math.Round(a.Cpu, 1)).ThenByDescending(a => a.Memory).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
    };

    /// <summary>
    /// The program file, or for a Store app its package without the version
    /// ("…\WindowsApps\Microsoft.WindowsNotepad_11.2410.21.0_x64__8wekyb3d8bbwe\Notepad\Notepad.exe"
    /// → "package:Microsoft.WindowsNotepad"), or the process name when the file isn't known.
    /// </summary>
    public static string KeyOf(string? path, string imageName)
    {
        if (path is not { Length: > 0 }) return "process:" + imageName.ToLowerInvariant();
        const string store = @"\WindowsApps\";
        int at = path.IndexOf(store, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            var rest = path[(at + store.Length)..];
            int slash = rest.IndexOf('\\');
            var package = slash > 0 ? rest[..slash] : rest;
            int underscore = package.IndexOf('_');
            return "package:" + (underscore > 0 ? package[..underscore] : package).ToLowerInvariant();
        }
        return path.ToLowerInvariant();
    }

    public static bool IsWindowsProcess(ProcessSample process, string? path, IReadOnlySet<int> withWindows, string windowsFolder)
    {
        if (process.Pid <= 4 || process.SessionId == 0) return true;
        if (withWindows.Contains(process.Pid)) return false;
        if (path is not { Length: > 0 }) return HolderProcess.CriticalNames.Contains(FileName(process.ImageName));
        if (string.Equals(Path.GetFileName(path), "explorer.exe", StringComparison.OrdinalIgnoreCase)) return false;
        var folder = windowsFolder.TrimEnd('\\') + '\\';
        return path.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    private static string FileName(string imageName) =>
        imageName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? imageName[..^4] : imageName;
}
