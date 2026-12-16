using System.Globalization;
using System.Windows;
using System.Windows.Automation;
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
    Action OpenTaskManager,
    Func<AppGroup, bool>? IsPaused = null)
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
        () => PulseLaunch.Open("taskmgr.exe"),
        g => g.Processes.Any(p => ProcessControl.Paused.Contains(p.Process.Pid, p.Process.CreatedUtc)));

    private static IReadOnlyList<ProcessSample> Processes(AppGroup g) => g.Processes.Select(p => p.Process).ToList();

    /// <summary>Paused by Imp Lab (cheap: the saved list, not a look at the process).</summary>
    public bool Paused(AppGroup g) => IsPaused?.Invoke(g) ?? State(g).IsPaused;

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
/// The PC panel, opened from the PC tile: frosted glass like the rest of Imp Lab, with the
/// processor, memory and disk, and every app (not every process: "Google Chrome · 14") by CPU,
/// memory or disk, updated each second while open. A search box and filters (busy, with a window,
/// in the background, paused, Windows' own) pick the rows; rows hold still while the pointer is
/// over the list. Click a row for one line of buttons: End (a polite close first, End now after
/// three seconds), Pause and Resume, Efficiency mode, Open file location.
/// Three sizes, from the header: compact shows only what's busy; standard the whole list; large
/// adds graphs of the last three minutes, for the PC and for the app picked.
/// Drag the header (anywhere but its buttons) to move it.
/// </summary>
/// <summary>The PC panel's two tabs: the apps now, and what the recorder kept.</summary>
public enum PcTab { Now, Earlier, Flagged }

internal sealed class PcPanel : FrostedWindow
{
    /// <summary>The tab shown last, kept while Imp Lab runs.</summary>
    internal static PcTab LastTab = PcTab.Now;

    /// <summary>How long after a polite close End now is offered (tests set it to zero).</summary>
    internal static TimeSpan EndGrace = TimeSpan.FromSeconds(3);

    /// <summary>The size the panel opens at: the last one chosen, while Imp Lab runs.</summary>
    internal static PcPanelSize LastSize = PcPanelSize.Standard;

    private static readonly Color MemoryBlue = Color.FromRgb(0x60, 0xA5, 0xFA);
    private static readonly Color DiskViolet = Color.FromRgb(0xC0, 0x84, 0xFC);

    private readonly PcOps _ops;
    private readonly bool _live;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, Row> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _closeAsked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _messages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<PcFilter, RadioButton> _filterButtons = [];
    private readonly Dictionary<AppSort, RadioButton> _sortButtons = [];
    private readonly Dictionary<PcPanelSize, RadioButton> _sizeButtons = [];
    private readonly Dictionary<PcTab, RadioButton> _tabButtons = [];
    private readonly PcEarlierView _earlier;
    private readonly PcFlaggedView _flagged;
    private readonly TextBlock _title = new() { Text = Lang.T("PC", "الحاسوب"), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
    private readonly Grid _nowView = new();
    private PcTab _tab = PcTab.Now;
    private readonly PcHistory _history = new();
    private readonly StackPanel _list = new();
    private readonly Border _listHost = new() { Background = Brushes.Transparent };
    private readonly TextBlock _hint = new() { FontSize = 11.5, Margin = new Thickness(2, 6, 2, 6), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _counts = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox _search = new() { Height = 32, FontSize = 12.5, Padding = new Thickness(30, 0, 28, 0) };
    private readonly TextBlock _searchHint = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(31, 0, 0, 0), IsHitTestVisible = false };
    private readonly Button _searchClear = new() { Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed };
    private readonly Meter _cpuMeter;
    private readonly Meter _memoryMeter;
    private readonly Meter _diskMeter;
    private readonly Grid _meters = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly Grid _heads = Columns();
    private readonly TextBlock[] _columnHeads = new TextBlock[3];
    private readonly FrameworkElement _filters;
    private readonly FrameworkElement _footer;
    private readonly ColumnDefinition _chartsColumn = new() { Width = new GridLength(0) };
    private readonly FrameworkElement _charts;
    private readonly HistoryChart _cpuChart = new() { Colour = PulseTileView.Green, Height = 50 };
    private readonly HistoryChart _memoryChart = new() { Colour = MemoryBlue, Height = 50 };
    private readonly HistoryChart _diskChart = new() { Colour = DiskViolet, Height = 50 };
    private readonly HistoryChart _appCpuChart = new() { Colour = PulseTileView.Green, Height = 50, Max = 0, Floor = 5 };
    private readonly HistoryChart _appMemoryChart = new() { Colour = MemoryBlue, Height = 50, Max = 0, Floor = 64 * (1 << 20) };
    private readonly TextBlock _cpuNow = ChartValue();
    private readonly TextBlock _memoryNow = ChartValue();
    private readonly TextBlock _diskNow = ChartValue();
    private readonly TextBlock _appCpuNow = ChartValue();
    private readonly TextBlock _appMemoryNow = ChartValue();
    private readonly TextBlock _appTitle = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _appNote = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private List<string> _order = [];
    private AppSort _sort = AppSort.Cpu;
    private PcFilter _filter = PcFilter.All;
    private PcPanelSize _size;
    private string _query = "";
    private bool _frozen;
    private bool _sampling;
    private string? _selected;
    private PixelRect? _tile;
    private string _edge = "right";
    private (int Left, int Top)? _spot;

    /// <param name="history">The record for the Earlier tab (by default the recorder's).</param>
    /// <param name="now">The clock for the Earlier tab (tests set it).</param>
    public PcPanel(PcOps? ops = null, bool live = true, PcHistoryStore? history = null, Func<DateTime>? now = null, PcFlagLog? flags = null)
    {
        _ops = ops ?? PcOps.Real;
        _live = live;
        Title = Lang.T("PC", "الحاسوب");
        Topmost = true;
        Left = -32000;
        Top = -32000;

        _cpuMeter = new Meter(Lang.T("Processor", "المعالج"));
        _memoryMeter = new Meter(Lang.T("Memory", "الذاكرة"));
        _diskMeter = new Meter(Lang.T("Disk", "القرص"));
        _filters = BuildFilters();
        _footer = BuildFooter();
        _charts = BuildCharts();
        _earlier = new PcEarlierView(history ?? (live ? PcRecorder.Shared.Store : null), now, live ? () => PcRecorder.Shared.Running : null) { Live = live, Visibility = Visibility.Collapsed };
        _flagged = new PcFlaggedView(flags ?? (live ? PcRecorder.Shared.Flags : null), now, live ? () => PcRecorder.Shared.Running && PcRecorder.Shared.Flagging : null)
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 4, 0, 0),
            SeeInEarlier = flag =>
            {
                ShowTab(PcTab.Earlier);
                _earlier.ShowAround(flag.PeakAt, sync: !_live);
            },
            IsIgnored = name => PcFlagging.IsIgnored(name),
            SetIgnored = (name, ignored) => PcFlagging.SetIgnored?.Invoke(name, ignored),
        };
        Body = Build();
        SetSize(LastSize);
        ShowTab(LastTab);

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
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(PlaceNow, DispatcherPriority.Render);
    }

    // ---- state for tests ------------------------------------------------------------------------

    internal IReadOnlyList<string> Order => _list.Children.OfType<FrameworkElement>().Select(r => (string)r.Tag).ToList();

    internal AppSort Sort => _sort;

    internal PcFilter Filter => _filter;

    internal PcPanelSize PanelSize => _size;

    internal bool Frozen => _frozen;

    internal string HintText => _hint.Text;

    internal string CountsText => _counts.Text;

    internal string? Selected => _selected;

    internal bool ChartsShown => _charts.Visibility == Visibility.Visible;

    internal string ChartApp => _appTitle.Text;

    internal int ChartPoints => _cpuChart.Values.Count;

    internal IReadOnlyList<Button> Buttons(string key) => _rows.TryGetValue(key, out var row) ? row.Actions.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>()).ToList() : [];

    internal string NoteOf(string key) => _rows.TryGetValue(key, out var row) && row.Note.Visibility == Visibility.Visible ? row.Note.Text : "";

    internal void Select(string key) => Toggle(key);

    internal void SortBy(AppSort sort)
    {
        _sort = sort;
        if (_sortButtons.TryGetValue(sort, out var b) && b.IsChecked != true) b.IsChecked = true;
        UpdateColumns();
        Show(Current);
    }

    internal void FilterBy(PcFilter filter)
    {
        _filter = filter;
        if (_filterButtons.TryGetValue(filter, out var b) && b.IsChecked != true) b.IsChecked = true;
        Show(Current);
    }

    /// <summary>The Windows filter on or off (tests from before the filters).</summary>
    internal void ShowWindowsProcesses(bool on) => FilterBy(on ? PcFilter.Windows : PcFilter.All);

    internal void SearchFor(string text) => _search.Text = text;

    internal void SetSize(PcPanelSize size)
    {
        _size = size;
        LastSize = size;
        if (_sizeButtons.TryGetValue(size, out var b) && b.IsChecked != true) b.IsChecked = true;
        var (w, h) = Dimensions(size);
        Width = w + 2 * Shadow;
        Height = h + 2 * Shadow;
        bool compact = size == PcPanelSize.Compact;
        foreach (var meter in new[] { _cpuMeter, _memoryMeter, _diskMeter }) meter.SetCompact(compact);
        _filters.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        _footer.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        _charts.Visibility = size == PcPanelSize.Large ? Visibility.Visible : Visibility.Collapsed;
        _earlier.SetWide(!compact);
        // Compact: the three tabs need the title's room (the tile's icon still says what this is).
        _title.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        foreach (var tab in _tabButtons.Values) tab.Padding = compact ? new Thickness(7, 0, 7, 0) : new Thickness(10, 0, 10, 0);
        if (_flagged.Compact != compact)
        {
            _flagged.Compact = compact;
            if (_tab == PcTab.Flagged) _flagged.Load();
        }
        _chartsColumn.Width = size == PcPanelSize.Large ? new GridLength(Dimensions(PcPanelSize.Large).Width - Dimensions(PcPanelSize.Standard).Width) : new GridLength(0);
        UpdateColumns();
        Show(Current);
        if (_selected is not null && _rows.TryGetValue(_selected, out var row)) BuildActions(row);
    }

    /// <summary>The glass's size (DIPs) at each size; the window adds room for the shadow.</summary>
    internal static (double Width, double Height) Dimensions(PcPanelSize size) => size switch
    {
        PcPanelSize.Compact => (380, 520),
        PcPanelSize.Large => (900, 690),
        _ => (520, 690),
    };

    internal void PointerOver(bool over)
    {
        _frozen = over;
        UpdateHint();
        if (!over) Show(Current);
    }

    internal PcReading Current { get; private set; } = PcReading.Empty;

    internal PcTab Tab => _tab;

    internal PcEarlierView Earlier => _earlier;

    internal PcFlaggedView Flagged => _flagged;

    /// <summary>Shows the apps now, or Earlier (read from the record when it opens).</summary>
    internal void ShowTab(PcTab tab)
    {
        _tab = tab;
        LastTab = tab;
        if (_tabButtons.TryGetValue(tab, out var b) && b.IsChecked != true) b.IsChecked = true;
        _nowView.Visibility = tab == PcTab.Now ? Visibility.Visible : Visibility.Collapsed;
        _earlier.Visibility = tab == PcTab.Earlier ? Visibility.Visible : Visibility.Collapsed;
        _flagged.Visibility = tab == PcTab.Flagged ? Visibility.Visible : Visibility.Collapsed;
        if (tab == PcTab.Earlier) _earlier.ShowRange(PcEarlierView.LastRange, sync: !_live);
        if (tab == PcTab.Flagged) _flagged.Load();
    }

    protected override void OnEscape()
    {
        if (_search.Text.Length > 0) _search.Text = "";
        else Close();
    }

    // ---- layout ---------------------------------------------------------------------------------

    private FrameworkElement Build()
    {
        var body = new DockPanel { Margin = new Thickness(16, 7, 16, 14) };

        // The header: a grip, the title, the three sizes and X. Drag it anywhere but its buttons.
        var head = new StackPanel { Background = Brushes.Transparent, ToolTip = Lang.T("Drag to move", "اسحب للتحريك") };
        var grip = new Border { Width = 40, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 7) };
        grip.SetResourceReference(Border.BackgroundProperty, "Brush.Line2");
        head.Children.Add(grip);
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var close = new Button { Style = SettingsPage.Res("Lap.Caption.Close"), Width = 32, Height = 30, Content = SettingsPage.Glyph("close", 12, stroke: 2.2), ToolTip = Lang.T("Close (Esc)", "إغلاق (Esc)") };
        close.Click += (_, _) => Close();
        AutomationProperties.SetName(close, Lang.T("Close", "إغلاق"));
        AutomationProperties.SetAutomationId(close, "Close");
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        var sizes = Segments(
            [PcPanelSize.Compact, PcPanelSize.Standard, PcPanelSize.Large], _sizeButtons, LastSize, SetSize,
            s => SettingsPage.Glyph(s switch { PcPanelSize.Compact => "lap-panel-s", PcPanelSize.Large => "lap-panel-l", _ => "lap-panel-m" }, 16, stroke: 1.7),
            s => s switch
            {
                PcPanelSize.Compact => Lang.T("Compact: only what's busy", "مضغوط: المشغول فقط"),
                PcPanelSize.Large => Lang.T("Large: with graphs over time", "كبير: مع رسوم بيانية عبر الوقت"),
                _ => Lang.T("Standard: every app", "عادي: كل التطبيقات"),
            },
            height: 28, padding: new Thickness(7, 0, 7, 0));
        sizes.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(sizes, Dock.Right);
        bar.Children.Add(sizes);
        var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 10, 0), Child = SettingsPage.Glyph("lap-system", 17, "Brush.Accent", stroke: 1.9) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentWash");
        DockPanel.SetDock(tile, Dock.Left);
        bar.Children.Add(tile);
        var title = _title;
        DockPanel.SetDock(title, Dock.Left);
        bar.Children.Add(title);
        var tabs = Segments([PcTab.Now, PcTab.Earlier, PcTab.Flagged], _tabButtons, LastTab, ShowTab,
            t => new TextBlock { Text = t switch { PcTab.Now => Lang.T("Now", "الآن"), PcTab.Earlier => Lang.T("Earlier", "سابقًا"), _ => Lang.T("Flagged", "المرصود") } },
            t => t switch { PcTab.Earlier => Lang.T("What was busy earlier", "ما كان مشغولًا سابقًا"), PcTab.Flagged => Lang.T("What did too much, kept a year", "ما أفرط في الاستهلاك، يُحفظ سنة"), _ => null },
            height: 28, padding: new Thickness(10, 0, 10, 0));
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        bar.Children.Add(tabs);
        head.Children.Add(bar);
        MakeDragHandle(head);
        DockPanel.SetDock(head, Dock.Top);
        body.Children.Add(head);

        // Now: the list, and beside it in the large size the graphs. Earlier: what the recorder kept.
        _nowView.ColumnDefinitions.Add(new ColumnDefinition());
        _nowView.ColumnDefinitions.Add(_chartsColumn);
        _nowView.Children.Add(BuildMain());
        Grid.SetColumn(_charts, 1);
        _nowView.Children.Add(_charts);
        var content = new Grid();
        content.Children.Add(_nowView);
        content.Children.Add(_earlier);
        content.Children.Add(_flagged);
        body.Children.Add(content);
        return body;
    }

    private FrameworkElement BuildMain()
    {
        var main = new DockPanel();

        for (int i = 0; i < 3; i++) _meters.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var (meter, column) in new[] { (_cpuMeter, 0), (_memoryMeter, 1), (_diskMeter, 2) })
        {
            meter.Root.Margin = new Thickness(column == 0 ? 0 : 4, 0, column == 2 ? 0 : 4, 0);
            Grid.SetColumn(meter.Root, column);
            _meters.Children.Add(meter.Root);
        }
        DockPanel.SetDock(_meters, Dock.Top);
        main.Children.Add(_meters);

        // Search, and the sort.
        var tools = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        tools.ColumnDefinitions.Add(new ColumnDefinition());
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.Children.Add(BuildSearch());
        var sort = Segments([AppSort.Cpu, AppSort.Memory, AppSort.Disk], _sortButtons, _sort, SortBy,
            s => new TextBlock { Text = ColumnName(s) }, s => null, height: 32, padding: new Thickness(10, 0, 10, 0));
        sort.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(sort, 1);
        tools.Children.Add(sort);
        DockPanel.SetDock(tools, Dock.Top);
        main.Children.Add(tools);

        DockPanel.SetDock(_filters, Dock.Top);
        main.Children.Add(_filters);

        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        DockPanel.SetDock(_hint, Dock.Top);
        main.Children.Add(_hint);

        _heads.Margin = new Thickness(10, 0, 20, 4);
        _heads.Children.Add(Head(Lang.T("App", "التطبيق"), 1, HorizontalAlignment.Left));
        for (int i = 0; i < 3; i++)
        {
            var by = (AppSort)i;
            _columnHeads[i] = Head(ColumnName(by), 2 + i, HorizontalAlignment.Right);
            _columnHeads[i].Cursor = Cursors.Hand;
            _columnHeads[i].ToolTip = Lang.T("Sort by this", "رتّب حسب هذا");
            _columnHeads[i].MouseLeftButtonUp += (_, _) => SortBy(by);
            _heads.Children.Add(_columnHeads[i]);
        }
        DockPanel.SetDock(_heads, Dock.Top);
        main.Children.Add(_heads);

        DockPanel.SetDock(_footer, Dock.Bottom);
        main.Children.Add(_footer);

        var scroll = new ScrollViewer { Style = SettingsPage.Res("Lap.Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 10, 0), Content = _list };
        _listHost.Child = scroll;
        _listHost.MouseEnter += (_, _) => PointerOver(true);
        _listHost.MouseLeave += (_, _) => PointerOver(false);
        main.Children.Add(_listHost);
        UpdateHint();
        return main;

        static TextBlock Head(string text, int column, HorizontalAlignment align)
        {
            var t = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = align, Background = Brushes.Transparent };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            Grid.SetColumn(t, column);
            return t;
        }
    }

    private FrameworkElement BuildSearch()
    {
        var grid = new Grid();
        _search.Style = SettingsPage.Res("Lap.TextBox");
        _search.Height = 32;
        _search.Padding = new Thickness(30, 0, 28, 0);
        _search.SetResourceReference(Control.BackgroundProperty, "Brush.Pill");
        AutomationProperties.SetName(_search, Lang.T("Search apps", "ابحث في التطبيقات"));
        _search.TextChanged += (_, _) =>
        {
            _query = _search.Text;
            _searchHint.Visibility = _query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _searchClear.Visibility = _query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Show(Current);
        };
        grid.Children.Add(_search);
        var glyph = SettingsPage.Glyph("search", 14, "Brush.Text3", stroke: 2);
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.Margin = new Thickness(11, 0, 0, 0);
        grid.Children.Add(glyph);
        _searchHint.Text = Lang.T("Search apps", "ابحث في التطبيقات");
        _searchHint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        grid.Children.Add(_searchHint);
        _searchClear.Style = SettingsPage.Res("Lap.Caption");
        _searchClear.Content = SettingsPage.Glyph("lap-x", 10, stroke: 2.2);
        _searchClear.ToolTip = Lang.T("Clear", "مسح");
        _searchClear.Click += (_, _) => { _search.Text = ""; _search.Focus(); };
        grid.Children.Add(_searchClear);
        return grid;
    }

    private FrameworkElement BuildFilters() => Segments(
        [PcFilter.All, PcFilter.Busy, PcFilter.WithWindow, PcFilter.Background, PcFilter.Paused, PcFilter.Windows],
        _filterButtons, PcFilter.All, FilterBy,
        f => new TextBlock { Text = FilterName(f) },
        f => f switch
        {
            PcFilter.Busy => Lang.T("Using the processor or the disk now", "تستخدم المعالج أو القرص الآن"),
            PcFilter.WithWindow => Lang.T("Apps with a window open", "تطبيقات لها نافذة مفتوحة"),
            PcFilter.Background => Lang.T("Apps with no window", "تطبيقات بلا نافذة"),
            PcFilter.Paused => Lang.T("Apps Imp Lab has paused", "تطبيقات أوقفها إمب لاب مؤقتًا"),
            PcFilter.Windows => Lang.T("Windows' own processes", "عمليات ويندوز نفسه"),
            _ => null,
        },
        height: 26, padding: new Thickness(9, 0, 9, 0), fontSize: 12, bar: false).With(f => f.Margin = new Thickness(-2, 0, 0, 2));

    private FrameworkElement BuildFooter()
    {
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var taskManager = SettingsPage.Button("", () => _ops.OpenTaskManager(), ghost: true);
        taskManager.Content = IconLabel("lap-monitor", Lang.T("Open Task Manager", "فتح إدارة المهام"), iconOnly: false);
        taskManager.Height = 30;
        taskManager.FontSize = 12;
        taskManager.Padding = new Thickness(10, 0, 12, 0);
        DockPanel.SetDock(taskManager, Dock.Right);
        footer.Children.Add(taskManager);
        _counts.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        footer.Children.Add(_counts);
        return footer;
    }

    private FrameworkElement BuildCharts()
    {
        var stack = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
        stack.Children.Add(new TextBlock { Text = Lang.T("Over time", "عبر الوقت"), FontSize = 13, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(Muted(Lang.T("The last three minutes, while this panel is open", "آخر ثلاث دقائق، ما دامت هذه اللوحة مفتوحة"), new Thickness(0, 2, 0, 8)));
        stack.Children.Add(ChartBlock(Lang.T("Processor", "المعالج"), _cpuChart, _cpuNow));
        stack.Children.Add(ChartBlock(Lang.T("Memory", "الذاكرة"), _memoryChart, _memoryNow));
        stack.Children.Add(ChartBlock(Lang.T("Disk", "القرص"), _diskChart, _diskNow));

        var line = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 10) };
        line.SetResourceReference(Border.BackgroundProperty, "Brush.Line2");
        stack.Children.Add(line);
        stack.Children.Add(_appTitle);
        _appNote.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        stack.Children.Add(_appNote);
        stack.Children.Add(ChartBlock(Lang.T("Its processor", "معالجه"), _appCpuChart, _appCpuNow).With(b => b.Margin = new Thickness(0, 8, 0, 8)));
        stack.Children.Add(ChartBlock(Lang.T("Its memory", "ذاكرته"), _appMemoryChart, _appMemoryNow));

        var axis = new DockPanel { Margin = new Thickness(2, 2, 2, 0), FlowDirection = FlowDirection.LeftToRight }; // like the graphs: now on the right
        var now = Muted(Lang.T("now", "الآن"), new Thickness(0));
        DockPanel.SetDock(now, Dock.Right);
        axis.Children.Add(now);
        axis.Children.Add(Muted(Lang.T("3 min ago", "قبل 3 دقائق"), new Thickness(0)));
        stack.Children.Add(axis);
        return stack;

        static FrameworkElement ChartBlock(string title, HistoryChart chart, TextBlock value)
        {
            var block = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 8), Margin = new Thickness(0, 0, 0, 8) };
            block.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
            var stack = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            DockPanel.SetDock(value, Dock.Right);
            head.Children.Add(value);
            head.Children.Add(new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeights.SemiBold }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
            stack.Children.Add(head);
            chart.FlowDirection = FlowDirection.LeftToRight; // time runs left to right in both languages, like Task Manager
            stack.Children.Add(chart);
            block.Child = stack;
            return block;
        }
    }

    private static TextBlock ChartValue()
    {
        var t = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, FlowDirection = FlowDirection.LeftToRight };
        System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        return t;
    }

    private static TextBlock Muted(string text, Thickness margin)
    {
        var t = new TextBlock { Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = margin };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        return t;
    }

    /// <summary>A row of segment buttons (one checked), in a bar or, for the filters, on their own.</summary>
    internal static Border Segments<T>(T[] options, Dictionary<T, RadioButton> buttons, T current, Action<T> changed,
        Func<T, object> content, Func<T, string?> tip, double height, Thickness padding, double fontSize = 12.5, bool bar = true) where T : notnull
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        var group = Guid.NewGuid().ToString("N");
        foreach (var option in options)
        {
            var rb = new RadioButton
            {
                Content = content(option), Style = SettingsPage.Res("Lap.Segment"), GroupName = group, Height = height, Padding = padding, FontSize = fontSize,
                MinWidth = 30, IsChecked = EqualityComparer<T>.Default.Equals(option, current), ToolTip = tip(option),
            };
            AutomationProperties.SetAutomationId(rb, option.ToString());
            if (tip(option) is { } name) AutomationProperties.SetHelpText(rb, name);
            rb.Checked += (_, _) => changed(option);
            buttons[option] = rb;
            stack.Children.Add(rb);
        }
        if (stack.Children.Count > 0 && stack.Children[^1] is FrameworkElement last) last.Margin = new Thickness(0);
        return bar ? new Border { Style = SettingsPage.Res("Lap.SegmentBar"), Child = stack, VerticalAlignment = VerticalAlignment.Center } : new Border { Child = stack };
    }

    private static string ColumnName(AppSort sort) => sort switch
    {
        AppSort.Memory => Lang.T("Memory", "الذاكرة"),
        AppSort.Disk => Lang.T("Disk", "القرص"),
        _ => Lang.T("CPU", "المعالج"),
    };

    internal static string FilterName(PcFilter filter) => filter switch
    {
        PcFilter.Busy => Lang.T("Busy", "مشغولة"),
        PcFilter.WithWindow => Lang.T("With a window", "بنافذة"),
        PcFilter.Background => Lang.T("Background", "في الخلفية"),
        PcFilter.Paused => Lang.T("Paused", "متوقفة"),
        PcFilter.Windows => Lang.T("Windows", "ويندوز"),
        _ => Lang.T("All apps", "كل التطبيقات"),
    };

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

    /// <summary>All three figures, or in the compact size only the one sorted by.</summary>
    private void SetColumns(Grid grid)
    {
        bool compact = _size == PcPanelSize.Compact;
        grid.ColumnDefinitions[0].Width = new GridLength(compact ? 30 : 34);
        double[] widths = [62, 80, 78];
        for (int i = 0; i < 3; i++)
            grid.ColumnDefinitions[2 + i].Width = new GridLength(!compact ? widths[i] : (int)_sort == i ? 78 : 0);
    }

    private void UpdateColumns()
    {
        SetColumns(_heads);
        for (int i = 0; i < 3; i++)
        {
            _columnHeads[i].SetResourceReference(TextBlock.ForegroundProperty, (int)_sort == i ? "Brush.Accent" : "Brush.Text3");
            _columnHeads[i].Visibility = _size == PcPanelSize.Compact && (int)_sort != i ? Visibility.Collapsed : Visibility.Visible;
        }
        foreach (var row in _rows.Values) SetColumns(row.Cells);
    }

    private void UpdateHint()
    {
        _hint.Text = !Current.Ready
            ? Lang.T("Measuring…", "جارٍ القياس…")
            : _frozen
                ? Lang.T("Paused while you point", "متوقف أثناء الإشارة")
                : _query.Trim().Length > 0
                    ? Lang.T($"Apps matching “{_query.Trim()}”", $"التطبيقات المطابقة لـ «{_query.Trim()}»")
                    : _size == PcPanelSize.Compact
                        ? Lang.T("Only what's busy now, updated every second", "المشغول الآن فقط، يتحدّث كل ثانية")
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

    /// <summary>Shows a reading: meters, rows, counts, graphs. The order is kept while the pointer is over the list.</summary>
    internal void Show(PcReading reading)
    {
        if (reading.Ready && !ReferenceEquals(reading, Current)) _history.Add(reading.Cpu, reading.Memory, reading.Disk, reading.Apps);
        Current = reading;
        _cpuMeter.Set(reading.Ready ? reading.Cpu : null);
        _memoryMeter.Set(reading.Memory);
        _diskMeter.Set(reading.Disk);
        UpdateHint();

        bool searching = _query.Trim().Length > 0;
        bool wantsPaused = _filter == PcFilter.Paused;
        var visible = reading.Apps
            .Where(a => PcView.Matches(a, _filter, wantsPaused && _ops.Paused(a), searching) && PcView.Search(a, _query))
            .ToList();
        var byKey = visible.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<AppGroup> sortedApps = AppGrouper.Sort(visible, _sort);
        if (_size == PcPanelSize.Compact && !searching) sortedApps = PcView.Compact(sortedApps, _sort);
        var sorted = sortedApps.Select(a => a.Key).ToList();
        var shown = new HashSet<string>(sorted, StringComparer.OrdinalIgnoreCase);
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
                SetColumns(row.Cells);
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
        if (_size == PcPanelSize.Large) ShowCharts();
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    /// <summary>The graphs: the PC's, then the app picked (or the top of the list).</summary>
    private void ShowCharts()
    {
        _cpuChart.Set(_history.Cpu.ToArray(), PcHistory.Capacity);
        _memoryChart.Set(_history.Memory.ToArray(), PcHistory.Capacity);
        _diskChart.Set(_history.Disk.ToArray(), PcHistory.Capacity);
        _cpuNow.Text = Current.Ready ? Percent(Current.Cpu) : "–";
        _memoryNow.Text = Current.Memory.ToString("0", CultureInfo.InvariantCulture) + "%";
        _diskNow.Text = Current.Disk is { } d ? d.ToString("0", CultureInfo.InvariantCulture) + "%" : "–";

        string? key = _selected ?? _order.FirstOrDefault();
        var app = key is null ? null : Current.Apps.FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase));
        var history = key is null ? null : _history.App(key);
        _appTitle.Text = app?.Name ?? Lang.T("No app", "لا تطبيق");
        _appNote.Text = _selected is null
            ? Lang.T("The top of the list. Click an app to see its own.", "أعلى القائمة. انقر تطبيقًا لترى رسمه.")
            : Lang.T("The app you picked.", "التطبيق الذي اخترته.");
        _appCpuChart.Set(history?.Cpu.ToArray() ?? [], PcHistory.Capacity);
        _appMemoryChart.Set(history?.Memory.ToArray() ?? [], PcHistory.Capacity);
        _appCpuNow.Text = app is null ? "–" : Percent(app.Cpu);
        _appMemoryNow.Text = app is null ? "–" : Bytes(app.Memory);
    }

    // ---- a row's actions ------------------------------------------------------------------------

    private void Toggle(string key)
    {
        string? before = _selected;
        _selected = string.Equals(_selected, key, StringComparison.OrdinalIgnoreCase) ? null : key;
        if (before is not null && _rows.TryGetValue(before, out var old)) old.Collapse();
        if (_selected is not null && _rows.TryGetValue(_selected, out var row)) BuildActions(row);
        if (_size == PcPanelSize.Large) ShowCharts();
    }

    private void BuildActions(Row row)
    {
        var group = row.Group;
        if (group is null) return;
        var state = _ops.State(group);
        bool waiting = _closeAsked.TryGetValue(row.Key, out var ready) && DateTime.UtcNow < ready;
        state = state with { CloseAsked = _closeAsked.ContainsKey(row.Key) && !waiting };
        var actions = PcChoices.For(state);
        bool iconsOnly = _size == PcPanelSize.Compact;

        row.Actions.Children.Clear();
        // One line of buttons, each with its icon (only the icons in the compact size).
        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var action in actions)
        {
            var (label, name, accent, icon) = Label(action);
            var button = SettingsPage.Button("", () => _ = Act(row.Key, action), accent: accent, ghost: !accent && action == PcAction.OpenLocation);
            if (!accent) button.SetResourceReference(Control.BackgroundProperty, "Brush.Pill");
            button.Content = IconLabel(icon, label, iconsOnly, action == PcAction.EfficiencyOff ? "Brush.Success" : null);
            button.Tag = name;
            button.ToolTip = iconsOnly ? label : null;
            AutomationProperties.SetAutomationId(button, name);
            AutomationProperties.SetName(button, label);
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Height = 28;
            button.FontSize = 12;
            button.Padding = iconsOnly ? new Thickness(8, 0, 8, 0) : new Thickness(9, 0, 11, 0);
            if (action == PcAction.End && waiting)
            {
                button.Content = IconLabel("lap-x", Lang.T("Closing…", "جارٍ الإغلاق…"), iconsOnly);
                button.IsEnabled = false;
            }
            buttons.Children.Add(button);
        }
        if (buttons.Children.Count > 0) row.Actions.Children.Add(buttons);
        var note = _messages.TryGetValue(row.Key, out var message) ? message : Note(state, waiting);
        row.ShowNote(note);
        row.Expand();
    }

    private static FrameworkElement IconLabel(string icon, string label, bool iconOnly, string? iconBrush = null)
    {
        var glyph = SettingsPage.Glyph(icon, 13, iconBrush, stroke: 2);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        if (iconOnly) return glyph;
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        stack.Children.Add(glyph);
        stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return stack;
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

    private static (string Label, string Name, bool Accent, string Icon) Label(PcAction action) => action switch
    {
        PcAction.End => (Lang.T("End", "إنهاء"), "End", false, "lap-x"),
        PcAction.EndNow => (Lang.T("End now", "إنهاء الآن"), "End now", true, "lap-x"),
        PcAction.Pause => (Lang.T("Pause", "إيقاف مؤقت"), "Pause", false, "pause"),
        PcAction.Resume => (Lang.T("Resume", "استئناف"), "Resume", true, "lap-play"),
        PcAction.EfficiencyOn => (Lang.T("Efficiency mode", "وضع الكفاءة"), "Efficiency mode", false, "lap-leaf"),
        PcAction.EfficiencyOff => (Lang.T("Efficiency off", "إيقاف الكفاءة"), "Efficiency mode off", false, "lap-leaf"),
        PcAction.RestartExplorer => (Lang.T("Restart Explorer", "إعادة تشغيل المستكشف"), "Restart Explorer", false, "lap-refresh"),
        _ => (Lang.T("Open file location", "فتح موقع الملف"), "Open file location", false, "lap-folder"),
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

    /// <summary>Opens where the user last dragged it (physical pixels, the window's top-left).</summary>
    public void PlaceAt(int left, int top)
    {
        _spot = (left, top);
        if (IsLoaded) PlaceNow();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceNow();
    }

    /// <summary>
    /// Beside the tile, or where it was dragged to; after a size change the side facing the tile
    /// stays put. Always inside the work area (its shadow may run past the edge).
    /// </summary>
    private void PlaceNow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var rect)) return;
        int w = rect.Width, h = rect.Height;
        if (MovedByUser || _spot is not null)
        {
            var at = MovedByUser ? (rect.Left, rect.Top) : _spot!.Value;
            var m = ScreenGeometry.MonitorAt(new Native.POINT { X = at.Item1 + w / 2, Y = at.Item2 + 20 });
            int shadow = (int)(Shadow * m.Scale);
            MoveTo(Math.Clamp(at.Item1, m.WorkArea.Left - shadow, Math.Max(m.WorkArea.Left - shadow, m.WorkArea.Right - w + shadow)),
                   Math.Clamp(at.Item2, m.WorkArea.Top - shadow, Math.Max(m.WorkArea.Top - shadow, m.WorkArea.Bottom - h + shadow)));
            return;
        }
        if (_tile is not { } tile)
        {
            var area = ScreenGeometry.MonitorAt(ScreenGeometry.CursorPosition()).WorkArea;
            MoveTo(area.Left + Math.Max(0, (area.Right - area.Left - w) / 2), area.Top + Math.Max(0, (area.Bottom - area.Top - h) / 2));
            return;
        }
        var monitor = ScreenGeometry.MonitorAt(new Native.POINT { X = tile.CenterX, Y = tile.CenterY });
        var work = monitor.WorkArea;
        int pad = (int)(Shadow * monitor.Scale);
        int gap = (int)(10 * monitor.Scale) - pad; // 10 DIPs between the tile and the glass
        var (left, top) = _edge switch
        {
            "left" => (tile.Right + gap, tile.CenterY - h / 2),
            "top" => (tile.CenterX - w / 2, tile.Bottom + gap),
            "bottom" => (tile.CenterX - w / 2, tile.Y - h - gap),
            _ => (tile.X - w - gap, tile.CenterY - h / 2),
        };
        left = Math.Clamp(left, work.Left - pad, Math.Max(work.Left - pad, work.Right - w + pad));
        top = Math.Clamp(top, work.Top - pad, Math.Max(work.Top - pad, work.Bottom - h + pad));
        MoveTo(left, top);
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

    /// <summary>One of the three meters at the top: name, figure and a bar in Pulse's colours, on a faint wash rather than a box.</summary>
    private sealed class Meter
    {
        private readonly TextBlock _title = new() { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        // "47%" reads left to right in both languages; in Arabic it still sits on the right, under its name.
        private readonly TextBlock _value = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6), FlowDirection = FlowDirection.LeftToRight, TextAlignment = Lang.Flow == FlowDirection.RightToLeft ? TextAlignment.Right : TextAlignment.Left };
        private readonly Border _fill = new() { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        private readonly Grid _track = new() { Height = 6, ClipToBounds = true };
        private double _used;

        public Meter(string title)
        {
            var stack = new StackPanel();
            _title.Text = title;
            _title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            stack.Children.Add(_title);
            System.Windows.Documents.Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            _value.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            stack.Children.Add(_value);
            _track.Children.Add(new Border { CornerRadius = new CornerRadius(3) }.With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.LapTrack")));
            _track.Children.Add(_fill);
            _track.SizeChanged += (_, e) => _fill.Width = e.NewSize.Width * _used / 100;
            stack.Children.Add(_track);
            Root = new Border { Padding = new Thickness(12, 10, 12, 12), CornerRadius = new CornerRadius(12), Child = stack };
            Root.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
            Set(null);
        }

        public Border Root { get; }

        public void SetCompact(bool compact)
        {
            _value.FontSize = compact ? 15 : 18;
            _value.Margin = compact ? new Thickness(0, 1, 0, 5) : new Thickness(0, 2, 0, 6);
            _track.Height = compact ? 4 : 6;
            Root.Padding = compact ? new Thickness(10, 7, 10, 9) : new Thickness(12, 10, 12, 12);
        }

        public void Set(double? used)
        {
            _used = used ?? 0;
            _value.Text = used is { } u ? u.ToString("0", CultureInfo.InvariantCulture) + "%" : "–";
            _fill.Background = new SolidColorBrush(Usage.LevelOf(_used) switch { UsageLevel.Hot => PulseTileView.Red, UsageLevel.Warn => PulseTileView.Amber, _ => PulseTileView.Green });
            if (_track.ActualWidth > 0) _fill.Width = _track.ActualWidth * _used / 100;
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
            Cells.Children.Add(_icon);
            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(_name);
            name.Children.Add(_count);
            _count.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            _name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            Grid.SetColumn(name, 1);
            Cells.Children.Add(name);
            foreach (var v in _values) Cells.Children.Add(v);

            Note.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
            var stack = new StackPanel();
            stack.Children.Add(Cells);
            stack.Children.Add(Actions);
            stack.Children.Add(Note);
            Root = new Border { Tag = key, Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 2), Child = stack, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            Root.MouseEnter += (_, _) => { if (!IsOpen) Root.SetResourceReference(Border.BackgroundProperty, "Brush.Line"); };
            Root.MouseLeave += (_, _) => { if (!IsOpen) Root.Background = Brushes.Transparent; };
            Cells.Background = Brushes.Transparent;
            Cells.MouseLeftButtonUp += (_, e) => { _panel.Toggle(Key); e.Handled = true; };
        }

        public string Key { get; }

        public Border Root { get; }

        public Grid Cells { get; } = Columns();

        public StackPanel Actions { get; } = new();

        public TextBlock Note { get; } = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 3), Visibility = Visibility.Collapsed };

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
            Root.SetResourceReference(Border.BackgroundProperty, "Brush.Line2");
            Actions.Visibility = Visibility.Visible;
        }

        public void Collapse()
        {
            IsOpen = false;
            Root.Background = Brushes.Transparent;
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
            var t = new TextBlock { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, TextTrimming = TextTrimming.CharacterEllipsis };
            System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            Grid.SetColumn(t, column);
            return t;
        }
    }
}

/// <summary>Opens, toggles and closes the one PC panel. It reopens where it was last dragged to.</summary>
internal static class PcPanels
{
    private static PcPanel? _open;
    private static (int Left, int Top)? _spot;

    public static PcPanel? Open => _open;

    /// <summary>Closes the panel when open, otherwise opens it beside <paramref name="tile"/> (the PC tile's click).</summary>
    public static void Toggle(PixelRect? tile, string edge)
    {
        if (_open is not null) { _open.Close(); return; }
        var panel = new PcPanel();
        _open = panel;
        panel.Closing += (_, _) =>
        {
            if (panel.MovedByUser && Native.GetWindowRect(new WindowInteropHelper(panel).Handle, out var r)) _spot = (r.Left, r.Top);
        };
        panel.Closed += (_, _) => { if (ReferenceEquals(_open, panel)) _open = null; };
        panel.PlaceBeside(tile, edge);
        if (_spot is { } spot) panel.PlaceAt(spot.Left, spot.Top);
        panel.Show();
        Shell.Foreground.Activate(panel);
    }

    /// <summary>Opens the panel on its Flagged tab (or switches the open one to it).</summary>
    public static void ShowFlagged(PixelRect? tile, string edge)
    {
        PcPanel.LastTab = PcTab.Flagged;
        if (_open is { } open)
        {
            open.ShowTab(PcTab.Flagged);
            Shell.Foreground.Activate(open);
            return;
        }
        Toggle(tile, edge);
    }

    public static void CloseOpen() => _open?.Close();
}
