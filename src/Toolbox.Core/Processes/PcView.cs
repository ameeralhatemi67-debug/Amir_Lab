namespace Toolbox.Core.Processes;

/// <summary>The PC panel's three sizes: only what's busy, the list, or the list with graphs.</summary>
public enum PcPanelSize { Compact, Standard, Large }

/// <summary>Which apps the PC panel lists.</summary>
public enum PcFilter
{
    /// <summary>Every app (not Windows' own processes).</summary>
    All,

    /// <summary>Apps using the processor or the disk right now.</summary>
    Busy,

    /// <summary>Apps with a window of their own.</summary>
    WithWindow,

    /// <summary>Apps running with no window.</summary>
    Background,

    /// <summary>Apps Imp Lab has paused.</summary>
    Paused,

    /// <summary>Windows' own processes.</summary>
    Windows,
}

/// <summary>The PC panel's choice of rows: filter, search, and what the compact size keeps.</summary>
public static class PcView
{
    /// <summary>At least this much processor (percent) counts as busy.</summary>
    public const double BusyCpu = 1.0;

    /// <summary>At least this much disk (bytes a second, 0.1 MB/s) counts as busy.</summary>
    public const double BusyDisk = 0.1 * (1 << 20);

    /// <summary>The compact size always shows this many rows, busy or not, so it is never empty.</summary>
    public const int CompactAtLeast = 5;

    /// <summary>By memory, the compact size shows the top this many.</summary>
    public const int CompactByMemory = 10;

    public static bool IsBusy(AppGroup app) => app.Cpu >= BusyCpu || app.Disk >= BusyDisk;

    /// <summary>
    /// Whether <paramref name="app"/> is listed under <paramref name="filter"/>. While searching,
    /// "All" takes in Windows' own processes too, so a search finds anything that runs.
    /// </summary>
    public static bool Matches(AppGroup app, PcFilter filter, bool paused, bool searching = false) => filter switch
    {
        PcFilter.Windows => app.IsWindows,
        PcFilter.All => searching || !app.IsWindows,
        _ when app.IsWindows => false,
        PcFilter.Busy => IsBusy(app),
        PcFilter.WithWindow => app.HasWindow,
        PcFilter.Background => !app.HasWindow,
        PcFilter.Paused => paused,
        _ => true,
    };

    /// <summary>The app's name or its program file contains <paramref name="text"/> (any case); empty text matches all.</summary>
    public static bool Search(AppGroup app, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var t = text.Trim();
        return app.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)
            || (app.ExeFile?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false)
            || app.Processes.Any(p => p.Process.ImageName.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// What the compact size keeps of a sorted list: the first few, then only busy apps (by memory,
    /// simply the top ten).
    /// </summary>
    public static IReadOnlyList<AppGroup> Compact(IReadOnlyList<AppGroup> sorted, AppSort sort) => sort == AppSort.Memory
        ? sorted.Take(CompactByMemory).ToList()
        : sorted.Where((app, i) => i < CompactAtLeast || IsBusy(app)).ToList();
}

/// <summary>The last <see cref="Capacity"/> values, oldest first.</summary>
public sealed class Ring
{
    private readonly double[] _values;
    private int _start;

    public Ring(int capacity) => _values = new double[capacity];

    public int Capacity => _values.Length;

    public int Count { get; private set; }

    public double Last => Count == 0 ? 0 : _values[(_start + Count - 1) % Capacity];

    public void Add(double value)
    {
        if (Count < Capacity) _values[(_start + Count++) % Capacity] = value;
        else
        {
            _values[_start] = value;
            _start = (_start + 1) % Capacity;
        }
    }

    public double[] ToArray()
    {
        var copy = new double[Count];
        for (int i = 0; i < Count; i++) copy[i] = _values[(_start + i) % Capacity];
        return copy;
    }
}

/// <summary>
/// What the PC panel's graphs draw: the processor, memory and disk, and each app's processor and
/// memory, one value a second for the last three minutes, kept only while the panel is open.
/// </summary>
public sealed class PcHistory
{
    public const int Capacity = 180;

    private readonly Dictionary<string, (Ring Cpu, Ring Memory, long LastSeen)> _apps = new(StringComparer.OrdinalIgnoreCase);
    private long _tick;

    public Ring Cpu { get; } = new(Capacity);

    public Ring Memory { get; } = new(Capacity);

    public Ring Disk { get; } = new(Capacity);

    public int AppCount => _apps.Count;

    /// <summary>One reading. Apps not seen for the whole window are dropped.</summary>
    public void Add(double cpu, double memory, double? disk, IEnumerable<AppGroup> apps)
    {
        _tick++;
        Cpu.Add(cpu);
        Memory.Add(memory);
        Disk.Add(disk ?? 0);
        foreach (var app in apps)
        {
            if (!_apps.TryGetValue(app.Key, out var entry)) entry = (new Ring(Capacity), new Ring(Capacity), 0);
            entry.Cpu.Add(app.Cpu);
            entry.Memory.Add(app.Memory);
            _apps[app.Key] = entry with { LastSeen = _tick };
        }
        foreach (var gone in _apps.Where(kv => _tick - kv.Value.LastSeen >= Capacity).Select(kv => kv.Key).ToList()) _apps.Remove(gone);
    }

    /// <summary>One app's processor (percent) and memory (bytes), or null when it hasn't been seen.</summary>
    public (Ring Cpu, Ring Memory)? App(string key) => _apps.TryGetValue(key, out var e) ? (e.Cpu, e.Memory) : null;
}
