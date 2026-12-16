using System.Globalization;
using Toolbox.Core.Processes;

namespace Toolbox.Core.Tests;

/// <summary>The recorder's day files and the busy stretches found in them (the Earlier tab).</summary>
public sealed class PcHistoryStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pc-history-" + Guid.NewGuid().ToString("N"));

    // Local times, so day files fall where a person would expect them.
    private static readonly DateTime Today = new(2026, 12, 15, 0, 0, 0, DateTimeKind.Local);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static DateTime At(int day, int hour, int minute, int second = 0) => Today.AddDays(day).AddHours(hour).AddMinutes(minute).AddSeconds(second).ToUniversalTime();

    private static PcSample Sample(DateTime at, double cpu, double memory = 50, double? disk = 5, params PcAppSample[] apps) => new(at, cpu, memory, disk, apps);

    private static PcAppSample Chrome(double cpu) => new("Google Chrome", cpu, 2L << 30, 1024 * 50);

    private static AppGroup App(string name, double cpu, long memoryMb, double diskKb) =>
        new(name, name, $@"C:\Apps\{name}.exe", false,
            [new ProcessUsage(new ProcessSample(Math.Abs(name.GetHashCode() % 9000) + 10, 1, DateTime.UtcNow, TimeSpan.Zero, memoryMb << 20, 0, 1, name + ".exe"), cpu, diskKb * 1024)]);

    [Fact]
    public void A_moment_is_written_and_read_back_with_names_and_numbers_only()
    {
        var store = new PcHistoryStore(_folder);
        var at = At(0, 14, 10, 20);
        store.Append(Sample(at, 84.25, 61.5, null, Chrome(71.3), new PcAppSample("Microsoft Teams", 6, 1210L << 20, 0)));
        store.Append(Sample(at.AddSeconds(10), 12, 60, 3.5, Chrome(9)));

        var back = store.Read(at.AddMinutes(-1), at.AddMinutes(1));
        Assert.Equal(2, back.Count);
        Assert.Equal(at, back[0].At);
        Assert.Equal(84.3, back[0].Cpu, 1); // tenths of a percent
        Assert.Equal(61.5, back[0].Memory, 1);
        Assert.Null(back[0].Disk);
        Assert.Equal(3.5, back[1].Disk!.Value, 1);
        Assert.Equal(["Google Chrome", "Microsoft Teams"], back[0].Apps.Select(a => a.Name));
        Assert.Equal(71.3, back[0].Apps[0].Cpu, 1);
        Assert.Equal(2L << 30, back[0].Apps[0].Memory);
        Assert.Equal(50 * 1024, back[0].Apps[0].Disk);

        // One file for the day; each name is written once.
        var file = Assert.Single(Directory.GetFiles(_folder));
        Assert.Equal("2026-12-15.pclog", Path.GetFileName(file));
        var text = File.ReadAllText(file);
        Assert.Single(text.Split('\n'), l => l.EndsWith("Google Chrome", StringComparison.Ordinal));
    }

    [Fact]
    public void A_restart_carries_on_the_same_day_file()
    {
        var at = At(0, 9, 0);
        new PcHistoryStore(_folder).Append(Sample(at, 10, apps: Chrome(5)));
        new PcHistoryStore(_folder).Append(Sample(at.AddSeconds(10), 20, apps: [Chrome(15), new PcAppSample("Spotify", 1, 300L << 20, 0)]));
        var back = new PcHistoryStore(_folder).Read(at.AddMinutes(-1), at.AddMinutes(1));
        Assert.Equal(["Google Chrome", "Spotify"], back[1].Apps.Select(a => a.Name));
    }

    [Fact]
    public void A_new_day_packs_the_days_before_and_drops_those_past_seven()
    {
        var store = new PcHistoryStore(_folder, keepDays: 7);
        for (int day = -9; day <= 0; day++) store.Append(Sample(At(day, 12, 0), 30 + day, apps: Chrome(10)));

        var names = Directory.GetFiles(_folder).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(7, names.Count);
        Assert.Equal("2026-12-09.pclog.gz", names[0]);
        Assert.Equal("2026-12-15.pclog", names[^1]);
        Assert.All(names[..^1], n => Assert.EndsWith(".gz", n));
        Assert.Equal(7, store.Days().Count);

        // Packed days read back like today's.
        var week = store.Read(At(-6, 0, 0), At(0, 23, 59));
        Assert.Equal(7, week.Count);
        Assert.Equal(24, week[0].Cpu, 1);
        Assert.Equal("Google Chrome", week[0].Apps[0].Name);
    }

    [Fact]
    public void A_month_is_kept_by_default()
    {
        var store = new PcHistoryStore(_folder);
        for (int day = -40; day <= 0; day++) store.Append(Sample(At(day, 12, 0), 10, apps: Chrome(5)));
        Assert.Equal(31, store.Days().Count);
        Assert.Equal(new DateTime(2026, 11, 15), store.Days()[^1]);
    }

    [Fact]
    public void A_long_range_is_thinned_but_its_stretches_come_from_every_moment()
    {
        var store = new PcHistoryStore(_folder);
        var start = At(0, 9, 0);
        for (int i = 0; i < 360; i++) // an hour; 09:20–09:22 busy for two minutes
        {
            double cpu = i is >= 120 and < 132 ? 90 : 10 + i % 7;
            store.Append(Sample(start.AddSeconds(i * 10), cpu, apps: Chrome(cpu - 5)));
        }
        var (samples, stretches) = store.ReadThinned(start, start.AddHours(1), TimeSpan.FromMinutes(5));
        Assert.Equal(12, samples.Count);              // one moment for each five minutes
        Assert.Equal(90, samples[4].Cpu);             // the busiest of 09:20–09:25
        var stretch = Assert.Single(stretches);
        Assert.Equal(start.AddMinutes(20), stretch.Start);
        Assert.Equal(TimeSpan.FromMinutes(2), stretch.Length);
    }

    [Fact]
    public void Clear_deletes_everything()
    {
        var store = new PcHistoryStore(_folder);
        store.Append(Sample(At(0, 9, 0), 10));
        store.Clear();
        Assert.Empty(store.Days());
        Assert.Empty(store.Read(At(0, 0, 0), At(0, 23, 0)));
        store.Append(Sample(At(0, 9, 1), 10, apps: Chrome(3)));
        Assert.Equal("Google Chrome", Assert.Single(store.Read(At(0, 0, 0), At(0, 23, 0))).Apps[0].Name);
    }

    [Fact]
    public void A_broken_line_is_skipped()
    {
        var text = "n 1 Google Chrome\ns 100 500 600 -\ns oops\ns 110 x 600 -\ns 120 700 610 20 1:300:2048:10 9:1:1:1\n";
        var back = PcHistoryStore.Parse(Today, text).ToList();
        Assert.Equal(2, back.Count);
        Assert.Equal(70, back[1].Cpu, 1);
        Assert.Equal("Google Chrome", Assert.Single(back[1].Apps).Name); // app 9 has no name: left out
    }

    [Fact]
    public void Pick_keeps_the_busiest_by_processor_memory_and_disk()
    {
        var apps = new[]
        {
            App("a", 40, 100, 0), App("b", 30, 100, 0), App("c", 20, 100, 0), App("d", 10, 100, 0), App("e", 5, 100, 0), App("f", 4, 100, 0),
            App("big", 0, 4000, 0), App("bigger", 0, 6000, 0), App("disk", 0, 50, 8000), App("idle", 0, 10, 0),
        };
        var kept = PcHistoryStore.Pick(apps).Select(a => a.Name).ToList();
        Assert.Equal(["a", "b", "c", "d", "e", "bigger", "big", "disk"], kept);
    }

    [Fact]
    public void Busy_stretches_need_a_minute_and_name_the_app_behind_them()
    {
        var samples = new List<PcSample>();
        var start = At(0, 14, 0);
        for (int i = 0; i < 360; i++) // an hour, every ten seconds
        {
            var at = start.AddSeconds(i * 10);
            double c = i is >= 60 and < 240 ? 90 : 20;     // 14:10–14:40: busy for 30 minutes
            if (i is 300 or 301 or 302) c = 95;             // a 30-second spike: ignored
            double m = i is >= 320 and < 330 ? 93 : 60;     // memory short for 100 seconds
            samples.Add(Sample(at, c, m, 5, Chrome(c - 10), new PcAppSample("Microsoft Teams", 5, m > 90 ? 3L << 30 : 1L << 30, 0)));
        }

        var found = PcTimeline.Stretches(samples);
        Assert.Equal(2, found.Count);
        var memory = found[0]; // newest first
        Assert.Equal(PcStretchKind.Memory, memory.Kind);
        Assert.Equal("Microsoft Teams", memory.App);
        Assert.Equal(TimeSpan.FromSeconds(100), memory.Length);
        var cpu = found[1];
        Assert.Equal(PcStretchKind.Cpu, cpu.Kind);
        Assert.Equal(start.AddMinutes(10), cpu.Start);
        Assert.Equal(start.AddMinutes(40), cpu.End);
        Assert.Equal("Google Chrome", cpu.App);
        Assert.Equal(90, cpu.Peak);
    }

    [Fact]
    public void A_gap_in_the_record_ends_a_stretch()
    {
        var start = At(0, 10, 0);
        var samples = new List<PcSample>();
        for (int i = 0; i < 4; i++) samples.Add(Sample(start.AddSeconds(i * 10), 99));
        for (int i = 0; i < 4; i++) samples.Add(Sample(start.AddMinutes(30).AddSeconds(i * 10), 99)); // the PC slept in between
        Assert.Empty(PcTimeline.Stretches(samples)); // two 40-second stretches, not one of half an hour
    }

    [Fact]
    public void Slices_average_and_leave_gaps_empty()
    {
        var from = At(0, 10, 0);
        var samples = new[] { Sample(from.AddMinutes(1), 10, 40), Sample(from.AddMinutes(2), 30, 60), Sample(from.AddMinutes(50), 80, 70) };
        var slices = PcTimeline.Slices(samples, from, from.AddHours(1), 6); // ten minutes each
        Assert.Equal(20, slices[0].Cpu!.Value, 3);
        Assert.Equal(50, slices[0].Memory!.Value, 3);
        Assert.Null(slices[1].Cpu);
        Assert.Equal(80, slices[5].Cpu!.Value, 3);

        Assert.Equal(30, PcTimeline.Busiest(samples, from, from.AddMinutes(10))!.Cpu);
        Assert.Null(PcTimeline.Busiest(samples, from.AddMinutes(10), from.AddMinutes(20)));
        Assert.Equal(80, PcTimeline.Nearest(samples, from.AddMinutes(40))!.Cpu);
    }

    [Fact]
    public void A_day_of_moments_stays_near_a_megabyte()
    {
        var store = new PcHistoryStore(_folder);
        var names = new[] { "Google Chrome", "Microsoft Teams", "Visual Studio Code", "Spotify", "OneDrive", "Windows Explorer", "Imp Lab", "Antimalware Service Executable" };
        var start = At(0, 0, 0);
        for (int i = 0; i < 8640; i++)
            store.Append(Sample(start.AddSeconds(i * 10), i % 97, 55 + i % 20, i % 13,
                names.Select((n, k) => new PcAppSample(n, (i + k * 7) % 41, (300L + k * 211 + i % 50) << 20, (i * k) % 900 * 1024.0)).ToArray()));
        var size = new FileInfo(Path.Combine(_folder, "2026-12-15.pclog")).Length;
        Assert.True(size < 1_600_000, $"a day is {size:N0} bytes");

        // Packed the next day, it is much smaller.
        store.Append(Sample(At(1, 0, 0), 5));
        var packed = new FileInfo(Path.Combine(_folder, "2026-12-15.pclog.gz")).Length;
        Assert.True(packed < size / 2, $"packed {packed:N0} of {size:N0} bytes");
        Assert.Equal(8640, store.Read(start, At(0, 23, 59, 59)).Count);
    }
}
