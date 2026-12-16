using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Toolbox.Core.Processes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse;

/// <summary>The apps the owner chose not to flag (Pulse keeps the list in its settings).</summary>
internal static class PcFlagging
{
    public static Func<string, bool> IsIgnored { get; set; } = _ => false;

    public static Action<string, bool>? SetIgnored { get; set; }
}

/// <summary>What the PC panel, the PC tile's card and the note say about a flag, in English and Arabic.</summary>
internal static class PcFlagWords
{
    public static Color Colour(PcFlag flag) => flag.Serious ? PulseTileView.Red : flag.Kind == PcFlagKind.Disk ? PcEarlierView.DiskSlate : PulseTileView.Amber;

    /// <summary>"Google Chrome is keeping the processor busy" while it goes on; "…kept…" after.</summary>
    public static string Title(PcFlag f)
    {
        bool now = f.Ongoing;
        var app = f.App;
        return f.Kind switch
        {
            PcFlagKind.Cpu => now ? Lang.T($"{app} is keeping the processor busy", $"يُبقي {app} المعالج مشغولًا") : Lang.T($"{app} kept the processor busy", $"أبقى {app} المعالج مشغولًا"),
            PcFlagKind.Core => now ? Lang.T($"{app} is keeping a processor core busy", $"يُبقي {app} نواة معالج مشغولة") : Lang.T($"{app} kept a processor core busy", $"أبقى {app} نواة معالج مشغولة"),
            PcFlagKind.Memory => now ? Lang.T("Memory is running short", "الذاكرة توشك أن تنفد") : Lang.T("Memory ran short", "كادت الذاكرة تنفد"),
            PcFlagKind.Leak => now ? Lang.T($"{app} keeps using more memory", $"يستهلك {app} ذاكرة أكثر فأكثر") : Lang.T($"{app} kept using more memory", $"استهلك {app} ذاكرة أكثر فأكثر"),
            PcFlagKind.Disk => now ? Lang.T("The disk is busy", "القرص مشغول") : Lang.T("The disk was busy", "كان القرص مشغولًا"),
            _ => app is null
                ? now ? Lang.T("The graphics card is busy", "بطاقة الرسوميات مشغولة") : Lang.T("The graphics card was busy", "كانت بطاقة الرسوميات مشغولة")
                : now ? Lang.T($"{app} is keeping the graphics card busy", $"يُبقي {app} بطاقة الرسوميات مشغولة") : Lang.T($"{app} kept the graphics card busy", $"أبقى {app} بطاقة الرسوميات مشغولة"),
        };
    }

    /// <summary>How much and for how long, and what to do about it where there is something.</summary>
    public static string Detail(PcFlag f)
    {
        var d = PcEarlierView.Duration(f.Length);
        var peak = PcPanel.Percent(f.Peak);
        switch (f.Kind)
        {
            case PcFlagKind.Cpu:
                return Lang.T($"Over half of the processor for {d}, at most {peak}.", $"أكثر من نصف المعالج لمدة {d}، وبلغ {peak}.");
            case PcFlagKind.Core:
                return Lang.T($"A whole core's worth for {d}. Fine for work you started; otherwise it may be stuck.", $"ما يعادل نواة كاملة لمدة {d}. لا بأس إن كنت بدأت عملًا كهذا؛ وإلا فربما علق.");
            case PcFlagKind.Memory:
                var big = f.Apps.Where(a => a.Name == f.App).Select(a => a.Memory).FirstOrDefault();
                return f.App is null
                    ? Lang.T($"Over 90% for {d}.", $"فوق 90% لمدة {d}.")
                    : Lang.T($"Over 90% for {d}; {f.App} uses the most ({PcPanel.Bytes(big)}).", $"فوق 90% لمدة {d}؛ ويستخدم {f.App} أكثرها ({PcPanel.Bytes(big)}).");
            case PcFlagKind.Leak:
                return Lang.T($"From {PcPanel.Bytes(f.From)} to {PcPanel.Bytes((long)f.Peak)} in {d}. Restarting it usually gives the memory back.",
                    $"من {PcPanel.Bytes(f.From)} إلى {PcPanel.Bytes((long)f.Peak)} خلال {d}. إعادة تشغيله تُعيد الذاكرة عادةً.");
            case PcFlagKind.Disk:
                return f.App is null
                    ? Lang.T($"Over 90% for {d}.", $"فوق 90% لمدة {d}.")
                    : Lang.T($"Over 90% for {d}, mostly {f.App}.", $"فوق 90% لمدة {d}، وأغلبه من {f.App}.");
            default:
                return Lang.T($"Over 90% for {d}.", $"فوق 90% لمدة {d}.");
        }
    }

    /// <summary>"Since 14:10", "14:10 to 14:40", "Yesterday, 14:10", "2/12, 14:10".</summary>
    public static string When(PcFlag f, DateTime nowUtc)
    {
        var start = f.Start.ToLocalTime();
        var today = nowUtc.ToLocalTime().Date;
        var from = Clock(f.Start);
        if (f.Ongoing) return Lang.T($"Since {from}", $"منذ {from}");
        if (start.Date == today) return Lang.T($"{from}–{Clock(f.End)}", $"من {from} إلى {Clock(f.End)}");
        var day = start.Date == today.AddDays(-1) ? Lang.T("Yesterday", "أمس") : start.ToString("d/M", CultureInfo.InvariantCulture);
        return day + Lang.T(", ", "، ") + from;
    }

    /// <summary>The busiest apps at the worst moment: "Google Chrome 62% · Microsoft Teams 8%".</summary>
    public static string Apps(PcFlag f) => string.Join(" · ", f.Apps.Take(3).Select(a => f.Kind switch
    {
        PcFlagKind.Memory or PcFlagKind.Leak => $"{a.Name} {PcPanel.Bytes(a.Memory)}",
        PcFlagKind.Gpu => $"{a.Name} {PcPanel.Percent(a.Gpu)}",
        PcFlagKind.Disk => $"{a.Name} {PcPanel.Rate(a.Disk)}",
        _ => $"{a.Name} {PcPanel.Percent(a.Cpu)}",
    }));

    /// <summary>The day heading in the Flagged list.</summary>
    public static string Day(DateTime localDate, DateTime nowUtc)
    {
        var today = nowUtc.ToLocalTime().Date;
        if (localDate == today) return Lang.T("Today", "اليوم");
        if (localDate == today.AddDays(-1)) return Lang.T("Yesterday", "أمس");
        return localDate.ToString("d MMMM yyyy", Lang.IsArabic ? new CultureInfo("ar-SA") { DateTimeFormat = { Calendar = new GregorianCalendar() } } : CultureInfo.InvariantCulture);
    }

    private static string Clock(DateTime utc) => utc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A small button with an icon, like the PC panel's.</summary>
    public static Button Action(string icon, string label, Action click, bool iconOnly = false)
    {
        var button = SettingsPage.Button("", click);
        button.SetResourceReference(Control.BackgroundProperty, "Brush.Pill");
        var glyph = SettingsPage.Glyph(icon, 12, stroke: 2);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        if (iconOnly) button.Content = glyph;
        else
        {
            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            stack.Children.Add(glyph);
            stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            button.Content = stack;
        }
        button.Tag = label;
        button.ToolTip = iconOnly ? label : null;
        AutomationProperties.SetName(button, label);
        button.Height = 26;
        button.FontSize = 11.5;
        button.Padding = new Thickness(8, 0, 10, 0);
        button.Margin = new Thickness(0, 0, 6, 0);
        return button;
    }

    /// <summary>
    /// A flag as a block: a dot, what, when and how much, and its buttons. The PC tile's card and
    /// the Flagged list both use it.
    /// </summary>
    public static Border Block(PcFlag f, DateTime nowUtc, IEnumerable<Button> buttons, bool showApps)
    {
        var box = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 9, 10, 10), Tag = f.Id };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Colour(f)), Margin = new Thickness(0, 5, 9, 0), VerticalAlignment = VerticalAlignment.Top });
        var text = new StackPanel();
        var head = new DockPanel();
        if (f.Ongoing)
        {
            var now = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0x33, Colour(f).R, Colour(f).G, Colour(f).B)) };
            now.Child = new TextBlock { Text = Lang.T("Now", "الآن"), FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(now, Dock.Right);
            head.Children.Add(now);
        }
        head.Children.Add(new TextBlock { Text = Title(f), FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
        text.Children.Add(head);
        text.Children.Add(new TextBlock { Text = When(f, nowUtc) + " · " + Detail(f), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 16, Margin = new Thickness(0, 2, 0, 0) }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
        if (showApps && f.Apps.Count > 0)
            text.Children.Add(new TextBlock { Text = Lang.T("At the worst moment: ", "في أسوأ لحظة: ") + Apps(f), FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 15, Margin = new Thickness(0, 3, 0, 0) }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3")));
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var b in buttons) row.Children.Add(b);
        if (row.Children.Count > 0) text.Children.Add(row);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        box.Child = grid;
        return box;
    }
}

/// <summary>
/// The PC panel's Flagged tab: every flag of the last year from <see cref="PcFlagLog"/>, newest
/// first, by day. Each can be seen in Earlier (within its 30 days) or stopped for its app.
/// </summary>
internal sealed class PcFlaggedView : Grid
{
    private readonly PcFlagLog? _log;
    private readonly Func<DateTime> _now;
    private readonly Func<bool> _flagging;
    private readonly StackPanel _list = new();
    private readonly TextBlock _summary = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 10) };
    private readonly Border _empty = new() { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
    private readonly TextBlock _emptyTitle = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _emptyText = new() { FontSize = 12.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 18 };
    private readonly ScrollViewer _scroll;
    private IReadOnlyList<PcFlag> _flags = [];

    public PcFlaggedView(PcFlagLog? log, Func<DateTime>? now = null, Func<bool>? flagging = null)
    {
        _log = log;
        _now = now ?? (() => DateTime.UtcNow);
        _flagging = flagging ?? (() => true);
        var main = new DockPanel();
        _summary.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        DockPanel.SetDock(_summary, Dock.Top);
        main.Children.Add(_summary);
        _scroll = new ScrollViewer { Style = SettingsPage.Res("Lap.Scroll"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 10, 0), Content = _list };
        main.Children.Add(_scroll);
        Children.Add(main);

        var emptyStack = new StackPanel();
        emptyStack.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Center, Child = SettingsPage.Glyph("lap-system", 22, "Brush.Accent", stroke: 1.8) }
            .With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.AccentWash")));
        emptyStack.Children.Add(_emptyTitle);
        _emptyText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        emptyStack.Children.Add(_emptyText);
        _empty.Child = emptyStack;
        Children.Add(_empty);
    }

    /// <summary>Shows a flag in Earlier (the panel switches tabs).</summary>
    public Action<PcFlag>? SeeInEarlier { get; set; }

    /// <summary>Whether an app is not to be flagged, and changing that.</summary>
    public Func<string, bool> IsIgnored { get; set; } = _ => false;

    public Action<string, bool>? SetIgnored { get; set; }

    /// <summary>Icons only on the buttons (the compact size).</summary>
    public bool Compact { get; set; }

    // ---- state for tests ------------------------------------------------------------------------

    internal IReadOnlyList<PcFlag> Flags => _flags;

    internal string SummaryText => _summary.Text;

    internal bool EmptyShown => _empty.Visibility == Visibility.Visible;

    internal string EmptyText => _emptyTitle.Text + " " + _emptyText.Text;

    internal IReadOnlyList<string> Headings => _list.Children.OfType<TextBlock>().Select(t => t.Text).ToList();

    internal IReadOnlyList<string> ButtonsOf(string id) =>
        _list.Children.OfType<Border>().FirstOrDefault(b => (string)b.Tag == id) is { } block
            ? Descendants(block).OfType<Button>().Select(b => (string)b.Tag).ToList()
            : [];

    internal void Press(string id, string label)
    {
        if (_list.Children.OfType<Border>().FirstOrDefault(b => (string)b.Tag == id) is { } block
            && Descendants(block).OfType<Button>().FirstOrDefault(b => (string)b.Tag == label) is { } button)
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    // ---- showing --------------------------------------------------------------------------------

    /// <summary>Reads the log and shows it.</summary>
    public void Load()
    {
        var now = _now();
        _flags = _log?.Read(now) ?? [];
        _list.Children.Clear();
        if (_flags.Count == 0)
        {
            bool on = _flagging();
            _emptyTitle.Text = on ? Lang.T("Nothing flagged", "لم يُرصد شيء") : Lang.T("Flagging is off", "الرصد متوقف");
            _emptyText.Text = on
                ? Lang.T("Imp Lab flags an app that keeps over half of the processor busy for 5 minutes, memory running short, an app whose memory keeps growing, and a busy disk or graphics card. Each is kept here for a year.",
                    "يرصد Imp Lab التطبيق الذي يُبقي أكثر من نصف المعالج مشغولًا 5 دقائق، ونفاد الذاكرة، والتطبيق الذي تكبر ذاكرته باستمرار، وانشغال القرص أو بطاقة الرسوميات. ويُحفظ كل ذلك هنا سنة.")
                : Lang.T("Switch on “Flag apps that do too much” in Pulse › PC.", "شغّل «رصد التطبيقات التي تُفرط» من Pulse › الحاسوب.");
            _empty.Visibility = Visibility.Visible;
            ((FrameworkElement)Children[0]).Visibility = Visibility.Collapsed;
            return;
        }
        _empty.Visibility = Visibility.Collapsed;
        ((FrameworkElement)Children[0]).Visibility = Visibility.Visible;

        int week = _flags.Count(f => now - f.Start <= TimeSpan.FromDays(7));
        _summary.Text = Lang.T($"{week} in the last 7 days, {_flags.Count} in all. Kept on this PC for a year.",
            $"{week} في آخر 7 أيام، و{_flags.Count} في المجموع. تُحفظ على هذا الحاسوب سنة.");

        DateTime? day = null;
        foreach (var flag in _flags)
        {
            var d = flag.Start.ToLocalTime().Date;
            if (day != d)
            {
                day = d;
                var heading = new TextBlock { Text = PcFlagWords.Day(d, now), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, _list.Children.Count == 0 ? 0 : 8, 0, 6) };
                heading.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
                _list.Children.Add(heading);
            }
            var block = PcFlagWords.Block(flag, now, Buttons(flag, now), showApps: true);
            block.Margin = new Thickness(0, 0, 0, 6);
            _list.Children.Add(block);
        }
    }

    private IEnumerable<Button> Buttons(PcFlag flag, DateTime now)
    {
        if (now - flag.End <= TimeSpan.FromDays(30) && SeeInEarlier is { } see)
            yield return PcFlagWords.Action("lap-history", Lang.T("See in Earlier", "عرض في «سابقًا»"), () => see(flag), Compact);
        if (flag.App is { } app && SetIgnored is { } set && flag.Kind is not (PcFlagKind.Memory or PcFlagKind.Disk))
        {
            bool ignored = IsIgnored(app);
            yield return PcFlagWords.Action(ignored ? "lap-undo" : "lap-x",
                ignored ? Lang.T("Flag it again", "ارصده مجددًا") : Lang.T("Don't flag this app", "لا ترصد هذا التطبيق"),
                () => { set(app, !ignored); Load(); }, Compact);
        }
    }
}
