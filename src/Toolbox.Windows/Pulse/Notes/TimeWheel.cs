using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Toolbox.Core.Pulse.Notes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// The time wheel (§6.1): hour, minutes in steps of 5, and AM/PM, each turned by the mouse wheel,
/// the arrows above and below, or Up and Down (Left and Right move between columns). Chips for Now,
/// −15 min and "Like last night"; a typed box takes any minute ("1140p"). Enter is Done, Esc cancels.
/// </summary>
internal sealed class TimeWheel : Border
{
    private readonly TextBlock[] _values = new TextBlock[3];
    private readonly TextBlock[] _above = new TextBlock[3];
    private readonly TextBlock[] _below = new TextBlock[3];
    private readonly TranslateTransform[] _slide = [new(), new(), new()];
    private readonly Border[] _columns = new Border[3];
    private readonly TextBox _typed;
    private int _focus;

    public TimeWheel(int minutes, int? like, string likeLabel)
    {
        Value = ((minutes % 1440) + 1440) % 1440;
        Focusable = true;
        FocusVisualStyle = null;
        Width = 260;
        Padding = new Thickness(14, 12, 14, 12);
        CornerRadius = new CornerRadius(16);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Brush.LapCard");
        SetResourceReference(BorderBrushProperty, "Brush.Line2");
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = ThemeResources.Lap.IsDark ? 0.5 : 0.18, Color = Colors.Black };
        FlowDirection = FlowDirection.LeftToRight; // the wheel reads hour, minutes, AM/PM in every language

        var stack = new StackPanel();
        var wheel = new Grid { Height = 132 };
        var band = new Border { Height = 38, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        band.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        wheel.Children.Add(band);
        var cols = new Grid();
        for (int c = 0; c < 3; c++) cols.ColumnDefinitions.Add(new ColumnDefinition { Width = c == 2 ? new GridLength(0.8, GridUnitType.Star) : new GridLength(1, GridUnitType.Star) });
        for (int c = 0; c < 3; c++)
        {
            int col = c;
            var column = new Grid { Background = Brushes.Transparent, ClipToBounds = true };
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            column.RowDefinitions.Add(new RowDefinition());
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            var up = Arrow("lap-chev-up", () => { _focus = col; Step(col, -1); });
            var down = Arrow("lap-chev-down", () => { _focus = col; Step(col, +1); });
            Grid.SetRow(down, 2);
            column.Children.Add(up);
            column.Children.Add(down);
            var values = new StackPanel { VerticalAlignment = VerticalAlignment.Center, RenderTransform = _slide[c] };
            _above[c] = Faint();
            _values[c] = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            _values[c].SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            _below[c] = Faint();
            values.Children.Add(_above[c]);
            values.Children.Add(_values[c]);
            values.Children.Add(_below[c]);
            Grid.SetRow(values, 1);
            column.Children.Add(values);
            column.MouseWheel += (_, e) => { _focus = col; Step(col, e.Delta > 0 ? -1 : +1); e.Handled = true; };
            column.MouseLeftButtonDown += (_, _) => { _focus = col; Paint(); Focus(); };
            var holder = new Border { Child = column, CornerRadius = new CornerRadius(10), Margin = new Thickness(2, 0, 2, 0), BorderThickness = new Thickness(1.5) };
            _columns[c] = holder;
            Grid.SetColumn(holder, c);
            cols.Children.Add(holder);
        }
        wheel.Children.Add(cols);
        stack.Children.Add(wheel);

        var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), FlowDirection = Lang.Flow };
        chips.Children.Add(NotesPanel.Chip(Lang.T("Now", "الآن"), () => { var n = DateTime.Now; Set((n.Hour * 60 + n.Minute + 2) / 5 * 5); }));
        chips.Children.Add(NotesPanel.Chip(Lang.T("−15 min", "−15 د"), () => Set(Value - 15)));
        if (like is { } l) chips.Children.Add(NotesPanel.Chip(likeLabel, () => Set(l)));
        stack.Children.Add(chips);

        var bottom = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var done = SettingsPage.Button(Lang.T("Done", "تم"), () => Done?.Invoke(Value), accent: true);
        DockPanel.SetDock(done, Dock.Right);
        bottom.Children.Add(done);
        _typed = SettingsPage.TextBox("", double.NaN);
        _typed.Height = 32;
        _typed.Margin = new Thickness(0, 0, 8, 0);
        _typed.ToolTip = Lang.T("Or type a time: 1140p, 7:05", "أو اكتب وقتًا: 1140p، 7:05");
        System.Windows.Automation.AutomationProperties.SetName(_typed, Lang.T("Type a time", "اكتب وقتًا"));
        _typed.TextChanged += (_, _) => { if (TimeText.Parse(_typed.Text, Value) is { } m) { Value = m; Paint(); } };
        _typed.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Done?.Invoke(Value); }
            else if (e.Key == Key.Escape) { e.Handled = true; Cancelled?.Invoke(); }
        };
        bottom.Children.Add(_typed);
        stack.Children.Add(bottom);
        Child = stack;
        Paint();
        Loaded += (_, _) => Focus();
    }

    /// <summary>Minutes since midnight.</summary>
    public int Value { get; private set; }

    public event Action<int>? Done;

    public event Action? Cancelled;

    private static TextBlock Faint()
    {
        var t = new TextBlock { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.5 };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
        return t;
    }

    private static Button Arrow(string icon, Action click)
    {
        var b = new Button { Style = SettingsPage.Res("Lap.Caption"), Height = 22, Padding = new Thickness(0), Content = SettingsPage.Glyph(icon, 12, stroke: 2), Focusable = false };
        b.Click += (_, _) => click();
        return b;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up: Step(_focus, -1); break;
            case Key.Down: Step(_focus, +1); break;
            case Key.Left: _focus = Math.Max(0, _focus - 1); Paint(); break;
            case Key.Right: _focus = Math.Min(2, _focus + 1); Paint(); break;
            case Key.Enter: Done?.Invoke(Value); break;
            case Key.Escape: Cancelled?.Invoke(); break;
            default:
                if (e.Key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9 or Key.A or Key.P)
                {
                    _typed.Focus(); // typing goes to the typed box
                    return;
                }
                return;
        }
        e.Handled = true;
    }

    private void Set(int minutes)
    {
        int before = Value;
        Value = ((minutes % 1440) + 1440) % 1440;
        Paint();
        if (Value != before) for (int c = 0; c < 3; c++) Motion.FromTo(_slide[c], TranslateTransform.YProperty, Value > before ? 6 : -6, 0, 140);
    }

    /// <summary>One notch: <paramref name="dir"/> -1 shows the earlier value (up), +1 the later one.</summary>
    private void Step(int col, int dir)
    {
        int h = Value / 60, m = Value % 60;
        switch (col)
        {
            case 0: h = ((h + dir) % 24 + 24) % 24; if (h / 12 != Value / 60 / 12) h = (h + 12) % 24; break; // the hour turns within AM or PM
            case 1: m = (m / 5 * 5 + dir * 5 + (m % 5 != 0 && dir < 0 ? 5 : 0) + 60) % 60; break;
            default: h = (h + 12) % 24; break;
        }
        Value = h * 60 + m;
        Paint();
        Motion.FromTo(_slide[col], TranslateTransform.YProperty, dir * 8, 0, 140);
    }

    private void Paint()
    {
        var t = TimeText.FromMinutes(Value);
        int hour12 = t.Hour % 12 == 0 ? 12 : t.Hour % 12;
        int m = Value % 60;
        static string H(int h) => (((h - 1) % 12 + 12) % 12 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        static string M(int v) => (((v % 60) + 60) % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        _values[0].Text = hour12.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _above[0].Text = H(hour12 - 1);
        _below[0].Text = H(hour12 + 1);
        _values[1].Text = M(m);
        _above[1].Text = M(m / 5 * 5 - 5 + (m % 5 != 0 ? 5 : 0));
        _below[1].Text = M(m / 5 * 5 + 5);
        bool pm = t.Hour >= 12;
        _values[2].Text = pm ? "PM" : "AM";
        _above[2].Text = pm ? "AM" : "";
        _below[2].Text = pm ? "" : "PM";
        for (int c = 0; c < 3; c++)
        {
            if (c == _focus && IsKeyboardFocused) _columns[c].SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
            else _columns[c].BorderBrush = Brushes.Transparent;
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Paint();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Paint();
    }

    /// <summary>
    /// Opens the wheel as a small popover beside <paramref name="target"/>. It stays on screen (it
    /// flips when there is no room) and follows the language's direction.
    /// </summary>
    public static Popup Open(FrameworkElement target, int minutes, int? like, string likeLabel, Action<int> done)
    {
        var wheel = new TimeWheel(minutes, like, likeLabel);
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = Motion.IsReduced ? PopupAnimation.None : PopupAnimation.Fade,
            Child = new Border { Padding = new Thickness(10, 4, 10, 16), Child = wheel },
            FlowDirection = Lang.Flow,
        };
        var scale = new ScaleTransform(0.96, 0.96);
        wheel.RenderTransformOrigin = new Point(0.5, 0);
        wheel.RenderTransform = scale;
        wheel.Done += m => { popup.IsOpen = false; done(m); };
        wheel.Cancelled += () => popup.IsOpen = false;
        popup.Opened += (_, _) =>
        {
            Motion.To(scale, ScaleTransform.ScaleXProperty, 1, 160);
            Motion.To(scale, ScaleTransform.ScaleYProperty, 1, 160);
            wheel.Focus();
        };
        popup.IsOpen = true;
        return popup;
    }
}
