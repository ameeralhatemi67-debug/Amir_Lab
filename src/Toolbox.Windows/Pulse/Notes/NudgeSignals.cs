using System.Runtime.InteropServices;
using Microsoft.Win32;
using Toolbox.Core.Pulse.Notes;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// What the nudge planner needs from Windows: time since the last key or mouse input, whether the
/// user is presenting, in a full-screen app or in quiet time, and the last unlock or resume.
/// </summary>
internal sealed class NudgeSignals : INudgeSignals, IDisposable
{
    private readonly Func<DateTime> _clock;
    private readonly Func<string, bool> _inUse;

    public NudgeSignals(Func<DateTime> clock, Func<string, bool> inUse)
    {
        _clock = clock;
        _inUse = inUse;
        try
        {
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPower;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ExternalException) { }
    }

    public DateTime Now => _clock();

    public DateTime? LastUnlockOrResume { get; private set; }

    public TimeSpan SinceLastInput
    {
        get
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            uint now = unchecked((uint)Environment.TickCount);
            return TimeSpan.FromMilliseconds(unchecked(now - info.dwTime));
        }
    }

    public bool Busy
    {
        get
        {
            try
            {
                if (SHQueryUserNotificationState(out var state) != 0) return false;
                // 2 busy (full screen), 3 presenting, 4 a game (D3D full screen), 7 quiet time.
                return state is 2 or 3 or 4 or 7;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
        }
    }

    public bool NoteInUse(string templateId) => _inUse(templateId);

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon or SessionSwitchReason.ConsoleConnect)
            LastUnlockOrResume = _clock();
    }

    private void OnPower(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) LastUnlockOrResume = _clock();
    }

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPower;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
