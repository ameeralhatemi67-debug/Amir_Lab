using System.Runtime.InteropServices;
using Toolbox.Core;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Processes;

namespace Toolbox.Windows.Interop;

/// <summary>
/// What the PC panel does to a process: pause and resume it, put it in Windows' efficiency mode,
/// or end it. Every action first checks the PID still names the process that was listed (its start
/// time), and refuses Windows' critical processes and Imp Lab itself. Paused processes are written
/// to <see cref="Paused"/> so they are resumed when Imp Lab quits, or on its next start after a crash.
/// </summary>
internal static partial class ProcessControl
{
    private const uint ProcessTerminate = 0x0001;
    private const uint ProcessSetInformation = 0x0200;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessSuspendResume = 0x0800;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ProcessPowerThrottling = 4;
    private const uint PowerThrottlingCurrentVersion = 1;
    private const uint PowerThrottlingExecutionSpeed = 0x1;
    private const uint IdlePriorityClass = 0x40;
    private const uint NormalPriorityClass = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("ntdll.dll")]
    private static partial int NtSuspendProcess(IntPtr process);

    [LibraryImport("ntdll.dll")]
    private static partial int NtResumeProcess(IntPtr process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsProcessCritical(IntPtr process, [MarshalAs(UnmanagedType.Bool)] out bool critical);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPriorityClass(IntPtr process, uint priority);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint GetPriorityClass(IntPtr process);

    private static PausedApps? _paused;

    /// <summary>The paused list in Imp Lab's data folder.</summary>
    public static PausedApps Paused => _paused ??= new PausedApps(IOPath.Combine(AppPaths.DataDir, "pc-paused.json"));

    /// <summary>For tests: a paused list somewhere else.</summary>
    internal static void UsePausedList(PausedApps list) => _paused = list;

    /// <summary>
    /// Windows' critical processes (the names Imp Lab never touches, or ones Windows marks critical:
    /// ending them stops the PC) and Imp Lab itself.
    /// </summary>
    public static bool IsCritical(ProcessSample process)
    {
        if (process.Pid <= 4 || process.Pid == Environment.ProcessId) return true;
        var name = process.ImageName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process.ImageName[..^4] : process.ImageName;
        if (HolderProcess.CriticalNames.Contains(name)) return true;
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, process.Pid);
        if (handle == IntPtr.Zero) return false;
        try { return IsProcessCritical(handle, out bool critical) && critical; }
        finally { CloseHandle(handle); }
    }

    /// <summary>True while the PID still names the process that was sampled.</summary>
    public static bool IsSame(ProcessSample process) =>
        HolderControl.StartedUtc(process.Pid) is { } started && Math.Abs((started - process.CreatedUtc).TotalMilliseconds) < 1;

    /// <summary>Pauses every process of an app; returns how many were paused.</summary>
    public static int Pause(IEnumerable<ProcessSample> processes, string name)
    {
        var done = new List<PausedProcess>();
        foreach (var p in processes)
        {
            if (IsCritical(p) || !IsSame(p)) continue;
            if (WithHandle(p.Pid, ProcessSuspendResume, h => NtSuspendProcess(h) == 0)) done.Add(new PausedProcess(p.Pid, p.CreatedUtc, name));
        }
        if (done.Count > 0)
        {
            Paused.Add(done);
            Log.Info($"PC: paused {name} ({done.Count} process{(done.Count == 1 ? "" : "es")}).");
        }
        return done.Count;
    }

    /// <summary>Resumes every process of an app that Imp Lab paused.</summary>
    public static int Resume(IEnumerable<ProcessSample> processes, string name)
    {
        int count = 0;
        var resumed = new List<(int, DateTime)>();
        foreach (var p in processes)
        {
            resumed.Add((p.Pid, p.CreatedUtc));
            if (IsSame(p) && WithHandle(p.Pid, ProcessSuspendResume, h => NtResumeProcess(h) == 0)) count++;
        }
        Paused.Remove(resumed);
        if (count > 0) Log.Info($"PC: resumed {name}.");
        return count;
    }

    /// <summary>
    /// Resumes everything on the paused list: called when Imp Lab quits, and when it starts (after a
    /// crash, a paused program would otherwise stay frozen).
    /// </summary>
    public static int ResumeSaved()
    {
        int count = 0;
        try
        {
            foreach (var p in Paused.TakeAll())
            {
                var sample = new ProcessSample(p.Pid, 0, p.CreatedUtc, TimeSpan.Zero, 0, 0, 1, p.Name);
                if (IsSame(sample) && WithHandle(p.Pid, ProcessSuspendResume, h => NtResumeProcess(h) == 0)) count++;
            }
            if (count > 0) Log.Info($"PC: resumed {count} process(es) Imp Lab had paused.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"PC: paused list not read: {ex.Message}");
        }
        return count;
    }

    /// <summary>
    /// Efficiency mode, as Task Manager's: Windows runs the process slower to save power (EcoQoS) at
    /// the lowest priority. Off returns both to Windows' choice.
    /// </summary>
    public static int SetEfficiency(IEnumerable<ProcessSample> processes, bool on)
    {
        int count = 0;
        foreach (var p in processes)
        {
            if (IsCritical(p) || !IsSame(p)) continue;
            if (WithHandle(p.Pid, ProcessSetInformation | ProcessQueryLimitedInformation, h =>
            {
                var state = new PowerThrottlingState
                {
                    Version = PowerThrottlingCurrentVersion,
                    ControlMask = on ? PowerThrottlingExecutionSpeed : 0,
                    StateMask = on ? PowerThrottlingExecutionSpeed : 0,
                };
                bool throttled = SetProcessInformation(h, ProcessPowerThrottling, ref state, Marshal.SizeOf<PowerThrottlingState>());
                bool priority = SetPriorityClass(h, on ? IdlePriorityClass : NormalPriorityClass);
                return throttled || priority;
            })) count++;
        }
        return count;
    }

    /// <summary>True when the process runs in efficiency mode (throttled and at idle priority).</summary>
    public static bool IsEfficient(ProcessSample process) => WithHandle(process.Pid, ProcessQueryLimitedInformation | ProcessQueryInformation, h =>
    {
        var state = new PowerThrottlingState { Version = PowerThrottlingCurrentVersion };
        bool throttled = GetProcessInformation(h, ProcessPowerThrottling, ref state, Marshal.SizeOf<PowerThrottlingState>())
            && (state.ControlMask & state.StateMask & PowerThrottlingExecutionSpeed) != 0;
        return throttled && GetPriorityClass(h) == IdlePriorityClass;
    });

    /// <summary>Forces every process of an app to quit (after the start-time check); returns how many ended.</summary>
    public static int End(IEnumerable<ProcessSample> processes, string name)
    {
        int count = 0;
        foreach (var p in processes)
        {
            if (IsCritical(p)) continue;
            if (HolderControl.End(ToHolder(p, name))) count++;
        }
        return count;
    }

    /// <summary>Asks each window of the app to close (it may ask to save first); returns how many were asked.</summary>
    public static int Close(IEnumerable<ProcessSample> processes, string name)
    {
        int count = 0;
        foreach (var p in processes)
            if (!IsCritical(p) && HolderControl.Close(ToHolder(p, name))) count++;
        return count;
    }

    public static bool HasWindow(IEnumerable<ProcessSample> processes) => processes.Any(p => HolderControl.Windows(p.Pid).Count > 0);

    public static bool IsElevated(IEnumerable<ProcessSample> processes) => processes.Any(p => HolderControl.IsElevated(p.Pid));

    internal static HolderProcess ToHolder(ProcessSample p, string name) =>
        new(p.Pid, p.CreatedUtc, name, null, string.Equals(p.ImageName, "explorer.exe", StringComparison.OrdinalIgnoreCase) ? HolderKind.Explorer : HolderKind.App);

    private static bool WithHandle(int pid, uint access, Func<IntPtr, bool> action)
    {
        var handle = OpenProcess(access, false, pid);
        if (handle == IntPtr.Zero) return false;
        try { return action(handle); }
        finally { CloseHandle(handle); }
    }
}
