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
    private bool _flagsHooked;
    private bool _cardHasFlags;
    private readonly HashSet<string> _flagsSeen = [];

    /// <summary>How long a flag stays on the PC tile's card after it ends.</summary>
    internal static readonly TimeSpan FlagShownFor = TimeSpan.FromHours(3);

    /// <summary>Records for the Earlier tab while the switch in Pulse › PC is on.</summary>
    private void UpdateRecorder()
    {
        var recorder = PcRecorder.Shared;
        recorder.Flagging = S.FlagPc;
        recorder.Ignored = name => S.FlagIgnore.Contains(name);
        PcFlagging.IsIgnored = name => S.FlagIgnore.Contains(name);
        PcFlagging.SetIgnored = (name, ignored) => Save(p =>
        {
            p.FlagIgnore = [.. p.FlagIgnore.Where(n => n != name)];
            if (ignored) p.FlagIgnore.Add(name);
        });
        if (!_flagsHooked)
        {
            _flagsHooked = true;
            recorder.FlagsChanged += changes => Application.Current?.Dispatcher.BeginInvoke(() => OnFlags(changes));
        }
        if (S.RecordPc) recorder.Start();
        else recorder.Stop();
    }

    /// <summary>A flag began: a note for memory running short or a leak (the switch, and not over a full-screen app).</summary>
    private void OnFlags(Toolbox.Core.Processes.PcFlagChanges changes)
    {
        if (!IsRunning || !S.FlagPc) return;
        foreach (var flag in changes.Started)
        {
            if (!flag.Serious || !S.FlagNotes || _dock?.FullScreenInFront == true) continue;
            PulseToast.Show(PcFlagWords.Colour(flag), "lap-system", PcFlagWords.Title(flag), PcFlagWords.Detail(flag),
                Lang.T("Show", "عرض"), ShowFlagged, TopGap());
        }
        if (_dock?.CardTile == PulseTiles.System) _dock.RefreshCard();
    }

    /// <summary>Opens the PC panel on its Flagged tab, beside the PC tile.</summary>
    private void ShowFlagged()
    {
        var placed = TilePlacement(PulseTiles.System);
        PcPanels.ShowFlagged(placed?.Tile, placed?.Edge ?? "right");
    }

    /// <summary>The PC tile's dot: while something is flagged, or flagged lately and not yet seen.</summary>
    private Color? FlagDot()
    {
        if (!S.FlagPc || !PcRecorder.Shared.Running) return null;
        var lately = PcRecorder.Shared.Lately(TimeSpan.FromMinutes(30)).Where(f => f.Ongoing || !_flagsSeen.Contains(f.Id)).ToList();
        if (lately.Count == 0) return null;
        return lately.Any(f => f.Serious) ? PulseTileView.Red : PulseTileView.Amber;
    }

    /// <summary>The flags of the last three hours on the PC tile's card, with what can be done about each.</summary>
    private List<UIElement> FlagParts()
    {
        var parts = new List<UIElement>();
        if (!S.FlagPc || !PcRecorder.Shared.Running) return parts;
        var flags = PcRecorder.Shared.Lately(FlagShownFor).Take(2).ToList();
        foreach (var f in flags) _flagsSeen.Add(f.Id);
        var now = DateTime.UtcNow;
        var reading = PcMonitor.Shared.Current;
        foreach (var flag in flags)
        {
            var group = flag.App is { } name ? reading.Apps.FirstOrDefault(a => a.Name == name) : null;
            parts.Add(FlagBlock(flag, now, group, PcOps.Real, ShowFlagged));
        }
        return parts;
    }

    /// <summary>A flag on the card: what happened, and Show, Pause (while an app is still at it) and Don't flag.</summary>
    internal static FrameworkElement FlagBlock(Toolbox.Core.Processes.PcFlag flag, DateTime nowUtc, Toolbox.Core.Processes.AppGroup? group, PcOps ops, Action show)
    {
        var buttons = new List<Button> { PcFlagWords.Action("lap-system", Lang.T("Show", "عرض"), show) };
        if (flag.Ongoing && group is not null && flag.Kind is not (Toolbox.Core.Processes.PcFlagKind.Memory or Toolbox.Core.Processes.PcFlagKind.Disk))
        {
            var state = ops.State(group);
            if (state is { IsWindows: false, IsCritical: false, IsImpLab: false, IsExplorer: false, IsPaused: false })
            {
                Button? pause = null;
                pause = PcFlagWords.Action("pause", Lang.T("Pause", "إيقاف مؤقت"), () =>
                {
                    int done = ops.Pause(group);
                    pause!.Content = new TextBlock { Text = done > 0 ? Lang.T("Paused", "أُوقف مؤقتًا") : Lang.T("Couldn't pause", "تعذّر الإيقاف") };
                    pause.IsEnabled = false;
                });
                buttons.Add(pause);
            }
        }
        if (flag.App is { } app && flag.Kind is not (Toolbox.Core.Processes.PcFlagKind.Memory or Toolbox.Core.Processes.PcFlagKind.Disk))
        {
            Button? ignore = null;
            ignore = PcFlagWords.Action("lap-x", Lang.T("Don't flag", "لا ترصده"), () =>
            {
                PcFlagging.SetIgnored?.Invoke(app, true);
                ignore!.Content = new TextBlock { Text = Lang.T("Won't flag it", "لن يُرصد") };
                ignore.IsEnabled = false;
            });
            buttons.Add(ignore);
        }
        var block = PcFlagWords.Block(flag, nowUtc, buttons, showApps: false);
        block.Margin = new Thickness(0, 12, 0, 0);
        return block;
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
        var flags = FlagParts();
        _cardHasFlags = flags.Count > 0;
        // A flag says more than the busy stretch: show the stretch only when nothing is flagged.
        return Busiest(reading, ProcessControl.Paused.All.Select(p => p.Name).Distinct().ToList(), flags.Count > 0 ? null : PcRecorder.Shared.Recent).Concat(flags);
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
