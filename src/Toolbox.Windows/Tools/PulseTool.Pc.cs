using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.Core.Pulse;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Tools;

/// <summary>
/// The PC tile's card: "Busiest now", the three apps using the most processor, sampled every two
/// seconds while the card shows (and from the panel's own readings while it is open).
/// </summary>
internal sealed partial class PulseTool
{
    private bool _pcSampling;

    /// <summary>Records for the Earlier tab while the switch in Pulse › PC is on.</summary>
    private void UpdateRecorder()
    {
        if (S.RecordPc) PcRecorder.Shared.Start();
        else PcRecorder.Shared.Stop();
    }

    private async Task RefreshPcCard()
    {
        if (_pcSampling) return;
        _pcSampling = true;
        try
        {
            // The open panel samples every second already; the card reads what it found.
            if (PcPanels.Open is null) await Task.Run(PcMonitor.Shared.Sample);
        }
        finally
        {
            _pcSampling = false;
        }
        if (_dock?.CardTile == PulseTiles.System) _dock.RefreshCard();
    }

    private IEnumerable<UIElement> PcCardParts()
    {
        var reading = PcMonitor.Shared.Current;
        // Opened after a while: take a first sample now, so the next one (in two seconds) has numbers.
        if (PcMonitor.Shared.Age > TimeSpan.FromSeconds(4) && PcPanels.Open is null) _ = RefreshPcCard();
        return Busiest(reading, ProcessControl.Paused.All.Select(p => p.Name).Distinct().ToList(), PcRecorder.Shared.Recent);
    }

    /// <summary>"Busiest now" with up to three apps and a small bar each, and any app Imp Lab has paused.</summary>
    internal static IEnumerable<UIElement> Busiest(PcReading reading, IReadOnlyList<string> paused, Toolbox.Core.Processes.PcStretch? recent = null, DateTime? nowUtc = null)
    {
        var title = new TextBlock { Text = Lang.T("Busiest now", "الأكثر انشغالًا الآن"), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 2) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        yield return title;
        var top = Toolbox.Core.Processes.AppGrouper.Sort(reading.UserApps, Toolbox.Core.Processes.AppSort.Cpu).Take(3).ToList();
        if (!reading.Ready || top.Count == 0)
        {
            yield return PulseCards.Note(Lang.T("Measuring…", "جارٍ القياس…"), top: 4);
        }
        else
        {
            double most = Math.Max(1, top[0].Cpu);
            foreach (var app in top)
            {
                var row = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                var name = new TextBlock { Text = app.Count > 1 ? $"{app.Name} · {app.Count}" : app.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
                row.Children.Add(name);
                var track = new Grid { Height = 5, Margin = new Thickness(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
                track.Children.Add(new Border { CornerRadius = new CornerRadius(2.5) }.With(b => b.SetResourceReference(Border.BackgroundProperty, "Brush.LapTrack")));
                var share = app.Cpu / most;
                var fill = new Border { CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Usage.LevelOf(app.Cpu) switch { UsageLevel.Hot => PulseTileView.Red, UsageLevel.Warn => PulseTileView.Amber, _ => PulseTileView.Green }) };
                track.Children.Add(fill);
                track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * share;
                Grid.SetColumn(track, 1);
                row.Children.Add(track);
                var value = new TextBlock { Text = PcPanel.Percent(app.Cpu), FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
                value.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                Grid.SetColumn(value, 2);
                row.Children.Add(value);
                yield return row;
            }
        }
        if (paused.Count > 0)
            yield return PulseCards.Status(PulseTileView.Amber, Lang.T($"Paused: {string.Join(", ", paused)}", $"متوقف مؤقتًا: {string.Join("، ", paused)}"));
        if (recent is not null) yield return Recent(recent, nowUtc ?? DateTime.UtcNow);
    }

    /// <summary>"Earlier today, 14:10–14:40: Google Chrome kept the processor over 80%…", from the recorder.</summary>
    private static UIElement Recent(Toolbox.Core.Processes.PcStretch stretch, DateTime nowUtc)
    {
        var box = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 8), Margin = new Thickness(0, 12, 0, 0) };
        box.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(PcEarlierView.KindColour(stretch.Kind)), Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top });
        var text = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 17 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        var when = stretch.End > nowUtc.AddMinutes(-1) ? Lang.T("Busy now", "مشغول الآن") : Lang.T("Earlier today", "في وقت سابق اليوم");
        text.Inlines.Add(new System.Windows.Documents.Run(when + Lang.T(", ", "، ") + PcEarlierView.Span(stretch, PcRange.Today, nowUtc) + Lang.T(": ", ": ")) { FontWeight = FontWeights.SemiBold }.With(r => r.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Brush.Text")));
        text.Inlines.Add(new System.Windows.Documents.Run(PcEarlierView.What(stretch)));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        box.Child = grid;
        return box;
    }
}
