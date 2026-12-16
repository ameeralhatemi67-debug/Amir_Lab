using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.Core.Processes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Sound;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse;

public enum PcRange { Hour, Today, Week, Month }

/// <summary>
/// The PC panel's Earlier tab: what the recorder kept (<see cref="PcRecorder"/>) as a chart of the
/// processor and memory with the busy stretches marked, the busiest apps at the moment picked on
/// the chart, and "Worth knowing", the stretches themselves.
/// </summary>
internal sealed class PcEarlierView : Grid
{
    internal static readonly Color CpuBlue = Color.FromRgb(0x3B, 0x82, 0xF6);
    internal static readonly Color MemoryGrey = Color.FromRgb(0x9A, 0xA0, 0xAD);
    internal static readonly Color DiskSlate = Color.FromRgb(0x64, 0x74, 0x8B);

    /// <summary>The range picked last, kept while Imp Lab runs.</summary>
    internal static PcRange LastRange = PcRange.Today;

    private readonly PcHistoryStore? _store;
    private readonly Func<DateTime> _now;
    private readonly Func<bool> _recording;
    private readonly Dictionary<PcRange, RadioButton> _rangeButtons = [];
    private readonly EarlierChart _chart = new() { Height = 150 };
    private readonly Grid _axis = new() { Margin = new Thickness(2, 5, 2, 0), FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBlock _atTitle = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _atNumbers = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 1) };
    private readonly Border _context = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock _contextText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 17 };
    private readonly StackPanel _apps = new();
    private readonly StackPanel _events = new();
    private readonly Grid _split = new();
    private readonly Border _atBox;
    private readonly Border _eventsBox;
    private readonly FrameworkElement _content;
    private readonly Border _empty = new() { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
    private readonly TextBlock _emptyTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _emptyText = new() { FontSize = 12.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 18 };
    private readonly StackPanel _key = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(30) };
    private PcRange _range = LastRange;
    private IReadOnlyList<PcSample> _samples = [];
    private IReadOnlyList<PcStretch> _stretches = [];
    private (DateTime From, DateTime To, int Count) _window;
    private int _slice = -1;
    private PcStretch? _pickedStretch;
    private DateTime? _showAt;
    private int _loads;
    private bool _wide = true;

    public PcEarlierView(PcHistoryStore? store, Func<DateTime>? now = null, Func<bool>? recording = null)
    {
        _store = store;
        _now = now ?? (() => DateTime.UtcNow);
        _recording = recording ?? (() => true);

        var main = new DockPanel();

        // The ranges, and the chart's key.
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var key = _key;
        key.Children.Add(Key(CpuBlue, Lang.T("Processor", "المعالج"), dashed: false));
        key.Children.Add(Key(MemoryGrey, Lang.T("Memory", "الذاكرة"), dashed: true));
        DockPanel.SetDock(key, Dock.Right);
        top.Children.Add(key);
        top.Children.Add(PcPanel.Segments([PcRange.Hour, PcRange.Today, PcRange.Week, PcRange.Month], _rangeButtons, _range, r => ShowRange(r),
            r => new TextBlock { Text = RangeName(r) }, _ => null, height: 30, padding: new Thickness(11, 0, 11, 0)).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        DockPanel.SetDock(top, Dock.Top);
        main.Children.Add(top);

        // The chart.
        var chartBox = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 26, 12, 8), Margin = new Thickness(0, 0, 0, 10) };
        chartBox.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        var chartStack = new StackPanel();
        _chart.Picked += Pick;
        AutomationProperties.SetName(_chart, Lang.T("Chart: click a moment to see what was busy", "رسم بياني: انقر لحظة لترى ما كان مشغولًا"));
        chartStack.Children.Add(_chart);
        chartStack.Children.Add(_axis);
        chartBox.Child = chartStack;
        DockPanel.SetDock(chartBox, Dock.Top);
        main.Children.Add(chartBox);

        // The footer.
        var foot = new TextBlock
        {
            Text = Lang.T("Kept on this PC for 30 days: app names and numbers only. Switch it off in Pulse › PC.", "تُحفظ على هذا الحاسوب 30 يومًا: أسماء التطبيقات وأرقامها فقط. أوقفها من Pulse › الحاسوب."),
            FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 10, 2, 0),
        };
        foot.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        DockPanel.SetDock(foot, Dock.Bottom);
        main.Children.Add(foot);

        // The moment picked, and "Worth knowing".
        var atStack = new StackPanel();
        var atHead = new StackPanel { Orientation = Orientation.Horizontal };
        atHead.Children.Add(_atTitle);
        _atNumbers.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        atHead.Children.Add(_atNumbers);
        atStack.Children.Add(atHead);
        _contextText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        _context.Child = _contextText;
        atStack.Children.Add(_context);
        atStack.Children.Add(_apps);
        _atBox = Box(atStack);

        var eventsStack = new DockPanel();
        var eventsTitle = new TextBlock { Text = Lang.T("Worth knowing", "يستحق المعرفة"), FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(eventsTitle, Dock.Top);
        eventsStack.Children.Add(eventsTitle);
        eventsStack.Children.Add(new ScrollViewer { Style = SettingsPage.Res("Lap.Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _events });
        _eventsBox = Box(eventsStack);

        _split.Children.Add(_atBox);
        _split.Children.Add(_eventsBox);
        main.Children.Add(new ScrollViewer { Style = SettingsPage.Res("Lap.Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _split });
        _content = main;
        Children.Add(main);

        var emptyStack = new StackPanel();
        emptyStack.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Center, Child = SettingsPage.Glyph("lap-history", 22, "Brush.Accent", stroke: 1.8) }
            .With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.AccentWash")));
        emptyStack.Children.Add(_emptyTitle);
        _emptyText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        emptyStack.Children.Add(_emptyText);
        _empty.Child = emptyStack;
        Children.Add(_empty);

        SetWide(true);
        _refresh.Tick += (_, _) => { if (IsVisible && _range < PcRange.Week) Load(sync: false); };
        IsVisibleChanged += (_, _) => { if (IsVisible && _store is not null && Live) _refresh.Start(); else _refresh.Stop(); };
        Unloaded += (_, _) => _refresh.Stop();
    }

    /// <summary>False in tests: no refresh timer.</summary>
    internal bool Live { get; init; } = true;

    // ---- state for tests ------------------------------------------------------------------------

    internal PcRange Range => _range;

    internal IReadOnlyList<PcStretch> Stretches => _stretches;

    internal string AtTitle => _atTitle.Text;

    internal string ContextText => _contextText.Text;

    internal IReadOnlyList<string> AppNames => _apps.Children.OfType<FrameworkElement>().Select(r => (string)r.Tag).ToList();

    internal IReadOnlyList<string> EventTexts => _events.Children.OfType<Border>().Select(b => (string)b.Tag).ToList();

    internal bool EmptyShown => _empty.Visibility == Visibility.Visible;

    internal string EmptyText => _emptyTitle.Text + " " + _emptyText.Text;

    internal int Points => _chart.Points.Count(p => p.Cpu is not null);

    internal int Loads => _loads;

    /// <summary>Clicks the chart at a share of its width (0 = left).</summary>
    internal void ClickAt(double share) => Pick(share);

    internal void ClickStretch(int index) => PickStretch(_stretches[index]);

    /// <summary>
    /// Opens the range that holds a moment (today, the last 7 days or 30) and picks it: the busy
    /// stretch around it if there is one. The Flagged tab's "See in Earlier".
    /// </summary>
    internal void ShowAround(DateTime atUtc, bool sync = false)
    {
        var today = _now().ToLocalTime().Date;
        var day = atUtc.ToLocalTime().Date;
        var range = day == today ? PcRange.Today : day > today.AddDays(-7) ? PcRange.Week : PcRange.Month;
        ShowRange(range, sync);
        _showAt = atUtc;
        if (sync) ApplyShowAt(); // otherwise when the record has been read
    }

    private void ApplyShowAt()
    {
        if (_showAt is not { } at || _window.Count == 0 || _empty.Visibility == Visibility.Visible) return;
        _showAt = null;
        if (_stretches.FirstOrDefault(s => at >= s.Start - TimeSpan.FromMinutes(1) && at <= s.End + TimeSpan.FromMinutes(1)) is { } stretch) PickStretch(stretch);
        else
        {
            var span = (_window.To - _window.From).Ticks / (double)_window.Count;
            PickSlice((int)Math.Clamp((at - _window.From).Ticks / span, 0, _window.Count - 1));
        }
    }

    internal void ShowRange(PcRange range, bool sync = false)
    {
        _showAt = null;
        _range = range;
        LastRange = range;
        if (_rangeButtons.TryGetValue(range, out var b) && b.IsChecked != true) b.IsChecked = true;
        _slice = -1;
        _pickedStretch = null;
        Load(sync);
    }

    /// <summary>Side by side (standard and large sizes) or one above the other (compact).</summary>
    internal void SetWide(bool wide)
    {
        _wide = wide;
        _key.Visibility = wide ? Visibility.Visible : Visibility.Collapsed; // the four ranges need the room
        _split.ColumnDefinitions.Clear();
        _split.RowDefinitions.Clear();
        if (wide)
        {
            _split.ColumnDefinitions.Add(new ColumnDefinition());
            _split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.72, GridUnitType.Star) });
            Grid.SetColumn(_eventsBox, 1);
            Grid.SetRow(_eventsBox, 0);
            _atBox.Margin = new Thickness(0, 0, 5, 0);
            _eventsBox.Margin = new Thickness(5, 0, 0, 0);
        }
        else
        {
            _split.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _split.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(_eventsBox, 0);
            Grid.SetRow(_eventsBox, 1);
            _atBox.Margin = new Thickness(0, 0, 0, 10);
            _eventsBox.Margin = new Thickness(0);
        }
    }

    // ---- loading --------------------------------------------------------------------------------

    /// <summary>Reads the range from the record (on a background thread unless <paramref name="sync"/>) and shows it.</summary>
    internal void Load(bool sync = true)
    {
        var range = _range;
        var window = Window(range, _now());
        _window = window;
        if (_store is null || !_recording() && _store.Days().Count == 0)
        {
            ShowEmpty(Lang.T("Recording is off", "التسجيل متوقف"),
                Lang.T("Switch on “Remember what was busy” in Pulse › PC, and Imp Lab will note the busiest apps every 10 seconds.",
                    "شغّل «تذكّر ما كان مشغولًا» من Pulse › الحاسوب، وسيدوّن Imp Lab التطبيقات الأكثر انشغالًا كل 10 ثوانٍ."));
            return;
        }
        var store = _store;
        // A week or a month is read day by day and thinned (the busiest moment of each minute, or
        // each five), so a month never holds a quarter of a million moments.
        (IReadOnlyList<PcSample>, IReadOnlyList<PcStretch>?) Read() => range switch
        {
            PcRange.Week => store.ReadThinned(window.From, window.To, TimeSpan.FromMinutes(1)),
            PcRange.Month => store.ReadThinned(window.From, window.To, TimeSpan.FromMinutes(5)),
            _ => (store.Read(window.From, window.To), null),
        };
        if (sync)
        {
            var (samples, stretches) = Read();
            Apply(range, window, samples, stretches);
        }
        else
        {
            Task.Run(Read).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully && _range == range) Apply(range, window, t.Result.Item1, t.Result.Item2);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private void Apply(PcRange range, (DateTime From, DateTime To, int Count) window, IReadOnlyList<PcSample> samples, IReadOnlyList<PcStretch>? stretches)
    {
        _loads++;
        _samples = samples;
        _stretches = stretches ?? PcTimeline.Stretches(samples);
        if (samples.Count == 0)
        {
            ShowEmpty(Lang.T("Nothing recorded yet", "لم يُسجَّل شيء بعد"),
                range == PcRange.Hour
                    ? Lang.T("Imp Lab notes the busiest apps every 10 seconds. Look again in a few minutes, or pick Today or 7 days.", "يدوّن Imp Lab التطبيقات الأكثر انشغالًا كل 10 ثوانٍ. عُد بعد دقائق، أو اختر اليوم أو 7 أيام.")
                    : Lang.T("Imp Lab notes the busiest apps every 10 seconds while it runs. Look again in a few minutes.", "يدوّن Imp Lab التطبيقات الأكثر انشغالًا كل 10 ثوانٍ ما دام يعمل. عُد بعد دقائق."));
            return;
        }
        _empty.Visibility = Visibility.Collapsed;
        _content.Visibility = Visibility.Visible;

        // Today starts at the hour of the first moment recorded, not at midnight.
        if (range == PcRange.Today)
        {
            var first = samples[0].At.ToLocalTime();
            var from = new DateTime(first.Year, first.Month, first.Day, first.Hour, 0, 0, DateTimeKind.Local).ToUniversalTime();
            if (from > window.From && window.To - from >= TimeSpan.FromHours(1)) window = (from, window.To, window.Count);
            _window = window;
        }

        var slices = PcTimeline.Slices(samples, window.From, window.To, window.Count);
        _chart.Points = slices;
        _chart.Bands = _stretches.Select(s => (Share(s.Start), Share(s.End), KindColour(s.Kind))).ToList();
        BuildAxis(range, window);
        BuildEvents();

        // Keep the moment picked across a refresh; otherwise the latest busy stretch, or now.
        if (_pickedStretch is { } kept && _stretches.FirstOrDefault(s => s.Kind == kept.Kind && s.Start == kept.Start) is { } same) PickStretch(same);
        else if (_slice >= 0) PickSlice(_slice);
        else if (_stretches.Count > 0) PickStretch(_stretches[0]);
        else PickSlice(LastSliceWithData(slices));
        ApplyShowAt();
    }

    private void ShowEmpty(string title, string text)
    {
        _emptyTitle.Text = title;
        _emptyText.Text = text;
        _empty.Visibility = Visibility.Visible;
        _content.Visibility = Visibility.Collapsed;
        _samples = [];
        _stretches = [];
        _chart.Points = [];
        _chart.Bands = [];
    }

    /// <summary>The time a range covers, and how many points its chart has.</summary>
    internal static (DateTime From, DateTime To, int Count) Window(PcRange range, DateTime nowUtc)
    {
        var local = nowUtc.ToLocalTime();
        return range switch
        {
            PcRange.Hour => (nowUtc.AddHours(-1), nowUtc, 120),
            PcRange.Week => (local.Date.AddDays(-6).ToUniversalTime(), nowUtc, 168),
            PcRange.Month => (local.Date.AddDays(-29).ToUniversalTime(), nowUtc, 180),
            _ => (local.Date.ToUniversalTime(), Max(nowUtc, local.Date.AddHours(1).ToUniversalTime()), 144),
        };

        static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    }

    private double Share(DateTime at) => Math.Clamp((at - _window.From).Ticks / (double)(_window.To - _window.From).Ticks, 0, 1);

    private static int LastSliceWithData((double? Cpu, double? Memory)[] slices)
    {
        for (int i = slices.Length - 1; i >= 0; i--) if (slices[i].Cpu is not null) return i;
        return slices.Length - 1;
    }

    // ---- picking a moment -----------------------------------------------------------------------

    private void Pick(double share)
    {
        _pickedStretch = null;
        int i = (int)Math.Clamp(Math.Floor(share * _window.Count), 0, _window.Count - 1);
        // A click on a gap picks the nearest point that has something.
        var points = _chart.Points;
        if (i < points.Length && points[i].Cpu is null)
        {
            int best = -1;
            for (int d = 1; d < points.Length && best < 0; d++)
            {
                if (i - d >= 0 && points[i - d].Cpu is not null) best = i - d;
                else if (i + d < points.Length && points[i + d].Cpu is not null) best = i + d;
            }
            if (best >= 0) i = best;
        }
        PickSlice(i);
    }

    private void PickStretch(PcStretch stretch)
    {
        _pickedStretch = stretch;
        var span = (_window.To - _window.From).Ticks / (double)_window.Count;
        _slice = (int)Math.Clamp((stretch.PeakAt - _window.From).Ticks / span, 0, _window.Count - 1);
        ShowMoment(PcTimeline.Nearest(_samples, stretch.PeakAt));
    }

    private void PickSlice(int slice)
    {
        _slice = slice;
        var span = TimeSpan.FromTicks((long)((_window.To - _window.From).Ticks / (double)_window.Count));
        var from = _window.From + span * slice;
        ShowMoment(PcTimeline.Busiest(_samples, from, from + span) ?? PcTimeline.Nearest(_samples, from + span / 2));
    }

    private void ShowMoment(PcSample? sample)
    {
        if (sample is null) return;
        _chart.Cursor = Share(sample.At);
        _chart.CursorLabel = When(sample.At, _range, _now());
        _atTitle.Text = Lang.T("At ", "عند ") + _chart.CursorLabel;
        _atNumbers.Text = Lang.T($"Processor {PcPanel.Percent(sample.Cpu)} · Memory {PcPanel.Percent(sample.Memory)}", $"المعالج {PcPanel.Percent(sample.Cpu)} · الذاكرة {PcPanel.Percent(sample.Memory)}");

        var during = _pickedStretch ?? _stretches.FirstOrDefault(s => sample.At >= s.Start && sample.At < s.End);
        if (during is not null)
        {
            _contextText.Text = Span(during, _range, _now()) + " · " + What(during);
            _context.Background = new SolidColorBrush(Color.FromArgb(0x2A, KindColour(during.Kind).R, KindColour(during.Kind).G, KindColour(during.Kind).B));
        }
        else
        {
            _contextText.Text = Lang.T("A calm moment: nothing stood out.", "لحظة هادئة: لم يبرز شيء.");
            _context.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        }

        _apps.Children.Clear();
        var top = sample.Apps.OrderByDescending(a => a.Cpu).ThenByDescending(a => a.Memory).Take(5).ToList();
        double most = Math.Max(1, top.Count > 0 ? top[0].Cpu : 1);
        foreach (var app in top) _apps.Children.Add(AppRow(app, most));

        Showing = during;
        Highlight();
        _chart.InvalidateVisual();
    }

    /// <summary>The stretch the moment picked falls in (null: a calm moment).</summary>
    private PcStretch? Showing { get; set; }

    private void Highlight()
    {
        foreach (var item in _events.Children.OfType<Border>())
        {
            if (ReferenceEquals(item.DataContext, Showing)) item.SetResourceReference(Border.BackgroundProperty, "Brush.Line2");
            else item.Background = Brushes.Transparent;
        }
    }

    // ---- pieces ---------------------------------------------------------------------------------

    private void BuildEvents()
    {
        _events.Children.Clear();
        if (_stretches.Count == 0)
        {
            var calm = new TextBlock { Text = Lang.T("Nothing stood out: no stretch of a minute or more with the processor over 80%, memory over 90% or a busy disk.", "لم يبرز شيء: لا فترة دقيقة أو أكثر كان فيها المعالج فوق 80% أو الذاكرة فوق 90% أو القرص مشغولًا."), FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 17 };
            calm.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            _events.Children.Add(calm);
            return;
        }
        foreach (var stretch in _stretches)
        {
            var when = Span(stretch, _range, _now());
            var what = What(stretch);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(KindColour(stretch.Kind)), Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top });
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = when, FontSize = 12, FontWeight = FontWeights.SemiBold }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
            text.Children.Add(new TextBlock { Text = what, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 16, Margin = new Thickness(0, 1, 0, 0) }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var item = new Border
            {
                Child = grid, Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(10),
                Background = Brushes.Transparent, Tag = when + " " + what, DataContext = stretch, Cursor = Cursors.Hand,
            };
            AutomationProperties.SetName(item, when + ": " + what);
            item.MouseEnter += (_, _) => { if (!ReferenceEquals(_pickedStretch ?? Showing, stretch)) item.SetResourceReference(Border.BackgroundProperty, "Brush.Line"); };
            item.MouseLeave += (_, _) => Highlight();
            item.MouseLeftButtonUp += (_, _) => PickStretch(stretch);
            _events.Children.Add(item);
        }
    }

    private static FrameworkElement AppRow(PcAppSample app, double most)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8), Tag = app.Name };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        row.Children.Add(new Border { Width = 24, Height = 24, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center, Child = SoundViews.AppIcon(app.Name, app.Name, null, false, 24) });

        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        middle.Children.Add(new TextBlock { Text = app.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var track = new Grid { Height = 4, Margin = new Thickness(0, 4, 0, 0), ClipToBounds = true };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(2) }.With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.LapTrack")));
        var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(CpuBlue) };
        track.Children.Add(fill);
        var share = Math.Max(0.04, app.Cpu / most);
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * share;
        middle.Children.Add(track);
        Grid.SetColumn(middle, 1);
        row.Children.Add(middle);

        var numbers = new StackPanel { VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        numbers.Children.Add(new TextBlock { Text = PcPanel.Percent(app.Cpu), FontSize = 12.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right });
        numbers.Children.Add(new TextBlock { Text = PcPanel.Bytes(app.Memory), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Right }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3")));
        Grid.SetColumn(numbers, 2);
        row.Children.Add(numbers);
        return row;
    }

    private void BuildAxis(PcRange range, (DateTime From, DateTime To, int Count) window)
    {
        _axis.Children.Clear();
        _axis.ColumnDefinitions.Clear();
        var labels = new List<string>();
        if (range == PcRange.Month)
        {
            for (int k = 0; k < 5; k++)
            {
                var at = window.From + (window.To - window.From) * (k / 4.0);
                labels.Add(k == 4 ? Lang.T("Today", "اليوم") : ShortDate(at.ToLocalTime()));
            }
        }
        else if (range == PcRange.Week)
        {
            var first = window.From.ToLocalTime().Date;
            for (int d = 0; d < 7; d++) labels.Add(d == 6 ? Lang.T("Today", "اليوم") : DayName(first.AddDays(d).DayOfWeek, short_: true));
        }
        else
        {
            for (int k = 0; k < 5; k++)
            {
                var at = window.From + (window.To - window.From) * (k / 4.0);
                labels.Add(k == 4 && window.To >= _now().AddMinutes(-1) ? Lang.T("now", "الآن") : Clock(at));
            }
        }
        for (int k = 0; k < labels.Count; k++)
        {
            _axis.ColumnDefinitions.Add(new ColumnDefinition());
            var t = new TextBlock
            {
                Text = labels[k], FontSize = 10.5,
                HorizontalAlignment = range == PcRange.Week ? HorizontalAlignment.Center : k == 0 ? HorizontalAlignment.Left : k == labels.Count - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center,
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            Grid.SetColumn(t, k);
            _axis.Children.Add(t);
        }
    }

    private static Border Box(UIElement child)
    {
        var box = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 12, 6), Child = child, VerticalAlignment = VerticalAlignment.Stretch };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        return box;
    }

    private static FrameworkElement Key(Color colour, string text, bool dashed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        row.Children.Add(new Line { X1 = 0, X2 = 14, Y1 = 0, Y2 = 0, Stroke = new SolidColorBrush(colour), StrokeThickness = 2.5, StrokeDashArray = dashed ? [2, 1.4] : null, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        row.Children.Add(new TextBlock { Text = text, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
        return row;
    }

    // ---- words ----------------------------------------------------------------------------------

    internal static string RangeName(PcRange range) => range switch
    {
        PcRange.Hour => Lang.T("Last hour", "آخر ساعة"),
        PcRange.Week => Lang.T("7 days", "7 أيام"),
        PcRange.Month => Lang.T("30 days", "30 يومًا"),
        _ => Lang.T("Today", "اليوم"),
    };

    internal static Color KindColour(PcStretchKind kind) => kind switch
    {
        PcStretchKind.Memory => PulseTileView.Red,
        PcStretchKind.Disk => DiskSlate,
        _ => PulseTileView.Amber,
    };

    /// <summary>What happened in a busy stretch, in a sentence.</summary>
    internal static string What(PcStretch s)
    {
        var d = Duration(s.Length);
        return s.Kind switch
        {
            PcStretchKind.Memory => s.App is { } m
                ? Lang.T($"Memory stayed over 90% for {d}; {m} used the most.", $"بقيت الذاكرة فوق 90% لمدة {d}، وكان {m} الأكثر استخدامًا لها.")
                : Lang.T($"Memory stayed over 90% for {d}.", $"بقيت الذاكرة فوق 90% لمدة {d}."),
            PcStretchKind.Disk => s.App is { } k
                ? Lang.T($"The disk was busy for {d}, mostly {k}.", $"كان القرص مشغولًا لمدة {d}، وأغلبه من {k}.")
                : Lang.T($"The disk was busy for {d}.", $"كان القرص مشغولًا لمدة {d}."),
            _ => s.App is { } c
                ? Lang.T($"{c} kept the processor over 80% for {d}.", $"أبقى {c} المعالج فوق 80% لمدة {d}.")
                : Lang.T($"The processor stayed over 80% for {d}.", $"بقي المعالج فوق 80% لمدة {d}."),
        };
    }

    /// <summary>"4 minutes", "1 h 10 min".</summary>
    internal static string Duration(TimeSpan length)
    {
        int minutes = Math.Max(1, (int)Math.Round(length.TotalMinutes));
        if (minutes >= 60)
        {
            int h = minutes / 60, m = minutes % 60;
            return m == 0 ? Lang.T($"{h} h", $"{h} س") : Lang.T($"{h} h {m} min", $"{h} س {m} د");
        }
        return Lang.T(minutes == 1 ? "1 minute" : $"{minutes} minutes",
            minutes switch { 1 => "دقيقة واحدة", 2 => "دقيقتين", <= 10 => $"{minutes} دقائق", _ => $"{minutes} دقيقة" });
    }

    /// <summary>When a stretch was: "14:10–14:40" today, "Thu, 13:30" this week, "2/12, 13:30" before.</summary>
    internal static string Span(PcStretch s, PcRange range, DateTime nowUtc)
    {
        var start = s.Start.ToLocalTime();
        var today = nowUtc.ToLocalTime().Date;
        // In Arabic "من 14:10 إلى 14:40": a dash between two times reads backwards inside Arabic text.
        if (start.Date == today && range < PcRange.Week) return Lang.T(Clock(s.Start) + "–" + Clock(s.End), "من " + Clock(s.Start) + " إلى " + Clock(s.End));
        var day = start.Date == today ? Lang.T("Today", "اليوم")
            : start.Date == today.AddDays(-1) ? Lang.T("Yesterday", "أمس")
            : start.Date > today.AddDays(-7) ? DayName(start.DayOfWeek, short_: false)
            : ShortDate(start);
        return day + Lang.T(", ", "، ") + Clock(s.Start);
    }

    /// <summary>A moment on the chart: "14:23", "Thu 14:23" in the 7 days, "2/12 14:23" in the 30.</summary>
    internal static string When(DateTime at, PcRange range, DateTime nowUtc)
    {
        var local = at.ToLocalTime();
        if (range < PcRange.Week || local.Date == nowUtc.ToLocalTime().Date) return Clock(at);
        return (range == PcRange.Month ? ShortDate(local) : DayName(local.DayOfWeek, short_: true)) + " " + Clock(at);
    }

    /// <summary>"2/12": the day, then the month, as most of the world and the Arab world write it.</summary>
    private static string ShortDate(DateTime local) => local.ToString("d/M", CultureInfo.InvariantCulture);

    private static string Clock(DateTime utc) => utc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string DayName(DayOfWeek day, bool short_)
    {
        string en = CultureInfo.InvariantCulture.DateTimeFormat.GetDayName(day);
        string ar = day switch
        {
            DayOfWeek.Sunday => "الأحد", DayOfWeek.Monday => "الاثنين", DayOfWeek.Tuesday => "الثلاثاء", DayOfWeek.Wednesday => "الأربعاء",
            DayOfWeek.Thursday => "الخميس", DayOfWeek.Friday => "الجمعة", _ => "السبت",
        };
        return Lang.T(short_ ? en[..3] : en, ar);
    }
}

/// <summary>
/// The Earlier chart: the processor as a filled line, memory as a dashed one, busy stretches as
/// coloured bands, and the moment picked as a line with its time. Time runs left to right in both
/// languages. Click or drag to pick a moment.
/// </summary>
internal sealed class EarlierChart : FrameworkElement
{
    public (double? Cpu, double? Memory)[] Points { get; set; } = [];

    public IReadOnlyList<(double From, double To, Color Colour)> Bands { get; set; } = [];

    /// <summary>The moment picked, as a share of the width (null: none).</summary>
    public new double? Cursor { get; set; }

    public string CursorLabel { get; set; } = "";

    public event Action<double>? Picked;

    public EarlierChart()
    {
        FlowDirection = FlowDirection.LeftToRight;
        base.Cursor = Cursors.Hand;
        Focusable = false;
        SnapsToDevicePixels = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        CaptureMouse();
        Raise(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) Raise(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    private void Raise(Point p)
    {
        if (ActualWidth > 0) Picked?.Invoke(Math.Clamp(p.X / ActualWidth, 0, 0.9999));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        var guide = new Pen(TryFindResource("Brush.Line2") as Brush ?? Brushes.Gray, 1) { DashStyle = new DashStyle([3, 3], 0) };
        foreach (var share in new[] { 0.0, 0.5 }) dc.DrawLine(guide, new Point(0, Math.Round(h * share) + 0.5), new Point(w, Math.Round(h * share) + 0.5));

        foreach (var (from, to, colour) in Bands)
        {
            var rect = new Rect(from * w, 0, Math.Max(3, (to - from) * w), h);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x30, colour.R, colour.G, colour.B)), null, rect, 4, 4);
            dc.DrawRectangle(new SolidColorBrush(colour), null, new Rect(rect.X, 0, rect.Width, 2));
        }

        int n = Points.Length;
        if (n > 0)
        {
            double X(int i) => n == 1 ? w / 2 : (i + 0.5) / n * w;
            double Y(double v) => h - Math.Clamp(v, 0, 100) / 100 * (h - 2);
            var cpuLine = new StreamGeometry();
            var cpuArea = new StreamGeometry();
            var memLine = new StreamGeometry();
            using (var line = cpuLine.Open())
            using (var area = cpuArea.Open())
            using (var mem = memLine.Open())
            {
                Runs(i => Points[i].Cpu, (start, end) =>
                {
                    line.BeginFigure(new Point(X(start), Y(Points[start].Cpu!.Value)), false, false);
                    area.BeginFigure(new Point(X(start), h), true, true);
                    area.LineTo(new Point(X(start), Y(Points[start].Cpu!.Value)), false, false);
                    for (int i = start + 1; i <= end; i++)
                    {
                        line.LineTo(new Point(X(i), Y(Points[i].Cpu!.Value)), true, true);
                        area.LineTo(new Point(X(i), Y(Points[i].Cpu!.Value)), false, false);
                    }
                    area.LineTo(new Point(X(end), h), false, false);
                });
                Runs(i => Points[i].Memory, (start, end) =>
                {
                    mem.BeginFigure(new Point(X(start), Y(Points[start].Memory!.Value)), false, false);
                    for (int i = start + 1; i <= end; i++) mem.LineTo(new Point(X(i), Y(Points[i].Memory!.Value)), true, true);
                });
            }
            var blue = PcEarlierView.CpuBlue;
            var fill = new LinearGradientBrush(Color.FromArgb(0x48, blue.R, blue.G, blue.B), Color.FromArgb(0x08, blue.R, blue.G, blue.B), 90);
            dc.DrawGeometry(fill, null, cpuArea);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(PcEarlierView.MemoryGrey), 1.6) { DashStyle = new DashStyle([3, 2.5], 0), LineJoin = PenLineJoin.Round }, memLine);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(blue), 1.8) { LineJoin = PenLineJoin.Round }, cpuLine);
        }

        if (Cursor is { } c)
        {
            var text = TryFindResource("Brush.Text") as SolidColorBrush ?? Brushes.Black;
            double x = Math.Round(c * w) + 0.5;
            dc.DrawRectangle(text, null, new Rect(x - 1, -4, 2, h + 4));
            if (CursorLabel.Length > 0)
            {
                var label = new FormattedText(CursorLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 10.5,
                    TryFindResource("Brush.Content") as Brush ?? Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                double lw = label.Width + 12, lh = 18;
                double lx = Math.Clamp(x - lw / 2, -8, w - lw + 8);
                dc.DrawRoundedRectangle(text, null, new Rect(lx, -24, lw, lh), 6, 6);
                dc.DrawText(label, new Point(lx + 6, -24 + (lh - label.Height) / 2));
            }
        }
    }

    /// <summary>Calls <paramref name="run"/> for each stretch of points that have a value.</summary>
    private void Runs(Func<int, double?> value, Action<int, int> run)
    {
        int start = -1;
        for (int i = 0; i <= Points.Length; i++)
        {
            bool has = i < Points.Length && value(i) is not null;
            if (has && start < 0) start = i;
            if (!has && start >= 0) { run(start, i - 1); start = -1; }
        }
    }
}
