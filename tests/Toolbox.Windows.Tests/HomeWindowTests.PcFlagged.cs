using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.Core.Processes;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Tests;

/// <summary>
/// Flagged over the same made-up month as Earlier: the flagger reads the record moment by moment,
/// as the recorder would have, and its log fills the PC panel's Flagged tab. A leak yesterday is
/// added by hand. The PC tile's card shows Chrome busy now. Nothing real is read.
/// </summary>
public partial class HomeWindowTests
{
    private static readonly Lazy<string> FlaggedLog = new(WriteFlaggedLog);

    private static string WriteFlaggedLog()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pc-flagged-" + Guid.NewGuid().ToString("N"));
        var log = new PcFlagLog(folder);
        var flagger = new PcFlagger(cores: 8);
        foreach (var moment in new PcHistoryStore(EarlierRecord.Value).Read(EarlierNow.AddDays(-31), EarlierNow))
            log.Write(flagger.Add(moment), moment.At);
        // Yesterday afternoon a build tool kept growing.
        var yesterday = new DateTime(2026, 12, 14, 15, 5, 0, DateTimeKind.Local).ToUniversalTime();
        log.Write(new PcFlagChanges([], [new PcFlag
        {
            Kind = PcFlagKind.Leak, App = "Node.js", Start = yesterday, End = yesterday.AddMinutes(48),
            From = 1150L << 20, Peak = 2480L << 20, PeakAt = yesterday.AddMinutes(48),
            Apps = [new PcFlagApp("Node.js", 4, 2480L << 20, 0, 0), new PcFlagApp("Google Chrome", 6, 2140L << 20, 0, 0)],
        }]), EarlierNow);
        return folder;
    }

    private static void RenderPcFlagged(string? snapshots, string theme, string lang)
    {
        var previous = (PcPanel.LastSize, PcPanel.LastTab);
        PcPanel.LastSize = PcPanelSize.Standard;
        PcPanel.LastTab = PcTab.Flagged;
        const double Pad = 2 * Toolbox.Windows.Theme.FrostedWindow.Shadow;
        var ignored = new HashSet<string>();
        var (wasIgnored, wasSet) = (PcFlagging.IsIgnored, PcFlagging.SetIgnored);
        PcFlagging.IsIgnored = ignored.Contains;
        PcFlagging.SetIgnored = (name, on) => { if (on) ignored.Add(name); else ignored.Remove(name); };
        var panel = new PcPanel(live: false, history: new PcHistoryStore(EarlierRecord.Value), now: () => EarlierNow, flags: new PcFlagLog(FlaggedLog.Value));
        try
        {
            Assert.Equal(PcTab.Flagged, panel.Tab);
            var view = panel.Flagged;
            Assert.False(view.EmptyShown);
            var flags = view.Flags;
            // Today: Chrome's half hour, the memory and the update; the call, the short OneDrive and the
            // Teams core aren't flags. Before: the leak, Thursday's memory, Saturday's backup, 1 December.
            Assert.Equal(
                [(PcFlagKind.Cpu, "Google Chrome"), (PcFlagKind.Memory, "Microsoft Teams"), (PcFlagKind.Disk, "Windows Update"),
                 (PcFlagKind.Leak, "Node.js"), (PcFlagKind.Cpu, "Backup utility"), (PcFlagKind.Memory, "Microsoft Teams"), (PcFlagKind.Disk, "Windows Update")],
                flags.Select(f => (f.Kind, f.App)).Where(f => f != (PcFlagKind.Core, "Microsoft Teams")));
            Assert.All(flags, f => Assert.False(f.Ongoing));
            if (lang == "en")
            {
                Assert.Equal("Today", view.Headings[0]);
                Assert.Equal("Yesterday", view.Headings[1]);
                Assert.Equal("Google Chrome kept the processor busy", PcFlagWords.Title(flags[0]));
                Assert.StartsWith("14:10–14:4", PcFlagWords.When(flags[0], EarlierNow));
                Assert.Equal("From 1.1 GB to 2.4 GB in 48 minutes. Restarting it usually gives the memory back.", PcFlagWords.Detail(flags.Single(f => f.Kind == PcFlagKind.Leak)));
                Assert.StartsWith("7 in the last 7 days", view.SummaryText.Replace(flags.Count(f => EarlierNow - f.Start <= TimeSpan.FromDays(7)).ToString(), "7"));
            }
            // Every flag within the month can be seen in Earlier; app flags can be stopped.
            var chrome = flags[0];
            Assert.Equal(2, view.ButtonsOf(chrome.Id).Count);
            Assert.Single(view.ButtonsOf(flags.First(f => f.Kind == PcFlagKind.Memory).Id));

            var (sw, sh) = PcPanel.Dimensions(PcPanelSize.Standard);
            var frame = OnDesktop(panel, theme, 940, 720);
            Layout(frame, (int)(sw + Pad), (int)(sh + Pad));
            Save(snapshots, frame, (int)(sw + Pad), (int)(sh + Pad), $"pc-flagged-{theme}-{lang}");

            panel.SetSize(PcPanelSize.Compact);
            var (cw, ch) = PcPanel.Dimensions(PcPanelSize.Compact);
            Layout(frame, (int)(cw + Pad), (int)(ch + Pad));
            Save(snapshots, frame, (int)(cw + Pad), (int)(ch + Pad), $"pc-flagged-compact-{theme}-{lang}");
            panel.SetSize(PcPanelSize.Standard);

            // Don't flag this app, then flag it again.
            view.Press(chrome.Id, lang == "en" ? "Don't flag this app" : "لا ترصد هذا التطبيق");
            Assert.Contains("Google Chrome", ignored);
            view.Press(chrome.Id, lang == "en" ? "Flag it again" : "ارصده مجددًا");
            Assert.Empty(ignored);

            // See in Earlier: today's range, Chrome's half hour picked.
            view.Press(chrome.Id, lang == "en" ? "See in Earlier" : "عرض في «سابقًا»");
            Assert.Equal(PcTab.Earlier, panel.Tab);
            Assert.Equal(PcRange.Today, panel.Earlier.Range);
            Assert.Equal("Google Chrome", panel.Earlier.AppNames[0]);
            if (lang == "en") Assert.StartsWith("14:10–14:40 · Google Chrome", panel.Earlier.ContextText);

            // Saturday's backup: the week.
            panel.ShowTab(PcTab.Flagged);
            view.Press(flags.Single(f => f.App == "Backup utility").Id, lang == "en" ? "See in Earlier" : "عرض في «سابقًا»");
            Assert.Equal(PcRange.Week, panel.Earlier.Range);
            Assert.Equal("Backup utility", panel.Earlier.AppNames[0]);
        }
        finally
        {
            panel.Close();
            (PcPanel.LastSize, PcPanel.LastTab) = previous;
            (PcFlagging.IsIgnored, PcFlagging.SetIgnored) = (wasIgnored, wasSet);
        }

        // The PC tile's card: Chrome busy now (with Pause), and memory short an hour ago.
        var reading = PcReadingSample(chromeCpu: 71.2);
        var now = EarlierNow;
        var busy = new PcFlag
        {
            Kind = PcFlagKind.Cpu, App = "Google Chrome", Start = now.AddMinutes(-8), End = now, Peak = 74.5, PeakAt = now.AddMinutes(-2), Ongoing = true,
            Apps = [new PcFlagApp("Google Chrome", 74.5, 2150L << 20, 0, 0)],
        };
        var memory = new PcFlag
        {
            Kind = PcFlagKind.Memory, App = "Microsoft Teams", Start = now.AddMinutes(-72), End = now.AddMinutes(-61), Peak = 93, PeakAt = now.AddMinutes(-65),
            Apps = [new PcFlagApp("Microsoft Teams", 3, 2870L << 20, 0, 0), new PcFlagApp("Google Chrome", 5, 2460L << 20, 0, 0)],
        };
        var paused = new List<string>();
        var ops = new PcOps(() => reading, g => new PcAppState(IsWindows: g.IsWindows, IsImpLab: g.Name == "Imp Lab"), _ => true, _ => 0, _ => 0,
            g => { paused.Add(g.Name); return g.Count; }, _ => 0, (_, _) => 0, _ => Task.FromResult(false), _ => { }, () => { });
        int shown = 0;
        var chromeBlock = PulseTool.FlagBlock(busy, now, reading.Apps.First(a => a.Name == "Google Chrome"), ops, () => shown++);
        var memoryBlock = PulseTool.FlagBlock(memory, now, null, ops, () => shown++);
        var buttons = Descendants(chromeBlock).OfType<Button>().ToList();
        Assert.Equal(3, buttons.Count);                                       // Show, Pause, Don't flag
        Assert.Single(Descendants(memoryBlock).OfType<Button>());             // Show
        buttons[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(["Google Chrome"], paused);
        buttons[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(1, shown);
        paused.Clear();

        var card = PulseCards.Card([PulseCards.Head("lap-system", lang == "en" ? "PC status" : "حالة الحاسوب"),
            .. PulseTool.Busiest(reading, []),
            PulseTool.FlagBlock(busy, now, reading.Apps.First(a => a.Name == "Google Chrome"), ops, () => { }),
            PulseTool.FlagBlock(memory, now, null, ops, () => { }),
            PulseCards.Note(lang == "en" ? "Click for all apps." : "انقر لكل التطبيقات.")]);
        card.FlowDirection = Toolbox.Windows.Theme.Lang.Flow; // as the dock shows it
        var behind = Desktop(theme, 340, 520);
        PulseCards.SetGlassPicture(card, behind);
        var cardStage = new Border { Child = card, Padding = new Thickness(16), Background = new ImageBrush(behind) };
        Layout(cardStage, 340, 520);
        Save(snapshots, cardStage, 340, 520, $"pc-card-flagged-{theme}-{lang}");

        // Nothing flagged, and flagging off.
        var empty = new PcFlaggedView(new PcFlagLog(Path.Combine(Path.GetTempPath(), "pc-flagged-empty-" + Guid.NewGuid().ToString("N"))), () => EarlierNow);
        empty.Load();
        Assert.True(empty.EmptyShown);
        if (lang == "en") Assert.StartsWith("Nothing flagged", empty.EmptyText);
        var off = new PcFlaggedView(null, () => EarlierNow, flagging: () => false);
        off.Load();
        if (lang == "en") Assert.StartsWith("Flagging is off", off.EmptyText);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    [Fact]
    public void Graphics_engine_names_give_the_process_and_engine()
    {
        Assert.Equal((1234, "0x00000000_0x0000D1B2_phys_0_eng_3"), Toolbox.Windows.Interop.GpuMeter.Parse("pid_1234_luid_0x00000000_0x0000D1B2_phys_0_eng_3_engtype_3D"));
        Assert.Equal((8, "0x0_0x1_phys_0_eng_0"), Toolbox.Windows.Interop.GpuMeter.Parse("pid_8_luid_0x0_0x1_phys_0_eng_0_engtype_VideoDecode"));
        Assert.Null(Toolbox.Windows.Interop.GpuMeter.Parse("_Total"));
        Assert.Null(Toolbox.Windows.Interop.GpuMeter.Parse("pid_x_luid_0"));
    }
}
