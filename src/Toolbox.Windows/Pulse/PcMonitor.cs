using System.Collections.Concurrent;
using System.Diagnostics;
using Toolbox.Core.Processes;
using Toolbox.Core.Sound;
using Toolbox.Windows.Interop;

namespace Toolbox.Windows.Pulse;

/// <summary>What the PC is doing now: the whole processor, memory and disks, and every app.</summary>
/// <param name="Ready">False for the first reading: usage needs two samples, so the apps have no numbers yet.</param>
internal sealed record PcReading(DateTime At, double Cpu, double Memory, double? Disk, IReadOnlyList<AppGroup> Apps, bool Ready)
{
    public static readonly PcReading Empty = new(DateTime.MinValue, 0, 0, null, [], false);

    /// <summary>Apps that aren't Windows' own.</summary>
    public IEnumerable<AppGroup> UserApps => Apps.Where(a => !a.IsWindows);

    public int AppCount => Apps.Count(a => !a.IsWindows);

    /// <summary>Windows' own processes, counted one by one.</summary>
    public int BackgroundCount => Apps.Where(a => a.IsWindows).Sum(a => a.Count);
}

/// <summary>
/// Samples the processes on demand (<see cref="Sample"/>), keeping the previous sample to work out
/// usage, and the program files and names it has looked up. Nothing here runs by itself: the PC
/// panel asks once a second while open, the PC tile's card every two seconds while it shows.
/// </summary>
internal sealed class PcMonitor
{
    public static readonly PcMonitor Shared = new();

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<(int, DateTime), string?> _paths = new();
    private readonly ConcurrentDictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private readonly TimeSpan _restartAfter;
    private ProcessSnapshot? _last;
    private DiskMeter? _disk;

    /// <param name="restartAfter">A previous sample older than this says little about now: start again.
    /// Ten seconds for the panel's once-a-second readings; longer for the recorder's every ten seconds.</param>
    public PcMonitor(TimeSpan? restartAfter = null) => _restartAfter = restartAfter ?? TimeSpan.FromSeconds(10);

    public PcReading Current { get; private set; } = PcReading.Empty;

    /// <summary>Counts disk activity too (the panel's Disk meter); off again when the panel closes.</summary>
    public bool MeasureDisk
    {
        get => _disk is not null;
        set
        {
            lock (_gate)
            {
                if (value && _disk is null) _disk = new DiskMeter();
                else if (!value) { _disk?.Dispose(); _disk = null; }
            }
        }
    }

    /// <summary>How old the current reading is.</summary>
    public TimeSpan Age => Current.At == DateTime.MinValue ? TimeSpan.MaxValue : DateTime.UtcNow - Current.At;

    /// <summary>Takes a sample and returns the new reading. Safe to call from a background thread.</summary>
    public PcReading Sample()
    {
        lock (_gate)
        {
            var now = ProcessSampler.Take();
            var before = _last;
            _last = now;
            // A reading older than a few seconds says little about "now": start again from this one.
            if (before is null || now.TakenUtc - before.TakenUtc > _restartAfter || now.Processes.Count == 0)
            {
                Remember(now);
                return Current = new PcReading(now.TakenUtc, 0, SystemStatus.Memory(), _disk?.Read(), Group(ProcessMath.Between(now, now, 1)), false);
            }
            int cores = Environment.ProcessorCount;
            var usage = ProcessMath.Between(before, now, cores);
            Remember(now);
            return Current = new PcReading(now.TakenUtc, ProcessMath.TotalCpu(before, now, cores), SystemStatus.Memory(), _disk?.Read(), Group(usage), true);
        }
    }

    /// <summary>Forgets the previous sample (the next reading starts over), e.g. when the panel closes.</summary>
    public void Reset()
    {
        lock (_gate) _last = null;
    }

    private IReadOnlyList<AppGroup> Group(IReadOnlyList<ProcessUsage> usage)
    {
        var windows = new HashSet<int>();
        foreach (var pid in WindowOwners()) windows.Add(pid);
        return AppGrouper.Group(usage, PathOf, NameOf, windows, _windowsFolder);
    }

    private void Remember(ProcessSnapshot snapshot)
    {
        // Forget the files of processes that ended, so the cache stays the size of the process list.
        if (_paths.Count > snapshot.Processes.Count * 2)
        {
            var alive = snapshot.Processes.Select(p => (p.Pid, p.CreatedUtc)).ToHashSet();
            foreach (var key in _paths.Keys) if (!alive.Contains(key)) _paths.TryRemove(key, out _);
        }
    }

    private string? PathOf(ProcessSample p) => p.Pid <= 4 ? null : _paths.GetOrAdd((p.Pid, p.CreatedUtc), _ => HolderControl.ImagePath(p.Pid));

    private string NameOf(string path) => _names.GetOrAdd(path, static path =>
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return SoundApps.NameFrom(info.FileDescription, info.ProductName, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return SoundApps.NameFrom(null, null, path);
        }
    });

    /// <summary>PIDs that own a visible, titled top-level window (one call for all of them).</summary>
    private static IEnumerable<int> WindowOwners() => HolderControl.WindowOwners();
}
