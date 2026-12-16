using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Toolbox.Core.Processes;

/// <summary>What was flagged.</summary>
public enum PcFlagKind
{
    /// <summary>An app kept over half of the processor busy.</summary>
    Cpu,
    /// <summary>An app kept a whole processor core busy for a long time.</summary>
    Core,
    /// <summary>Memory ran short.</summary>
    Memory,
    /// <summary>An app's memory kept growing.</summary>
    Leak,
    /// <summary>The disk stayed busy.</summary>
    Disk,
    /// <summary>The graphics card stayed busy.</summary>
    Gpu,
}

/// <summary>
/// A moment worth telling the owner about: what, which app (null when none stood out), from when
/// to when, how bad at most (percent; bytes for a leak), and the busiest apps at the worst moment.
/// </summary>
public sealed record PcFlag
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public PcFlagKind Kind { get; init; }
    public string? App { get; init; }
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public double Peak { get; init; }
    public DateTime PeakAt { get; init; }

    /// <summary>For a leak: the app's memory when it began to grow.</summary>
    public long From { get; init; }

    /// <summary>True while it is still going on.</summary>
    public bool Ongoing { get; init; }

    public IReadOnlyList<PcFlagApp> Apps { get; init; } = [];

    [JsonIgnore]
    public TimeSpan Length => End - Start;

    /// <summary>Memory running short and leaks are worth a note; the rest show on the tile and card.</summary>
    [JsonIgnore]
    public bool Serious => Kind is PcFlagKind.Memory or PcFlagKind.Leak;
}

/// <summary>An app at the worst moment of a flag: names and numbers only.</summary>
public sealed record PcFlagApp(string Name, double Cpu, long Memory, double Disk, double Gpu);

/// <summary>What one new moment changed: flags that began (worth a note) and flags that went on or ended.</summary>
public sealed record PcFlagChanges(IReadOnlyList<PcFlag> Started, IReadOnlyList<PcFlag> Updated)
{
    public static readonly PcFlagChanges None = new([], []);
}

/// <summary>
/// Watches the recorder's moments (every ten seconds) and flags what is doing too much:
/// <list type="bullet">
/// <item>an app over half of the processor for 5 minutes;</item>
/// <item>an app keeping one core busy for 15 minutes;</item>
/// <item>memory over 90% for 2 minutes (naming the biggest app);</item>
/// <item>an app whose memory keeps growing for 30 minutes;</item>
/// <item>the disk, or the graphics card, over 90% for 5 minutes.</item>
/// </list>
/// "For 5 minutes" means at least nine moments in ten over those minutes, with no gap in the record.
/// The same kind for the same app within an hour carries on the same flag rather than raising a new one.
/// Imp Lab itself, and the apps the owner chose not to flag, are never flagged.
/// </summary>
public sealed class PcFlagger
{
    public const double AppCpu = 50;
    public const double Busy = 90;
    public static readonly TimeSpan CpuFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan CoreFor = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MemoryFor = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan LeakFor = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan DeviceFor = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Quiet = TimeSpan.FromHours(1);
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(31);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(35);
    private const string ImpLab = "Imp Lab";

    private readonly double _core;
    private readonly Func<string, bool> _ignored;
    private readonly List<PcSample> _window = [];
    private readonly Dictionary<(PcFlagKind, string?), PcFlag> _flags = [];

    /// <param name="cores">The PC's logical processors (one core's share of the whole).</param>
    /// <param name="ignored">Apps the owner chose not to flag.</param>
    public PcFlagger(int cores, Func<string, bool>? ignored = null)
    {
        _core = 100.0 / Math.Max(1, cores);
        _ignored = ignored ?? (_ => false);
    }

    /// <summary>The flags going on now.</summary>
    public IReadOnlyList<PcFlag> Active => _flags.Values.Where(f => f.Ongoing).OrderByDescending(f => f.Start).ToList();

    /// <summary>The flags going on now, and those that ended since <paramref name="since"/>, newest first.</summary>
    public IReadOnlyList<PcFlag> Lately(DateTime since) => _flags.Values.Where(f => f.Ongoing || f.End >= since).OrderByDescending(f => f.Ongoing).ThenByDescending(f => f.Start).ToList();

    /// <summary>Takes the next moment and says what began, went on or ended.</summary>
    public PcFlagChanges Add(PcSample sample)
    {
        if (_window.Count > 0 && sample.At - _window[^1].At > MaxGap) _window.Clear(); // asleep or closed: start over
        _window.Add(sample);
        while (_window.Count > 0 && sample.At - _window[0].At > Keep) _window.RemoveAt(0);

        var held = new Dictionary<(PcFlagKind, string?), Held>();
        void Hold(PcFlagKind kind, string? app, double peak, Func<PcSample, bool>? busy, long from = 0)
        {
            if (app is not null && (app == ImpLab || _ignored(app))) return;
            held[(kind, app)] = new Held(peak, from, busy);
        }

        // Apps over half of the processor, or a whole core for a long time.
        foreach (var app in sample.Apps.Select(a => a.Name).Distinct())
        {
            Func<PcSample, bool> overHalf = s => AppOf(s, app)?.Cpu >= AppCpu, aCore = s => AppOf(s, app)?.Cpu >= _core * 0.9;
            if (Mostly(CpuFor, overHalf)) Hold(PcFlagKind.Cpu, app, AppOf(sample, app)!.Cpu, overHalf);
            // A whole core is the weaker of the two: not for an app flagged for the processor within the hour.
            else if (!_flags.ContainsKey((PcFlagKind.Cpu, app)) && Mostly(CoreFor, aCore)) Hold(PcFlagKind.Core, app, AppOf(sample, app)!.Cpu, aCore);
        }

        // Memory short: name the biggest app.
        Func<PcSample, bool> memoryShort = s => s.Memory >= Busy, diskBusy = s => s.Disk >= Busy, gpuBusy = s => s.Gpu >= Busy;
        if (Mostly(MemoryFor, memoryShort))
            Hold(PcFlagKind.Memory, Behind(MemoryFor, a => a.Memory), sample.Memory, memoryShort);

        // An app that keeps growing: each five minutes bigger than the last, by half or half a gigabyte in all.
        foreach (var app in sample.Apps.Select(a => a.Name).Distinct())
            if (Growth(app) is { } grew) Hold(PcFlagKind.Leak, app, grew.To, null, grew.From);

        if (Mostly(DeviceFor, diskBusy)) Hold(PcFlagKind.Disk, Behind(DeviceFor, a => a.Disk), sample.Disk ?? 0, diskBusy);
        if (Mostly(DeviceFor, gpuBusy)) Hold(PcFlagKind.Gpu, Behind(DeviceFor, a => a.Gpu), sample.Gpu ?? 0, gpuBusy);

        var started = new List<PcFlag>();
        var updated = new List<PcFlag>();
        foreach (var (key, h) in held)
        {
            var apps = Worst(sample, key.Item1);
            if (_flags.TryGetValue(key, out var flag) && (flag.Ongoing || sample.At - flag.End <= Quiet))
            {
                // Going on (or back within the hour): the same flag, longer.
                bool worse = h.Peak >= flag.Peak;
                flag = flag with
                {
                    End = sample.At, Ongoing = true,
                    Peak = worse ? h.Peak : flag.Peak, PeakAt = worse ? sample.At : flag.PeakAt, Apps = worse ? apps : flag.Apps,
                };
                _flags[key] = flag;
                updated.Add(flag);
            }
            else
            {
                var since = Since(key.Item1, h.Busy);
                flag = new PcFlag { Kind = key.Item1, App = key.Item2, Start = since, End = sample.At, Peak = h.Peak, PeakAt = sample.At, From = h.From, Ongoing = true, Apps = apps };
                _flags[key] = flag;
                started.Add(flag);
            }
        }
        foreach (var (key, flag) in _flags.ToList())
        {
            if (flag.Ongoing && !held.ContainsKey(key))
            {
                var ended = flag with { Ongoing = false };
                _flags[key] = ended;
                updated.Add(ended);
            }
            else if (!flag.Ongoing && sample.At - flag.End > Quiet) _flags.Remove(key);
        }
        return started.Count == 0 && updated.Count == 0 ? PcFlagChanges.None : new PcFlagChanges(started, updated);
    }

    /// <summary>The busiest apps of a moment by what the flag is about (those doing something on it).</summary>
    private static List<PcFlagApp> Worst(PcSample sample, PcFlagKind kind)
    {
        Func<PcAppSample, double> by = kind switch
        {
            PcFlagKind.Memory or PcFlagKind.Leak => a => a.Memory,
            PcFlagKind.Disk => a => a.Disk,
            PcFlagKind.Gpu => a => a.Gpu,
            _ => a => a.Cpu,
        };
        return sample.Apps.Where(a => by(a) > 0).OrderByDescending(by).Take(5)
            .Select(a => new PcFlagApp(a.Name, a.Cpu, a.Memory, a.Disk, a.Gpu)).ToList();
    }

    private readonly record struct Held(double Peak, long From, Func<PcSample, bool>? Busy);

    private static PcAppSample? AppOf(PcSample s, string name)
    {
        foreach (var a in s.Apps) if (a.Name == name) return a;
        return null;
    }

    /// <summary>True when the record covers the last <paramref name="span"/> and nine moments in ten of it pass.</summary>
    private bool Mostly(TimeSpan span, Func<PcSample, bool> test)
    {
        var now = _window[^1].At;
        if (now - _window[0].At < span - TimeSpan.FromSeconds(15)) return false;
        int all = 0, pass = 0;
        for (int i = _window.Count - 1; i >= 0 && now - _window[i].At <= span; i--)
        {
            all++;
            if (test(_window[i])) pass++;
        }
        return all > 0 && pass >= all * 0.9;
    }

    /// <summary>The app most behind a measure over the last <paramref name="span"/>.</summary>
    private string? Behind(TimeSpan span, Func<PcAppSample, double> share)
    {
        var now = _window[^1].At;
        return _window.Where(s => now - s.At <= span).SelectMany(s => s.Apps)
            .Where(a => a.Name != ImpLab)
            .GroupBy(a => a.Name).Select(g => (g.Key, Sum: g.Sum(share))).Where(g => g.Sum > 0)
            .OrderByDescending(g => g.Sum).Select(g => g.Key).FirstOrDefault();
    }

    /// <summary>For an app that kept growing over the last half hour: its memory then and now.</summary>
    private (long From, long To)? Growth(string app)
    {
        var now = _window[^1].At;
        if (now - _window[0].At < LeakFor - TimeSpan.FromSeconds(15)) return null;
        var steps = new double[6];
        var counts = new int[6];
        int seen = 0, all = 0;
        foreach (var s in _window)
        {
            var age = now - s.At;
            if (age > LeakFor) continue;
            all++;
            if (AppOf(s, app) is not { } a) continue;
            seen++;
            int step = Math.Clamp(5 - (int)(age.TotalMinutes / 5), 0, 5);
            steps[step] += a.Memory;
            counts[step]++;
        }
        if (seen < all * 0.9 || counts.Any(c => c == 0)) return null;
        for (int i = 0; i < 6; i++) steps[i] /= counts[i];
        for (int i = 1; i < 6; i++) if (steps[i] < steps[i - 1] * 1.01) return null;
        double from = steps[0], to = steps[5];
        return to - from >= Math.Max(500L << 20, from * 0.5) ? ((long)from, (long)to) : null;
    }

    /// <summary>When a new flag began: the first busy moment of the span its rule looks at.</summary>
    private DateTime Since(PcFlagKind kind, Func<PcSample, bool>? busy)
    {
        var span = kind switch
        {
            PcFlagKind.Core => CoreFor,
            PcFlagKind.Memory => MemoryFor,
            PcFlagKind.Leak => LeakFor,
            _ => CpuFor,
        };
        var now = _window[^1].At;
        return _window.First(s => now - s.At <= span && (busy is null || busy(s))).At;
    }
}

/// <summary>
/// Every flag, kept for a year in <c>flagged.jsonl</c> beside the record: one line each time a
/// flag begins, every few minutes while it goes on, and when it ends (the last line of an id wins).
/// A few hundred bytes a flag. Names and numbers only.
/// </summary>
public sealed class PcFlagLog
{
    public const string FileName = "flagged.jsonl";
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(365);
    private static readonly TimeSpan WriteEvery = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly object _gate = new();
    private readonly Dictionary<string, DateTime> _written = [];

    public PcFlagLog(string folder) => Path = System.IO.Path.Combine(folder, FileName);

    public string Path { get; }

    /// <summary>Writes the flags that began or ended, and those going on every five minutes.</summary>
    public void Write(PcFlagChanges changes, DateTime nowUtc)
    {
        var lines = new StringBuilder();
        foreach (var flag in changes.Started.Concat(changes.Updated))
        {
            bool due = !flag.Ongoing || !_written.TryGetValue(flag.Id, out var last) || nowUtc - last >= WriteEvery;
            if (!due) continue;
            lines.Append(JsonSerializer.Serialize(flag, Json)).Append('\n');
            if (flag.Ongoing) _written[flag.Id] = nowUtc;
            else _written.Remove(flag.Id);
        }
        if (lines.Length == 0) return;
        lock (_gate)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.AppendAllText(Path, lines.ToString(), Encoding.UTF8);
        }
    }

    /// <summary>Every flag of the last year, newest first.</summary>
    public IReadOnlyList<PcFlag> Read(DateTime nowUtc)
    {
        string[] lines;
        lock (_gate)
        {
            if (!File.Exists(Path)) return [];
            try { lines = File.ReadAllLines(Path, Encoding.UTF8); }
            catch (IOException) { return []; }
        }
        var byId = new Dictionary<string, PcFlag>();
        foreach (var line in lines)
        {
            if (line.Length == 0) continue;
            try
            {
                if (JsonSerializer.Deserialize<PcFlag>(line, Json) is { } flag) byId[flag.Id] = flag;
            }
            catch (JsonException) { }
        }
        return byId.Values.Where(f => nowUtc - f.End <= KeepFor).OrderByDescending(f => f.Start).ToList();
    }

    /// <summary>Rewrites the file with one line a flag, dropping those over a year old (once a day is plenty).</summary>
    public void Tidy(DateTime nowUtc)
    {
        var keep = Read(nowUtc);
        lock (_gate)
        {
            if (!File.Exists(Path)) return;
            var text = new StringBuilder();
            foreach (var flag in keep.OrderBy(f => f.Start)) text.Append(JsonSerializer.Serialize(flag, Json)).Append('\n');
            File.WriteAllText(Path, text.ToString(), Encoding.UTF8);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _written.Clear();
            try { File.Delete(Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
