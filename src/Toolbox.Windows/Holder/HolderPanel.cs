using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Toolbox.Core.Diagnostics;
using Toolbox.Core.Holder;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>
/// The File Holder's panel: set tabs, a search box and the list of kept files with where they live and
/// whether they are missing or changed. Click picks one, Ctrl adds or removes, Shift picks a range.
/// Picked files can be dragged out (copy only), copied, shown in their folder, opened or taken out
/// (the reference only; the file stays where it is). It is its own window that takes keys, shown beside
/// the dock, because the dock itself never takes focus.
/// </summary>
internal sealed partial class HolderPanel : GlassWindow
{
    private const int OpenAllAsk = 8;

    private static readonly ConcurrentDictionary<string, ImageSource?> Visuals = new();

    private readonly HolderStore _store;
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly TextBox _search = SettingsPage.TextBox("");
    private readonly TextBlock _searchHint = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
    private readonly Button _rename;
    private readonly Button _deleteSet;
    private readonly Border _strip = new() { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1) };
    private readonly ListBox _list = new() { SelectionMode = SelectionMode.Extended, BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _empty = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 0, 24, 0), IsHitTestVisible = false };
    private readonly TextBlock _picked = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
    private readonly TextBlock _note = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 6, 2, 0), Visibility = Visibility.Collapsed };
    private readonly Button _show;
    private readonly Button _open;
    private readonly Button _takeOut;
    private readonly Button _send;
    private readonly Button _copyTo;
    private readonly Button _onePdf;
    private readonly Button _fit;
    private readonly Button _print;
    private readonly Button _byName;
    private readonly Button _insidePdfs;
    private readonly ListBox _hits = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(380) };
    private CancellationTokenSource? _inside;
    private Task _insideTask = Task.CompletedTask;
    private bool _insidePdfMode;
    private string? _insideQuery;
    private IReadOnlyDictionary<HolderItem, HolderState> _states = new Dictionary<HolderItem, HolderState>();
    private bool _dragging;
    private bool _collapseOnUp;
    private Point? _down;
    private ListBoxItem? _downItem;
    private PixelRect? _tile;
    private string _edge = "right";
    private CancellationTokenSource? _finding;

    public HolderPanel(HolderStore store)
    {
        _store = store;
        Title = Lang.T("File Holder", "حافظة الملفات");
        Width = 470;
        Height = 560;
        MinHeight = 360;
        ShowInTaskbar = false;
        Topmost = true;
        AllowDrop = true;
        Left = -32000;
        Top = -32000;
        FlowDirection = Lang.Flow;

        _rename = Small(Lang.T("Rename", "إعادة تسمية"), () => BeginRename());
        _deleteSet = Small(Lang.T("Delete set", "حذف المجموعة"), BeginDeleteSet);
        _show = SettingsPage.Button(Lang.T("Show in folder", "إظهار في المجلد"), ShowInFolder);
        _open = SettingsPage.Button(Lang.T("Open all", "فتح الكل"), OpenAll);
        _takeOut = SettingsPage.Button(Lang.T("Take out", "إخراج"), TakeOut, ghost: true);
        _takeOut.ToolTip = Lang.T("Removes the reference only. The file stays where it is.", "يزيل المرجع فقط. يبقى الملف في مكانه.");
        _send = SettingsPage.Button(Lang.T("Send or share", "إرسال أو مشاركة"), SendPicked);
        _send.ToolTip = Lang.T("Send the picked files to a phone, a PC nearby or an app", "أرسل الملفات المختارة إلى هاتف أو حاسوب قريب أو تطبيق");
        _copyTo = SettingsPage.Button(Lang.T("Copy to folder…", "نسخ إلى مجلد…"), CopyToFolder);
        _copyTo.ToolTip = Lang.T("Copies the picked files into a folder you choose. Nothing is overwritten.", "ينسخ الملفات المختارة إلى مجلد تختاره. لا يُستبدل شيء.");
        _onePdf = SettingsPage.Button(Lang.T("One PDF", "ملف PDF واحد"), MakeOnePdf);
        _onePdf.ToolTip = Lang.T("Join the picked files into one PDF, in the order of the list", "اضمم الملفات المختارة في ملف PDF واحد بترتيب القائمة");
        _fit = SettingsPage.Button(Lang.T("Fit a size…", "ضبط الحجم…"), FitSize);
        _fit.ToolTip = Lang.T("Make smaller copies that fit a size limit, for e-mail or a form", "اصنع نسخًا أصغر ضمن حد حجم، للبريد أو لنموذج");
        _print = SettingsPage.Button(Lang.T("Print", "طباعة"), PrintPicked);
        foreach (var b in new[] { _show, _open, _takeOut, _send, _copyTo, _onePdf, _fit, _print }) { b.Height = 32; b.Padding = new Thickness(12, 0, 12, 0); b.FontSize = 12.5; b.Margin = new Thickness(6, 0, 0, 0); }
        _byName = Mode(Lang.T("Names", "الأسماء"), inside: false);
        _insidePdfs = Mode(Lang.T("Inside PDFs", "داخل ملفات PDF"), inside: true);
        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = SearchInsideNow(again: false); };

        Content = Build();
        WireList();
        Drop += OnDrop;
        DragOver += OnDragOver;
        Closed += (_, _) => { _finding?.Cancel(); _inside?.Cancel(); _debounce.Stop(); _store.Changed -= OnStoreChanged; };
        _store.Changed += OnStoreChanged;
        Loaded += (_, _) => { Refresh(); };
        ThemeResources.Changed += RestyleStrip;
        Closed += (_, _) => ThemeResources.Changed -= RestyleStrip;
    }

    // ---- state for tests and the tool ---------------------------------------------------------------

    internal ListBox List => _list;

    internal TextBox Search => _search;

    internal HolderSet? Set => _store.Current;

    /// <summary>The picked items, in list order.</summary>
    internal IReadOnlyList<HolderItem> Picked => _list.Items.OfType<ListBoxItem>().Where(i => i.IsSelected).Select(i => (HolderItem)i.Tag).ToList();

    internal string NoteText => _note.Visibility == Visibility.Visible ? _note.Text : "";

    internal bool StripOpen => _strip.Visibility == Visibility.Visible;

    internal string PickedText => _picked.Text;

    /// <summary>What the footer's actions hand files to (replaced in tests).</summary>
    internal HolderActions Actions { get; set; } = new();

    /// <summary>The list of matches while searching inside PDFs.</summary>
    internal ListBox Hits => _hits;

    internal bool InsidePdfs => _insidePdfMode;

    /// <summary>The footer's action buttons, for tests.</summary>
    internal IReadOnlyList<Button> FooterButtons => [_show, _open, _takeOut, _send, _copyTo, _onePdf, _fit, _print];

    /// <summary>For tests: the buttons of the open strip (name box, confirm).</summary>
    internal Border Strip => _strip;

    // ---- layout -------------------------------------------------------------------------------------

    private UIElement Build()
    {
        var root = new Grid { Margin = new Thickness(16, 12, 16, 14) };
        for (int i = 0; i < 6; i++) root.RowDefinitions.Add(new RowDefinition { Height = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        // Header: icon, title, close.
        var header = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 10) };
        var close = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Width = 30, Height = 30, MinWidth = 30, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, ToolTip = Lang.T("Close (Esc)", "إغلاق (Esc)"), Content = SettingsPage.Glyph("close", 12, "Brush.Text2", 1.8) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var glyph = SettingsPage.Glyph("lap-holder", 20, "Brush.Text", 1.8);
        glyph.Margin = new Thickness(0, 0, 9, 0);
        DockPanel.SetDock(glyph, Dock.Left);
        header.Children.Add(glyph);
        header.Children.Add(new TextBlock { Text = Lang.T("File Holder", "حافظة الملفات"), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")));
        MakeDragHandle(header);
        root.Children.Add(header);

        // Set tabs and the "+ New set" button.
        var tabRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var add = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Height = 30, Padding = new Thickness(10, 0, 12, 0), FontSize = 12.5, Margin = new Thickness(6, 0, 0, 0), ToolTip = Lang.T("Make a new set", "إنشاء مجموعة جديدة") };
        add.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { SettingsPage.Glyph("lap-plus", 12, null, 2).With(g => g.Margin = new Thickness(0, 0, 6, 0)), new TextBlock { Text = Lang.T("New set", "مجموعة جديدة") } } };
        add.Click += (_, _) => BeginNewSet();
        DockPanel.SetDock(add, Dock.Right);
        tabRow.Children.Add(add);
        tabRow.Children.Add(new ScrollViewer { Content = _tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
        Grid.SetRow(tabRow, 1);
        root.Children.Add(tabRow);

        // Search, rename, delete set, and the strip they open (name box or a question).
        var tools = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var toolRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var b in new[] { _deleteSet, _rename })
        {
            b.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            toolRow.Children.Add(b);
        }
        _search.Height = 32;
        _searchHint.Text = Lang.T("Search by name or note", "ابحث بالاسم أو الملاحظة");
        _searchHint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        _searchHint.FontSize = 12.5;
        _search.TextChanged += (_, _) =>
        {
            _searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_insidePdfMode) QueryChangedInside();
            else BuildRows();
        };
        toolRow.Children.Add(new Grid { Children = { _search, _searchHint } });
        tools.Children.Add(toolRow);
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, -2, 0, 8) };
        modeRow.Children.Add(_byName);
        modeRow.Children.Add(_insidePdfs);
        tools.Children.Add(modeRow);
        RestyleMode();
        tools.Children.Add(_strip);
        Grid.SetRow(tools, 2);
        root.Children.Add(tools);
        RestyleStrip();

        // The list, with a message over it when there is nothing to show.
        _list.ItemContainerStyle = ItemStyle();
        _hits.ItemContainerStyle = ItemStyle();
        _list.SetResourceReference(ForegroundProperty, "Brush.Text");
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _empty.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        var listCard = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(4), Child = new Grid { Children = { _list, _hits, _empty } } };
        listCard.SetResourceReference(Border.BackgroundProperty, "Brush.LapCard");
        listCard.SetResourceReference(Border.BorderBrushProperty, "Brush.Line2");
        Grid.SetRow(listCard, 3);
        root.Children.Add(listCard);

        // A line for what just happened.
        Grid.SetRow(_note, 4);
        _note.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        root.Children.Add(_note);

        // Footer: how many are picked, then the actions.
        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var first = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_show);
        buttons.Children.Add(_open);
        buttons.Children.Add(_takeOut);
        DockPanel.SetDock(buttons, Dock.Right);
        first.Children.Add(buttons);
        _picked.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        first.Children.Add(_picked);
        footer.Children.Add(first);
        var more = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in new[] { _send, _copyTo, _onePdf, _fit, _print }) { b.Margin = new Thickness(6, 0, 0, 4); more.Children.Add(b); }
        footer.Children.Add(more);
        Grid.SetRow(footer, 5);
        root.Children.Add(footer);

        var surface = new Border { Child = root };
        surface.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        return surface;
    }

    private static Button Small(string text, Action click)
    {
        var b = SettingsPage.Button(text, click, ghost: true);
        b.Height = 32;
        b.Padding = new Thickness(10, 0, 10, 0);
        b.FontSize = 12;
        return b;
    }

    private static Style ItemStyle()
    {
        var template = new ControlTemplate(typeof(ListBoxItem));
        var bd = new FrameworkElementFactory(typeof(Border)) { Name = "Bd" };
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        bd.SetValue(Border.PaddingProperty, new Thickness(8, 6, 8, 6));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bd.SetValue(Border.SnapsToDevicePixelsProperty, true);
        bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        template.VisualTree = bd;
        template.Triggers.Add(new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Brush.NavHover"), "Bd") } });
        template.Triggers.Add(new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true, Setters = { new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Brush.AccentSoft"), "Bd") } });
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1)));
        return style;
    }

    private void RestyleStrip()
    {
        _strip.SetResourceReference(Border.BackgroundProperty, "Brush.Card2");
        _strip.SetResourceReference(Border.BorderBrushProperty, "Brush.Line2");
    }

    // ---- placing ------------------------------------------------------------------------------------

    /// <summary>Shows beside a dock tile (physical pixels): on the side of the tile that faces the screen's middle.</summary>
    public void PlaceBeside(PixelRect tile, string edge)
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
        if (_tile is not { } tile)
        {
            // Opened without a dock tile (the Explorer entry, the shortcut): mid-screen on the pointer's monitor.
            var area = ScreenGeometry.MonitorAt(ScreenGeometry.CursorPosition()).WorkArea;
            Native.SetWindowPos(hwnd, IntPtr.Zero, area.Left + Math.Max(0, (area.Right - area.Left - rect.Width) / 2), area.Top + Math.Max(0, (area.Bottom - area.Top - rect.Height) / 2), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            return;
        }
        var monitor = ScreenGeometry.MonitorAt(new Native.POINT { X = tile.CenterX, Y = tile.CenterY });
        var work = monitor.WorkArea;
        int w = rect.Width, h = rect.Height, gap = (int)(10 * monitor.Scale);
        int left, top;
        switch (_edge)
        {
            case "left": left = tile.Right + gap; top = tile.CenterY - h / 2; break;
            case "top": left = tile.CenterX - w / 2; top = tile.Bottom + gap; break;
            case "bottom": left = tile.CenterX - w / 2; top = tile.Y - h - gap; break;
            default: left = tile.X - w - gap; top = tile.CenterY - h / 2; break;
        }
        left = Math.Clamp(left, work.Left, Math.Max(work.Left, work.Right - w));
        top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - h));
        Native.SetWindowPos(hwnd, IntPtr.Zero, left, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>Shows the panel (if hidden), resolves the files and takes the keyboard.</summary>
    public void Bring()
    {
        if (!IsVisible) Show();
        Refresh();
        Toolbox.Windows.Shell.Foreground.Activate(this);
        _list.Focus();
    }

    // ---- content ------------------------------------------------------------------------------------

    private void OnStoreChanged()
    {
        // Changes made here call Refresh themselves; this is for adds from the tile while the panel is open.
        if (_changing) return;
        Dispatcher.BeginInvoke(() => { if (IsLoaded) Refresh(); });
    }

    private bool _changing;

    /// <summary>Looks at every file of the current set again (moved, missing, changed) and redraws.</summary>
    public void Refresh()
    {
        _changing = true;
        try
        {
            _states = _store.Current is { } set ? _store.ResolveAll(set) : new Dictionary<HolderItem, HolderState>();
        }
        finally { _changing = false; }
        BuildTabs();
        BuildRows();
    }

    private void BuildTabs()
    {
        _tabs.Children.Clear();
        foreach (var set in _store.Sets)
        {
            bool current = set.Id == _store.Data.Current;
            var tab = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Height = 30, Padding = new Thickness(12, 0, 12, 0), FontSize = 12.5, Margin = new Thickness(0, 0, 6, 0), MaxWidth = 190, Tag = set };
            tab.Content = new TextBlock { Text = set.Name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = set.Name };
            if (current)
            {
                tab.SetResourceReference(BackgroundProperty, "Brush.AccentSoft");
                tab.SetResourceReference(BorderBrushProperty, "Brush.Accent");
            }
            tab.Click += (_, _) => { CloseStrip(); _store.SetCurrent(set); _search.Text = ""; Refresh(); };
            _tabs.Children.Add(tab);
        }
        bool any = _store.Current is not null;
        _rename.Visibility = _deleteSet.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildRows()
    {
        var keep = Picked.ToHashSet();
        _list.Items.Clear();
        var set = _store.Current;
        var query = _search.Text.Trim();
        int total = set?.Items.Count ?? 0;
        if (set is not null)
        {
            foreach (var item in set.Items)
            {
                if (!_insidePdfMode && query.Length > 0 && !MatchesQuery(item, query)) continue;
                var state = _states.TryGetValue(item, out var s) ? s : default;
                var row = new ListBoxItem { Content = Row(item, state), Tag = item, ToolTip = item.Path };
                row.ContextMenuOpening += OnRowMenu;
                _list.Items.Add(row);
                if (keep.Contains(item)) row.IsSelected = true;
            }
        }
        if (_insidePdfMode) { UpdateFooter(); ShowInsideState(); return; }
        _empty.Visibility = _list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Text = set is null
            ? Lang.T("Nothing kept yet. Drop files on the Holder tile, or on this window.", "لا شيء محفوظ بعد. أسقِط ملفات على مربع الحافظة أو على هذه النافذة.")
            : total == 0
                ? Lang.T("This set is empty. Drop files here to keep them at hand. They stay in their own folders.", "هذه المجموعة فارغة. أسقِط ملفات هنا لتبقى في متناولك. تبقى في مجلداتها.")
                : Lang.T("No file matches that.", "لا يوجد ملف مطابق.");
        UpdateFooter();
    }

    private FrameworkElement Row(HolderItem item, HolderState state)
    {
        var grid = new Grid { Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Grid { Width = 32, Height = 32, FlowDirection = FlowDirection.LeftToRight };
        var fallback = SettingsPage.Glyph(item.IsFolder ? "lap-folder" : "lap-holder", 20, "Brush.Text3", 1.6);
        fallback.HorizontalAlignment = HorizontalAlignment.Center;
        fallback.VerticalAlignment = VerticalAlignment.Center;
        icon.Children.Add(fallback);
        if (state.Status != HolderStatus.Missing) LoadVisual(item, icon, fallback);
        else icon.Opacity = 0.55;
        grid.Children.Add(icon);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
        var name = IOPath.GetFileName(item.Path.TrimEnd('\\', '/'));
        text.Children.Add(new TextBlock { Text = name.Length == 0 ? item.Path : name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left }
            .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, state.Status == HolderStatus.Missing ? "Brush.Text3" : "Brush.Text")));
        text.Children.Add(new TextBlock { Text = IOPath.GetDirectoryName(item.Path.TrimEnd('\\', '/')) ?? "", FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left }
            .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3")));
        if (!string.IsNullOrWhiteSpace(item.Note))
            text.Children.Add(new TextBlock { Text = item.Note, FontSize = 11.5, FontStyle = FontStyles.Italic, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = item.Note }
                .With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        FrameworkElement? chip = state.Status switch
        {
            HolderStatus.Missing => MissingChip(item),
            HolderStatus.Changed => Chip(Lang.T("Changed ", "تغيّر ") + Lang.Ago(new DateTimeOffset(state.ModifiedUtc, TimeSpan.Zero), DateTimeOffset.Now), "Brush.Success"),
            _ => null,
        };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var colour in item.Tags.Where(HolderTagColours.IsKnown))
            chips.Children.Add(TagDot(colour));
        if (item.Expires is { } date)
        {
            var info = HolderExpiry.Of(date, HolderService.Today());
            var expiry = Chip(HolderText.ExpiryChip(info, date), info.State switch { ExpiryState.Past => "Brush.Danger", ExpiryState.Soon => "Brush.Warning", _ => "Brush.Text3" });
            expiry.ToolTip = Lang.T("Valid to ", "صالح حتى ") + HolderText.Long(date);
            expiry.Margin = new Thickness(6, 0, 0, 0);
            chips.Children.Add(expiry);
        }
        if (chip is not null)
        {
            chip.VerticalAlignment = VerticalAlignment.Center;
            chip.Margin = new Thickness(6, 0, 0, 0);
            chips.Children.Add(chip);
        }
        Grid.SetColumn(chips, 2);
        grid.Children.Add(chips);
        return grid;
    }

    private static Ellipse TagDot(string colour) => new()
    {
        Width = 11,
        Height = 11,
        Margin = new Thickness(2, 0, 2, 0),
        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(HolderTagColours.Hex(colour))),
        ToolTip = HolderText.TagName(colour),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>The words a search looks in: the file's name and its note.</summary>
    private static bool MatchesQuery(HolderItem item, string query) =>
        IOPath.GetFileName(item.Path.TrimEnd('\\', '/')).Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || (item.Note?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false);

    private static Border Chip(string text, string brush)
    {
        var chip = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), BorderThickness = new Thickness(1), Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, brush)) };
        chip.SetResourceReference(Border.BorderBrushProperty, brush);
        return chip;
    }

    private Button MissingChip(HolderItem item)
    {
        var b = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Height = 26, Padding = new Thickness(9, 0, 9, 0), FontSize = 11.5, Content = Lang.T("Missing · Find it", "مفقود · ابحث عنه"), ToolTip = Lang.T("Look for it in its old folder, Documents, Downloads and Desktop", "ابحث عنه في مجلده القديم والمستندات والتنزيلات وسطح المكتب") };
        b.SetResourceReference(ForegroundProperty, "Brush.Danger");
        b.SetResourceReference(BorderBrushProperty, "Brush.Danger");
        b.Click += async (_, e) => { e.Handled = true; await FindIt(item); };
        return b;
    }

    private static void LoadVisual(HolderItem item, Grid host, FrameworkElement fallback)
    {
        var path = item.Path;
        bool folder = item.IsFolder;
        var key = $"{path}|{item.ModifiedAtAdd.Ticks}|{item.SizeAtAdd}";
        void Show(ImageSource? source)
        {
            if (source is null) return;
            host.Children.Add(new Image { Source = source, Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5) });
            fallback.Visibility = Visibility.Collapsed;
        }
        if (Visuals.TryGetValue(key, out var cached)) { Show(cached); return; }
        var dispatcher = host.Dispatcher;
        _ = Task.Run(() =>
        {
            var source = VisualOf(path, folder);
            Visuals[key] = source;
            dispatcher.BeginInvoke(() => Show(source));
        });
    }

    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico" };

    /// <summary>A small picture for an image file, else the file type's own icon; null for folders and when none can be read.</summary>
    private static ImageSource? VisualOf(string path, bool folder)
    {
        if (folder) return null;
        try
        {
            if (Pictures.Contains(IOPath.GetExtension(path)))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.DecodePixelWidth = 72;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;
            var bitmap = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FileFormatException or COMException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private void UpdateFooter()
    {
        int n = _list.SelectedItems.Count;
        _picked.Text = Lang.IsArabic ? $"تم اختيار {n}" : n == 1 ? "1 file picked" : $"{n} files picked";
        foreach (var b in FooterButtons) b.IsEnabled = n > 0;
    }

    private void Say(string text)
    {
        _note.Text = text;
        _note.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- selection, keys, drag out -------------------------------------------------------------------

    private void WireList()
    {
        _list.SelectionChanged += (_, _) => UpdateFooter();
        _list.PreviewMouseLeftButtonDown += OnDown;
        _list.PreviewMouseMove += OnMove;
        _list.PreviewMouseLeftButtonUp += OnUp;
        _list.MouseDoubleClick += (_, e) =>
        {
            if (ItemUnder(e.OriginalSource) is { Tag: HolderItem item } && !InButton(e.OriginalSource)) OpenItems([item]);
        };
        _list.KeyDown += (_, e) =>
        {
            var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.Modifiers == ModifierKeys.Alt && pressed is Key.Up or Key.Down) { e.Handled = true; MovePicked(pressed == Key.Up ? -1 : 1); }
            else if (e.Key == Key.Delete) { e.Handled = true; TakeOut(); }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; CopyPicked(); }
            else if (e.Key == Key.Enter) { e.Handled = true; OpenAll(); }
        };
    }

    private ListBoxItem? ItemUnder(object? source) => source is DependencyObject d ? ItemsControl.ContainerFromElement(_list, d) as ListBoxItem : null;

    private static bool InButton(object? source)
    {
        for (var d = source as DependencyObject; d is not null; d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is ButtonBase) return true;
        return false;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _down = null;
        _collapseOnUp = false;
        if (ItemUnder(e.OriginalSource) is not { } item || InButton(e.OriginalSource)) return;
        _down = e.GetPosition(_list);
        _downItem = item;
        bool modifier = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
        if (item.IsSelected && !modifier && _list.SelectedItems.Count > 1)
        {
            // Keep the picked files for a drag; if it is only a click, the others let go on release.
            e.Handled = true;
            _collapseOnUp = true;
            _list.Focus();
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_down is not { } start || e.LeftButton != MouseButtonState.Pressed || _dragging) return;
        var delta = e.GetPosition(_list) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _down = null;
        _collapseOnUp = false;
        if (_downItem is { IsSelected: false } unpicked) { _list.SelectedItems.Clear(); unpicked.IsSelected = true; }
        StartDrag();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_collapseOnUp && _downItem is { } item)
        {
            _list.SelectedItems.Clear();
            item.IsSelected = true;
        }
        _collapseOnUp = false;
        _down = null;
    }

    /// <summary>Drags the picked files out (copy only); files that are missing are left out and said so.</summary>
    internal void StartDrag()
    {
        var payload = HolderPayload.Of(Picked, _store);
        if (payload.Missing > 0) Say(payload.MissingNote());
        if (payload.Data is not { } data) return;
        _dragging = true;
        try { DragDrop.DoDragDrop(_list, data, DragDropEffects.Copy); }
        finally { _dragging = false; }
        Refresh();
    }

    // ---- actions ------------------------------------------------------------------------------------

    internal void CopyPicked()
    {
        var payload = HolderPayload.Of(Picked, _store);
        if (payload.Paths.Count == 0) { Say(payload.Missing > 0 ? payload.MissingNote() : ""); return; }
        var files = new StringCollection();
        foreach (var p in payload.Paths) files.Add(p);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Clipboard.SetFileDropList(files);
                var n = payload.Paths.Count;
                Say(Lang.T(n == 1 ? "Copied 1 file. Paste it into a chat, an e-mail or a folder." : $"Copied {n} files. Paste them into a chat, an e-mail or a folder.",
                           n == 1 ? "نُسخ ملف واحد. الصقه في محادثة أو بريد أو مجلد." : $"نُسخت {n} ملفات. الصقها في محادثة أو بريد أو مجلد.")
                    + (payload.Missing > 0 ? " " + payload.MissingNote() : ""));
                return;
            }
            catch (ExternalException)
            {
                if (attempt >= 3)
                {
                    Say(Lang.T("The clipboard is busy. Try again in a moment.", "الحافظة مشغولة. حاول مرة أخرى بعد لحظة."));
                    return;
                }
                Thread.Sleep(60);
            }
        }
    }

    internal void ShowInFolder()
    {
        var payload = HolderPayload.Of(Picked, _store);
        foreach (var group in payload.Paths.GroupBy(p => IOPath.GetDirectoryName(p.TrimEnd('\\', '/')) ?? "", StringComparer.OrdinalIgnoreCase).Take(4))
            ShellActions.Reveal(group.ToList());
        Say(payload.Missing > 0 ? payload.MissingNote() : "");
        Refresh();
    }

    internal void OpenAll()
    {
        var picked = Picked;
        if (picked.Count == 0) return;
        if (picked.Count > OpenAllAsk)
            Confirm(Lang.T($"Open {picked.Count} files at once?", $"فتح {picked.Count} ملفًا دفعة واحدة؟"), Lang.T("Open them", "افتحها"), () => OpenItems(picked), danger: false);
        else OpenItems(picked);
    }

    private void OpenItems(IReadOnlyList<HolderItem> items)
    {
        var payload = HolderPayload.Of(items, _store);
        foreach (var path in payload.Paths) ShellActions.Open(path);
        Say(payload.Missing > 0 ? payload.MissingNote() : "");
        Refresh();
    }

    /// <summary>Removes the references of the picked files; the files stay where they are.</summary>
    internal void TakeOut()
    {
        var picked = Picked;
        if (picked.Count == 0 || _store.Current is not { } set) return;
        _store.TakeOut(set, picked);
        Say(Lang.T(picked.Count == 1 ? "Taken out. The file stays in its folder." : $"Took out {picked.Count} files. They stay in their folders.",
                   picked.Count == 1 ? "أُخرج. يبقى الملف في مجلده." : $"أُخرجت {picked.Count} ملفات. تبقى في مجلداتها."));
        Refresh();
    }

    /// <summary>Keeps files and folders in the current set (a first one is made if there is none).</summary>
    public int AddFiles(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        var set = _store.EnsureCurrent(Lang.T("My files", "ملفاتي"));
        int added = _store.Add(set, list);
        int skipped = list.Count - added;
        Say(added == 0
            ? Lang.T("Already kept here.", "محفوظ هنا بالفعل.")
            : Lang.T(added == 1 ? "Kept 1 file." : $"Kept {added} files.", added == 1 ? "حُفظ ملف واحد." : $"حُفظت {added} ملفات.")
              + (skipped > 0 ? " " + Lang.T($"{skipped} already here.", $"{skipped} موجودة بالفعل.") : ""));
        if (IsLoaded) Refresh();
        return added;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        // Our own drag may land back on the list to put the picked files somewhere else in the order.
        if (_dragging) e.Effects = CanReorder ? DragDropEffects.Copy : DragDropEffects.None;
        else e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (_dragging)
        {
            DropOnList(e.GetPosition(_list));
            e.Handled = true;
            return;
        }
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        AddFiles(files);
        e.Handled = true;
    }

    // ---- sets ---------------------------------------------------------------------------------------

    private void CloseStrip()
    {
        _strip.Visibility = Visibility.Collapsed;
        _strip.Child = null;
    }

    private void OnStripEscape()
    {
        CloseStrip();
        _list.Focus();
    }

    protected override void OnEscape()
    {
        if (StripOpen) OnStripEscape();
        else Close();
    }

    internal void BeginNewSet() => EditName(Lang.T("New set", "مجموعة جديدة"), Lang.T("Make", "إنشاء"), name =>
    {
        _store.CreateSet(name);
        _search.Text = "";
        Refresh();
    });

    internal void BeginRename()
    {
        if (_store.Current is not { } set) return;
        EditName(set.Name, Lang.T("Rename", "إعادة تسمية"), name =>
        {
            _store.RenameSet(set, name);
            Refresh();
        });
    }

    internal void BeginDeleteSet()
    {
        if (_store.Current is not { } set) return;
        int n = set.Items.Count;
        Confirm(Lang.T($"Delete the set \"{set.Name}\" and its {n} reference{(n == 1 ? "" : "s")}? The files stay in their folders.",
                       $"حذف المجموعة \"{set.Name}\" و{n} من مراجعها؟ تبقى الملفات في مجلداتها."),
            Lang.T("Delete set", "حذف المجموعة"), () =>
            {
                _store.DeleteSet(set);
                Refresh();
            }, danger: true);
    }

    private void EditName(string initial, string okText, Action<string> done, int maxLength = 60, string? label = null)
    {
        var box = SettingsPage.TextBox(initial);
        box.Height = 32;
        box.MaxLength = maxLength;
        void Commit()
        {
            var text = box.Text;
            CloseStrip();
            done(text);
            _list.Focus();
        }
        var ok = SettingsPage.Button(okText, Commit, accent: true);
        ok.Height = 32;
        ok.Padding = new Thickness(12, 0, 12, 0);
        ok.FontSize = 12.5;
        ok.Margin = new Thickness(6, 0, 0, 0);
        var cancel = SettingsPage.Button(Lang.T("Cancel", "إلغاء"), OnStripEscape, ghost: true);
        cancel.Height = 32;
        cancel.Padding = new Thickness(12, 0, 12, 0);
        cancel.FontSize = 12.5;
        cancel.Margin = new Thickness(6, 0, 0, 0);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Commit(); }
            else if (e.Key == Key.Escape) { e.Handled = true; OnStripEscape(); }
        };
        var row = new DockPanel();
        DockPanel.SetDock(cancel, Dock.Right);
        DockPanel.SetDock(ok, Dock.Right);
        row.Children.Add(cancel);
        row.Children.Add(ok);
        row.Children.Add(box);
        if (label is null) OpenStrip(row);
        else OpenStrip(new StackPanel { Children = { new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")), row } });
        box.Focus();
        box.SelectAll();
    }

    private void Confirm(string question, string okText, Action yes, bool danger)
    {
        var ok = SettingsPage.Button(okText, () => { CloseStrip(); yes(); _list.Focus(); }, accent: !danger, ghost: danger);
        ok.Height = 30;
        ok.Padding = new Thickness(12, 0, 12, 0);
        ok.FontSize = 12.5;
        ok.Margin = new Thickness(6, 0, 0, 0);
        if (danger) { ok.SetResourceReference(ForegroundProperty, "Brush.Danger"); ok.SetResourceReference(BorderBrushProperty, "Brush.Danger"); }
        var keep = SettingsPage.Button(Lang.T("Keep it", "إبقاء"), OnStripEscape, ghost: true);
        keep.Height = 30;
        keep.Padding = new Thickness(12, 0, 12, 0);
        keep.FontSize = 12.5;
        keep.Margin = new Thickness(6, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { keep, ok } };
        var stack = new StackPanel { Children = { new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text")), buttons } };
        OpenStrip(stack);
    }

    private void OpenStrip(UIElement child)
    {
        _strip.Child = child;
        _strip.Visibility = Visibility.Visible;
    }

    // ---- Find it ------------------------------------------------------------------------------------

    /// <summary>Looks for a missing file (its old folder, Documents, Downloads, Desktop: by name and size); if it is not there, asks for it.</summary>
    internal async Task FindIt(HolderItem item)
    {
        _finding?.Cancel();
        var cancel = _finding = new CancellationTokenSource();
        var name = IOPath.GetFileName(item.Path.TrimEnd('\\', '/'));
        Say(Lang.T($"Looking for {name}…", $"جارٍ البحث عن {name}…"));
        string? found;
        try
        {
            var roots = HolderFinder.DefaultRoots(item);
            found = await Task.Run(() => HolderFinder.Find(item, roots, cancel.Token));
        }
        catch (OperationCanceledException) { return; }
        if (cancel.IsCancellationRequested) return;
        found ??= PickFile(item);
        if (found is null)
        {
            Say(Lang.T($"Could not find {name}.", $"تعذّر العثور على {name}."));
            return;
        }
        Relink(item, found);
    }

    /// <summary>For tests: where the file picker is replaced.</summary>
    internal Func<HolderItem, string?>? PickOverride { get; set; }

    private string? PickFile(HolderItem item)
    {
        if (PickOverride is { } pick) return pick(item);
        var name = IOPath.GetFileName(item.Path.TrimEnd('\\', '/'));
        Say(Lang.T($"Not found in the usual places. Pick {name} yourself.", $"لم يُعثر عليه في الأماكن المعتادة. اخترْ {name} بنفسك."));
        if (item.IsFolder)
        {
            var folder = new Microsoft.Win32.OpenFolderDialog { Title = name };
            return folder.ShowDialog(this) == true ? folder.FolderName : null;
        }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = name, FileName = name, CheckFileExists = true };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    internal void Relink(HolderItem item, string path)
    {
        _store.Resolver.Relink(item, path);
        _store.Save();
        Say(Lang.T($"Found it: {IOPath.GetDirectoryName(path)}", $"عُثر عليه: {IOPath.GetDirectoryName(path)}"));
        Refresh();
    }
}
