using Toolbox.Core.Settings;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Home;

/// <summary>
/// The global shortcut that opens the shortcut cheat sheet. It belongs to the app, not to a tool,
/// so it has its own registration; it is edited with the same <see cref="ShortcutBox"/> as the
/// tools' shortcuts and checked against theirs.
/// </summary>
internal sealed class ShortcutSheetHotkey : IDisposable
{
    private readonly HotkeyManager _hotkeys = new();
    private AppSettings? _last;
    private Action _open = () => { };
    private bool _paused;

    public HotkeyState State { get; private set; } = HotkeyState.Off;

    /// <summary>Raised after the shortcut was (re)registered.</summary>
    public event Action? Changed;

    /// <summary>Registers the shortcut in the settings (or releases it when there is none).</summary>
    public void Apply(AppSettings settings, Action open)
    {
        _last = settings;
        _open = open;
        if (_paused) return;
        _hotkeys.UnregisterAll();
        State = HotkeyState.Off;
        if (KeyChord.TryParse(settings.ShortcutSheetShortcut ?? "", out var chord))
            State = _hotkeys.Register(chord, _open);
        Changed?.Invoke();
    }

    /// <summary>Releases the shortcut while a new one is being recorded, so pressing it reaches the recorder.</summary>
    public IDisposable Pause()
    {
        _paused = true;
        _hotkeys.UnregisterAll();
        return new Resume(this);
    }

    private sealed class Resume(ShortcutSheetHotkey owner) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            owner._paused = false;
            if (owner._last is { } settings) owner.Apply(settings, owner._open);
        }
    }

    public void Dispose() => _hotkeys.Dispose();

    /// <summary>
    /// What the shortcut box edits for this shortcut. <paramref name="live"/> is null when the app's
    /// shortcuts are not running (the tests): the box then only reads and saves the setting.
    /// </summary>
    public static ShortcutTarget Target(ToolRegistry tools, SettingsStore settings, ShortcutSheetHotkey? live) => new(
        Theme.Lang.T("the shortcut sheet", "قائمة الاختصارات"),
        DefaultShortcut: null,
        Chord: () => KeyChord.TryParse(settings.Current.ShortcutSheetShortcut ?? "", out var c) ? c : null,
        State: () => live?.State ?? HotkeyState.Off,
        Set: text =>
        {
            var next = settings.Current.Clone();
            next.ShortcutSheetShortcut = text ?? "";
            settings.Save(next);
        },
        UsedBy: chord => tools.Tools.SelectMany(t => t.Commands.Select(c => (Tool: t, Command: c)))
            .Where(x => tools.ChordOf(x.Tool, x.Command) == chord)
            .Select(x => $"{x.Tool.Name}: {x.Command.Label}")
            .FirstOrDefault(),
        IsAvailable: tools.IsAvailable,
        Pause: () => new Both(tools.PauseShortcuts(), live?.Pause()),
        Attach: h => { tools.Changed += h; if (live is not null) live.Changed += h; },
        Detach: h => { tools.Changed -= h; if (live is not null) live.Changed -= h; });

    private sealed class Both(IDisposable first, IDisposable? second) : IDisposable
    {
        public void Dispose()
        {
            second?.Dispose();
            first.Dispose();
        }
    }
}
