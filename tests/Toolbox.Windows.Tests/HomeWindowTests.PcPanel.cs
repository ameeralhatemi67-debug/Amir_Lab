using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Toolbox.Core.Processes;
using Toolbox.Windows.Home;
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

    private static AppGroup PcApp(string key, string name, double cpu, long memoryMb, double diskMb = 0, int count = 1, bool windows = false, string? exe = null, bool window = true)
    {
        var processes = Enumerable.Range(0, count).Select(i => new ProcessUsage(
            new ProcessSample(1000 + Math.Abs(key.GetHashCode() % 5000) * 10 + i, 1, PcStart, TimeSpan.Zero, memoryMb * (1L << 20) / count, 0, windows ? 0 : 1, (exe ?? key) + ".exe"),
            cpu / count, diskMb * (1 << 20) / count)).ToList();
        return new AppGroup(key, name, windows ? null : $@"C:\Apps\{exe ?? key}.exe", windows, processes) { HasWindow = window && !windows };
    }

    private static PcReading PcReadingSample(double chromeCpu = 23.4, double codeCpu = 8.1) => new(PcStart, 47, 62, 9, [
        PcApp("chrome", "Google Chrome", chromeCpu, 2150, 1.2, count: 14),
        PcApp("code", "Visual Studio Code", codeCpu, 940, 0.3, count: 6),
        PcApp("teams", "Microsoft Teams", 3.6, 610, count: 4),
        PcApp("spotify", "Spotify", 1.4, 280, count: 3, window: false),
        PcApp("explorer", "Windows Explorer", 0.8, 160, exe: "explorer"),
        PcApp("admin", "Disk Cleanup Pro", 0.6, 120),
        PcApp("implab", "Imp Lab", 0.3, 140),
        PcApp("notepad", "Notepad", 0, 30),
        PcApp("svchost", "Service Host", 2.2, 540, 4.5, count: 48, windows: true),
        PcApp("system", "System", 0.4, 0, 0.8, windows: true),
    ], Ready: true);

    /// <summary>A made-up desktop (a bright wallpaper and two windows) for the glass to frost in snapshots.</summary>
    private static BitmapSource Desktop(string theme, int width, int height)
    {
        var stage = new Grid
        {
            Width = width, Height = height,
            Background = theme == "dark"
                ? new LinearGradientBrush(Color.FromRgb(0x3A, 0x0E, 0x5C), Color.FromRgb(0xB0, 0x1E, 0x8C), 30)
                : new LinearGradientBrush(Color.FromRgb(0x9C, 0x6C, 0xF0), Color.FromRgb(0xF0, 0x7C, 0xB4), 30),
        };
        var canvas = new Canvas();
        foreach (var (x, y, w, h, c) in new[] { (30, 60, 300, 220, Color.FromRgb(0xF4, 0xF5, 0xF8)), (width - 360, height - 330, 320, 260, Color.FromRgb(0x1E, 0x22, 0x2C)) })
        {
            var window = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(c) };
            for (int i = 0; i < 6; i++)
                canvas.Children.Add(new Border { Width = w - 60, Height = 10, Background = new SolidColorBrush(Color.FromArgb(0x80, 0x60, 0x80, 0xE0)) }.With(b => { Canvas.SetLeft(b, x + 24); Canvas.SetTop(b, y + 40 + i * 28); }));
            Canvas.SetLeft(window, x);
            Canvas.SetTop(window, y);
            canvas.Children.Insert(0, window);
        }
        stage.Children.Add(canvas);
        Layout(stage, width, height);
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(stage);
        picture.Freeze();
        return picture;
    }

    /// <summary>Puts a frosted window's content on a desktop picture, the glass frosting the same picture.</summary>
    private static Border OnDesktop(Toolbox.Windows.Theme.FrostedWindow window, string theme, int width, int height)
    {
        var picture = Desktop(theme, width, height);
        window.Backdrop.SetPicture(picture);
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        content.VerticalAlignment = VerticalAlignment.Top;
        return new Border { Child = content, Background = new ImageBrush(picture) };
    }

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
            OpenTaskManager: () => log.Add("taskmgr"),
            IsPaused: g => paused.Contains(g.Key));
        var previousGrace = PcPanel.EndGrace;
        var previousSize = PcPanel.LastSize;
        PcPanel.EndGrace = TimeSpan.Zero;
        PcPanel.LastSize = PcPanelSize.Standard;
        var panel = new PcPanel(ops, live: false);
        const double Pad = 2 * Toolbox.Windows.Theme.FrostedWindow.Shadow;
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

            var (sw, sh) = PcPanel.Dimensions(PcPanelSize.Standard);
            int w = (int)(sw + Pad), h = (int)(sh + Pad);
            var frame = OnDesktop(panel, theme, 940, 720);
            Layout(frame, w, h);
            Save(snapshots, frame, w, h, $"pc-panel-{theme}-{lang}");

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
            Assert.DoesNotContain("chrome", panel.Order);
            panel.ShowWindowsProcesses(false);
            panel.SortBy(AppSort.Cpu);

            // Search: by name or program file; Windows' own processes are found too.
            panel.SearchFor("chr");
            Assert.Equal(["chrome"], panel.Order);
            if (lang == "en") Assert.Equal("Apps matching “chr”", panel.HintText);
            panel.SearchFor("SERVICE");
            Assert.Equal(["svchost"], panel.Order);
            panel.SearchFor("");
            Assert.Equal(8, panel.Order.Count);

            // Filters.
            panel.FilterBy(PcFilter.Busy);
            Assert.Equal(["chrome", "code", "teams", "spotify"], panel.Order);
            panel.FilterBy(PcFilter.Background);
            Assert.Equal(["spotify"], panel.Order);
            panel.FilterBy(PcFilter.WithWindow);
            Assert.DoesNotContain("spotify", panel.Order);
            panel.FilterBy(PcFilter.Paused);
            Assert.Empty(panel.Order);
            panel.FilterBy(PcFilter.All);

            string Names(string key) => string.Join(",", panel.Buttons(key).Select(b => (string)b.Tag));
            void Click(string key, string name) => panel.Buttons(key).Single(b => (string)b.Tag == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            panel.Select("chrome");
            Assert.Equal("End,Pause,Efficiency mode,Open file location", Names("chrome"));
            Layout(frame, w, h);
            Save(snapshots, frame, w, h, $"pc-panel-open-{theme}-{lang}");
            // The four buttons sit on one line.
            var tops = panel.Buttons("chrome").Select(b => Math.Round(b.TranslatePoint(new Point(0, 0), frame).Y)).Distinct().ToList();
            Assert.Single(tops);

            // End: a polite close first, then End now (after the grace period; zero here).
            Click("chrome", "End");
            Assert.Equal(["close chrome"], log);
            Assert.Equal("End now,Pause,Efficiency mode,Open file location", Names("chrome"));
            if (lang == "en") Assert.StartsWith("Still running", panel.NoteOf("chrome"));
            Click("chrome", "End now");
            Assert.Equal("end chrome", log[^1]);

            Click("chrome", "Pause");
            Assert.Equal("Resume,Open file location", Names("chrome"));
            panel.FilterBy(PcFilter.Paused);
            Assert.Equal(["chrome"], panel.Order);
            panel.FilterBy(PcFilter.All);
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

            // Compact: only what's busy (at least five rows), one figure, icon-only buttons.
            panel.SetSize(PcPanelSize.Compact);
            Assert.Equal(["chrome", "code", "teams", "spotify", "explorer"], panel.Order);
            panel.SortBy(AppSort.Memory);
            Assert.Equal(8, panel.Order.Count);
            panel.SortBy(AppSort.Cpu);
            var (cw, ch) = PcPanel.Dimensions(PcPanelSize.Compact);
            panel.Select("chrome");
            Layout(frame, (int)(cw + Pad), (int)(ch + Pad));
            Save(snapshots, frame, (int)(cw + Pad), (int)(ch + Pad), $"pc-panel-compact-{theme}-{lang}");
            panel.Select("chrome");

            // Large: graphs of the last minutes, for the PC and the app picked (else the top one).
            for (int i = 0; i < 90; i++)
                panel.Show(PcReadingSample(chromeCpu: 18 + 12 * Math.Sin(i / 6.0), codeCpu: 4 + 3 * Math.Cos(i / 9.0)) with { Cpu = 40 + 20 * Math.Sin(i / 8.0), Memory = 60 + i / 10.0 });
            panel.SetSize(PcPanelSize.Large);
            Assert.True(panel.ChartsShown);
            Assert.True(panel.ChartPoints >= 90);
            Assert.Equal("Google Chrome", panel.ChartApp);
            panel.Select("code");
            Assert.Equal("Visual Studio Code", panel.ChartApp);
            var (lw, lh) = PcPanel.Dimensions(PcPanelSize.Large);
            Layout(frame, (int)(lw + Pad), (int)(lh + Pad));
            Save(snapshots, frame, (int)(lw + Pad), (int)(lh + Pad), $"pc-panel-large-{theme}-{lang}");
            panel.SetSize(PcPanelSize.Standard);
            Assert.False(panel.ChartsShown);

            // The card beside the PC tile: the three busiest apps, and what Imp Lab has paused.
            var card = PulseCards.Card([PulseCards.Head("lap-system", lang == "en" ? "PC status" : "حالة الحاسوب"),
                .. PulseTool.Busiest(PcReadingSample(), ["Notepad"]),
                PulseCards.Note(lang == "en" ? "Click for all apps." : "انقر لكل التطبيقات.")]);
            var behind = Desktop(theme, 320, 300);
            PulseCards.SetGlassPicture(card, behind);
            var cardStage = new Border { Child = card, Padding = new Thickness(16), Background = new ImageBrush(behind) };
            Layout(cardStage, 320, 300);
            Save(snapshots, cardStage, 320, 300, $"pc-card-{theme}-{lang}");
            var waiting = PulseCards.Card([.. PulseTool.Busiest(PcReading.Empty, [])]);
            Layout(waiting, 272, 120);
        }
        finally
        {
            PcPanel.EndGrace = previousGrace;
            PcPanel.LastSize = previousSize;
            panel.Close();
        }
    }
}
