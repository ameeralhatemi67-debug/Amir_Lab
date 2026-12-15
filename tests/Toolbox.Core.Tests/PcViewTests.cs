using Toolbox.Core.Processes;

namespace Toolbox.Core.Tests;

/// <summary>The PC panel's filters, search, compact size and graph history.</summary>
public class PcViewTests
{
    private static readonly DateTime Start = new(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);

    private static AppGroup App(string key, double cpu, long memoryMb = 100, double diskMb = 0, bool windows = false, bool window = true, string? image = null) =>
        new(key, key[..1].ToUpperInvariant() + key[1..], windows ? null : $@"C:\Apps\{key}.exe", windows,
            [new ProcessUsage(new ProcessSample(Math.Abs(key.GetHashCode() % 9000) + 10, 1, Start, TimeSpan.Zero, memoryMb << 20, 0, windows ? 0 : 1, image ?? key + ".exe"), cpu, diskMb * (1 << 20))])
        { HasWindow = window && !windows };

    [Fact]
    public void Filters_pick_their_apps_and_keep_Windows_apart()
    {
        var chrome = App("chrome", 12);
        var sync = App("sync", 0, diskMb: 0.5, window: false);
        var idle = App("idle", 0.2, window: false);
        var svchost = App("svchost", 3, windows: true);

        Assert.True(PcView.Matches(chrome, PcFilter.All, paused: false));
        Assert.False(PcView.Matches(svchost, PcFilter.All, paused: false));
        Assert.True(PcView.Matches(svchost, PcFilter.All, paused: false, searching: true));
        Assert.True(PcView.Matches(svchost, PcFilter.Windows, paused: false));
        Assert.False(PcView.Matches(chrome, PcFilter.Windows, paused: false));

        Assert.True(PcView.Matches(chrome, PcFilter.Busy, false));
        Assert.True(PcView.Matches(sync, PcFilter.Busy, false));   // the disk counts
        Assert.False(PcView.Matches(idle, PcFilter.Busy, false));
        Assert.False(PcView.Matches(svchost, PcFilter.Busy, false)); // busy, but Windows' own

        Assert.True(PcView.Matches(chrome, PcFilter.WithWindow, false));
        Assert.True(PcView.Matches(sync, PcFilter.Background, false));
        Assert.False(PcView.Matches(chrome, PcFilter.Background, false));
        Assert.True(PcView.Matches(idle, PcFilter.Paused, paused: true));
        Assert.False(PcView.Matches(idle, PcFilter.Paused, paused: false));
    }

    [Fact]
    public void Search_looks_at_the_name_and_the_program()
    {
        var code = App("code", 1, image: "Code.exe") with { Name = "Visual Studio Code" };
        Assert.True(PcView.Search(code, ""));
        Assert.True(PcView.Search(code, "  studio "));
        Assert.True(PcView.Search(code, "CODE.EXE"));
        Assert.False(PcView.Search(code, "chrome"));
    }

    [Fact]
    public void Compact_keeps_five_then_only_busy_and_by_memory_the_top_ten()
    {
        var apps = Enumerable.Range(0, 14).Select(i => App($"a{i:00}", i == 9 ? 6 : 0.1, memoryMb: 1000 - i)).ToList();
        var byCpu = PcView.Compact(apps, AppSort.Cpu);
        Assert.Equal(["a00", "a01", "a02", "a03", "a04", "a09"], byCpu.Select(a => a.Key));
        Assert.Equal(10, PcView.Compact(apps, AppSort.Memory).Count);
        Assert.Equal(2, PcView.Compact(apps.Take(2).ToList(), AppSort.Cpu).Count);
    }

    [Fact]
    public void History_keeps_the_last_three_minutes_and_forgets_apps_that_left()
    {
        var history = new PcHistory();
        for (int i = 0; i < 200; i++)
            history.Add(i, 50, i % 2 == 0 ? null : 7, i < 10 ? [App("brief", 4), App("stays", i % 50)] : [App("stays", i % 50)]);
        Assert.Equal(PcHistory.Capacity, history.Cpu.Count);
        Assert.Equal(20, history.Cpu.ToArray()[0]);    // the oldest kept
        Assert.Equal(199, history.Cpu.Last);
        Assert.Equal(7, history.Disk.Last);
        Assert.Equal(0, history.Disk.ToArray()[^2]); // no disk reading counts as 0
        Assert.Null(history.App("brief"));            // gone for the whole window
        var stays = history.App("stays");
        Assert.NotNull(stays);
        Assert.Equal(49, stays!.Value.Cpu.Last);
        Assert.Equal(100L << 20, (long)stays.Value.Memory.Last);
    }
}
