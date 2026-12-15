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
