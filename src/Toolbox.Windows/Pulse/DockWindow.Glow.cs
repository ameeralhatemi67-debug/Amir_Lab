using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse;

/// <summary>
/// Pulse Notes' quiet nudge (§8.3): a soft amber light breathing along the dock's inner edge
/// (0.45 → 1 → 0.45 over 2.4 s; steady with reduced motion). It sits where the slid-away line is,
/// so it still shows when the dock has slid away. Never takes focus.
/// </summary>
internal sealed partial class DockWindow
{
    private readonly Border _glow = new() { CornerRadius = new CornerRadius(2), Opacity = 0, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    /// <summary>Whether the amber glow is on.</summary>
    public bool Glowing { get; private set; }

    private void AddGlow()
    {
        var amber = PulseTileView.Amber;
        _glow.Background = new SolidColorBrush(amber);
        _glow.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Color = amber, Opacity = 0.95 };
        _dock.Children.Add(_glow);
    }

    private void OrientGlow(string edge)
    {
        bool vertical = edge is "left" or "right";
        _glow.Width = vertical ? 4 : double.NaN;
        _glow.Height = vertical ? double.NaN : 4;
        _glow.HorizontalAlignment = edge switch { "right" => HorizontalAlignment.Left, "left" => HorizontalAlignment.Right, _ => HorizontalAlignment.Stretch };
        _glow.VerticalAlignment = edge switch { "bottom" => VerticalAlignment.Top, "top" => VerticalAlignment.Bottom, _ => VerticalAlignment.Stretch };
        _glow.Margin = edge switch
        {
            "right" => new Thickness(1, 14, 0, 14),
            "left" => new Thickness(0, 14, 1, 14),
            "bottom" => new Thickness(14, 1, 14, 0),
            _ => new Thickness(14, 0, 14, 1),
        };
    }

    /// <summary>Turns the breathing amber edge on or off.</summary>
    public void SetGlow(bool on)
    {
        if (on == Glowing) return;
        Glowing = on;
        _glow.BeginAnimation(OpacityProperty, null);
        if (!on)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300));
            fade.Completed += (_, _) => { if (!Glowing) _glow.Visibility = Visibility.Collapsed; };
            _glow.BeginAnimation(OpacityProperty, fade);
            return;
        }
        _glow.Visibility = Visibility.Visible;
        if (Motion.IsReduced)
        {
            _glow.Opacity = 0.85;
            return;
        }
        _glow.Opacity = 0.45;
        _glow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.InOut });
    }

    /// <summary>The middle of the dock's inner edge on screen (physical pixels), to open windows beside it.</summary>
    public (Native.POINT Anchor, string Edge)? InnerEdge()
    {
        try
        {
            if (!IsVisible || _dock.ActualWidth <= 0 || PresentationSource.FromVisual(_dock) is null) return null;
            double w = _dock.ActualWidth, h = _dock.ActualHeight;
            var local = _edge switch
            {
                "right" => new Point(0, h / 2),
                "left" => new Point(w, h / 2),
                "top" => new Point(w / 2, h),
                _ => new Point(w / 2, 0),
            };
            var p = _dock.PointToScreen(local);
            return (new Native.POINT { X = (int)p.X, Y = (int)p.Y }, _edge);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
