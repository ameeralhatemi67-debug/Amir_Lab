using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Longshot;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// The glow card (§8.5): a small card next to the dock while its edge breathes amber ("Still no list
/// for today", Open). It never takes focus. It stays until it is clicked, the note opens, or the
/// next rung comes; it hides while the user is away or busy and comes back when they return.
/// </summary>
internal sealed class NudgeCard : GlassWindow
{
    private readonly Func<(Native.POINT Anchor, string Edge)?> _beside;

    public NudgeCard(string title, string text, Func<(Native.POINT Anchor, string Edge)?> beside, Action open, Action snooze, Action notToday)
    {
        _beside = beside;
        BackdropKind = Backdrop.Solid;
        NoActivate = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        CloseOnEscape = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        FlowDirection = Lang.Flow;

        var stack = new StackPanel { MaxWidth = 300 };
        var head = new DockPanel();
        var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(PulseTileView.Amber), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(dot, Dock.Left);
        head.Children.Add(dot);
        head.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(head);
        var sub = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 3, 0, 0) };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        stack.Children.Add(sub);
        var buttons = new WrapPanel { Margin = new Thickness(20, 10, 0, 0) };
        buttons.Children.Add(SettingsPage.Button(Lang.T("Open", "فتح"), () => { Close(); open(); }, accent: true).With(b => b.Margin = new Thickness(0, 0, 6, 0)));
        buttons.Children.Add(SettingsPage.Button(Lang.T("30 min", "٣٠ دقيقة"), () => { Close(); snooze(); }, ghost: true).With(b => { b.Margin = new Thickness(0, 0, 6, 0); b.ToolTip = Lang.T("Ask again in 30 minutes", "اسأل مجددًا بعد ٣٠ دقيقة"); }));
        buttons.Children.Add(SettingsPage.Button(Lang.T("Not today", "ليس اليوم"), () => { Close(); notToday(); }, ghost: true));
        stack.Children.Add(buttons);

        var border = new Border { Child = stack, Padding = new Thickness(14, 12, 14, 12), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16) };
        border.SetResourceReference(Border.BorderBrushProperty, "Brush.Rim");
        Content = border;
        Left = -32000;
        Top = -32000;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        CaptureWindows.MakeNoActivate(new WindowInteropHelper(this).Handle);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Place();
        Motion.FromTo(this, OpacityProperty, 0, 1, 240);
    }

    /// <summary>Beside the dock's inner edge, or at the bottom right of the main screen.</summary>
    public void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var r)) return;
        int w = r.Width, h = r.Height, x, y;
        if (_beside() is { } spot)
        {
            var monitor = ScreenGeometry.MonitorAt(spot.Anchor);
            var work = monitor.WorkArea;
            int gap = (int)(12 * monitor.Scale);
            x = spot.Edge switch { "right" => spot.Anchor.X - gap - w, "left" => spot.Anchor.X + gap, _ => spot.Anchor.X - w / 2 };
            y = spot.Edge switch { "top" => spot.Anchor.Y + gap, "bottom" => spot.Anchor.Y - gap - h, _ => spot.Anchor.Y - h / 2 };
            x = Math.Clamp(x, work.Left + 8, Math.Max(work.Left + 8, work.Right - w - 8));
            y = Math.Clamp(y, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
        }
        else
        {
            var monitor = ScreenGeometry.MonitorAt(new Native.POINT());
            var work = monitor.WorkArea;
            x = work.Right - w - (int)(16 * monitor.Scale);
            y = work.Bottom - h - (int)(16 * monitor.Scale);
        }
        Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }
}
