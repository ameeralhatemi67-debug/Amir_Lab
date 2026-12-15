using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Toolbox.Core.Processes;
using Toolbox.Windows.Pulse;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Tests;

/// <summary>
/// The PC panel and the PC tile's card, in the four looks, with made-up apps and stand-in actions
/// (no real program is touched): sorting, rows holding still under the pointer, Windows' processes
/// hidden, and each kind of app's buttons.
/// </summary>
public partial class HomeWindowTests
{
    private static readonly DateTime PcStart = new(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);

    private static AppGroup PcApp(string key, string name, double cpu, long memoryMb, double diskMb = 0, int count = 1, bool windows = false, string? exe = null)
    {
        var processes = Enumerable.Range(0, count).Select(i => new ProcessUsage(
            new ProcessSample(1000 + Math.Abs(key.GetHashCode() % 5000) * 10 + i, 1, PcStart, TimeSpan.Zero, memoryMb * (1L << 20) / count, 0, windows ? 0 : 1, (exe ?? key) + ".exe"),
            cpu / count, diskMb * (1 << 20) / count)).ToList();
        return new AppGroup(key, name, windows ? null : $@"C:\Apps\{exe ?? key}.exe", windows, processes);
    }

    private static PcReading PcReadingSample(double chromeCpu = 23.4, double codeCpu = 8.1) => new(PcStart, 47, 62, 9, [
        PcApp("chrome", "Google Chrome", chromeCpu, 2150, 1.2, count: 14),
        PcApp("code", "Visual Studio Code", codeCpu, 940, 0.3, count: 6),
        PcApp("teams", "Microsoft Teams", 3.6, 610, count: 4),
        PcApp("spotify", "Spotify", 1.4, 280, count: 3),
        PcApp("explorer", "Windows Explorer", 0.8, 160, exe: "explorer"),
        PcApp("admin", "Disk Cleanup Pro", 0.6, 120),
        PcApp("implab", "Imp Lab", 0.3, 140),
        PcApp("notepad", "Notepad", 0, 30),
        PcApp("svchost", "Service Host", 2.2, 540, 4.5, count: 48, windows: true),
        PcApp("system", "System", 0.4, 0, 0.8, windows: true),
    ], Ready: true);

    private static void RenderPcPanel(string? snapshots, string theme, string lang)
    {
        var paused = new HashSet<string>();
        var efficient = new HashSet<string>();
        var log = new List<string>();
        var ops = new PcOps(
            Sample: () => PcReadingSample(),
            State: g => new PcAppState(
                IsWindows: g.IsWindows,
                IsElevated: g.Key == "admin",
                IsExplorer: g.Key == "explorer",
                IsImpLab: g.Key == "implab",
                IsPaused: paused.Contains(g.Key),
                IsEfficient: efficient.Contains(g.Key),
                HasPath: g.ExePath is not null),
            HasWindow: g => g.Key != "spotify",
            Close: g => { log.Add("close " + g.Key); return 1; },
            EndNow: g => { log.Add("end " + g.Key); return g.Count; },
            Pause: g => { paused.Add(g.Key); return g.Count; },
            Resume: g => { paused.Remove(g.Key); return g.Count; },
            Efficiency: (g, on) => { if (on) efficient.Add(g.Key); else efficient.Remove(g.Key); return g.Count; },
            RestartExplorer: _ => Task.FromResult(true),
            OpenLocation: path => log.Add("open " + path),
            OpenTaskManager: () => log.Add("taskmgr"));
        var previousGrace = PcPanel.EndGrace;
        PcPanel.EndGrace = TimeSpan.Zero;
        var panel = new PcPanel(ops, live: false);
        try
        {
            panel.Show(PcReadingSample());
            // Apps, busiest first; Windows' own hidden until asked for.
            Assert.Equal(["chrome", "code", "teams", "spotify", "explorer", "admin", "implab", "notepad"], panel.Order);
            if (lang == "en")
            {
                Assert.Equal("8 apps · 49 Windows processes", panel.CountsText);
                Assert.Equal("Busiest first by processor, updated every second", panel.HintText);
            }

            var content = (FrameworkElement)panel.Content;
            panel.Content = null;
            var frame = new Border
            {
                Child = content,
                Background = theme == "dark"
                    ? new LinearGradientBrush(Color.FromRgb(0x10, 0x16, 0x2C), Color.FromRgb(0x24, 0x10, 0x22), 30)
                    : new LinearGradientBrush(Color.FromRgb(0xD6, 0xE0, 0xF6), Color.FromRgb(0xF4, 0xE4, 0xEC), 30),
            };
            Layout(frame, 500, 660);
            Save(snapshots, frame, 500, 660, $"pc-panel-{theme}-{lang}");

            // Rows hold still while the pointer is over the list, then re-sort.
            panel.PointerOver(true);
            panel.Show(PcReadingSample(chromeCpu: 2, codeCpu: 30));
            Assert.Equal("chrome", panel.Order[0]);
            if (lang == "en") Assert.Equal("Paused while you point", panel.HintText);
            panel.PointerOver(false);
            Assert.Equal("code", panel.Order[0]);
            panel.Show(PcReadingSample());

            panel.SortBy(AppSort.Memory);
            Assert.Equal(["chrome", "code", "teams"], panel.Order.Take(3));
            panel.ShowWindowsProcesses(true);
            Assert.Contains("svchost", panel.Order);
            panel.ShowWindowsProcesses(false);
            panel.SortBy(AppSort.Cpu);

            string Names(string key) => string.Join(",", panel.Buttons(key).Select(b => (string)b.Tag));
            void Click(string key, string name) => panel.Buttons(key).Single(b => (string)b.Tag == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            panel.Select("chrome");
            Assert.Equal("End,Pause,Efficiency mode,Open file location", Names("chrome"));
            Layout(frame, 500, 660);
            Save(snapshots, frame, 500, 660, $"pc-panel-open-{theme}-{lang}");

            // End: a polite close first, then End now (after the grace period; zero here).
            Click("chrome", "End");
            Assert.Equal(["close chrome"], log);
            Assert.Equal("End now,Pause,Efficiency mode,Open file location", Names("chrome"));
            if (lang == "en") Assert.StartsWith("Still running", panel.NoteOf("chrome"));
            Click("chrome", "End now");
            Assert.Equal("end chrome", log[^1]);

            Click("chrome", "Pause");
            Assert.Equal("Resume,Open file location", Names("chrome"));
            Click("chrome", "Resume");
            Click("chrome", "Efficiency mode");
            Assert.Contains("Efficiency mode off", Names("chrome"));

            // No window: End offers End now at once, saying why.
            panel.Select("spotify");
            Click("spotify", "End");
            Assert.StartsWith("End now", Names("spotify"));
            Assert.DoesNotContain("close spotify", log);

            panel.Select("explorer");
            Assert.Equal("Restart Explorer,Open file location", Names("explorer"));
            panel.Select("admin");
            Assert.Equal("Open file location", Names("admin"));
            if (lang == "en") Assert.Equal("Runs as administrator: close it from its own window.", panel.NoteOf("admin"));
            panel.Select("implab");
            Assert.Equal("Open file location", Names("implab"));
            panel.Select("implab");
            Assert.Null(panel.Selected);

            // The card beside the PC tile: the three busiest apps, and what Imp Lab has paused.
            var card = PulseCards.Card([PulseCards.Head("lap-system", lang == "en" ? "PC status" : "حالة الحاسوب"),
                .. PulseTool.Busiest(PcReadingSample(), ["Notepad"]),
                PulseCards.Note(lang == "en" ? "Click for all apps." : "انقر لكل التطبيقات.")]);
            var cardStage = new Border { Child = card, Padding = new Thickness(16), Background = frame.Background };
            Layout(cardStage, 320, 300);
            Save(snapshots, cardStage, 320, 300, $"pc-card-{theme}-{lang}");
            var waiting = PulseCards.Card([.. PulseTool.Busiest(PcReading.Empty, [])]);
            Layout(waiting, 272, 120);
        }
        finally
        {
            PcPanel.EndGrace = previousGrace;
            panel.Close();
        }
    }
}
