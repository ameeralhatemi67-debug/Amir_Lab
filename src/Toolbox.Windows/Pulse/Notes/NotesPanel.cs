using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// The frame every Pulse Notes window shares: Imp Lab's glass, a header with the note's mark, title
/// and close button, a notice bar, and a body built fresh on every render. A theme or language
/// switch rebuilds it in place; nothing is reused between builds, so nothing is left with a parent
/// (LESSONS: "A window that rebuilds must let go of the parts it reuses"). The file is read again
/// whenever the window gets focus.
/// </summary>
internal abstract class NotesPanel : GlassWindow
{
    private readonly Grid _root = new();
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private string? _notice;

    protected NotesPanel(NotesService notes, double width)
    {
        Notes = notes;
        Width = width;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        ShowInTaskbar = true;
        FollowsGlassSetting = true;
        Content = _root;
        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); _notice = null; Render(); };
        ThemeResources.Changed += OnLook;
        notes.Changed += OnNotesChanged;
        notes.Message += OnMessage;
        Activated += (_, _) => { LastUsed = DateTime.Now; Reload(); };
        PreviewKeyDown += (_, _) => LastUsed = DateTime.Now;
        PreviewMouseDown += (_, _) => LastUsed = DateTime.Now;
        SizeChanged += (_, _) => PlaceBeside();
        Closed += (_, _) =>
        {
            ThemeResources.Changed -= OnLook;
            notes.Changed -= OnNotesChanged;
            notes.Message -= OnMessage;
            _noticeTimer.Stop();
        };
    }

    protected NotesService Notes { get; }

    /// <summary>When the window was last used (the nudges leave a note that is in use alone).</summary>
    public DateTime LastUsed { get; private set; } = DateTime.Now;

    /// <summary>Where the dock's inner edge is (physical pixels) and which edge it is on, to open beside it.</summary>
    public Func<(Native.POINT Anchor, string Edge)?>? Beside { get; set; }

    protected abstract string Mark { get; }

    protected abstract string Heading { get; }

    protected virtual string? Subheading => null;

    /// <summary>Builds the body (below the header) from the file as it is now.</summary>
    protected abstract void Build(StackPanel body);

    /// <summary>Reads the file again and re-renders (on focus and after a change).</summary>
    public virtual void Reload() => Render();

    private void OnNotesChanged() => Dispatcher.BeginInvoke(Reload, DispatcherPriority.Background);

    private void OnMessage(string text)
    {
        if (!IsActive && !IsVisible) return;
        ShowNotice(text);
    }

    private void OnLook() => Dispatcher.BeginInvoke(Render, DispatcherPriority.Background);

    public void ShowNotice(string text)
    {
        _notice = text;
        _noticeTimer.Stop();
        _noticeTimer.Start();
        Render();
    }

    protected void Render()
    {
        Title = Heading;
        _root.Children.Clear();
        _root.FlowDirection = Lang.Flow;
        var tint = new Border { CornerRadius = new CornerRadius(14) };
        tint.SetResourceReference(Border.BackgroundProperty, "Brush.Window");
        _root.Children.Add(tint);

        var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10), Background = Brushes.Transparent };
        var close = new Button { Style = SettingsPage.Res("Lap.Caption.Close"), Width = 32, Height = 28, Content = SettingsPage.Glyph("close", 11, stroke: 2.2), ToolTip = Lang.T("Close", "إغلاق") };
        System.Windows.Automation.AutomationProperties.SetName(close, Lang.T("Close", "إغلاق"));
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        if (HeaderTrailing() is { } trailing)
        {
            trailing.VerticalAlignment = VerticalAlignment.Center;
            trailing.Margin = new Thickness(8, 0, 6, 0);
            DockPanel.SetDock(trailing, Dock.Right);
            head.Children.Add(trailing);
        }
        var mark = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 10, 0), Child = SettingsPage.Glyph(Mark, 16, stroke: 1.9, brush: Brushes.White) };
        mark.SetResourceReference(Border.BackgroundProperty, "Brush.AccentTile");
        DockPanel.SetDock(mark, Dock.Left);
        head.Children.Add(mark);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        titles.Children.Add(new TextBlock { Text = Heading, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (Subheading is { Length: > 0 } sub) titles.Children.Add(Muted(sub, 12));
        head.Children.Add(titles);
        MakeDragHandle(head);
        stack.Children.Add(head);

        if (_notice is { } notice)
        {
            var bar = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 10) };
            bar.Background = new SolidColorBrush(Color.FromArgb(0x33, PulseTileView.Amber.R, PulseTileView.Amber.G, PulseTileView.Amber.B));
            bar.Child = new TextBlock { Text = notice, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            stack.Children.Add(bar);
            Motion.FromTo(bar, OpacityProperty, 0, 1, 200);
        }

        var body = new StackPanel();
        try { Build(body); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            body.Children.Clear();
            body.Children.Add(Muted(Lang.T("Couldn't read the note: ", "تعذّرت قراءة الملاحظة: ") + ex.Message, 12.5));
        }
        stack.Children.Add(body);
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        _root.Children.Add(scroll);
    }

    /// <summary>Something on the header's far side (a progress ring).</summary>
    protected virtual FrameworkElement? HeaderTrailing() => null;

    // ---- placing beside the dock ----------------------------------------------------------------

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceBeside();
    }

    private bool _placed;

    /// <summary>Opens next to the dock, on the screen's side of it, kept inside the work area.</summary>
    private void PlaceBeside()
    {
        if (Beside?.Invoke() is not { } spot) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var r)) return;
        if (_placed && r.Left > -30000) // after the first placing, only keep it on screen as it grows
        {
            var m = ScreenGeometry.MonitorAt(new Native.POINT { X = r.Left + r.Width / 2, Y = r.Top });
            int top = Math.Clamp(r.Top, m.WorkArea.Top + 8, Math.Max(m.WorkArea.Top + 8, m.WorkArea.Bottom - r.Height - 8));
            if (top != r.Top) Native.SetWindowPos(hwnd, IntPtr.Zero, r.Left, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            return;
        }
        var monitor = ScreenGeometry.MonitorAt(spot.Anchor);
        var work = monitor.WorkArea;
        int gap = (int)(14 * monitor.Scale), w = r.Width, h = r.Height;
        int x = spot.Edge switch { "right" => spot.Anchor.X - gap - w, "left" => spot.Anchor.X + gap, _ => spot.Anchor.X - w / 2 };
        int y = spot.Edge switch { "top" => spot.Anchor.Y + gap, "bottom" => spot.Anchor.Y - gap - h, _ => spot.Anchor.Y - h / 2 };
        x = Math.Clamp(x, work.Left + 8, Math.Max(work.Left + 8, work.Right - w - 8));
        y = Math.Clamp(y, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _placed = true;
    }

    // ---- small pieces ---------------------------------------------------------------------------

    public static TextBlock Muted(string text, double size = 12, string brush = "Brush.Text3")
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static TextBlock Text(string text, double size = 13.5, FontWeight? weight = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = weight ?? FontWeights.Normal };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        return t;
    }

    /// <summary>Times and dates stay in Western digits, left to right, inside Arabic text.</summary>
    public static TextBlock Ltr(string text, double size = 12.5, string brush = "Brush.Text2")
    {
        var t = Muted(text, size, brush);
        t.FlowDirection = FlowDirection.LeftToRight;
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    public static Button Chip(string text, Action click, string? tip = null)
    {
        var b = new Button { Content = text, Style = SettingsPage.Res("Lap.Chip"), Height = 28, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 6), FontSize = 12, ToolTip = tip };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A section label ("Last work day · Thu 19/11").</summary>
    public static FrameworkElement Section(string text, FrameworkElement? trailing = null)
    {
        var row = new DockPanel { Margin = new Thickness(2, 12, 0, 6) };
        if (trailing is not null) { DockPanel.SetDock(trailing, Dock.Right); row.Children.Add(trailing); }
        var t = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        row.Children.Add(t);
        return row;
    }

    /// <summary>A rounded card that holds rows.</summary>
    public static Border Card(UIElement child, Thickness? padding = null)
    {
        var b = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = padding ?? new Thickness(4), Child = child };
        b.SetResourceReference(Border.BackgroundProperty, "Brush.LapCard");
        b.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
        return b;
    }

    /// <summary>A ring with "2/5" in the middle.</summary>
    public static FrameworkElement Ring(int done, int total, double size = 34)
    {
        var grid = new Grid { Width = size, Height = size };
        var ring = new UsageRing { Thickness = 3.5, Track = (Brush?)Application.Current?.TryFindResource("Brush.LapTrack") ?? Brushes.Gray, Fill = new SolidColorBrush(done >= total && total > 0 ? PulseTileView.Green : ThemeResources.Lap.Accent) };
        ring.Value = total == 0 ? 0 : 100.0 * done / total;
        grid.Children.Add(ring);
        var label = new TextBlock { Text = FormattableString.Invariant($"{done}/{total}"), FontSize = size > 30 ? 10.5 : 9.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        grid.Children.Add(label);
        return grid;
    }
}

/// <summary>A round-cornered check box drawn the design's way: the box pops and the tick draws in.</summary>
internal sealed class NoteCheck : ToggleButton
{
    private readonly Border _box = new() { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.6) };
    private readonly Path _tick = new() { Data = Geometry.Parse("M5,10.5 L8.6,14 L15,6.5"), StrokeThickness = 2.2, Stroke = Brushes.White, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
    private readonly ScaleTransform _pop = new(1, 1);

    public NoteCheck(bool on, string mark = "")
    {
        Width = 26;
        Height = 26;
        Cursor = Cursors.Hand;
        FocusVisualStyle = SettingsPage.Res("Lap.Focus");
        Template = BuildTemplate();
        IsChecked = on;
        _box.RenderTransformOrigin = new Point(0.5, 0.5);
        _box.RenderTransform = _pop;
        _box.Child = new Canvas { Width = 20, Height = 20, Children = { _tick } };
        Mark = mark;
        Paint(false);
        Checked += (_, _) => Paint(true);
        Unchecked += (_, _) => Paint(true);
    }

    /// <summary>"&gt;" (moved) or "-" (dropped): drawn as a dash, not a tick.</summary>
    public string Mark { get; }

    private ControlTemplate BuildTemplate()
    {
        var t = new ControlTemplate(typeof(ToggleButton));
        var root = new FrameworkElementFactory(typeof(ContentPresenter));
        t.VisualTree = root;
        Content = _box;
        return t;
    }

    private void Paint(bool animate)
    {
        bool on = IsChecked == true;
        if (on)
        {
            _box.SetResourceReference(Border.BackgroundProperty, "Brush.Accent");
            _box.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            _tick.Opacity = 1;
        }
        else
        {
            _box.Background = Brushes.Transparent;
            _box.SetResourceReference(Border.BorderBrushProperty, "Brush.Text3");
            _tick.Opacity = 0;
        }
        if (!animate) return;
        Motion.FromTo(_pop, ScaleTransform.ScaleXProperty, 0.85, 1, 160);
        Motion.FromTo(_pop, ScaleTransform.ScaleYProperty, 0.85, 1, 160);
        if (on)
        {
            // The tick draws in: its dash offset runs from its length (in stroke widths) to 0.
            double length = 16 / _tick.StrokeThickness;
            _tick.StrokeDashArray = [length, length];
            Motion.FromTo(_tick, Shape.StrokeDashOffsetProperty, length, 0, 180);
        }
    }
}
