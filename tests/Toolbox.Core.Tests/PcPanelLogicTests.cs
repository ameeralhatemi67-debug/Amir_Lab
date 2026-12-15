using Toolbox.Core.Processes;

namespace Toolbox.Core.Tests;

/// <summary>The PC panel's arithmetic and rules: usage from two samples, apps, the busy tile, buttons, the paused list.</summary>
public class PcPanelLogicTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Started = T0.AddHours(-1);

    private static ProcessSample P(int pid, double cpuSeconds, long io = 0, DateTime? created = null, string image = "app.exe", int session = 1, long memory = 10 << 20) =>
        new(pid, 1, created ?? Started, TimeSpan.FromSeconds(cpuSeconds), memory, io, session, image);

    [Fact]
    public void Cpu_and_disk_come_from_the_difference_between_two_samples()
    {
        var before = new ProcessSnapshot(T0, [P(0, 100), P(10, 5, io: 1000)]);
        var after = new ProcessSnapshot(T0.AddSeconds(2), [P(0, 106), P(10, 6, io: 5000)]);
        var usage = Assert.Single(ProcessMath.Between(before, after, processors: 4));
        Assert.Equal(10, usage.Pid);
        Assert.Equal(12.5, usage.Cpu, 3);                 // 1 s of 8 core-seconds
        Assert.Equal(2000, usage.DiskBytesPerSecond, 3);  // 4000 bytes in 2 s
        Assert.Equal(25, ProcessMath.TotalCpu(before, after, 4), 3); // idle used 6 of 8
    }

    [Fact]
    public void A_process_that_started_in_between_counts_all_it_did_and_one_that_ended_is_gone()
    {
        var before = new ProcessSnapshot(T0, [P(0, 0), P(10, 5), P(11, 1)]);
        var after = new ProcessSnapshot(T0.AddSeconds(1), [P(0, 0), P(10, 5), P(12, 0.5, io: 300, created: T0.AddMilliseconds(400))]);
        var usage = ProcessMath.Between(before, after, 1);
        Assert.Equal([10, 12], usage.Select(u => u.Pid));
        Assert.Equal(50, usage.Single(u => u.Pid == 12).Cpu, 3);
        Assert.Equal(300, usage.Single(u => u.Pid == 12).DiskBytesPerSecond, 3);
    }

    [Fact]
    public void A_reused_PID_starts_from_zero_instead_of_going_negative()
    {
        var before = new ProcessSnapshot(T0, [P(10, 500)]);
        var after = new ProcessSnapshot(T0.AddSeconds(1), [P(10, 0.25, created: T0.AddMilliseconds(500))]);
        Assert.Equal(25, Assert.Single(ProcessMath.Between(before, after, 1)).Cpu, 3);
        Assert.Equal(0, ProcessMath.CpuPercent(TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(1), 1));
        Assert.Equal(100, ProcessMath.CpuPercent(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(1), 1));
    }

    [Fact]
    public void Processes_of_one_program_are_one_app_and_windows_own_are_marked()
    {
        var chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        var notepad = @"C:\Program Files\WindowsApps\Microsoft.WindowsNotepad_11.2410.21.0_x64__8wekyb3d8bbwe\Notepad\Notepad.exe";
        var paths = new Dictionary<int, string?>
        {
            [20] = chrome, [21] = chrome, [22] = chrome,
            [30] = notepad,
            [40] = @"C:\Windows\System32\svchost.exe",
            [41] = @"C:\Windows\explorer.exe",
            [42] = @"C:\Windows\System32\mspaint.exe",
            [50] = null,
        };
        ProcessUsage U(int pid, double cpu, string image, int session = 1) => new(P(pid, 0, image: image, session: session), cpu, 0);
        var usage = new[]
        {
            U(4, 0.1, "System", 0), U(20, 10, "chrome.exe"), U(21, 5, "chrome.exe"), U(22, 1, "chrome.exe"),
            U(30, 2, "Notepad.exe"), U(40, 3, "svchost.exe", 0), U(41, 1, "explorer.exe"), U(42, 0, "mspaint.exe"),
            U(50, 0, "lsass.exe"),
        };
        var apps = AppGrouper.Group(usage, p => paths.GetValueOrDefault(p.Pid), path => Path.GetFileNameWithoutExtension(path), withWindows: new HashSet<int> { 42 }, @"C:\Windows");

        var chromeApp = Assert.Single(apps, a => a.Name == "chrome");
        Assert.Equal(3, chromeApp.Count);
        Assert.Equal(16, chromeApp.Cpu, 3);
        Assert.Equal(30L << 20, chromeApp.Memory);
        Assert.False(chromeApp.IsWindows);
        Assert.Equal("package:microsoft.windowsnotepad", Assert.Single(apps, a => a.Name == "Notepad").Key);
        Assert.True(Assert.Single(apps, a => a.Name == "svchost").IsWindows);
        Assert.True(Assert.Single(apps, a => a.Key == "process:system").IsWindows);
        Assert.True(Assert.Single(apps, a => a.Key == "process:lsass.exe").IsWindows);   // protected, no path: named as critical
        var explorer = Assert.Single(apps, a => a.Name == "explorer");
        Assert.False(explorer.IsWindows);
        Assert.True(explorer.IsExplorer);
        Assert.False(Assert.Single(apps, a => a.Name == "mspaint").IsWindows);           // in the Windows folder, but with a window

        Assert.Equal(["chrome", "svchost", "Notepad"], AppGrouper.Sort(apps, AppSort.Cpu).Take(3).Select(a => a.Name));
    }

    [Fact]
    public void The_tile_turns_busy_only_after_five_seconds_over_80()
    {
        var meter = new BusyMeter();
        Assert.False(meter.Update(99)); // a spike
        Assert.False(meter.Update(30));
        foreach (var _ in Enumerable.Range(0, 4)) Assert.False(meter.Update(90));
        Assert.True(meter.Update(85));  // the fifth second
        Assert.True(meter.Update(75));  // still busy between 70 and 80
        Assert.False(meter.Update(60));
    }

    [Fact]
    public void Each_app_gets_the_buttons_it_can_use()
    {
        Assert.Equal([PcAction.End, PcAction.Pause, PcAction.EfficiencyOn, PcAction.OpenLocation], PcChoices.For(new PcAppState()));
        Assert.Equal([PcAction.EndNow, PcAction.Pause, PcAction.EfficiencyOff, PcAction.OpenLocation], PcChoices.For(new PcAppState(CloseAsked: true, IsEfficient: true)));
        Assert.Equal([PcAction.Resume, PcAction.OpenLocation], PcChoices.For(new PcAppState(IsPaused: true)));
        Assert.Equal([PcAction.RestartExplorer, PcAction.OpenLocation], PcChoices.For(new PcAppState(IsExplorer: true)));
        Assert.Equal([PcAction.OpenLocation], PcChoices.For(new PcAppState(IsWindows: true)));
        Assert.Equal([PcAction.OpenLocation], PcChoices.For(new PcAppState(IsCritical: true)));
        Assert.Equal([PcAction.OpenLocation], PcChoices.For(new PcAppState(IsElevated: true)));
        Assert.Equal([PcAction.OpenLocation], PcChoices.For(new PcAppState(IsImpLab: true)));
        Assert.Empty(PcChoices.For(new PcAppState(IsCritical: true, HasPath: false)));
    }

    [Fact]
    public void The_paused_list_is_kept_in_a_file_until_taken()
    {
        var dir = Directory.CreateTempSubdirectory("implab-paused-");
        try
        {
            var file = Path.Combine(dir.FullName, "pc-paused.json");
            var list = new PausedApps(file);
            list.Add([new PausedProcess(10, Started, "Notepad"), new PausedProcess(11, Started, "Notepad")]);
            list.Add([new PausedProcess(10, Started, "Notepad")]);
            Assert.Equal(2, new PausedApps(file).All.Count); // read back by a fresh instance, as after a crash
            Assert.True(list.Contains(10, Started));
            Assert.False(list.Contains(10, Started.AddSeconds(1)));

            list.Remove([(11, Started)]);
            Assert.Equal([10], list.All.Select(p => p.Pid));
            Assert.Equal([10], list.TakeAll().Select(p => p.Pid));
            Assert.Empty(list.All);
            Assert.False(File.Exists(file));

            File.WriteAllText(file, "not json");
            Assert.Empty(new PausedApps(file).All);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
