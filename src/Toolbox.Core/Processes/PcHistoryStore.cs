using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Toolbox.Core.Processes;

/// <summary>One app at one moment: its name and numbers, nothing else (no window title, command line or file).</summary>
public sealed record PcAppSample(string Name, double Cpu, long Memory, double Disk)
{
    /// <summary>Percent of the graphics card (its busiest engine), 0 when not measured.</summary>
    public double Gpu { get; init; }
}

/// <summary>The PC at one moment: processor, memory and disk (percent busy; null when not measured), and its busiest apps.</summary>
public sealed record PcSample(DateTime At, double Cpu, double Memory, double? Disk, IReadOnlyList<PcAppSample> Apps)
{
    /// <summary>Percent busy of the graphics card (its busiest engine), null when not measured.</summary>
    public double? Gpu { get; init; }
}

/// <summary>
/// The PC's recent past: one line every ten seconds, one file per day in Imp Lab's data folder,
/// a month (31 days) kept. Days before today are compressed. App names and numbers only.
/// </summary>
/// <remarks>
/// A day file is plain text. "n 3 Google Chrome" gives a name its number, once per file; then
/// "s 52230 234 812 15 g40 3:231:2150:0 7:12:610:40:35" is a moment: seconds since the day began
/// (local time), processor, memory and disk in tenths of a percent ("-" for no disk reading), the
/// graphics card ("g", when measured), then each app as number:processor tenths:memory MB:disk
/// KB/s, and its graphics tenths when it used any. Lines that can't be read are skipped.
/// </remarks>
public sealed class PcHistoryStore
{
    public const int KeepDays = 31;
    private const string Plain = ".pclog";
    private const string Packed = ".pclog.gz";

    private readonly string _folder;
    private readonly int _keepDays;
    private readonly object _gate = new();
    private DateTime _day = DateTime.MinValue;
    private Dictionary<string, int> _ids = new(StringComparer.Ordinal);

    public PcHistoryStore(string folder, int keepDays = KeepDays)
    {
        _folder = folder;
        _keepDays = keepDays;
    }

    public string Folder => _folder;

    /// <summary>
    /// The apps worth keeping from a moment: the five busiest by processor, the three biggest by memory,
    /// the three busiest on the disk and on the graphics card (apps doing nothing on a measure don't count for it).
    /// </summary>
    public static IReadOnlyList<PcAppSample> Pick(IEnumerable<AppGroup> apps, Func<AppGroup, double>? gpuOf = null)
    {
        var list = apps.ToList();
        var keep = new List<AppGroup>();
        void Add(IEnumerable<AppGroup> some) { foreach (var a in some) if (!keep.Contains(a)) keep.Add(a); }
        Add(list.Where(a => a.Cpu >= 0.1).OrderByDescending(a => a.Cpu).Take(5));
        Add(list.OrderByDescending(a => a.Memory).Take(3));
        Add(list.Where(a => a.Disk >= 1024).OrderByDescending(a => a.Disk).Take(3));
        if (gpuOf is not null) Add(list.Where(a => gpuOf(a) >= 1).OrderByDescending(gpuOf).Take(3));
        return keep.Select(a => new PcAppSample(a.Name, a.Cpu, a.Memory, a.Disk) { Gpu = gpuOf?.Invoke(a) ?? 0 }).ToList();
    }

    /// <summary>Writes one moment to its day's file (a new day packs the days before and drops old ones).</summary>
    public void Append(PcSample sample)
    {
        lock (_gate)
        {
            var local = sample.At.ToLocalTime();
            if (local.Date != _day) StartDay(local.Date);
            var line = new StringBuilder();
            foreach (var app in sample.Apps)
            {
                if (_ids.ContainsKey(app.Name)) continue;
                int id = _ids.Count + 1;
                _ids[app.Name] = id;
                line.Append("n ").Append(id).Append(' ').Append(Clean(app.Name)).Append('\n');
            }
            line.Append("s ").Append((int)(local - local.Date).TotalSeconds)
                .Append(' ').Append(Tenths(sample.Cpu)).Append(' ').Append(Tenths(sample.Memory))
                .Append(' ').Append(sample.Disk is { } d ? Tenths(d).ToString(CultureInfo.InvariantCulture) : "-");
            if (sample.Gpu is { } g) line.Append(" g").Append(Tenths(g));
            foreach (var app in sample.Apps)
            {
                line.Append(' ').Append(_ids[app.Name]).Append(':').Append(Tenths(app.Cpu)).Append(':')
                    .Append(Math.Max(0, app.Memory >> 20)).Append(':').Append((long)Math.Max(0, app.Disk / 1024));
                if (Tenths(app.Gpu) > 0) line.Append(':').Append(Tenths(app.Gpu));
            }
            line.Append('\n');
            File.AppendAllText(FileFor(local.Date), line.ToString(), Encoding.UTF8);
        }
    }

    /// <summary>Every moment from <paramref name="fromUtc"/> to <paramref name="toUtc"/>, oldest first.</summary>
    public IReadOnlyList<PcSample> Read(DateTime fromUtc, DateTime toUtc)
    {
        var result = new List<PcSample>();
        var first = fromUtc.ToLocalTime().Date;
        var last = toUtc.ToLocalTime().Date;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            string? text;
            lock (_gate) text = ReadDay(day);
            if (text is null) continue;
            foreach (var s in Parse(day, text))
                if (s.At >= fromUtc && s.At <= toUtc) result.Add(s);
        }
        return result;
    }

    /// <summary>
    /// A long range (7 or 30 days) without holding every moment: each day is read in full to find
    /// its busy stretches, then only the busiest moment of every <paramref name="every"/> is kept.
    /// </summary>
    public (IReadOnlyList<PcSample> Samples, IReadOnlyList<PcStretch> Stretches) ReadThinned(DateTime fromUtc, DateTime toUtc, TimeSpan every)
    {
        var samples = new List<PcSample>();
        var stretches = new List<PcStretch>();
        var first = fromUtc.ToLocalTime().Date;
        var last = toUtc.ToLocalTime().Date;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            string? text;
            lock (_gate) text = ReadDay(day);
            if (text is null) continue;
            var whole = Parse(day, text).Where(s => s.At >= fromUtc && s.At <= toUtc).ToList();
            stretches.AddRange(PcTimeline.Stretches(whole));
            PcSample? best = null;
            long bucket = long.MinValue;
            foreach (var s in whole)
            {
                long b = s.At.Ticks / every.Ticks;
                if (b != bucket)
                {
                    if (best is not null) samples.Add(best);
                    best = null;
                    bucket = b;
                }
                if (best is null || s.Cpu > best.Cpu) best = s;
            }
            if (best is not null) samples.Add(best);
        }
        return (samples, stretches.OrderByDescending(s => s.Start).ToList());
    }

    /// <summary>The days kept, newest first.</summary>
    public IReadOnlyList<DateTime> Days()
    {
        if (!Directory.Exists(_folder)) return [];
        return Directory.EnumerateFiles(_folder, "*.pclog*")
            .Select(f => DateTime.TryParseExact(Path.GetFileName(f)[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null)
            .OfType<DateTime>().Distinct().OrderDescending().ToList();
    }

    /// <summary>Deletes all of it (Pulse › PC › Delete the history).</summary>
    public void Clear()
    {
        lock (_gate)
        {
            if (Directory.Exists(_folder))
                foreach (var f in Directory.EnumerateFiles(_folder, "*.pclog*")) TryDelete(f);
            _day = DateTime.MinValue;
            _ids = new(StringComparer.Ordinal);
        }
    }

    /// <summary>Reads a day's text back into moments (tests use it directly).</summary>
    public static IEnumerable<PcSample> Parse(DateTime day, string text)
    {
        var names = new Dictionary<int, string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("n ", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', 3);
                if (parts.Length == 3 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) names[id] = parts[2];
                continue;
            }
            if (!line.StartsWith("s ", StringComparison.Ordinal)) continue;
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 5 || !Int(f[1], out var seconds) || !Int(f[2], out var cpu) || !Int(f[3], out var memory)) continue;
            double? disk = Int(f[4], out var dk) ? dk / 10.0 : null;
            double? gpu = null;
            var apps = new List<PcAppSample>();
            for (int i = 5; i < f.Length; i++)
            {
                if (f[i].StartsWith('g') && Int(f[i][1..], out var gt)) { gpu = gt / 10.0; continue; }
                var a = f[i].Split(':');
                if (a.Length is 4 or 5 && Int(a[0], out var id) && names.TryGetValue(id, out var name) && Int(a[1], out var ac) && long.TryParse(a[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) && long.TryParse(a[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kb))
                    apps.Add(new PcAppSample(name, ac / 10.0, mb << 20, kb * 1024.0) { Gpu = a.Length == 5 && Int(a[4], out var ag) ? ag / 10.0 : 0 });
            }
            yield return new PcSample(DateTime.SpecifyKind(day.AddSeconds(seconds), DateTimeKind.Local).ToUniversalTime(), cpu / 10.0, memory / 10.0, disk, apps) { Gpu = gpu };
        }

        static bool Int(string s, out int value) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private void StartDay(DateTime day)
    {
        Directory.CreateDirectory(_folder);
        _day = day;
        _ids = new(StringComparer.Ordinal);
        // Carry on today's file after a restart: learn the names it has already numbered.
        var path = FileFor(day);
        if (File.Exists(path))
            foreach (var line in File.ReadLines(path))
                if (line.StartsWith("n ", StringComparison.Ordinal) && line.Split(' ', 3) is { Length: 3 } p && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    _ids[p[2]] = id;
        Tidy(day);
    }

    /// <summary>Packs the days before <paramref name="today"/> and deletes those older than the days kept.</summary>
    private void Tidy(DateTime today)
    {
        foreach (var file in Directory.EnumerateFiles(_folder, "*.pclog*").ToList())
        {
            var name = Path.GetFileName(file);
            if (name.Length < 10 || !DateTime.TryParseExact(name[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            if (day <= today.AddDays(-_keepDays)) { TryDelete(file); continue; }
            if (day < today && name.EndsWith(Plain, StringComparison.Ordinal))
            {
                try
                {
                    using (var input = File.OpenRead(file))
                    using (var output = new GZipStream(File.Create(file + ".gz"), CompressionLevel.SmallestSize))
                        input.CopyTo(output);
                    File.Delete(file);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private string? ReadDay(DateTime day)
    {
        var plain = FileFor(day);
        try
        {
            if (File.Exists(plain)) return File.ReadAllText(plain, Encoding.UTF8);
            var packed = Path.Combine(_folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Packed);
            if (!File.Exists(packed)) return null;
            using var gz = new GZipStream(File.OpenRead(packed), CompressionMode.Decompress);
            using var reader = new StreamReader(gz, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (InvalidDataException) { return null; }
    }

    private string FileFor(DateTime day) => Path.Combine(_folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Plain);

    private static int Tenths(double v) => (int)Math.Round(Math.Max(0, v) * 10, MidpointRounding.AwayFromZero);

    private static string Clean(string name) => name.Replace('\n', ' ').Replace('\r', ' ').Trim();

    private static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public enum PcStretchKind { Cpu, Memory, Disk }

/// <summary>A while the PC was busy: what (processor, memory, disk), when, how busy at most, and the app most behind it.</summary>
public sealed record PcStretch(PcStretchKind Kind, DateTime Start, DateTime End, double Peak, DateTime PeakAt, string? App)
{
    public TimeSpan Length => End - Start;
}

/// <summary>Finds busy stretches and answers "what was busy then?" for the Earlier view.</summary>
public static class PcTimeline
{
    public const double CpuBusy = 80;
    public const double MemoryBusy = 90;
    public const double DiskBusy = 90;

    /// <summary>Samples are ten seconds apart; a longer gap (the PC asleep, Imp Lab closed) ends a stretch.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromSeconds(10);

    /// <summary>A stretch must last at least this long; shorter spikes are ignored.</summary>
    public static readonly TimeSpan AtLeast = TimeSpan.FromMinutes(1);

    /// <summary>Busy stretches, newest first: processor over 80%, memory over 90% or the disk over 90% for a minute or more.</summary>
    public static IReadOnlyList<PcStretch> Stretches(IReadOnlyList<PcSample> samples)
    {
        var found = new List<PcStretch>();
        Find(samples, PcStretchKind.Cpu, s => s.Cpu, CpuBusy, a => a.Cpu, found);
        Find(samples, PcStretchKind.Memory, s => s.Memory, MemoryBusy, a => a.Memory, found);
        Find(samples, PcStretchKind.Disk, s => s.Disk ?? 0, DiskBusy, a => a.Disk, found);
        return found.OrderByDescending(s => s.Start).ToList();
    }

    private static void Find(IReadOnlyList<PcSample> samples, PcStretchKind kind, Func<PcSample, double> value, double over, Func<PcAppSample, double> share, List<PcStretch> found)
    {
        int start = -1;
        for (int i = 0; i <= samples.Count; i++)
        {
            bool busy = i < samples.Count && value(samples[i]) > over && (start < 0 || samples[i].At - samples[i - 1].At <= Step * 3);
            if (busy && start < 0) start = i;
            if (busy) continue;
            if (start >= 0)
            {
                var run = samples.Skip(start).Take(i - start).ToList();
                var end = run[^1].At + Step;
                if (end - run[0].At >= AtLeast)
                {
                    var peak = run.MaxBy(value)!;
                    var app = run.SelectMany(s => s.Apps).GroupBy(a => a.Name).Select(g => (g.Key, Sum: g.Sum(share))).Where(g => g.Sum > 0).OrderByDescending(g => g.Sum).FirstOrDefault();
                    found.Add(new PcStretch(kind, run[0].At, end, value(peak), peak.At, app.Key));
                }
                start = i < samples.Count && value(samples[i]) > over ? i : -1;
            }
        }
    }

    /// <summary>The busiest moment (by processor) recorded from <paramref name="from"/> to <paramref name="to"/>, or null.</summary>
    public static PcSample? Busiest(IReadOnlyList<PcSample> samples, DateTime from, DateTime to)
    {
        PcSample? best = null;
        foreach (var s in samples)
            if (s.At >= from && s.At < to && (best is null || s.Cpu > best.Cpu)) best = s;
        return best;
    }

    /// <summary>The moment recorded nearest to <paramref name="at"/>, or null when there is none.</summary>
    public static PcSample? Nearest(IReadOnlyList<PcSample> samples, DateTime at) =>
        samples.Count == 0 ? null : samples.MinBy(s => (s.At - at).Duration());

    /// <summary>
    /// The samples squeezed into <paramref name="count"/> equal slices of time (the chart's points):
    /// each slice's average processor and memory, and null where nothing was recorded.
    /// </summary>
    public static (double? Cpu, double? Memory)[] Slices(IReadOnlyList<PcSample> samples, DateTime from, DateTime to, int count)
    {
        var sums = new (double Cpu, double Memory, int N)[count];
        double span = (to - from).Ticks;
        if (span <= 0 || count <= 0) return new (double?, double?)[Math.Max(0, count)];
        foreach (var s in samples)
        {
            int i = (int)((s.At - from).Ticks / span * count);
            if (i < 0 || i >= count) continue;
            sums[i] = (sums[i].Cpu + s.Cpu, sums[i].Memory + s.Memory, sums[i].N + 1);
        }
        return sums.Select(x => x.N == 0 ? ((double?)null, (double?)null) : (x.Cpu / x.N, x.Memory / x.N)).ToArray();
    }
}
