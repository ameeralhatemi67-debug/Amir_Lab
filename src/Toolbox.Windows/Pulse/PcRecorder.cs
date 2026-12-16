using System.Diagnostics;
using System.IO;
using Toolbox.Core;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Processes;

namespace Toolbox.Windows.Pulse;

/// <summary>
/// Keeps the PC's recent past for the PC panel's Earlier tab: every ten seconds, the processor,
/// memory and disk, and the busiest apps (names and numbers only), into <see cref="PcHistoryStore"/>.
/// Runs on a thread-pool timer while Pulse is on and the switch in Pulse › PC is on.
/// </summary>
internal sealed class PcRecorder : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    /// <summary>A busy stretch this recent is mentioned on the PC tile's card.</summary>
    public static readonly TimeSpan RecentFor = TimeSpan.FromHours(3);

    public static PcRecorder Shared { get; } = new(new PcHistoryStore(Path.Combine(AppPaths.DataDir, "pc-history")));

    private readonly PcMonitor _monitor = new(restartAfter: TimeSpan.FromSeconds(35));
    private readonly object _gate = new();
    private Timer? _timer;
    private int _busy;
    private DateTime _recentChecked = DateTime.MinValue;

    public PcRecorder(PcHistoryStore store) => Store = store;

    public PcHistoryStore Store { get; }

    public bool Running => _timer is not null;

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
            var reading = _monitor.Sample();
            if (reading.Ready)
                Store.Append(new PcSample(reading.At, reading.Cpu, reading.Memory, reading.Disk, PcHistoryStore.Pick(reading.Apps)));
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

    /// <summary>Finds the latest busy stretch of the last three hours.</summary>
    internal void CheckRecent(DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        _recentChecked = now;
        Recent = PcTimeline.Stretches(Store.Read(now - RecentFor, now)).FirstOrDefault();
    }

    /// <summary>Deletes everything recorded.</summary>
    public void Clear()
    {
        Store.Clear();
        Recent = null;
    }
}
