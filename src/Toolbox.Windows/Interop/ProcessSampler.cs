using System.Runtime.InteropServices;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Processes;

namespace Toolbox.Windows.Interop;

/// <summary>
/// Every process on the PC in one call (<c>NtQuerySystemInformation(SystemProcessInformation)</c>):
/// PID, parent, start time, processor time, private memory, bytes read and written, session and
/// name. One call is far cheaper than opening each process (<c>Process.GetProcesses()</c>). Used only
/// while the PC panel or the PC tile's card is open; nothing samples while they are closed.
/// </summary>
internal static class ProcessSampler
{
    private const int SystemProcessInformation = 5;
    private const uint StatusInfoLengthMismatch = 0xC0000004;

    // SYSTEM_PROCESS_INFORMATION on 64-bit Windows (stable since Windows Vista).
    private const int OffNext = 0x00;
    private const int OffPrivateWorkingSet = 0x08;
    private const int OffCreateTime = 0x20;
    private const int OffUserTime = 0x28;
    private const int OffKernelTime = 0x30;
    private const int OffNameLength = 0x38;
    private const int OffNameBuffer = 0x40;
    private const int OffPid = 0x50;
    private const int OffParent = 0x58;
    private const int OffSession = 0x64;
    private const int OffReadBytes = 0xE8;
    private const int OffWriteBytes = 0xF0;

    [DllImport("ntdll.dll")]
    private static extern unsafe uint NtQuerySystemInformation(int infoClass, byte* buffer, int length, out int needed);

    private static byte[] _buffer = new byte[512 * 1024];
    private static readonly object Gate = new();

    /// <summary>All processes now, or an empty snapshot if Windows refuses (logged once).</summary>
    public static unsafe ProcessSnapshot Take()
    {
        var taken = DateTime.UtcNow;
        if (!Environment.Is64BitProcess) return new ProcessSnapshot(taken, []);
        lock (Gate)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                fixed (byte* start = _buffer)
                {
                    uint status = NtQuerySystemInformation(SystemProcessInformation, start, _buffer.Length, out int needed);
                    if (status == StatusInfoLengthMismatch)
                    {
                        _buffer = new byte[Math.Max(needed, _buffer.Length) + 64 * 1024];
                        continue;
                    }
                    if (status != 0)
                    {
                        Log.Warn($"PC: process list failed (0x{status:X8}).");
                        return new ProcessSnapshot(taken, []);
                    }
                    taken = DateTime.UtcNow;
                    return new ProcessSnapshot(taken, Parse(start, _buffer.Length));
                }
            }
        }
        return new ProcessSnapshot(taken, []);
    }

    private static unsafe List<ProcessSample> Parse(byte* start, int length)
    {
        var list = new List<ProcessSample>(400);
        int offset = 0;
        while (offset + 0x100 <= length)
        {
            byte* entry = start + offset;
            int pid = (int)*(long*)(entry + OffPid);
            int nameLength = *(ushort*)(entry + OffNameLength);
            char* name = *(char**)(entry + OffNameBuffer);
            string image = pid == 0 ? "Idle" : name != null && nameLength > 0 ? new string(name, 0, nameLength / 2) : pid == 4 ? "System" : "";
            long created = *(long*)(entry + OffCreateTime);
            list.Add(new ProcessSample(
                pid,
                (int)*(long*)(entry + OffParent),
                created > 0 ? DateTime.FromFileTimeUtc(created) : DateTime.MinValue,
                TimeSpan.FromTicks(*(long*)(entry + OffUserTime) + *(long*)(entry + OffKernelTime)),
                *(long*)(entry + OffPrivateWorkingSet),
                *(long*)(entry + OffReadBytes) + *(long*)(entry + OffWriteBytes),
                *(int*)(entry + OffSession),
                image));
            uint next = *(uint*)(entry + OffNext);
            if (next == 0) break;
            offset += (int)next;
        }
        return list;
    }
}

/// <summary>
/// How busy the disks are (100 minus "% Idle Time" of all physical disks), from Windows' own
/// performance counters. Open only while the PC panel is; null until it has two readings.
/// </summary>
internal sealed class DiskMeter : IDisposable
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhFmtNoCap100 = 0x00008000;

    [StructLayout(LayoutKind.Explicit)]
    private struct PdhValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PdhValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private IntPtr _query;
    private IntPtr _counter;

    public DiskMeter()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
            if (PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out _counter) != 0) { Dispose(); return; }
            PdhCollectQueryData(_query);
        }
        catch (DllNotFoundException) { _query = IntPtr.Zero; }
    }

    /// <summary>Percent busy since the last reading, or null when not known.</summary>
    public double? Read()
    {
        if (_query == IntPtr.Zero) return null;
        if (PdhCollectQueryData(_query) != 0) return null;
        if (PdhGetFormattedCounterValue(_counter, PdhFmtDouble | PdhFmtNoCap100, out _, out var value) != 0 || value.Status > 1) return null;
        return Math.Clamp(100 - value.Value, 0, 100);
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}

/// <summary>
/// How busy the graphics card is, in total and for each process, from Windows' "GPU Engine"
/// counters (the ones Task Manager reads). Like Task Manager, a process's figure is its busiest
/// engine (3D, video decode, copy…), and the card's is the busiest engine across all processes.
/// Null until it has two readings, or on a PC without the counters.
/// </summary>
internal sealed class GpuMeter : IDisposable
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhFmtNoCap100 = 0x00008000;
    private const uint PdhMoreData = 0x800007D2;

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private IntPtr _query;
    private IntPtr _counter;

    public GpuMeter()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) { _query = IntPtr.Zero; return; }
            if (PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _counter) != 0) { Dispose(); return; }
            PdhCollectQueryData(_query);
        }
        catch (DllNotFoundException) { _query = IntPtr.Zero; }
    }

    /// <summary>The card's busiest engine, and each process's (by PID), since the last reading.</summary>
    public (double Total, IReadOnlyDictionary<int, double> ByPid)? Read()
    {
        if (_query == IntPtr.Zero || PdhCollectQueryData(_query) != 0) return null;
        uint size = 0;
        uint status = PdhGetFormattedCounterArray(_counter, PdhFmtDouble | PdhFmtNoCap100, ref size, out uint count, IntPtr.Zero);
        if (status != PdhMoreData || size == 0) return status == 0 ? (0, new Dictionary<int, double>()) : null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PdhFmtDouble | PdhFmtNoCap100, ref size, out count, buffer) != 0) return null;
            var engines = new Dictionary<string, double>(StringComparer.Ordinal);
            var perPid = new Dictionary<(int, string), double>();
            int item = IntPtr.Size + 16; // name pointer, then { status, padding, double }
            for (int i = 0; i < count; i++)
            {
                var at = buffer + i * item;
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(at));
                uint cstatus = (uint)Marshal.ReadInt32(at + IntPtr.Size);
                double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(at + IntPtr.Size + 8));
                if (name is null || cstatus > 1 || value <= 0) continue;
                if (Parse(name) is not { } parsed) continue;
                engines[parsed.Engine] = engines.GetValueOrDefault(parsed.Engine) + value;
                perPid[(parsed.Pid, parsed.Engine)] = perPid.GetValueOrDefault((parsed.Pid, parsed.Engine)) + value;
            }
            var byPid = new Dictionary<int, double>();
            foreach (var ((pid, _), value) in perPid) byPid[pid] = Math.Min(100, Math.Max(byPid.GetValueOrDefault(pid), value));
            return (Math.Min(100, engines.Count == 0 ? 0 : engines.Values.Max()), byPid);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>"pid_1234_luid_0x0_0xD1B2_phys_0_eng_3_engtype_3D" → PID 1234, engine "0x0_0xD1B2_phys_0_eng_3".</summary>
    internal static (int Pid, string Engine)? Parse(string instance)
    {
        if (!instance.StartsWith("pid_", StringComparison.Ordinal)) return null;
        int end = instance.IndexOf('_', 4);
        if (end < 0 || !int.TryParse(instance.AsSpan(4, end - 4), out int pid)) return null;
        int luid = instance.IndexOf("luid_", end, StringComparison.Ordinal);
        int type = instance.IndexOf("_engtype_", end, StringComparison.Ordinal);
        if (luid < 0) return null;
        return (pid, type > luid ? instance[(luid + 5)..type] : instance[(luid + 5)..]);
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}
