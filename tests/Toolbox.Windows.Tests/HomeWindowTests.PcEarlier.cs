using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.Core.Processes;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Tests;

/// <summary>
/// The PC panel's Earlier tab over a made-up week: a calm Tuesday with a Teams call, memory running
/// short, Chrome busy for half an hour and two busy disks; a short night backup on Saturday and
/// memory short on Thursday. Nothing real is read.
/// </summary>
public partial class HomeWindowTests
{
    /// <summary>Tuesday 15 December 2026, 16:30 here.</summary>
    private static readonly DateTime EarlierNow = new DateTime(2026, 12, 15, 16, 30, 0, DateTimeKind.Local).ToUniversalTime();

    private static readonly Lazy<string> EarlierRecord = new(WriteEarlierRecord);

    private static string WriteEarlierRecord()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pc-earlier-" + Guid.NewGuid().ToString("N"));
        var store = new PcHistoryStore(folder);
        var today = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Local);

        static double Noise(int i, int k) { var x = Math.Sin(i * 12.9898 + k * 78.233) * 43758.5453; return x - Math.Floor(x); }

        void Moment(DateTime local, int i, string? busy)
        {
            double cpu = 9 + Noise(i, 1) * 11, memory = 58 + Noise(i / 30, 2) * 6, disk = 3 + Noise(i, 3) * 6;
            var weight = new Dictionary<string, double>
            {
                ["Google Chrome"] = 5, ["Microsoft Teams"] = 2.5, ["Visual Studio Code"] = 2.5, ["Spotify"] = 0.8,
                ["OneDrive"] = 0.4, ["Imp Lab"] = 0.3,
            };
            long chromeMb = 2140, teamsMb = 1210;
            switch (busy)
            {
                case "chrome": cpu = 84 + Noise(i, 5) * 10; weight["Google Chrome"] += 60; break;
                case "call": cpu = 44 + Noise(i, 6) * 12; weight["Microsoft Teams"] += 25; break;
                case "memory": cpu += 10; memory = 91 + Noise(i, 7) * 3; teamsMb = 2870; chromeMb = 2460; break;
                case "update": disk = 93 + Noise(i, 8) * 6; weight["Windows Update"] = 6; break;
                case "onedrive": disk = 92 + Noise(i, 9) * 7; cpu += 8; weight["OneDrive"] += 14; break;
                case "backup": cpu = 82 + Noise(i, 4) * 9; disk = 60; weight["Backup utility"] = 70; break;
            }
            double sum = weight.Values.Sum();
            var apps = weight.Select(w => new PcAppSample(w.Key, w.Value / sum * (cpu - 3),
                (w.Key switch { "Google Chrome" => chromeMb, "Microsoft Teams" => teamsMb, "Visual Studio Code" => 980, "Spotify" => 410, "Backup utility" => 260, _ => 150L }) << 20,
                w.Key == "OneDrive" && busy == "onedrive" ? 40 << 20 : w.Key == "Windows Update" ? 30 << 20 : 0)).ToArray();
            store.Append(new PcSample(local.ToUniversalTime(), cpu, memory, disk, apps));
        }

        // Two weeks ago, Tuesday 1 December: Windows Update kept the disk busy at ten.
        var december1 = today.AddDays(-14);
        for (var t = december1.AddHours(9); t < december1.AddHours(12); t = t.AddSeconds(30))
            Moment(t, (int)(t - december1).TotalSeconds, t >= december1.AddHours(10) && t < december1.AddHours(10.25) ? "update" : null);

        // The six days before: office hours every 30 seconds, and Saturday's backup at night.
        for (int day = -6; day <= -1; day++)
        {
            var date = today.AddDays(day);
            if (date.DayOfWeek == DayOfWeek.Saturday)
                for (var t = date.AddHours(0.75); t < date.AddHours(2.5); t = t.AddSeconds(30))
                    Moment(t, (int)(t - date).TotalSeconds, t >= date.AddHours(1) && t < date.AddHours(2).AddMinutes(10) ? "backup" : null);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            for (var t = date.AddHours(9); t < date.AddHours(18); t = t.AddSeconds(30))
                Moment(t, (int)(t - date).TotalSeconds + day * 1000,
                    date.DayOfWeek == DayOfWeek.Thursday && t >= date.AddHours(13.5) && t < date.AddHours(13.6) ? "memory" : null);
        }

        // Today, every ten seconds from 08:00 to 16:30.
        for (var t = today.AddHours(8); t <= today.AddHours(16.5); t = t.AddSeconds(10))
        {
            var m = (t - today).TotalMinutes;
            string? busy = m switch
            {
                >= 540 and < 550 => "update",     // 09:00–09:10
                >= 600 and < 650 => "call",       // 10:00–10:50 (not marked: a call is normal)
                >= 680 and < 690 => "memory",     // 11:20–11:30
                >= 850 and < 880 => "chrome",     // 14:10–14:40
                >= 962 and < 966 => "onedrive",   // 16:02–16:06
                _ => null,
            };
            Moment(t, (int)(t - today).TotalSeconds, busy);
        }
        return folder;
    }

    private static void RenderPcEarlier(string? snapshots, string theme, string lang)
    {
        var previous = (PcPanel.LastSize, PcPanel.LastTab, PcEarlierView.LastRange);
        PcPanel.LastSize = PcPanelSize.Standard;
        PcPanel.LastTab = PcTab.Earlier;
        PcEarlierView.LastRange = PcRange.Today;
        const double Pad = 2 * Toolbox.Windows.Theme.FrostedWindow.Shadow;
        var panel = new PcPanel(live: false, history: new PcHistoryStore(EarlierRecord.Value), now: () => EarlierNow);
        try
        {
            // Today: four stretches worth knowing (the Teams call isn't one), the newest picked.
            Assert.Equal(PcTab.Earlier, panel.Tab);
            var view = panel.Earlier;
            Assert.False(view.EmptyShown);
            Assert.Equal(PcRange.Today, view.Range);
            Assert.Equal([PcStretchKind.Disk, PcStretchKind.Cpu, PcStretchKind.Memory, PcStretchKind.Disk], view.Stretches.Select(s => s.Kind));
            Assert.Equal(["OneDrive", "Google Chrome", "Microsoft Teams", "Windows Update"], view.Stretches.Select(s => s.App));
            Assert.True(view.Points > 100);
            Assert.Equal("OneDrive", view.AppNames[0]);
            if (lang == "en")
            {
                Assert.StartsWith("At 16:0", view.AtTitle);
                Assert.Equal("16:02–16:06 The disk was busy for 4 minutes, mostly OneDrive.", view.EventTexts[0]);
                Assert.Equal("14:10–14:40 Google Chrome kept the processor over 80% for 30 minutes.", view.EventTexts[1]);
                Assert.Equal("11:20–11:30 Memory stayed over 90% for 10 minutes; Microsoft Teams used the most.", view.EventTexts[2]);
            }

            // Picking Chrome's half hour shows Chrome on top, and the stretch in words.
            view.ClickStretch(1);
            Assert.Equal("Google Chrome", view.AppNames[0]);
            Assert.Equal(5, view.AppNames.Count);
            if (lang == "en")
            {
                Assert.StartsWith("At 14:", view.AtTitle);
                Assert.Equal("14:10–14:40 · Google Chrome kept the processor over 80% for 30 minutes.", view.ContextText);
            }
            var (sw, sh) = PcPanel.Dimensions(PcPanelSize.Standard);
            var frame = OnDesktop(panel, theme, 940, 720);
            Layout(frame, (int)(sw + Pad), (int)(sh + Pad));
            Save(snapshots, frame, (int)(sw + Pad), (int)(sh + Pad), $"pc-earlier-{theme}-{lang}");

            // A click on a calm moment (08:25) says so.
            view.ClickAt(0.05);
            if (lang == "en")
            {
                Assert.StartsWith("At 08:", view.AtTitle);
                Assert.Equal("A calm moment: nothing stood out.", view.ContextText);
            }

            // The last hour: only OneDrive's disk.
            view.ShowRange(PcRange.Hour, sync: true);
            Assert.Equal(["OneDrive"], view.Stretches.Select(s => s.App));
            panel.SetSize(PcPanelSize.Compact);
            var (cw, ch) = PcPanel.Dimensions(PcPanelSize.Compact);
            Layout(frame, (int)(cw + Pad), (int)(ch + Pad));
            Save(snapshots, frame, (int)(cw + Pad), (int)(ch + Pad), $"pc-earlier-compact-{theme}-{lang}");

            // Seven days: Saturday's backup at night and Thursday's memory join today's.
            view.ShowRange(PcRange.Week, sync: true);
            Assert.Equal(6, view.Stretches.Count);
            Assert.Contains("Backup utility", view.Stretches.Select(s => s.App));
            if (lang == "en")
            {
                Assert.Contains(view.EventTexts, t => t.StartsWith("Saturday, 01:00 Backup utility kept the processor over 80% for 1 h 10 min.", StringComparison.Ordinal));
                Assert.Contains(view.EventTexts, t => t.StartsWith("Thursday, 13:30 Memory stayed over 90% for 6 minutes", StringComparison.Ordinal));
                Assert.StartsWith("Today, 16:02", view.EventTexts[0]);
            }
            panel.SetSize(PcPanelSize.Large);
            var (lw, lh) = PcPanel.Dimensions(PcPanelSize.Large);
            Layout(frame, (int)(lw + Pad), (int)(lh + Pad));
            Save(snapshots, frame, (int)(lw + Pad), (int)(lh + Pad), $"pc-earlier-week-{theme}-{lang}");

            // Thirty days: 1 December's update joins them, by its date.
            view.ShowRange(PcRange.Month, sync: true);
            Assert.Equal(7, view.Stretches.Count);
            if (lang == "en") Assert.Equal("1/12, 10:00 The disk was busy for 15 minutes, mostly Windows Update.", view.EventTexts[^1]);
            Layout(frame, (int)(lw + Pad), (int)(lh + Pad));
            Save(snapshots, frame, (int)(lw + Pad), (int)(lh + Pad), $"pc-earlier-month-{theme}-{lang}");

            // Back to Now: the list again.
            panel.ShowTab(PcTab.Now);
            Assert.Equal(PcTab.Now, PcPanel.LastTab);

            // The PC tile's card mentions this afternoon's busy disk.
            var recent = view.Stretches[0];
            var card = PulseCards.Card([PulseCards.Head("lap-system", lang == "en" ? "PC status" : "حالة الحاسوب"),
                .. PulseTool.Busiest(PcReadingSample(), [], recent, EarlierNow.AddMinutes(-20)),
                PulseCards.Note(lang == "en" ? "Click for all apps." : "انقر لكل التطبيقات.")]);
            var behind = Desktop(theme, 320, 340);
            PulseCards.SetGlassPicture(card, behind);
            var cardStage = new Border { Child = card, Padding = new Thickness(16), Background = new ImageBrush(behind) };
            Layout(cardStage, 320, 340);
            Save(snapshots, cardStage, 320, 340, $"pc-card-earlier-{theme}-{lang}");
        }
        finally
        {
            panel.Close();
            (PcPanel.LastSize, PcPanel.LastTab, PcEarlierView.LastRange) = previous;
        }

        // Nothing recorded, and recording off.
        var empty = Path.Combine(Path.GetTempPath(), "pc-earlier-empty-" + Guid.NewGuid().ToString("N"));
        var view2 = new PcEarlierView(new PcHistoryStore(empty), () => EarlierNow) { Live = false };
        view2.ShowRange(PcRange.Today, sync: true);
        Assert.True(view2.EmptyShown);
        if (lang == "en") Assert.StartsWith("Nothing recorded yet", view2.EmptyText);
        var off = new PcEarlierView(new PcHistoryStore(empty), () => EarlierNow, recording: () => false) { Live = false };
        off.ShowRange(PcRange.Today, sync: true);
        if (lang == "en") Assert.StartsWith("Recording is off", off.EmptyText);
    }

    [Fact]
    public void A_recorder_tick_writes_a_moment_and_stays_cheap()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pc-recorder-" + Guid.NewGuid().ToString("N"));
        using var recorder = new PcRecorder(new PcHistoryStore(folder));
        var took = new List<double>();
        recorder.Tick(); // primes the numbers
        for (int i = 0; i < 5; i++)
        {
            Thread.Sleep(300);
            recorder.Tick();
            took.Add(recorder.LastTook.TotalMilliseconds);
        }
        var moments = recorder.Store.Read(DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(5, moments.Count);
        Assert.NotEmpty(moments[^1].Apps);
        Assert.All(moments, m => Assert.InRange(m.Cpu, 0, 100));
        took.Sort();
        var median = took[took.Count / 2];
        // Every ten seconds: 20 ms is 0.2% of one core, the recorder's budget.
        Assert.True(median < 20, $"a tick takes {median:0.0} ms (median of {string.Join(", ", took.Select(t => t.ToString("0.0")))})");
        Console.WriteLine($"PcRecorder tick median {median:0.0} ms, graphics card {(moments[^1].Gpu is { } g ? $"{g:0.0}%" : "not measured")}");
        Directory.Delete(folder, true);
    }
}
