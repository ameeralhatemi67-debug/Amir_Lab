using System.Diagnostics;
using System.IO;
using Toolbox.Core.Processes;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Pulse;
using Xunit.Abstractions;

namespace Toolbox.Windows.Tests;

/// <summary>
/// The PC panel's reading of every process, checked against .NET's own view of this test process,
/// and its actions (pause, resume, efficiency mode, end) on throwaway child processes only.
/// </summary>
public class ProcessSamplerTests(ITestOutputHelper output) : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("implab-pc-");

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void The_sample_matches_this_process()
    {
        var me = Process.GetCurrentProcess();
        var clock = Stopwatch.StartNew();
        var snapshot = ProcessSampler.Take();
        clock.Stop();
        output.WriteLine($"{snapshot.Processes.Count} processes in {clock.Elapsed.TotalMilliseconds:F1} ms.");
        Assert.True(snapshot.Processes.Count > 20);

        var mine = Assert.Single(snapshot.Processes, p => p.Pid == me.Id);
        me.Refresh();
        Assert.Equal(me.StartTime.ToUniversalTime(), mine.CreatedUtc, TimeSpan.FromMilliseconds(1));
        Assert.Equal(me.SessionId, mine.SessionId);
        Assert.Equal(Path.GetFileName(me.MainModule!.FileName), mine.ImageName, ignoreCase: true);
        Assert.InRange(mine.CpuTime, me.TotalProcessorTime - TimeSpan.FromSeconds(1), me.TotalProcessorTime + TimeSpan.FromSeconds(1));
        Assert.InRange(mine.PrivateBytes, 1L << 20, me.WorkingSet64 + (64L << 20));
        Assert.Contains(snapshot.Processes, p => p.IsIdle);
        Assert.Contains(snapshot.Processes, p => p.Pid == 4);
        Assert.Contains(snapshot.Processes, p => p.Pid == me.Id && p.ParentPid > 0);
    }

    [Fact]
    public void Two_samples_give_this_process_its_cpu_and_disk()
    {
        var file = Path.Combine(_dir.FullName, "busy.bin");
        var before = ProcessSampler.Take();
        var spin = Stopwatch.StartNew();
        double x = 0;
        while (spin.ElapsedMilliseconds < 300) x += Math.Sqrt(x + 1);
        File.WriteAllBytes(file, new byte[4 << 20]);
        Thread.Sleep(50);
        var after = ProcessSampler.Take();
        var usage = ProcessMath.Between(before, after, Environment.ProcessorCount);
        var mine = Assert.Single(usage, u => u.Pid == Environment.ProcessId);
        output.WriteLine($"cpu {mine.Cpu:F1}% (x={x:F0}), disk {mine.DiskBytesPerSecond / 1e6:F1} MB/s, total {ProcessMath.TotalCpu(before, after, Environment.ProcessorCount):F1}%");
        Assert.True(mine.Cpu > 50.0 / Environment.ProcessorCount, $"{mine.Cpu}%");
        Assert.True(mine.DiskBytesPerSecond * (after.TakenUtc - before.TakenUtc).TotalSeconds >= (4 << 20) - 4096);
        Assert.InRange(ProcessMath.TotalCpu(before, after, Environment.ProcessorCount), 0, 100);
    }

    [Fact]
    public void The_monitor_groups_apps_and_hides_windows_own()
    {
        var monitor = new PcMonitor();
        Assert.False(monitor.Sample().Ready);
        Thread.Sleep(200);
        var reading = monitor.Sample();
        Assert.True(reading.Ready);
        Assert.Contains(reading.Apps, a => a.IsWindows && a.Processes.Any(p => p.Pid == 4));
        Assert.Contains(reading.Apps, a => a.IsWindows && a.ExeFile.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase));
        Assert.True(reading.BackgroundCount > 10);
        var mine = Assert.Single(reading.Apps, a => a.Processes.Any(p => p.Pid == Environment.ProcessId));
        Assert.False(mine.IsWindows);
        Assert.False(string.IsNullOrWhiteSpace(mine.Name));
        Assert.InRange(reading.Memory, 1, 100);
    }

    [Fact]
    public void A_reading_costs_little_once_warm()
    {
        var monitor = new PcMonitor();
        monitor.Sample();
        Thread.Sleep(100);
        monitor.Sample(); // names and files looked up once
        const int runs = 20;
        // Wall time of a reading, the median of many: an upper bound on its processor time (a
        // reading never waits), and steady where the test runner's other threads are not.
        double Cost(Action a)
        {
            var times = new List<double>();
            for (int i = 0; i < runs; i++)
            {
                Thread.Sleep(50);
                var clock = Stopwatch.StartNew();
                a();
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            return times[runs / 2];
        }
        double take = Cost(() => ProcessSampler.Take());
        double each = Cost(() => monitor.Sample());
        output.WriteLine($"{each:F1} ms per reading at most (Windows' process list alone {take:F1} ms), {monitor.Current.Apps.Count} apps.");
        // Once a second: about 1% of one core. Allow a slow PC twice that.
        Assert.True(each < 25, $"{each:F1} ms per reading");
    }

    [Fact]
    public void A_child_is_paused_resumed_slowed_and_ended()
    {
        var list = new PausedApps(Path.Combine(_dir.FullName, "pc-paused.json"));
        ProcessControl.UsePausedList(list);
        using var child = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            var sample = Assert.Single(ProcessSampler.Take().Processes, p => p.Pid == child.Id);

            Assert.Equal(1, ProcessControl.Pause([sample], "Ping"));
            Assert.True(AllSuspended(child));
            Assert.True(list.Contains(sample.Pid, sample.CreatedUtc));

            Assert.Equal(1, ProcessControl.Resume([sample], "Ping"));
            Assert.False(AllSuspended(child));
            Assert.Empty(list.All);

            // After a crash the list is still there: the next start resumes what it holds.
            ProcessControl.Pause([sample], "Ping");
            Assert.Equal(1, ProcessControl.ResumeSaved());
            Assert.False(AllSuspended(child));
            Assert.Empty(list.All);

            Assert.Equal(1, ProcessControl.SetEfficiency([sample], on: true));
            Assert.True(ProcessControl.IsEfficient(sample));
            Assert.Equal(ProcessPriorityClass.Idle, Process.GetProcessById(child.Id).PriorityClass);
            Assert.Equal(1, ProcessControl.SetEfficiency([sample], on: false));
            Assert.False(ProcessControl.IsEfficient(sample));

            // A reused PID (another start time) is left alone.
            var reused = sample with { CreatedUtc = sample.CreatedUtc.AddSeconds(-3) };
            Assert.Equal(0, ProcessControl.Pause([reused], "Ping"));
            Assert.Equal(0, ProcessControl.End([reused], "Ping"));
            Assert.False(child.HasExited);

            Assert.Equal(1, ProcessControl.End([sample], "Ping"));
            Assert.True(child.WaitForExit(5000));
        }
        finally
        {
            if (!child.HasExited) child.Kill();
        }
    }

    [Fact]
    public void Windows_critical_processes_and_imp_lab_are_refused()
    {
        var snapshot = ProcessSampler.Take();
        var csrss = snapshot.Processes.First(p => p.ImageName.Equals("csrss.exe", StringComparison.OrdinalIgnoreCase));
        var me = snapshot.Processes.Single(p => p.Pid == Environment.ProcessId);
        Assert.True(ProcessControl.IsCritical(csrss));
        Assert.True(ProcessControl.IsCritical(me));
        Assert.True(ProcessControl.IsCritical(snapshot.Processes.Single(p => p.Pid == 4)));
        Assert.Equal(0, ProcessControl.Pause([csrss, me], "x"));
        Assert.Equal(0, ProcessControl.End([csrss, me], "x"));
        Assert.Equal(0, ProcessControl.SetEfficiency([me], on: true));
    }

    private static bool AllSuspended(Process process)
    {
        process.Refresh();
        return process.Threads.Cast<ProcessThread>().All(t => t.ThreadState == System.Diagnostics.ThreadState.Wait && t.WaitReason == ThreadWaitReason.Suspended);
    }
}
