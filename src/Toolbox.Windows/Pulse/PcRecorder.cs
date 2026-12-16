using System.Diagnostics;
using System.IO;
using Toolbox.Core;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Processes;
using Toolbox.Windows.Interop;

namespace Toolbox.Windows.Pulse;

/// <summary>
/// Keeps the PC's recent past for the PC panel's Earlier tab: every ten seconds, the processor,
/// memory, disk and graphics card, and the busiest apps (names and numbers only), into
/// <see cref="PcHistoryStore"/>. Each moment also goes to <see cref="PcFlagger"/>, which flags what
/// is doing too much; flags are kept a year in <see cref="PcFlagLog"/>. Runs on a thread-pool timer
/// while Pulse is on and the switch in Pulse › PC is on.
/// </summary>
internal sealed class PcRecorder : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    /// <summary>A busy stretch this recent is mentioned on the PC tile's card.</summary>
    public static readonly TimeSpan RecentFor = TimeSpan.FromHours(3);

    public static PcRecorder Shared { get; } = new(new PcHistoryStore(Path.Combine(AppPaths.DataDir, "pc-history")));

    private readonly PcMonitor _monitor = new(restartAfter: TimeSpan.FromSeconds(35));
    private readonly object _gate = new();
    private readonly object _flagGate = new();
    private readonly PcFlagger _flagger;
    private GpuMeter? _gpu;
    private Timer? _timer;
    private int _busy;
    private DateTime _recentChecked = DateTime.MinValue;
    private DateTime _tidied = DateTime.MinValue;

    public PcRecorder(PcHistoryStore store)
    {
        Store = store;
        Flags = new PcFlagLog(store.Folder);
        _flagger = new PcFlagger(Environment.ProcessorCount, name => Ignored(name));
    }

    public PcHistoryStore Store { get; }

    /// <summary>Every flag of the last year.</summary>
    public PcFlagLog Flags { get; }

    public bool Running => _timer is not null;

    /// <summary>Flags what does too much (the switch in Pulse › PC).</summary>
    public bool Flagging { get; set; } = true;

    /// <summary>The apps the owner chose not to flag.</summary>
    public Func<string, bool> Ignored { get; set; } = _ => false;

    /// <summary>Raised on the timer's thread when a flag begins, goes on or ends.</summary>
    public event Action<PcFlagChanges>? FlagsChanged;

    /// <summary>The flags going on now, and those that ended in the last <paramref name="within"/>.</summary>
    public IReadOnlyList<PcFlag> Lately(TimeSpan within)
    {
        lock (_flagGate) return _flagger.Lately(DateTime.UtcNow - within);
    }

    /// <summary>The latest busy stretch of the last three hours, for the PC tile's card (null: none).</summary>
    public PcStretch? Recent { get; private set; }

    /// <summary>How long the last moment took to record (the bench in the tests reads it).</summary>
    public TimeSpan LastTook { get; private set; }

    public void Start()
    {
        lock (_gate)
        {
            if (_timer is not null) return;
            _monitor.MeasureDisk = true;
            _gpu = new GpuMeter();
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), Every);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _monitor.MeasureDisk = false;
            _monitor.Reset();
            _gpu?.Dispose();
            _gpu = null;
        }
    }

    public void Dispose() => Stop();

    /// <summary>Takes one moment and writes it (the first after a start only primes the numbers).</summary>
    internal void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var clock = Stopwatch.StartNew();
            _gpu ??= new GpuMeter();
            var reading = _monitor.Sample();
            var gpu = _gpu.Read();
            if (reading.Ready)
            {
                Func<AppGroup, double>? gpuOf = gpu is { } g
                    ? app => Math.Min(100, app.Processes.Sum(p => g.ByPid.GetValueOrDefault(p.Process.Pid)))
                    : null;
                var sample = new PcSample(reading.At, reading.Cpu, reading.Memory, reading.Disk, PcHistoryStore.Pick(reading.Apps, gpuOf)) { Gpu = gpu?.Total };
                Store.Append(sample);
                if (Flagging) Flag(sample);
            }
            LastTook = clock.Elapsed;
            if (DateTime.UtcNow - _recentChecked > TimeSpan.FromMinutes(2)) CheckRecent();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"The PC record could not be written: {ex.Message}");
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    /// <summary>Passes a moment to the flagger, logs what changed and says so.</summary>
    internal void Flag(PcSample sample)
    {
        PcFlagChanges changes;
        lock (_flagGate) changes = _flagger.Add(sample);
        if (ReferenceEquals(changes, PcFlagChanges.None)) return;
        Flags.Write(changes, sample.At);
        if (sample.At - _tidied > TimeSpan.FromDays(1))
        {
            _tidied = sample.At;
            Flags.Tidy(sample.At);
        }
        FlagsChanged?.Invoke(changes);
    }

    /// <summary>Finds the latest busy stretch of the last three hours.</summary>
    internal void CheckRecent(DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        _recentChecked = now;
        Recent = PcTimeline.Stretches(Store.Read(now - RecentFor, now)).FirstOrDefault();
    }

    /// <summary>Deletes everything recorded, and the flags.</summary>
    public void Clear()
    {
        Store.Clear();
        Flags.Clear();
        Recent = null;
    }
}
