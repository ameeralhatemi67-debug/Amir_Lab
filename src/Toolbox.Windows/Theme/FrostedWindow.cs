using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Longshot;

namespace Toolbox.Windows.Theme;

/// <summary>
/// A window of frosted glass, Imp Lab's own look (the wheel, the dock, the Colour window): the
/// screen behind it, blurred, under a tint strong enough for small text ("Brush.ReadingGlass"),
/// with grain and a light rim. Like the dock it is left out of screen captures, which is how the
/// glass reads what is under it. With "Reduce transparency" on it is solid.
/// </summary>
/// <remarks>
/// The glass sits <see cref="Shadow"/> DIPs inside the window, leaving room for its shadow; subclasses
/// put their content in <see cref="Body"/>. Drag handles skip buttons and text boxes, so a header can
/// be grabbed anywhere on its title or icon (only the bare header could be, before).
/// </remarks>
internal class FrostedWindow : Window
{
    public const double Shadow = 14;
    public const double Radius = 18;

    private readonly ScreenBackdrop _backdrop = new();
    private readonly Border _shadow = new() { Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(Radius) };
    private readonly Border _tint = new() { Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(Radius) };
    private readonly Border _grain = new() { Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(Radius), IsHitTestVisible = false };
    private readonly Border _host = new() { Margin = new Thickness(Shadow) };
    private readonly DispatcherTimer _keepUp = new() { Interval = TimeSpan.FromSeconds(1) };
    private (Native.POINT Anchor, double OffsetDip)? _placement;
    private IntPtr _hwnd;
    private DateTime _lastBackdrop;
    private bool _placing;

    public FrostedWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        if (Application.Current?.Resources["Font.UI"] is FontFamily font) FontFamily = font;
        SetResourceReference(ForegroundProperty, "Brush.Text");

        var root = new Grid { FlowDirection = Lang.Flow };
        root.Children.Add(_shadow);
        root.Children.Add(_backdrop);
        _tint.SetResourceReference(Border.BackgroundProperty, "Brush.ReadingGlass");
        root.Children.Add(_tint);
        root.Children.Add(_grain);
        var rim = new Border { Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1), IsHitTestVisible = false };
        rim.SetResourceReference(Border.BorderBrushProperty, "Brush.Rim");
        root.Children.Add(rim);
        var top = new Border { Margin = new Thickness(Shadow + 1), CornerRadius = new CornerRadius(Radius - 1), BorderThickness = new Thickness(0, 1, 0, 0), IsHitTestVisible = false };
        top.SetResourceReference(Border.BorderBrushProperty, "Brush.RimTop");
        root.Children.Add(top);
        root.Children.Add(_host);
        Content = root;
        ApplyLook();

        ThemeResources.Changed += OnThemeChanged;
        _keepUp.Tick += (_, _) => RefreshBackdrop();
        LocationChanged += (_, _) =>
        {
            if (!_placing && IsLoaded) MovedByUser = true;
            if ((DateTime.UtcNow - _lastBackdrop).TotalMilliseconds > 33) RefreshBackdrop();
        };
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(RefreshBackdrop, DispatcherPriority.Render);
        IsVisibleChanged += (_, _) => { if (IsVisible) _keepUp.Start(); else _keepUp.Stop(); };
        Closed += (_, _) =>
        {
            _keepUp.Stop();
            ThemeResources.Changed -= OnThemeChanged;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            OnEscape();
        };
    }

    /// <summary>What the window shows, inside the glass.</summary>
    protected UIElement? Body
    {
        get => _host.Child;
        set => _host.Child = value;
    }

    /// <summary>The blurred screen behind the glass (tests give it a picture).</summary>
    internal ScreenBackdrop Backdrop => _backdrop;

    /// <summary>True once the user has dragged the window somewhere.</summary>
    public bool MovedByUser { get; private set; }

    protected virtual void OnEscape() => Close();

    /// <summary>
    /// Lets the user move the window by dragging <paramref name="element"/> anywhere except on a
    /// button or text box in it. The pointer shows the move arrows there.
    /// </summary>
    protected void MakeDragHandle(FrameworkElement element)
    {
        element.Cursor = Cursors.SizeAll;
        element.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed || e.ClickCount != 1 || IsControl(e.OriginalSource as DependencyObject, element)) return;
            try { DragMove(); } catch (InvalidOperationException) { }
            RefreshBackdrop();
        };
    }

    private static bool IsControl(DependencyObject? d, DependencyObject stop)
    {
        for (; d is not null && d != stop; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is ButtonBase or TextBoxBase or Thumb) return true;
        return false;
    }

    /// <summary>Moves the window (physical pixels) without counting it as the user's move.</summary>
    protected void MoveTo(int left, int top)
    {
        if (_hwnd == IntPtr.Zero) return;
        _placing = true;
        try { Native.SetWindowPos(_hwnd, IntPtr.Zero, left, top, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE); }
        finally { _placing = false; }
        RefreshBackdrop();
    }

    /// <summary>The window's rectangle in physical pixels (its shadow's room included).</summary>
    protected bool TryGetRect(out Native.RECT rect) => Native.GetWindowRect(_hwnd, out rect);

    /// <summary>
    /// Shows the window centred on a screen point (physical pixels), offset vertically, kept inside
    /// that monitor's work area.
    /// </summary>
    public void PlaceNear(Native.POINT anchor, double offsetYDip = 0)
    {
        _placement = (anchor, offsetYDip);
        if (IsLoaded) ApplyPlacement();
        else
        {
            Left = -32000;
            Top = -32000;
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        ApplyPlacement();
        RefreshBackdrop();
    }

    private void ApplyPlacement()
    {
        if (_placement is not { } p || _hwnd == IntPtr.Zero || !Native.GetWindowRect(_hwnd, out var rect)) return;
        var monitor = ScreenGeometry.MonitorAt(p.Anchor);
        var (left, top) = ScreenGeometry.PlaceNear(p.Anchor, rect.Width, rect.Height, p.OffsetDip, monitor);
        MoveTo(left, top);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        CaptureWindows.ExcludeFromCapture(_hwnd); // the glass reads the screen under it, never itself
    }

    /// <summary>Reads the screen behind the window again (on moving, resizing, and once a second).</summary>
    protected void RefreshBackdrop()
    {
        _lastBackdrop = DateTime.UtcNow;
        if (_hwnd != IntPtr.Zero && IsVisible && Left > -30000 && !ThemeResources.Lap.GlassOff) _backdrop.Refresh(_hwnd, Shadow, Radius);
    }

    private void OnThemeChanged() => Dispatcher.BeginInvoke(ApplyLook);

    private void ApplyLook()
    {
        var t = ThemeResources.Lap;
        _backdrop.Visibility = t.GlassOff ? Visibility.Collapsed : Visibility.Visible;
        _grain.Background = t.GlassOff ? null : GlassTexture.Grain(t.IsDark);
        _grain.Opacity = t.IsDark ? 0.45 : 0.6;
        _shadow.SetResourceReference(Border.BackgroundProperty, "Brush.Content");
        _shadow.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = t.IsDark ? 0.55 : 0.22, Color = Colors.Black };
    }
}
