namespace Toolbox.Core.Processes;

/// <summary>
/// One process as Windows reported it at one moment: its times are totals since it started, so
/// usage comes from the difference between two samples (<see cref="ProcessMath.Between"/>).
/// </summary>
/// <param name="CreatedUtc">When it started; with the PID, this names the process (PIDs are reused).</param>
/// <param name="CpuTime">Processor time used since it started (kernel plus user).</param>
/// <param name="PrivateBytes">Memory only it uses (its private working set), as Task Manager's Memory column.</param>
/// <param name="IoBytes">Bytes read and written since it started (files, disk and devices).</param>
public sealed record ProcessSample(int Pid, int ParentPid, DateTime CreatedUtc, TimeSpan CpuTime, long PrivateBytes, long IoBytes, int SessionId, string ImageName)
{
    /// <summary>Windows' "System Idle Process": its CPU time is the time nothing ran.</summary>
    public bool IsIdle => Pid == 0;
}

/// <summary>Every process at one moment.</summary>
public sealed record ProcessSnapshot(DateTime TakenUtc, IReadOnlyList<ProcessSample> Processes);

/// <summary>A process with its usage over the time between two samples.</summary>
/// <param name="Cpu">Share of the whole processor (all cores), 0 to 100.</param>
public sealed record ProcessUsage(ProcessSample Process, double Cpu, double DiskBytesPerSecond)
{
    public int Pid => Process.Pid;
}

public static class ProcessMath
{
    /// <summary>
    /// Usage of every process in <paramref name="after"/> since <paramref name="before"/>. A process
    /// is matched by PID and start time, so a PID reused by a new program starts from zero. One that
    /// started between the two samples counts everything it has done (it all happened in between);
    /// one that ended is simply not in the result. The idle process is left out.
    /// </summary>
    public static IReadOnlyList<ProcessUsage> Between(ProcessSnapshot before, ProcessSnapshot after, int processors)
    {
        var elapsed = after.TakenUtc - before.TakenUtc;
        var earlier = new Dictionary<(int, DateTime), ProcessSample>();
        foreach (var p in before.Processes) earlier.TryAdd((p.Pid, p.CreatedUtc), p);
        var result = new List<ProcessUsage>(after.Processes.Count);
        foreach (var p in after.Processes)
        {
            if (p.IsIdle) continue;
            TimeSpan cpu;
            long io;
            if (earlier.TryGetValue((p.Pid, p.CreatedUtc), out var was))
            {
                cpu = p.CpuTime - was.CpuTime;
                io = p.IoBytes - was.IoBytes;
            }
            else if (p.CreatedUtc >= before.TakenUtc)
            {
                cpu = p.CpuTime;
                io = p.IoBytes;
            }
            else
            {
                cpu = TimeSpan.Zero; // it was there but not in the first sample: nothing to compare with
                io = 0;
            }
            result.Add(new ProcessUsage(p, CpuPercent(cpu, elapsed, processors), Rate(io, elapsed)));
        }
        return result;
    }

    /// <summary>The whole processor's use: everything but the idle process's share.</summary>
    public static double TotalCpu(ProcessSnapshot before, ProcessSnapshot after, int processors)
    {
        var idleBefore = before.Processes.FirstOrDefault(p => p.IsIdle);
        var idleAfter = after.Processes.FirstOrDefault(p => p.IsIdle);
        if (idleBefore is null || idleAfter is null) return 0;
        return Math.Clamp(100 - CpuPercent(idleAfter.CpuTime - idleBefore.CpuTime, after.TakenUtc - before.TakenUtc, processors), 0, 100);
    }

    public static double CpuPercent(TimeSpan used, TimeSpan elapsed, int processors)
    {
        if (elapsed <= TimeSpan.Zero || processors <= 0 || used <= TimeSpan.Zero) return 0;
        return Math.Clamp(100.0 * used.Ticks / (elapsed.Ticks * (double)processors), 0, 100);
    }

    private static double Rate(long bytes, TimeSpan elapsed) =>
        elapsed <= TimeSpan.Zero || bytes <= 0 ? 0 : bytes / elapsed.TotalSeconds;
}

/// <summary>
/// The PC tile's busy state: amber only once the processor has stayed over 80% for about five
/// seconds (one reading a second), so a short spike doesn't light it. It clears once use falls
/// below 70%.
/// </summary>
public sealed class BusyMeter(double over = 80, double clearBelow = 70, int seconds = 5)
{
    private int _run;

    public bool IsBusy { get; private set; }

    public bool Update(double cpu)
    {
        if (cpu > over) _run++;
        else if (cpu < clearBelow) _run = 0;
        if (_run >= seconds) IsBusy = true;
        else if (cpu < clearBelow) IsBusy = false;
        return IsBusy;
    }
}
