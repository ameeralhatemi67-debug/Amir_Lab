using System.Windows;
using System.Windows.Threading;
using Toolbox.Core.Holder;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>
/// The Holder for the rest of the app: other code calls <see cref="Keep"/> and the files land in the
/// current (or a named) set, the panel updates if it is open, and a short toast says what happened.
/// It owns the store and the panel, so the Pulse tile, the Explorer entry (<c>--hold</c>, which a
/// second process forwards through the instance channel), the global shortcut and File Toolbox's
/// result toast all share them.
/// </summary>
internal static class HolderService
{
    private static HolderStore? _store;
    private static HolderPanel? _panel;
    private static DispatcherTimer? _batch;
    private static readonly List<string> Pending = [];
    private static string? _pendingSet;

    public static HolderStore Store => _store ??= HolderStore.Load(HolderStore.DefaultPath, new WindowsFileIdentity());

    /// <summary>For tests: use this store (null goes back to holder.json).</summary>
    internal static void UseStore(HolderStore? store) => _store = store;

    /// <summary>For tests: back to holder.json, the real notices and the real date.</summary>
    internal static void Reset()
    {
        _store = null;
        Notify = DefaultNotify;
        Today = () => DateOnly.FromDateTime(DateTime.Today);
    }

    /// <summary>For tests: today.</summary>
    internal static Func<DateOnly> Today { get; set; } = () => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>Shows a short notice: title, text, and how many notices are already stacked (0 for the first).</summary>
    internal static Action<string, string, int> Notify { get; set; } = DefaultNotify;

    /// <summary>Where the panel goes when it opens by itself: beside the Pulse dock's Holder tile (set by Pulse while it runs).</summary>
    internal static Func<(PixelRect Tile, string Edge)?>? Placement { get; set; }

    /// <summary>Raised after files are kept (the dock's hover card counts them).</summary>
    public static event Action? Kept;

    /// <summary>The panel when it is open.</summary>
    internal static HolderPanel? OpenPanel => _panel is { IsLoaded: true } ? _panel : null;

    // ---- keeping ------------------------------------------------------------------------------------

    /// <summary>
    /// Keeps files and folders in the named set (made if there is none of that name) or, without a name,
    /// in the current one; says so in a short toast. Missing paths and files already kept are skipped.
    /// </summary>
    public static HolderStore.KeepResult Keep(IEnumerable<string> paths, string? setName = null) => Keep(paths, setName, notify: true);

    internal static HolderStore.KeepResult Keep(IEnumerable<string> paths, string? setName, bool notify)
    {
        var result = Store.Keep(paths, setName, Lang.T("My files", "ملفاتي"));
        if (OpenPanel is { } panel) panel.Refresh();
        if (notify) Notify(Lang.T("File Holder", "حافظة الملفات"), HolderText.Kept(result.Added, result.Set.Name), 0);
        Kept?.Invoke();
        return result;
    }

    /// <summary>
    /// Like <see cref="Keep"/> for paths that arrive one process at a time (Explorer starts one per selected
    /// file): they are gathered for a moment, then kept together. No paths opens the panel.
    /// </summary>
    public static void KeepSoon(IReadOnlyList<string> paths, string? setName = null)
    {
        if (paths.Count == 0)
        {
            ShowPanel();
            return;
        }
        Pending.AddRange(paths);
        if (setName is { Length: > 0 }) _pendingSet = setName;
        _batch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Normal, (_, _) => FlushPending(), Dispatcher.CurrentDispatcher);
        _batch.Stop();
        _batch.Start();
    }

    private static void FlushPending()
    {
        _batch?.Stop();
        var batch = Pending.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var set = _pendingSet;
        Pending.Clear();
        _pendingSet = null;
        if (batch.Count > 0) Keep(batch, set);
    }

    /// <summary>The global shortcut: the files picked in the Explorer window in front are kept; with none picked the panel opens.</summary>
    public static void KeepExplorerSelection()
    {
        var picked = ExplorerSelection.Foreground();
        if (picked.Count == 0) ShowPanel();
        else Keep(picked);
    }

    // ---- the panel ----------------------------------------------------------------------------------

    /// <summary>Opens the panel (or brings it to the front). <paramref name="tile"/> places it beside a dock tile; without it, beside the dock's tile when Pulse is on, else mid-screen.</summary>
    public static HolderPanel ShowPanel(PixelRect? tile = null, string edge = "right")
    {
        if (OpenPanel is { } open)
        {
            open.Bring();
            return open;
        }
        var panel = new HolderPanel(Store);
        _panel = panel;
        panel.Closed += (_, _) => { if (ReferenceEquals(_panel, panel)) _panel = null; };
        if (tile is { } at) panel.PlaceBeside(at, edge);
        else if (Placement?.Invoke() is { } placed) panel.PlaceBeside(placed.Tile, placed.Edge);
        panel.Show();
        panel.Bring();
        return panel;
    }

    /// <summary>Closes the panel when it is open, opens it otherwise (the dock tile's click).</summary>
    public static void TogglePanel(PixelRect? tile, string edge)
    {
        if (_panel is not null) _panel.Close();
        else ShowPanel(tile, edge);
    }

    public static void ClosePanel()
    {
        _panel?.Close();
        _panel = null;
    }

    // ---- expiry reminders ---------------------------------------------------------------------------

    /// <summary>
    /// Says which kept files stop being valid within 30 days: one toast per file, once a day. More than
    /// three files get one toast for the rest. Returns how many files were reminded about.
    /// </summary>
    public static int RemindExpiring()
    {
        var today = Today();
        var due = HolderExpiry.Due(Store.Sets, today);
        if (due.Count == 0) return 0;
        foreach (var reminder in due) reminder.Item.RemindedOn = today;
        Store.Save();
        var title = Lang.T("Valid to", "صالح حتى");
        int shown = 0;
        foreach (var reminder in due.Take(3))
            Notify(title, HolderText.Reminder(IOPath.GetFileName(reminder.Item.Path.TrimEnd('\\', '/')), reminder.Days), shown++);
        if (due.Count > 3)
            Notify(title, Lang.T($"{due.Count - 3} more files expire within 30 days. Open the Holder to see them.", $"{due.Count - 3} ملفات أخرى تنتهي خلال 30 يومًا. افتح الحافظة لرؤيتها."), shown);
        return due.Count;
    }

    // ---- notices ------------------------------------------------------------------------------------

    private static void DefaultNotify(string title, string text, int stacked)
    {
        if (Application.Current is not App || App.Actions is not { } actions) return;
        var at = ScreenGeometry.CursorPosition();
        at.Y += stacked * 112;
        actions.Notice(title, text, at, warning: false);
    }
}
