using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Processes;

namespace Toolbox.Windows.Interop;

/// <summary>
/// Which programs have a file open, through Windows' Restart Manager: the same API Explorer uses
/// for "The action can't be completed because the file is open in…". It needs no admin rights and
/// reads only; it never closes anything itself.
/// </summary>
internal static class FileLocks
{
    private const int ErrorMoreData = 234;
    private const int CchRmMaxAppName = 255;
    private const int CchRmMaxSvcName = 63;
    private const int CchRmSessionKey = 32;

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxAppName + 1)] public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CchRmMaxSvcName + 1)] public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, StringBuilder strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames,
        uint nApplications, RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);

    /// <summary>At most this many files are checked at once (the wheel can carry hundreds).</summary>
    public const int MaxFiles = 20;

    /// <summary>
    /// The programs holding any of <paramref name="paths"/> (folders and missing files are left
    /// out), one entry per process, in the order Windows gives them. Empty when nothing holds them
    /// or the check fails; a failure is logged, never thrown, since this is advice, not an action.
    /// </summary>
    public static IReadOnlyList<HolderProcess> Find(IEnumerable<string> paths)
    {
        var files = paths.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFiles).ToArray();
        if (files.Length == 0) return [];
        var key = new StringBuilder(CchRmSessionKey + 1);
        int error = RmStartSession(out uint session, 0, key);
        if (error != 0)
        {
            Log.Warn($"Who has it: Restart Manager would not start ({error}).");
            return [];
        }
        try
        {
            error = RmRegisterResources(session, (uint)files.Length, files, 0, null, 0, null);
            if (error != 0) { Log.Warn($"Who has it: files not registered ({error})."); return []; }

            uint needed = 0, count = 0, reasons = 0;
            RM_PROCESS_INFO[]? list = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                error = RmGetList(session, out needed, ref count, list, ref reasons);
                if (error == 0) break;
                if (error != ErrorMoreData) { Log.Warn($"Who has it: list failed ({error})."); return []; }
                // The list can grow between the two calls; ask again with room for a few more.
                count = needed + 4;
                list = new RM_PROCESS_INFO[count];
            }
            if (error != 0 || list is null || count == 0) return [];

            int self = Environment.ProcessId;
            var holders = new List<HolderProcess>();
            foreach (var info in list.Take((int)count))
            {
                int pid = info.Process.dwProcessId;
                if (holders.Any(h => h.Pid == pid)) continue;
                var started = ToUtc(info.Process.ProcessStartTime);
                var path = ImagePath(pid);
                var kind = pid == self ? HolderKind.ImpLab : HolderProcess.KindFrom(info.ApplicationType);
                bool elevated = kind is not (HolderKind.Windows or HolderKind.Service or HolderKind.ImpLab) && IsElevated(pid);
                string name = string.IsNullOrWhiteSpace(info.strAppName) ? (path is null ? $"PID {pid}" : IOPath.GetFileNameWithoutExtension(path)) : info.strAppName.Trim();
                string? service = string.IsNullOrWhiteSpace(info.strServiceShortName) ? null : info.strServiceShortName.Trim();
                holders.Add(new HolderProcess(pid, started, name, path, kind, elevated, service));
            }
            return holders;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            Log.Warn($"Who has it: {ex.Message}");
            return [];
        }
        finally
        {
            RmEndSession(session);
        }
    }

    /// <summary>Loads Restart Manager once, so the first real check on the wheel is as fast as later ones.</summary>
    public static void WarmUp()
    {
        try
        {
            if (RmStartSession(out uint session, 0, new StringBuilder(CchRmSessionKey + 1)) == 0) RmEndSession(session);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    private static DateTime ToUtc(System.Runtime.InteropServices.ComTypes.FILETIME time)
    {
        long ticks = ((long)(uint)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime;
        return ticks <= 0 ? default : DateTime.FromFileTimeUtc(ticks);
    }

    internal static string? ImagePath(int pid) => HolderControl.ImagePath(pid);

    private static bool IsElevated(int pid) => HolderControl.IsElevated(pid);
}

/// <summary>
/// Acts on a holder: show its window, ask it to close, end it, or restart Explorer. Every action
/// first checks that the PID still names the same process (its start time), so a PID that Windows
/// gave to another program in the meantime is never touched. Windows' critical processes are refused.
/// </summary>
internal static partial class HolderControl
{
    private const uint ProcessTerminate = 0x0001;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevationClass = 20;
    private const uint WmClose = 0x0010;
    private const int SwRestore = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint Low, High; }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(IntPtr process, out FILETIME creation, out FILETIME exit, out FILETIME kernel, out FILETIME user);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(IntPtr process, int flags, char* name, ref int size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(IntPtr process, uint exitCode);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr window, out int pid);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr window, uint command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    private static partial int GetWindowTextLength(IntPtr window);

    /// <summary>The process's program file, or null when Windows won't say (it may have ended).</summary>
    public static string? ImagePath(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new char[1024];
            int size = buffer.Length;
            unsafe
            {
                fixed (char* name = buffer)
                    return QueryFullProcessImageName(handle, 0, name, ref size) ? new string(buffer, 0, size) : null;
            }
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>
    /// True when the process runs with administrator rights. Imp Lab runs without them, so Windows
    /// refuses to show us such a process's token; that refusal is the answer.
    /// </summary>
    public static bool IsElevated(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(handle, TokenQuery, out var token)) return Marshal.GetLastPInvokeError() == 5; // access denied
            try { return GetTokenInformation(token, TokenElevationClass, out int elevated, sizeof(int), out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>When the process started, or null when it has ended (or Windows won't say).</summary>
    public static DateTime? StartedUtc(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!GetProcessTimes(handle, out var created, out _, out _, out _)) return null;
            long ticks = ((long)created.High << 32) | created.Low;
            return ticks <= 0 ? null : DateTime.FromFileTimeUtc(ticks);
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>True while the PID still names the very process that was found (not a reused PID).</summary>
    public static bool IsSame(HolderProcess holder) =>
        StartedUtc(holder.Pid) is { } started && Math.Abs((started - holder.StartedUtc).TotalMilliseconds) < 1;

    /// <summary>The holder's visible top-level windows that have a title (its real windows, not helpers).</summary>
    public static IReadOnlyList<IntPtr> Windows(int pid)
    {
        var found = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out int owner);
            if (owner == pid && IsWindowVisible(window) && GetWindow(window, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowTextLength(window) > 0)
                found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool HasWindow(HolderProcess holder) => Windows(holder.Pid).Count > 0;

    /// <summary>Every PID that owns a visible, titled top-level window (one pass over the windows).</summary>
    public static HashSet<int> WindowOwners()
    {
        var owners = new HashSet<int>();
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindow(window, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowTextLength(window) > 0)
            {
                GetWindowThreadProcessId(window, out int owner);
                owners.Add(owner);
            }
            return true;
        }, IntPtr.Zero);
        return owners;
    }

    /// <summary>Brings the holder's first window to the front (restoring it if minimised).</summary>
    public static bool Show(HolderProcess holder)
    {
        if (!IsSame(holder)) return false;
        var window = Windows(holder.Pid).FirstOrDefault();
        if (window == IntPtr.Zero) return false;
        if (IsIconic(window)) ShowWindow(window, SwRestore);
        return SetForegroundWindow(window);
    }

    /// <summary>Asks the holder to close, as its X button would: it may ask to save, or refuse.</summary>
    public static bool Close(HolderProcess holder)
    {
        if (holder.IsCritical || holder.Kind is HolderKind.ImpLab or HolderKind.Service || !IsSame(holder)) return false;
        var windows = Windows(holder.Pid);
        foreach (var window in windows) PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero);
        return windows.Count > 0;
    }

    /// <summary>Forces the holder to quit. Unsaved work in it is lost; the card asks the user first.</summary>
    public static bool End(HolderProcess holder)
    {
        if (holder.IsCritical || holder.Kind is HolderKind.ImpLab or HolderKind.Service || holder.Elevated || !IsSame(holder)) return false;
        var handle = OpenProcess(ProcessTerminate | ProcessQueryLimitedInformation, false, holder.Pid);
        if (handle == IntPtr.Zero) return false;
        try
        {
            if (!TerminateProcess(handle, 1)) return false;
            WaitForSingleObject(handle, 3000);
            Log.Info($"Who has it: ended {holder.ExeName} (PID {holder.Pid}).");
            return true;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>
    /// Restarts File Explorer: ends the Explorer process found (Windows starts the shell again by
    /// itself), and starts it if it hasn't come back after a moment.
    /// </summary>
    public static async Task<bool> RestartExplorer(HolderProcess holder)
    {
        if (holder.Kind != HolderKind.Explorer || !IsSame(holder)) return false;
        var handle = OpenProcess(ProcessTerminate, false, holder.Pid);
        if (handle == IntPtr.Zero) return false;
        try { if (!TerminateProcess(handle, 1)) return false; }
        finally { CloseHandle(handle); }
        Log.Info($"Who has it: restarted Explorer (PID {holder.Pid}).");
        await Task.Delay(2500);
        if (Process.GetProcessesByName("explorer").Length == 0)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); }
            catch (Win32Exception ex) { Log.Warn($"Who has it: Explorer did not start again: {ex.Message}"); }
        }
        return true;
    }

    public static void OpenServices()
    {
        try { Process.Start(new ProcessStartInfo("services.msc") { UseShellExecute = true }); }
        catch (Win32Exception ex) { Log.Warn($"Who has it: Services did not open: {ex.Message}"); }
    }
}
