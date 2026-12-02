using System.Windows;
using System.Windows.Controls;
using Toolbox.Core;
using Toolbox.Core.History;
using Toolbox.Core.Settings;
using Toolbox.Windows.Home;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Tests;

/// <summary>
/// The shortcut cheat sheet, settings export/import, the tray's Recent menu and the window
/// remembering its place. Built off-screen like the rest: no tool starts, nothing is registered
/// with Windows, and the imports go to throw-away settings files.
/// </summary>
public partial class HomeWindowTests
{
    [Fact]
    public void Shortcut_sheet_settings_import_and_recent_menu_work_in_every_look()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { BuildQualityOfLife(); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>
    /// WPF allows one Application per process, and Every_page_and_window_builds_in_light_and_dark makes
    /// (and shuts down) one. Both tests run one after the other, so this lets the second one create its own.
    /// </summary>
    private static void AllowNewApplication() =>
        typeof(Application).GetField("_appCreatedInThisAppDomain", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, false);

    private static void BuildQualityOfLife()
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        var data = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"amirlap-qol-{Guid.NewGuid():N}");
        var previous = Environment.GetEnvironmentVariable(AppPaths.DataEnvironmentVariable);
        var previousClaude = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var previousCodex = Environment.GetEnvironmentVariable("CODEX_HOME");
        Environment.SetEnvironmentVariable(AppPaths.DataEnvironmentVariable, data);
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", System.IO.Path.Combine(data, "claude"));
        Environment.SetEnvironmentVariable("CODEX_HOME", System.IO.Path.Combine(data, "codex"));
        var snapshots = Environment.GetEnvironmentVariable("AMIRLAP_SNAPSHOT_DIR");
        App? app = null;
        try
        {
            Environment.SetEnvironmentVariable(App.StylesOnlyVariable, "1");
            AllowNewApplication();
            app = new App();
            app.InitializeComponent();
            var host = new ToolboxHost(new Diagnostics.DiagnosticsChannel(false));
            var dispatcher = new ActionDispatcher(host, new Jobs.ToastManager(host, _ => { }));
            using var registry = new ToolRegistry(host.Settings, [new FileToolboxTool(host, dispatcher, new Diagnostics.DiagnosticsChannel(false)), new LongshotTool(host), new PulseTool(host), new ImpStudioTool(host)]); // never applied

            foreach (var (theme, lang) in new[] { ("light", "en"), ("dark", "en"), ("light", "ar"), ("dark", "ar") })
            {
                Lang.Set(lang);
                ThemeResources.Apply(app, theme);
                RenderQualityOfLife(snapshots, theme, lang, registry);
            }
        }
        finally
        {
            Lang.Set("en");
            Environment.SetEnvironmentVariable(AppPaths.DataEnvironmentVariable, previous);
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", previousClaude);
            Environment.SetEnvironmentVariable("CODEX_HOME", previousCodex);
            Environment.SetEnvironmentVariable(App.StylesOnlyVariable, null);
            app?.Shutdown();
            AllowNewApplication();
            try { System.IO.Directory.Delete(data, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    private static void RenderQualityOfLife(string? snapshots, string theme, string lang, ToolRegistry registry)
    {
        var data = AppPaths.DataDir;
        var tools = registry.Tools;
        // A second settings file with Longshot off and a sheet shortcut. Its registry is built after the
        // save, so nothing is ever applied (no tool starts, no shortcut is registered).
        var store = new SettingsStore(System.IO.Path.Combine(data, $"qol-{theme}-{lang}.json"));
        var edited = store.Current.Clone();
        edited.EditTool(LongshotTool.ToolId).Enabled = false;
        edited.ShortcutSheetShortcut = "Ctrl+Alt+K";
        store.Save(edited);
        using var offRegistry = new ToolRegistry(store, tools);

        CheckShortcutSheet(snapshots, theme, lang, offRegistry, store);
        if (theme == "light" && lang == "en")
        {
            CheckRecentMenu();
            CheckSettingsImport(offRegistry);
            CheckWindowPlace(offRegistry);
        }
    }

    // ---- shortcut sheet ------------------------------------------------------------------------

    private static void CheckShortcutSheet(string? snapshots, string theme, string lang, ToolRegistry registry, SettingsStore store)
    {
        string? jumped = null;
        var sheet = new ShortcutSheetWindow(registry, store, id => jumped = id);

        // Every tool, every command, and the sheet's own shortcut.
        Assert.Equal(registry.Tools.Count + 1, sheet.Groups.Count);
        foreach (var tool in registry.Tools)
        {
            var group = Assert.Single(sheet.Groups, g => g.ToolId == tool.Id);
            Assert.Equal(tool.Name, group.Name);
            foreach (var command in tool.Commands)
            {
                var entry = Assert.Single(group.Entries, e => e.Label == command.Label);
                Assert.Equal(registry.ChordOf(tool, command)?.Parts().ToList() ?? [], entry.Keys);
            }
            Assert.True(group.Entries.Count >= tool.Commands.Count);
        }
        Assert.Equal(sheet.Groups.Sum(g => g.Entries.Count), sheet.Rows.Count());
        var own = sheet.Groups[^1];
        Assert.Equal(AmirLapWindow.GeneralPage, own.ToolId);
        Assert.Equal(["Ctrl", "Alt", "K"], own.Entries[0].Keys);

        // A tool that is off is listed, greyed.
        Assert.False(sheet.Groups.Single(g => g.ToolId == LongshotTool.ToolId).On);
        Assert.True(sheet.Groups.Single(g => g.ToolId == FileToolboxTool.ToolId).On);
        var longshotRow = sheet.Rows.First(r => ((FrameworkElement)r.Parent).Opacity < 1);
        Assert.True(((FrameworkElement)longshotRow.Parent).Opacity < 1);
        Assert.Equal(1, ((FrameworkElement)sheet.Rows.First(r => r.ToolTip is string t && t.Contains(registry.Tools[0].Name)).Parent).Opacity);

        var content = (FrameworkElement)sheet.Content;
        sheet.Content = null;
        var frame = new Border { Child = content, Background = System.Windows.Media.Brushes.Transparent };
        Layout(frame, 540, 680);
        Assert.Equal(lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, ((FrameworkElement)((Border)content).Child).FlowDirection);
        Save(snapshots, frame, 540, 680, $"shortcuts-{theme}-{lang}");

        // A click on a line opens that tool's page and closes the sheet.
        var row = sheet.Rows.First();
        row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(sheet.Groups[0].ToolId, jumped);
        sheet.Close();
    }

    // ---- tray: Recent -------------------------------------------------------------------------

    private static HistoryEntry Job(string title, DateTimeOffset when, params string[] outputs) => new(
        Guid.NewGuid(), when.AddSeconds(-2), when, "convert", title, null, new Dictionary<string, string>(),
        [new HistoryItem(["in.png"], "Done", null, outputs.Select(o => new HistoryOutput(o, 1000, null, null, null)).ToList(), [])]);

    private static void CheckRecentMenu()
    {
        var now = DateTimeOffset.Now;
        var history = new List<HistoryEntry>();
        for (int i = 0; i < 12; i++) history.Add(Job("Convert", now.AddMinutes(-i), $@"C:\out\file{i}.webp")); // newest first, as the store gives them
        history.Insert(3, Job("Gone", now.AddMinutes(-3), @"C:\out\missing.png"));
        history.Insert(1, Job("Again", now.AddMinutes(-1), @"C:\out\file0.webp")); // the same file twice

        var recent = RecentMenu.Gather(history, extra: [new RecentOutput(@"C:\shots\Longshot 1.png", "Long screenshot", now.AddSeconds(-30))],
            exists: p => !p.EndsWith("missing.png"));
        Assert.Equal(RecentMenu.Max, recent.Count);
        Assert.Equal(@"C:\out\file0.webp", recent[0].Path); // newest of the history
        Assert.Equal(@"C:\shots\Longshot 1.png", recent[0].Path == @"C:\out\file0.webp" ? recent[1].Path : recent[0].Path);
        Assert.DoesNotContain(recent, r => r.Path.EndsWith("missing.png"));
        Assert.Equal(recent.Count, recent.Select(r => r.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(recent.OrderByDescending(r => r.When).Select(r => r.Path), recent.Select(r => r.Path));

        var opened = new List<string>();
        var revealed = new List<string>();
        bool cleared = false;
        var menu = RecentMenu.Build(recent, opened.Add, revealed.Add, () => cleared = true, now);
        Assert.Equal(Lang.T("Recent", "الأحدث"), menu.Text);
        var children = menu.Children!;
        var files = children.Where(c => c.Action is not null && c.AltAction is not null).ToList();
        Assert.Equal(RecentMenu.Max, files.Count);
        Assert.All(files, f => Assert.False(string.IsNullOrEmpty(f.Shortcut))); // "2 min ago"
        files[0].Action!();
        files[1].AltAction!();
        Assert.Equal([recent[0].Path], opened);
        Assert.Equal([recent[1].Path], revealed);
        Assert.Equal(TrayItem.Separator, children[^2]);
        children[^1].Action!();
        Assert.True(cleared);

        // Into a real WinForms menu: one entry per file, tool tips, a click opens.
        using var strip = new System.Windows.Forms.ContextMenuStrip();
        TrayIcon.Fill(strip.Items, [menu]);
        var top = Assert.IsType<System.Windows.Forms.ToolStripMenuItem>(Assert.Single(strip.Items));
        Assert.Equal(children.Count, top.DropDownItems.Count);
        var first = Assert.IsType<System.Windows.Forms.ToolStripMenuItem>(top.DropDownItems[0]);
        Assert.Contains(recent[0].Path, first.ToolTipText);
        opened.Clear();
        first.PerformClick();
        Assert.Equal([recent[0].Path], opened);

        // Nothing yet: one grey line, and no "clear".
        var empty = RecentMenu.Build([], opened.Add, revealed.Add, () => { }, now);
        var only = Assert.Single(empty.Children!);
        Assert.Null(only.Action);
        // Without a way to clear, there is no "clear".
        var noClear = RecentMenu.Build(recent, opened.Add, revealed.Add, null, now);
        Assert.Equal(RecentMenu.Max, noClear.Children!.Count);

        // Names: an ampersand would become a menu shortcut; long names are shortened in the middle, keeping the extension.
        Assert.Equal("Tom && Jerry.png", RecentMenu.Label(@"C:\a\Tom & Jerry.png"));
        var shortened = RecentMenu.Label(@"C:\a\" + new string('x', 90) + ".pdf");
        Assert.EndsWith("….pdf", shortened);
        Assert.True(shortened.Length <= 45);
    }

    // ---- settings export / import -----------------------------------------------------------

    private static void CheckSettingsImport(ToolRegistry registry)
    {
        // A host (and so a settings store) of its own, in the test's data folder; the registry given is
        // bound to another store, so importing here never applies anything to the running tools.
        var host = new ToolboxHost(new Diagnostics.DiagnosticsChannel(false));
        var window = new AmirLapWindow(host, registry);
        var said = new List<string>();
        window.Informer = (text, _) => said.Add(text);
        var dir = System.IO.Path.Combine(AppPaths.DataDir, "import-check");
        System.IO.Directory.CreateDirectory(dir);

        // The General page has the sheet's shortcut box and both buttons; the title bar has the keyboard button.
        window.ShowPage(AmirLapWindow.GeneralPage);
        var content = (FrameworkElement)window.Content;
        Layout(content, 1180, 1400);
        Assert.NotNull(window.ShortcutsChip);
        Assert.Single(FindAll<ShortcutBox>(content));
        var labels = FindAll<Button>(content).Select(b => b.Content as string).ToList();
        Assert.Contains(Lang.T("Export…", "تصدير…"), labels);
        Assert.Contains(Lang.T("Import…", "استيراد…"), labels);

        // A file from "another computer".
        var source = new AppSettings { Accent = "teal", Theme = "dark", JpegQuality = 71 };
        source.EditTool(LongshotTool.ToolId).Enabled = false;
        var good = System.IO.Path.Combine(dir, "good.json");
        SettingsTransfer.ExportToFile(good, source, AppPaths.RecipesDir, AppPaths.PresetsDir);

        // No: nothing changes.
        TransferPreview? shown = null;
        Assert.Equal(ImportOutcome.Cancelled, window.ImportFile(good, p => { shown = p; return false; }));
        Assert.NotNull(shown);
        Assert.True(shown!.SettingsChanged >= 4);
        Assert.Equal("blue", host.Settings.Current.Accent);
        Assert.Empty(System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(host.Settings.Path)!, "settings.backup-*.json"));
        Assert.Contains("3", AmirLapWindow.ConfirmText(new TransferPreview(3, 1, 2, 0, 0)));

        // Yes: backed up, applied.
        Assert.Equal(ImportOutcome.Applied, window.ImportFile(good, _ => true));
        Assert.Equal("teal", host.Settings.Current.Accent);
        Assert.Equal(71, host.Settings.Current.JpegQuality);
        Assert.False(host.Settings.Current.Tool(LongshotTool.ToolId).Enabled);
        Assert.Single(System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(host.Settings.Path)!, "settings.backup-*.json"));
        Assert.Contains(said, s => s.Contains("imported", StringComparison.OrdinalIgnoreCase));

        // The same file again: nothing to do.
        Assert.Equal(ImportOutcome.NothingToChange, window.ImportFile(good, _ => throw new InvalidOperationException("no question to ask")));

        // A file that is damaged, not ours, or from a newer version: said plainly, nothing touched.
        said.Clear();
        var bad = System.IO.Path.Combine(dir, "bad.json");
        System.IO.File.WriteAllText(bad, "{ not json");
        Assert.Equal(ImportOutcome.Refused, window.ImportFile(bad, _ => true));
        Assert.Contains("damaged", said[^1]);
        System.IO.File.WriteAllText(bad, "{\"theme\":\"light\"}");
        Assert.Equal(ImportOutcome.Refused, window.ImportFile(bad, _ => true));
        Assert.Contains("not a file exported", said[^1]);
        System.IO.File.WriteAllText(bad, System.IO.File.ReadAllText(good).Replace("\"version\": 1", "\"version\": 99"));
        Assert.Equal(ImportOutcome.Refused, window.ImportFile(bad, _ => true));
        Assert.Contains("newer", said[^1]);
        Assert.Equal("dark", host.Settings.Current.Theme);

        window.Close();
    }

    private static void CheckWindowPlace(ToolRegistry registry)
    {
        var host = new ToolboxHost(new Diagnostics.DiagnosticsChannel(false));
        var next = host.Settings.Current.Clone();
        next.HomeWindow = new HomeWindowSettings { Width = 800, Height = 600, Left = -90000, Top = -90000, Page = AmirLapWindow.GeneralPage };
        host.Settings.Save(next);

        var window = new AmirLapWindow(host, registry);
        Assert.Equal(800, window.Width);
        Assert.Equal(600, window.Height);
        Assert.Equal(AmirLapWindow.GeneralPage, window.CurrentPage); // the page it was on
        Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation); // a spot on no screen is not used
        window.Close();

        // A page that no longer exists falls back to the Dashboard.
        next = host.Settings.Current.Clone();
        next.HomeWindow = new HomeWindowSettings { Page = "gone-tool" };
        host.Settings.Save(next);
        window = new AmirLapWindow(host, registry);
        Assert.Equal(AmirLapWindow.DashboardPage, window.CurrentPage);
        window.Close();
    }
}
