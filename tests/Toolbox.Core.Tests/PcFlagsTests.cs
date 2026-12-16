using Toolbox.Core.Processes;

namespace Toolbox.Core.Tests;

/// <summary>Flagged: what the rules flag over made-up moments, ten seconds apart, and the year-long log.</summary>
public sealed class PcFlagsTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pc-flags-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static PcAppSample App(string name, double cpu = 1, long memoryMb = 300, double diskKb = 0, double gpu = 0) =>
        new(name, cpu, memoryMb << 20, diskKb * 1024) { Gpu = gpu };

    private static PcSample Moment(int i, double cpu = 15, double memory = 55, double disk = 5, double gpu = 3, params PcAppSample[] apps) =>
        new(Start.AddSeconds(i * 10), cpu, memory, disk, apps) { Gpu = gpu };

    /// <summary>Runs <paramref name="minutes"/> of moments through a flagger and returns every flag that began.</summary>
    private static (List<PcFlag> Started, PcFlagger Flagger) Run(int minutes, Func<int, PcSample> moment, int cores = 8, Func<string, bool>? ignored = null)
    {
        var flagger = new PcFlagger(cores, ignored);
        var started = new List<PcFlag>();
        for (int i = 0; i < minutes * 6; i++) started.AddRange(flagger.Add(moment(i)).Started);
        return (started, flagger);
    }

    [Fact]
    public void A_calm_hour_flags_nothing()
    {
        var (started, flagger) = Run(60, i => Moment(i, cpu: 10 + i % 30, apps: [App("Google Chrome", 5 + i % 20, 2100), App("Spotify", 1, 400)]));
        Assert.Empty(started);
        Assert.Empty(flagger.Active);
    }

    [Fact]
    public void An_app_over_half_the_processor_for_five_minutes_is_flagged_once()
    {
        // 09:10 to 09:40 Chrome takes 70%, with a dip every two minutes.
        var (started, flagger) = Run(60, i =>
        {
            bool busy = i is >= 60 and < 240 && i % 12 != 3;
            return Moment(i, cpu: busy ? 80 : 15, apps: [App("Google Chrome", busy ? 70 : 5, 2100), App("Spotify", 1)]);
        });
        var flag = Assert.Single(started);
        Assert.Equal(PcFlagKind.Cpu, flag.Kind);
        Assert.Equal("Google Chrome", flag.App);
        Assert.InRange(flag.Start, Start.AddMinutes(10), Start.AddMinutes(11)); // flagged at about 09:15, dated from when it began
        Assert.Empty(flagger.Active);                    // over by 10:00
        var ended = flagger.Lately(Start).Single();
        Assert.Equal(70, ended.Peak);
        Assert.InRange(ended.End, Start.AddMinutes(39), Start.AddMinutes(41));
        Assert.Equal("Google Chrome", ended.Apps[0].Name);
    }

    [Fact]
    public void A_short_spike_is_not_flagged_and_coming_back_within_the_hour_is_the_same_flag()
    {
        var (started, _) = Run(90, i =>
        {
            bool busy = i is >= 6 and < 18                 // two minutes: too short
                || i is >= 60 and < 100                     // 09:10–09:16:40: flagged
                || i is >= 150 and < 200;                   // back at 09:25: the same flag
            return Moment(i, cpu: busy ? 80 : 15, apps: [App("Blender", busy ? 75 : 1)]);
        });
        Assert.Single(started);
    }

    [Fact]
    public void A_whole_core_for_fifteen_minutes_is_flagged()
    {
        // 8 cores: one core is 12.5% of the PC. A stuck helper at 12.4% for 20 minutes.
        var (started, _) = Run(25, i => Moment(i, apps: [App("Helper", i < 30 ? 1 : 12.4)]));
        var flag = Assert.Single(started);
        Assert.Equal(PcFlagKind.Core, flag.Kind);
        Assert.Equal("Helper", flag.App);
    }

    [Fact]
    public void Memory_running_short_names_the_biggest_app()
    {
        var (started, _) = Run(10, i => Moment(i, memory: i >= 12 ? 93 : 60,
            apps: [App("Microsoft Teams", 3, i >= 12 ? 2870 : 1200), App("Google Chrome", 4, 2400)]));
        var flag = Assert.Single(started);
        Assert.Equal(PcFlagKind.Memory, flag.Kind);
        Assert.Equal("Microsoft Teams", flag.App);
        Assert.True(flag.Serious);
    }

    [Fact]
    public void An_app_that_keeps_growing_for_half_an_hour_is_a_leak()
    {
        // From 400 MB to 1.6 GB, steadily; Chrome goes up and down and is left alone.
        var (started, _) = Run(40, i => Moment(i, apps: [App("Leaky", 2, 400 + i * 5), App("Google Chrome", 5, 2000 + (i % 60 < 30 ? i % 30 * 20 : 0))]));
        var flag = Assert.Single(started);
        Assert.Equal(PcFlagKind.Leak, flag.Kind);
        Assert.Equal("Leaky", flag.App);
        Assert.True(flag.Peak > flag.From + (500L << 20));
    }

    [Fact]
    public void The_disk_and_the_graphics_card_busy_for_five_minutes_are_flagged()
    {
        var (started, _) = Run(10, i => Moment(i, disk: 95, gpu: 97, apps: [App("OneDrive", 3, diskKb: 40_000), App("Game", 30, 3000, gpu: 96)]));
        Assert.Equal(2, started.Count);
        Assert.Contains(started, f => f.Kind == PcFlagKind.Disk && f.App == "OneDrive");
        Assert.Contains(started, f => f.Kind == PcFlagKind.Gpu && f.App == "Game");
    }

    [Fact]
    public void Imp_Lab_and_the_apps_not_to_flag_are_left_alone()
    {
        var (started, _) = Run(10, i => Moment(i, cpu: 90, apps: [App("Imp Lab", 70), App("Game", 60)]), ignored: n => n == "Game");
        Assert.Empty(started);
    }

    [Fact]
    public void A_gap_in_the_record_starts_over()
    {
        var flagger = new PcFlagger(8);
        for (int i = 0; i < 20; i++) flagger.Add(Moment(i, apps: [App("Game", 80)]));
        // The PC slept for an hour: four more minutes are not enough on their own.
        for (int i = 400; i < 424; i++) Assert.Empty(flagger.Add(Moment(i, apps: [App("Game", 80)])).Started);
    }

    [Fact]
    public void The_log_keeps_one_flag_per_id_for_a_year()
    {
        var log = new PcFlagLog(_folder);
        var flagger = new PcFlagger(8);
        for (int i = 0; i < 120; i++)
        {
            var moment = Moment(i, apps: [App("Game", i < 90 ? 80 : 1)]);
            log.Write(flagger.Add(moment), moment.At);
        }
        var flags = log.Read(Start.AddHours(1));
        var flag = Assert.Single(flags);
        Assert.False(flag.Ongoing);
        Assert.Equal("Game", flag.App);
        Assert.Equal(80, flag.Peak);
        // Begun, every five minutes while on, and ended: a handful of lines, not one a moment.
        Assert.InRange(File.ReadAllLines(log.Path).Length, 2, 5);

        // A year later it is gone; tidying leaves one line a flag.
        Assert.Empty(log.Read(Start.AddDays(366)));
        log.Tidy(Start.AddHours(1));
        Assert.Single(File.ReadAllLines(log.Path));
        log.Clear();
        Assert.Empty(log.Read(Start.AddHours(1)));
    }

    [Fact]
    public void The_record_keeps_the_graphics_card()
    {
        var store = new PcHistoryStore(_folder);
        store.Append(Moment(0, gpu: 42.5, apps: [App("Game", 30, 3000, gpu: 41), App("Spotify", 1)]));
        store.Append(Moment(1, gpu: 0, apps: [App("Game", 30, 3000)]) with { Gpu = null });
        var back = store.Read(Start.AddMinutes(-1), Start.AddMinutes(1));
        Assert.Equal(42.5, back[0].Gpu);
        Assert.Equal(41, back[0].Apps[0].Gpu);
        Assert.Equal(0, back[0].Apps[1].Gpu);
        Assert.Null(back[1].Gpu);
    }
}
