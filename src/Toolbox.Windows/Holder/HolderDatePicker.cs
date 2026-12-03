using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Holder;

/// <summary>
/// A small month calendar in the app's own look (the built-in WPF one ignores the dark theme): arrows
/// for the month, a grid of days, today outlined, the picked day filled.
/// </summary>
internal sealed class HolderDatePicker : StackPanel
{
    private readonly TextBlock _month = new() { FontWeight = FontWeights.SemiBold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly UniformGrid _days = new() { Columns = 7 };
    private readonly CultureInfo _culture = CultureInfo.GetCultureInfo(Lang.IsArabic ? "ar" : "en-GB");
    private DateOnly _shown;
    private DateOnly? _value;

    public HolderDatePicker(DateOnly? value, Func<DateOnly>? today = null)
    {
        Today = today ?? (() => DateOnly.FromDateTime(DateTime.Today));
        _value = value;
        _shown = FirstOfMonth(value ?? Today());
        FlowDirection = FlowDirection.LeftToRight;
        Width = 266;

        var prev = Arrow("‹", -1);
        var next = Arrow("›", 1);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(prev, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        head.Children.Add(prev);
        head.Children.Add(next);
        _month.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        head.Children.Add(_month);
        Children.Add(head);

        var names = new UniformGrid { Columns = 7 };
        for (int i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)_culture.DateTimeFormat.FirstDayOfWeek + i) % 7);
            var label = new TextBlock { Text = _culture.DateTimeFormat.GetShortestDayName(day), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            names.Children.Add(label);
        }
        Children.Add(names);
        Children.Add(_days);
        Render();
    }

    public Func<DateOnly> Today { get; }

    public DateOnly? Value
    {
        get => _value;
        set
        {
            _value = value;
            if (value is { } date) _shown = FirstOfMonth(date);
            Render();
        }
    }

    /// <summary>The month on show (first day of it).</summary>
    public DateOnly Shown => _shown;

    /// <summary>Raised when a day is clicked.</summary>
    public event Action<DateOnly>? Picked;

    public void ShowMonth(int months)
    {
        _shown = FirstOfMonth(_shown.AddMonths(months));
        Render();
    }

    /// <summary>Picks a day as a click on it would (for tests and the keyboard).</summary>
    public void Pick(DateOnly day)
    {
        _value = day;
        _shown = FirstOfMonth(day);
        Render();
        Picked?.Invoke(day);
    }

    private static DateOnly FirstOfMonth(DateOnly d) => new(d.Year, d.Month, 1);

    private Button Arrow(string glyph, int months)
    {
        var b = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Width = 30, Height = 26, MinWidth = 30, Padding = new Thickness(0), Content = glyph, FontSize = 15, ToolTip = months < 0 ? Lang.T("Earlier month", "الشهر السابق") : Lang.T("Later month", "الشهر التالي") };
        b.Click += (_, _) => ShowMonth(months);
        return b;
    }

    private void Render()
    {
        _month.Text = _shown.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", _culture);
        _days.Children.Clear();
        int offset = ((int)_shown.DayOfWeek - (int)_culture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        var start = _shown.AddDays(-offset);
        var today = Today();
        for (int i = 0; i < 42; i++)
        {
            var day = start.AddDays(i);
            bool inMonth = day.Month == _shown.Month;
            var b = new Button { Style = SettingsPage.Res("Lap.Button.Ghost"), Height = 28, MinWidth = 0, Padding = new Thickness(0), Margin = new Thickness(1), FontSize = 12, Content = day.Day.ToString(CultureInfo.InvariantCulture), Tag = day };
            if (!inMonth) b.Opacity = 0.45;
            if (_value == day)
            {
                b.SetResourceReference(Control.BackgroundProperty, "Brush.AccentSoft");
                b.SetResourceReference(Control.BorderBrushProperty, "Brush.Accent");
                b.FontWeight = FontWeights.Bold;
            }
            else if (day == today) b.SetResourceReference(Control.BorderBrushProperty, "Brush.Accent");
            b.Click += (_, _) => Pick(day);
            _days.Children.Add(b);
        }
    }
}
