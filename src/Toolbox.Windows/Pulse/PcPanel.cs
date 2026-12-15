using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Toolbox.Core.Processes;
using Toolbox.Core.Pulse;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Sound;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse;

/// <summary>
/// What the panel does to an app. The real ones act on Windows; tests pass their own, so the panel
/// can be built and clicked through without touching another program.
/// </summary>
internal sealed record PcOps(
    Func<PcReading> Sample,
    Func<AppGroup, PcAppState> State,
    Func<AppGroup, bool> HasWindow,
    Func<AppGroup, int> Close,
    Func<AppGroup, int> EndNow,
    Func<AppGroup, int> Pause,
    Func<AppGroup, int> Resume,
    Func<AppGroup, bool, int> Efficiency,
    Func<AppGroup, Task<bool>> RestartExplorer,
    Action<string> OpenLocation,
    Action OpenTaskManager)
{
    public static readonly PcOps Real = new(
        PcMonitor.Shared.Sample,
        RealState,
        g => ProcessControl.HasWindow(Processes(g)),
        g => ProcessControl.Close(Processes(g), g.Name),
        g => ProcessControl.End(Processes(g), g.Name),
        g => ProcessControl.Pause(Processes(g), g.Name),
        g => ProcessControl.Resume(Processes(g), g.Name),
        (g, on) => ProcessControl.SetEfficiency(Processes(g), on),
        g => g.Processes.FirstOrDefault(p => p.Process.ImageName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) is { } explorer
            ? HolderControl.RestartExplorer(ProcessControl.ToHolder(explorer.Process, g.Name))
            : Task.FromResult(false),
        path => Shell.ShellActions.Reveal([path]),
        () => PulseLaunch.Open("taskmgr.exe"));

    private static IReadOnlyList<ProcessSample> Processes(AppGroup g) => g.Processes.Select(p => p.Process).ToList();

    private static PcAppState RealState(AppGroup g)
    {
        var processes = Processes(g);
        bool self = processes.Any(p => p.Pid == Environment.ProcessId);
        return new PcAppState(
            IsWindows: g.IsWindows,
            IsCritical: !self && processes.Any(ProcessControl.IsCritical),
            IsElevated: !g.IsWindows && ProcessControl.IsElevated(processes),
            IsExplorer: g.IsExplorer,
            IsImpLab: self,
            IsPaused: processes.Any(p => ProcessControl.Paused.Contains(p.Pid, p.CreatedUtc)),
            IsEfficient: processes.Count > 0 && ProcessControl.IsEfficient(processes[0]),
            HasPath: g.ExePath is { Length: > 0 });
    }
}

/// <summary>
/// The PC panel, opened from the PC tile: the processor, memory and disks, and every app (not every
/// process: "Google Chrome · 14") by CPU, memory or disk, updated each second while open. Rows hold
/// still while the pointer is over the list. Click a row for what can be done: End (a polite close
/// first, End now after three seconds), Pause and Resume, Efficiency mode, Open file location.
/// Windows' own processes stay hidden unless asked for, and are never ended or paused.
/// </summary>
internal sealed class PcPanel : GlassWindow
{
    /// <summary>How long after a polite close End now is offered (tests set it to zero).</summary>
    internal static TimeSpan EndGrace = TimeSpan.FromSeconds(3);

    private readonly PcOps _ops;
    private readonly bool _live;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, Row> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _closeAsked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _messages = new(StringComparer.OrdinalIgnoreCase);
    private readonly StackPanel _list = new();
    private readonly Border _listHost = new() { Background = Brushes.Transparent };
    private readonly TextBlock _hint = new() { FontSize = 11.5, Margin = new Thickness(2, 8, 2, 6) };
    private readonly TextBlock _counts = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Meter _cpuMeter;
    private readonly Meter _memoryMeter;
    private readonly Meter _diskMeter;
    private readonly TextBlock[] _columnHeads = new TextBlock[3];
    private List<string> _order = [];
    private AppSort _sort = AppSort.Cpu;
    private bool _showWindows;
    private bool _frozen;
    private bool _sampling;
    private string? _selected;
    private PixelRect? _tile;
    private string _edge = "right";

    public PcPanel(PcOps? ops = null, bool live = true)
    {
        _ops = ops ?? PcOps.Real;
        _live = live;
        Title = Lang.T("PC", "الحاسوب");
        Width = 500;
        Height = 660;
        MinHeight = 420;
        ShowInTaskbar = false;
        Topmost = true;
        Left = -32000;
        Top = -32000;

        _cpuMeter = new Meter(Lang.T("Processor", "المعالج"));
        _memoryMeter = new Meter(Lang.T("Memory", "الذاكرة"));
        _diskMeter = new Meter(Lang.T("Disk", "القرص"));
        Content = Build();

        _timer.Tick += (_, _) => _ = Tick();
        Loaded += (_, _) =>
        {
            if (!_live) return;
            PcMonitor.Shared.MeasureDisk = true;
            _ = Tick();
            _timer.Start();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            if (_live) PcMonitor.Shared.MeasureDisk = false;
        };
    }

    // ---- state for tests ------------------------------------------------------------------------

    internal IReadOnlyList<string> Order => _list.Children.OfType<FrameworkElement>().Select(r => (string)r.Tag).ToList();

    internal AppSort Sort => _sort;

    internal bool Frozen => _frozen;

    internal string HintText => _hint.Text;

    internal string CountsText => _counts.Text;

    internal string? Selected => _selected;

    internal IReadOnlyList<Button> Buttons(string key) => _rows.TryGetValue(key, out var row) ? row.Actions.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>()).ToList() : [];

    internal string NoteOf(string key) => _rows.TryGetValue(key, out var row) && row.Note.Visibility == Visibility.Visible ? row.Note.Text : "";

    internal void Select(string key) => Toggle(key);

    internal void SortBy(AppSort sort)
    {
        _sort = sort;
        UpdateColumnHeads();
        Show(Current);
    }

    internal void ShowWindowsProcesses(bool on)
    {
        _showWindows = on;
        Show(Current);
    }

    internal void PointerOver(bool over)
    {
        _frozen = over;
        UpdateHint();
        if (!over) Show(Current);
    }

    internal PcReading Current { get; private set; } = PcReading.Empty;

    // ---- layout ---------------------------------------------------------------------------------

    private FrameworkElement Build()
    {
        var root = new DockPanel { Margin = new Thickness(18, 16, 18, 14), FlowDirection = Lang.Flow };

        var header = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 12) };
        var close = SettingsPage.Button(Lang.T("Close", "إغلاق"), Close, ghost: true);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var glyph = SettingsPage.Glyph("lap-system", 18, "Brush.Text", stroke: 1.9);
        glyph.Margin = new Thickness(0, 0, 10, 0);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(glyph);
        header.Children.Add(new TextBlock { Text = Lang.T("PC", "الحاسوب"), Style = SettingsPage.Res("Text.Title"), VerticalAlignment = VerticalAlignment.Center });
        MakeDragHandle(header);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var meters = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < 3; i++) meters.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (meter, column) in new[] { (_cpuMeter, 0), (_memoryMeter, 1), (_diskMeter, 2) })
        {
            meter.Root.Margin = new Thickness(column == 0 ? 0 : 6, 0, column == 2 ? 0 : 6, 0);
            Grid.SetColumn(meter.Root, column);
            meters.Children.Add(meter.Root);
        }
        DockPanel.SetDock(meters, Dock.Top);
        root.Children.Add(meters);

        var controls = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        var windowsSwitch = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        windowsSwitch.Children.Add(new TextBlock { Text = Lang.T("Windows processes", "عمليات ويندوز"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
        windowsSwitch.Children.Add(SettingsPage.Switch(false, ShowWindowsProcesses));
        DockPanel.SetDock(windowsSwitch, Dock.Right);
        controls.Children.Add(windowsSwitch);
        controls.Children.Add(SettingsPage.Choice(["cpu", "memory", "disk"], "cpu",
            v => SortBy(v switch { "memory" => AppSort.Memory, "disk" => AppSort.Disk, _ => AppSort.Cpu }),
            v => v switch { "memory" => Lang.T("Memory", "الذاكرة"), "disk" => Lang.T("Disk", "القرص"), _ => Lang.T("CPU", "المعالج") }).With(c => c.HorizontalAlignment = HorizontalAlignment.Left));
        DockPanel.SetDock(controls, Dock.Top);
        root.Children.Add(controls);

        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        DockPanel.SetDock(_hint, Dock.Top);
        root.Children.Add(_hint);

        var heads = Columns();
        heads.Margin = new Thickness(10, 0, 10, 4);
        heads.Children.Add(Head(Lang.T("App", "التطبيق"), 1, HorizontalAlignment.Left));
        _columnHeads[0] = Head(Lang.T("CPU", "المعالج"), 2, HorizontalAlignment.Right);
        _columnHeads[1] = Head(Lang.T("Memory", "الذاكرة"), 3, HorizontalAlignment.Right);
        _columnHeads[2] = Head(Lang.T("Disk", "القرص"), 4, HorizontalAlignment.Right);
        foreach (var h in _columnHeads) heads.Children.Add(h);
        UpdateColumnHeads();
        DockPanel.SetDock(heads, Dock.Top);
        root.Children.Add(heads);

        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var taskManager = SettingsPage.Button(Lang.T("Open Task Manager", "فتح إدارة المهام"), () => _ops.OpenTaskManager(), ghost: true);
        DockPanel.SetDock(taskManager, Dock.Right);
        footer.Children.Add(taskManager);
        _counts.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        footer.Children.Add(_counts);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _list };
        // Keep the column headings over their figures when the scroll bar takes room on the side.
        scroll.ScrollChanged += (_, _) => heads.Margin = new Thickness(10, 0, 10 + (scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0), 4);
        _listHost.Child = scroll;
        _listHost.MouseEnter += (_, _) => PointerOver(true);
        _listHost.MouseLeave += (_, _) => PointerOver(false);
        root.Children.Add(_listHost);
        UpdateHint();
        return root;

        static TextBlock Head(string text, int column, HorizontalAlignment align)
        {
            var t = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = align };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            Grid.SetColumn(t, column);
            return t;
        }
    }

    private static Grid Columns()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        return grid;
    }

    private void UpdateColumnHeads()
    {
        for (int i = 0; i < 3; i++)
            _columnHeads[i].SetResourceReference(TextBlock.ForegroundProperty, (int)_sort == i ? "Brush.Accent" : "Brush.Text3");
    }

    private void UpdateHint()
    {
        _hint.Text = !Current.Ready
            ? Lang.T("Measuring…", "جارٍ القياس…")
            : _frozen
                ? Lang.T("Paused while you point", "متوقف أثناء الإشارة")
                : _sort switch
                {
                    AppSort.Memory => Lang.T("Busiest first by memory, updated every second", "الأكثر استخدامًا للذاكرة أولًا، يتحدّث كل ثانية"),
                    AppSort.Disk => Lang.T("Busiest first by disk, updated every second", "الأكثر استخدامًا للقرص أولًا، يتحدّث كل ثانية"),
                    _ => Lang.T("Busiest first by processor, updated every second", "الأكثر استخدامًا للمعالج أولًا، يتحدّث كل ثانية"),
                };
    }

    // ---- updating -------------------------------------------------------------------------------

    private async Task Tick()
    {
        if (_sampling) return;
        _sampling = true;
        try { Show(await Task.Run(_ops.Sample)); }
        finally { _sampling = false; }
    }

    /// <summary>Shows a reading: meters, rows, counts. The order is kept while the pointer is over the list.</summary>
    internal void Show(PcReading reading)
    {
        Current = reading;
        _cpuMeter.Set(reading.Ready ? reading.Cpu : null);
        _memoryMeter.Set(reading.Memory);
        _diskMeter.Set(reading.Disk);
        UpdateHint();

        var visible = reading.Apps.Where(a => _showWindows || !a.IsWindows).ToList();
        var byKey = visible.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
        var sorted = AppGrouper.Sort(visible, _sort).Select(a => a.Key).ToList();
        _order = _frozen
            ? [.. _order.Where(byKey.ContainsKey), .. sorted.Where(k => !_order.Contains(k, StringComparer.OrdinalIgnoreCase))]
            : sorted;

        foreach (var gone in _rows.Keys.Where(k => !byKey.ContainsKey(k)).ToList())
        {
            _rows.Remove(gone);
            _closeAsked.Remove(gone);
            _messages.Remove(gone);
            if (string.Equals(_selected, gone, StringComparison.OrdinalIgnoreCase)) _selected = null;
        }
        foreach (var key in _order)
        {
            if (!_rows.TryGetValue(key, out var row))
            {
                row = new Row(this, key);
                _rows[key] = row;
            }
            row.Update(byKey[key], reading.Ready, _sort);
        }
        if (!Order.SequenceEqual(_order, StringComparer.OrdinalIgnoreCase))
        {
            _list.Children.Clear();
            foreach (var key in _order) _list.Children.Add(_rows[key].Root);
        }
        _counts.Text = Lang.T(
            $"{Plural(reading.AppCount, "app", "apps")} · {Plural(reading.BackgroundCount, "Windows process", "Windows processes")}",
            $"{reading.AppCount} تطبيق · {reading.BackgroundCount} عملية لويندوز");
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    // ---- a row's actions ------------------------------------------------------------------------

    private void Toggle(string key)
    {
        string? before = _selected;
        _selected = string.Equals(_selected, key, StringComparison.OrdinalIgnoreCase) ? null : key;
        if (before is not null && _rows.TryGetValue(before, out var old)) old.Collapse();
        if (_selected is not null && _rows.TryGetValue(_selected, out var row)) BuildActions(row);
    }

    private void BuildActions(Row row)
    {
        var group = row.Group;
        if (group is null) return;
        var state = _ops.State(group);
        bool waiting = _closeAsked.TryGetValue(row.Key, out var ready) && DateTime.UtcNow < ready;
        state = state with { CloseAsked = _closeAsked.ContainsKey(row.Key) && !waiting };
        var actions = PcChoices.For(state);

        row.Actions.Children.Clear();
        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var action in actions)
        {
            var (label, name, accent) = Label(action);
            var button = SettingsPage.Button(label, () => _ = Act(row.Key, action), accent: accent, ghost: !accent && action == PcAction.OpenLocation);
            button.Tag = name;
            System.Windows.Automation.AutomationProperties.SetAutomationId(button, name);
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Height = 30;
            button.FontSize = 12.5;
            if (action == PcAction.End && waiting)
            {
                button.Content = Lang.T("Closing…", "جارٍ الإغلاق…");
                button.IsEnabled = false;
            }
            buttons.Children.Add(button);
        }
        if (buttons.Children.Count > 0) row.Actions.Children.Add(buttons);
        var note = _messages.TryGetValue(row.Key, out var message) ? message : Note(state, waiting);
        row.ShowNote(note);
        row.Expand();
    }

    /// <summary>The line under an open row: what it is, or why there is nothing to press.</summary>
    internal static string Note(PcAppState state, bool closing)
    {
        if (state.IsImpLab) return Lang.T("Imp Lab itself.", "إمب لاب نفسه.");
        if (state.IsCritical) return Lang.T("Windows needs it to run, so it can't be ended or paused.", "يحتاجه ويندوز ليعمل، فلا يمكن إنهاؤه أو إيقافه.");
        if (state.IsWindows) return Lang.T("Part of Windows. Imp Lab leaves it alone.", "جزء من ويندوز. يتركه إمب لاب كما هو.");
        if (state.IsElevated) return Lang.T("Runs as administrator: close it from its own window.", "يعمل كمسؤول: أغلقه من نافذته.");
        if (state.IsExplorer) return Lang.T("File Explorer and the taskbar. Restarting it can fix a stuck desktop; your folders reopen.", "مستكشف الملفات وشريط المهام. إعادة تشغيله قد تصلح سطح مكتب عالقًا.");
        if (state.IsPaused) return Lang.T("Paused: it won't respond until you resume it. Imp Lab resumes it when it quits.", "متوقف مؤقتًا: لن يستجيب حتى تستأنفه. يستأنفه إمب لاب عند إغلاقه.");
        if (closing) return Lang.T("Asked to close. If it asks to save, answer it there.", "طُلب منه الإغلاق. إن طلب الحفظ فأجبه هناك.");
        if (state.CloseAsked) return Lang.T("Still running. End now forces it to quit; unsaved work is lost.", "ما زال يعمل. «إنهاء الآن» يجبره على الإغلاق ويضيع العمل غير المحفوظ.");
        if (state.IsEfficient) return Lang.T("Efficiency mode: Windows runs it slower to save power.", "وضع الكفاءة: يشغّله ويندوز أبطأ لتوفير الطاقة.");
        return "";
    }

    private static (string Label, string Name, bool Accent) Label(PcAction action) => action switch
    {
        PcAction.End => (Lang.T("End", "إنهاء"), "End", false),
        PcAction.EndNow => (Lang.T("End now", "إنهاء الآن"), "End now", true),
        PcAction.Pause => (Lang.T("Pause", "إيقاف مؤقت"), "Pause", false),
        PcAction.Resume => (Lang.T("Resume", "استئناف"), "Resume", true),
        PcAction.EfficiencyOn => (Lang.T("Efficiency mode", "وضع الكفاءة"), "Efficiency mode", false),
        PcAction.EfficiencyOff => (Lang.T("Efficiency mode off", "إيقاف وضع الكفاءة"), "Efficiency mode off", false),
        PcAction.RestartExplorer => (Lang.T("Restart Explorer", "إعادة تشغيل المستكشف"), "Restart Explorer", false),
        _ => (Lang.T("Open file location", "فتح موقع الملف"), "Open file location", false),
    };

    private async Task Act(string key, PcAction action)
    {
        if (!_rows.TryGetValue(key, out var row) || row.Group is not { } group) return;
        _messages.Remove(key);
        switch (action)
        {
            case PcAction.End:
                if (_ops.HasWindow(group))
                {
                    _ops.Close(group);
                    _closeAsked[key] = DateTime.UtcNow + EndGrace;
                    BuildActions(row);
                    await Task.Delay(EndGrace);
                }
                else
                {
                    _closeAsked[key] = DateTime.UtcNow; // nothing to close politely: End now at once
                    _messages[key] = Lang.T("It has no window to close. End now forces it to quit.", "لا نافذة لإغلاقها. «إنهاء الآن» يجبره على الإغلاق.");
                }
                break;
            case PcAction.EndNow:
                if (_ops.EndNow(group) == 0) _messages[key] = Lang.T("Windows didn't let Imp Lab end it.", "لم يسمح ويندوز لإمب لاب بإنهائه.");
                _closeAsked.Remove(key);
                break;
            case PcAction.Pause:
                if (_ops.Pause(group) == 0) _messages[key] = Lang.T("Windows didn't let Imp Lab pause it.", "لم يسمح ويندوز لإمب لاب بإيقافه.");
                break;
            case PcAction.Resume:
                _ops.Resume(group);
                break;
            case PcAction.EfficiencyOn:
            case PcAction.EfficiencyOff:
                if (_ops.Efficiency(group, action == PcAction.EfficiencyOn) == 0) _messages[key] = Lang.T("Windows didn't let Imp Lab change it.", "لم يسمح ويندوز لإمب لاب بتغييره.");
                break;
            case PcAction.RestartExplorer:
                _messages[key] = Lang.T("Restarting Explorer…", "جارٍ إعادة تشغيل المستكشف…");
                BuildActions(row);
                await _ops.RestartExplorer(group);
                _messages.Remove(key);
                break;
            case PcAction.OpenLocation:
                if (group.ExePath is { } path) _ops.OpenLocation(path);
                return;
        }
        if (_rows.TryGetValue(key, out var still) && string.Equals(_selected, key, StringComparison.OrdinalIgnoreCase)) BuildActions(still);
    }

    // ---- placing --------------------------------------------------------------------------------

    /// <summary>Shows beside the PC tile (physical pixels), on the side facing the screen's middle.</summary>
    public void PlaceBeside(PixelRect? tile, string edge)
    {
        _tile = tile;
        _edge = edge;
        if (IsLoaded) PlaceNow();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceNow();
    }

    private void PlaceNow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var rect)) return;
        int w = rect.Width, h = rect.Height;
        if (_tile is not { } tile)
        {
            var area = ScreenGeometry.MonitorAt(ScreenGeometry.CursorPosition()).WorkArea;
            Native.SetWindowPos(hwnd, IntPtr.Zero, area.Left + Math.Max(0, (area.Right - area.Left - w) / 2), area.Top + Math.Max(0, (area.Bottom - area.Top - h) / 2), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            return;
        }
        var monitor = ScreenGeometry.MonitorAt(new Native.POINT { X = tile.CenterX, Y = tile.CenterY });
        var work = monitor.WorkArea;
        int gap = (int)(10 * monitor.Scale);
        var (left, top) = _edge switch
        {
            "left" => (tile.Right + gap, tile.CenterY - h / 2),
            "top" => (tile.CenterX - w / 2, tile.Bottom + gap),
            "bottom" => (tile.CenterX - w / 2, tile.Y - h - gap),
            _ => (tile.X - w - gap, tile.CenterY - h / 2),
        };
        left = Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - w));
        top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - h));
        Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    // ---- formatting -----------------------------------------------------------------------------

    internal static string Percent(double value) =>
        value < 0.05 ? "0%" : value < 10 ? value.ToString("0.0", CultureInfo.InvariantCulture) + "%" : value.ToString("0", CultureInfo.InvariantCulture) + "%";

    internal static string Bytes(long bytes) => bytes >= 1L << 30
        ? (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + Lang.T(" GB", " غ.ب")
        : Math.Max(0, bytes / (1L << 20)).ToString("0", CultureInfo.InvariantCulture) + Lang.T(" MB", " م.ب");

    internal static string Rate(double bytesPerSecond) => bytesPerSecond < 0.05 * (1 << 20)
        ? Lang.T("0 MB/s", "0 م.ب/ث")
        : (bytesPerSecond / (1 << 20)).ToString(bytesPerSecond < 10 * (1 << 20) ? "0.0" : "0", CultureInfo.InvariantCulture) + Lang.T(" MB/s", " م.ب/ث");

    // ---- pieces ---------------------------------------------------------------------------------

    /// <summary>One of the three meters at the top: name, figure and a bar in Pulse's colours.</summary>
    private sealed class Meter
    {
        private readonly TextBlock _value = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6) };
        private readonly Border _fill = new() { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        private double _used;

        public Meter(string title)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.SemiBold }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3")));
            System.Windows.Documents.Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            _value.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            stack.Children.Add(_value);
            var track = new Grid { Height = 6, ClipToBounds = true };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3) }.With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.LapTrack")));
            track.Children.Add(_fill);
            track.SizeChanged += (_, e) => _fill.Width = e.NewSize.Width * _used / 100;
            stack.Children.Add(track);
            Root = new Border { Padding = new Thickness(12, 10, 12, 12), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = stack };
            Root.SetResourceReference(Border.BackgroundProperty, "Brush.Card2");
            Root.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
            Set(null);
        }

        public Border Root { get; }

        public void Set(double? used)
        {
            _used = used ?? 0;
            _value.Text = used is { } u ? u.ToString("0", CultureInfo.InvariantCulture) + "%" : "–";
            _fill.Background = new SolidColorBrush(Usage.LevelOf(_used) switch { UsageLevel.Hot => PulseTileView.Red, UsageLevel.Warn => PulseTileView.Amber, _ => PulseTileView.Green });
            if (_fill.Parent is FrameworkElement track && track.ActualWidth > 0) _fill.Width = track.ActualWidth * _used / 100;
        }
    }

    /// <summary>One app's row: icon, name and count, CPU, memory and disk, and when open its actions.</summary>
    private sealed class Row
    {
        private readonly PcPanel _panel;
        private readonly Border _icon = new() { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBlock _name = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _count = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock[] _values = [Value(2), Value(3), Value(4)];
        private string? _iconFor;

        public Row(PcPanel panel, string key)
        {
            _panel = panel;
            Key = key;
            var grid = Columns();
            grid.Children.Add(_icon);
            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(_name);
            name.Children.Add(_count);
            _count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            _name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
            foreach (var v in _values) grid.Children.Add(v);

            Note.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
            var stack = new StackPanel();
            stack.Children.Add(grid);
            stack.Children.Add(Actions);
            stack.Children.Add(Note);
            Root = new Border { Tag = key, Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 2), Child = stack, Background = Brushes.Transparent, Cursor = Cursors.Hand, BorderBrush = Brushes.Transparent };
            Root.MouseEnter += (_, _) => { if (!IsOpen) Root.SetResourceReference(Border.BackgroundProperty, "Brush.Line"); };
            Root.MouseLeave += (_, _) => { if (!IsOpen) Root.Background = Brushes.Transparent; };
            grid.Background = Brushes.Transparent;
            grid.MouseLeftButtonUp += (_, e) => { _panel.Toggle(Key); e.Handled = true; };
        }

        public string Key { get; }

        public Border Root { get; }

        public StackPanel Actions { get; } = new() { Margin = new Thickness(34, 0, 0, 0) };

        public TextBlock Note { get; } = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(34, 0, 0, 4), Visibility = Visibility.Collapsed };

        public AppGroup? Group { get; private set; }

        public bool IsOpen { get; private set; }

        public void Update(AppGroup group, bool ready, AppSort sort)
        {
            Group = group;
            _name.Text = group.Name;
            _count.Text = group.Count > 1 ? $" · {group.Count}" : "";
            _values[0].Text = ready ? Percent(group.Cpu) : "";
            _values[1].Text = Bytes(group.Memory);
            _values[2].Text = ready ? Rate(group.Disk) : "";
            for (int i = 0; i < 3; i++)
            {
                _values[i].FontWeight = (int)sort == i ? FontWeights.SemiBold : FontWeights.Normal;
                _values[i].SetResourceReference(TextBlock.ForegroundProperty, (int)sort == i ? "Brush.Text" : "Brush.Text2");
            }
            if (_iconFor != group.ExePath || _icon.Child is null)
            {
                _iconFor = group.ExePath;
                _icon.Child = group.IsWindows && group.ExePath is null
                    ? SettingsPage.Glyph("lap-system", 16, "Brush.Text3")
                    : SoundViews.AppIcon(group.Key, group.Name, group.ExePath, false, 22);
            }
        }

        public void Expand()
        {
            IsOpen = true;
            Root.SetResourceReference(Border.BackgroundProperty, "Brush.Card2");
            Root.SetResourceReference(Border.BorderBrushProperty, "Brush.Line2");
            Actions.Visibility = Visibility.Visible;
        }

        public void Collapse()
        {
            IsOpen = false;
            Root.Background = Brushes.Transparent;
            Root.BorderBrush = Brushes.Transparent;
            Actions.Children.Clear();
            Actions.Visibility = Visibility.Collapsed;
            Note.Visibility = Visibility.Collapsed;
        }

        public void ShowNote(string text)
        {
            Note.Text = text;
            Note.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private static TextBlock Value(int column)
        {
            var t = new TextBlock { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            Grid.SetColumn(t, column);
            return t;
        }
    }
}

/// <summary>Opens, toggles and closes the one PC panel.</summary>
internal static class PcPanels
{
    private static PcPanel? _open;

    public static PcPanel? Open => _open;

    /// <summary>Closes the panel when open, otherwise opens it beside <paramref name="tile"/> (the PC tile's click).</summary>
    public static void Toggle(PixelRect? tile, string edge)
    {
        if (_open is not null) { _open.Close(); return; }
        var panel = new PcPanel();
        _open = panel;
        panel.Closed += (_, _) => { if (ReferenceEquals(_open, panel)) _open = null; };
        panel.PlaceBeside(tile, edge);
        panel.Show();
        Shell.Foreground.Activate(panel);
    }

    public static void CloseOpen() => _open?.Close();
}
