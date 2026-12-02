using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Toolbox.Core.Settings;
using Toolbox.Windows.Shell;
using Toolbox.Windows.Theme;
using Toolbox.Windows.Tools;

namespace Toolbox.Windows.Home;

/// <summary>One line of the cheat sheet: what it does, and the keys (none: not set).</summary>
internal sealed record SheetEntry(string Label, IReadOnlyList<string> Keys, string? Gesture = null, string? Warning = null);

/// <summary>A tool's lines, or the app's own (<see cref="ToolId"/> is then the page to open).</summary>
internal sealed record SheetGroup(string ToolId, string Name, string Icon, bool On, IReadOnlyList<SheetEntry> Entries);

/// <summary>Collects every shortcut of every tool, in the order of the tools.</summary>
internal static class ShortcutSheetModel
{
    public static List<SheetGroup> Build(ToolRegistry tools, AppSettings settings)
    {
        var groups = new List<SheetGroup>();
        foreach (var tool in tools.Tools)
        {
            var entries = new List<SheetEntry>();
            foreach (var command in tool.Commands)
            {
                var chord = tools.ChordOf(tool, command);
                string? warning = tools.IsEnabled(tool) && chord is not null && tools.StateOf(tool, command) is HotkeyState.Taken or HotkeyState.Invalid
                    ? Lang.T("Not working", "لا يعمل")
                    : null;
                entries.Add(new SheetEntry(command.Label, chord?.Parts().ToList() ?? [], Warning: warning));
            }
            foreach (var gesture in tool.Gestures(settings))
                entries.Add(new SheetEntry(gesture.Title, gesture.Keys.Take(gesture.Keys.Count - 1).ToList(), Gesture: gesture.Keys[^1]));
            groups.Add(new SheetGroup(tool.Id, tool.Name, tool.Icon, tools.IsEnabled(tool), entries));
        }

        var sheet = KeyChord.TryParse(settings.ShortcutSheetShortcut ?? "", out var own) ? own.Parts().ToList() : [];
        groups.Add(new SheetGroup(AmirLapWindow.GeneralPage, Lang.T("Imp Lab", "إمب لاب"), "lap-keyboard", true,
            [new SheetEntry(Lang.T("Shortcut sheet", "قائمة الاختصارات"), sheet)]));
        return groups;
    }
}

/// <summary>
/// Every tool's shortcuts in one place, opened from the tray, the title bar or its own shortcut.
/// Tools that are off are greyed. A click on a line opens that tool's page, where the shortcut is set.
/// </summary>
internal sealed class ShortcutSheetWindow : GlassWindow
{
    private readonly ToolRegistry _tools;
    private readonly SettingsStore _settings;
    private readonly Action<string> _jump;
    private readonly StackPanel _list = new();

    public ShortcutSheetWindow(ToolRegistry tools, SettingsStore settings, Action<string> jump)
    {
        _tools = tools;
        _settings = settings;
        _jump = jump;
        Title = Lang.T("Shortcuts", "الاختصارات");
        Width = 540;
        Height = 680;
        MinHeight = 360;
        Resizable = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new DockPanel { FlowDirection = Lang.Flow };
        var head = new DockPanel { Margin = new Thickness(24, 20, 14, 12), Background = System.Windows.Media.Brushes.Transparent };
        var close = new Button { Style = SettingsPage.Res("Lap.Chip"), Content = SettingsPage.Glyph("lap-x", 15, stroke: 1.8), ToolTip = Lang.T("Close", "إغلاق"), VerticalAlignment = VerticalAlignment.Top };
        System.Windows.Automation.AutomationProperties.SetName(close, Lang.T("Close", "إغلاق"));
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var tile = SettingsPage.AccentTile("lap-keyboard", 44, 22);
        tile.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(tile, Dock.Left);
        head.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = Lang.T("Shortcuts", "الاختصارات"), Style = SettingsPage.Res("Lap.PageTitle"), FontSize = 22 });
        titles.Children.Add(new TextBlock { Text = Lang.T("Click a line to change it.", "انقر سطرًا لتغييره."), Style = SettingsPage.Res("Lap.Help"), FontSize = 13 });
        head.Children.Add(titles);
        MakeDragHandle(head);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var scroll = new ScrollViewer
        {
            Style = SettingsPage.Res("Lap.Scroll"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(18, 0, 18, 18),
            Content = _list,
            Focusable = false,
        };
        root.Children.Add(scroll);

        var border = new Border { Child = root };
        border.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        Content = border;

        Fill();
        _tools.Changed += Fill;
        Closed += (_, _) => _tools.Changed -= Fill;
    }

    /// <summary>The shortcuts as listed (for the tests).</summary>
    public IReadOnlyList<SheetGroup> Groups { get; private set; } = [];

    /// <summary>The line buttons, in order (for the tests).</summary>
    public IEnumerable<Button> Rows => _list.Children.OfType<StackPanel>().SelectMany(g => g.Children.OfType<Button>());

    private void Fill()
    {
        Groups = ShortcutSheetModel.Build(_tools, _settings.Current);
        _list.Children.Clear();
        foreach (var group in Groups)
        {
            var box = new StackPanel { Margin = new Thickness(0, 6, 0, 8), Opacity = group.On ? 1 : 0.45 };
            var title = new DockPanel { Margin = new Thickness(12, 8, 12, 4) };
            var icon = SettingsPage.Glyph(group.Icon, 17, "Brush.Accent");
            icon.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(icon, Dock.Left);
            title.Children.Add(icon);
            if (!group.On)
            {
                var off = SettingsPage.Badge(Lang.T("Off", "متوقفة"));
                DockPanel.SetDock(off, Dock.Right);
                title.Children.Add(off);
            }
            title.Children.Add(new TextBlock { Text = group.Name, Style = SettingsPage.Res("Lap.Text"), FontWeight = FontWeights.SemiBold, FontSize = 14 });
            box.Children.Add(title);
            foreach (var entry in group.Entries) box.Children.Add(Row(group, entry));
            _list.Children.Add(box);
        }
    }

    private Button Row(SheetGroup group, SheetEntry entry)
    {
        var line = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        if (entry.Keys.Count == 0 && entry.Gesture is null)
        {
            var none = new TextBlock { Text = Lang.T("Not set", "غير معيّن"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            none.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3");
            right.Children.Add(none);
        }
        else
        {
            if (entry.Warning is not null)
            {
                var warn = new TextBlock { Text = entry.Warning, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                warn.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Danger");
                right.Children.Add(warn);
            }
            right.Children.Add(SettingsPage.Keys(entry.Keys));
            if (entry.Gesture is not null) right.Children.Add(SettingsPage.Badge(entry.Gesture).With(b => b.Margin = new Thickness(entry.Keys.Count > 0 ? 8 : 0, 0, 0, 0)));
        }
        DockPanel.SetDock(right, Dock.Right);
        line.Children.Add(right);
        line.Children.Add(new TextBlock { Text = entry.Label, Style = SettingsPage.Res("Lap.Text"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0) });

        var row = new Button
        {
            Style = SettingsPage.Res("Lap.Button.Ghost"),
            Content = line,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Height = double.NaN,
            MinHeight = 36,
            Padding = new Thickness(12, 6, 12, 6),
            BorderThickness = new Thickness(0),
            FontWeight = FontWeights.Normal,
            Cursor = Cursors.Hand,
            ToolTip = Lang.T($"Change it on the {group.Name} page", $"غيّره في صفحة {group.Name}"),
        };
        System.Windows.Automation.AutomationProperties.SetName(row, entry.Label + (entry.Keys.Count > 0 ? ", " + string.Join("+", entry.Keys) : ""));
        Fx.SetLift(row, 0);
        row.Click += (_, _) =>
        {
            Close();
            _jump(group.ToolId);
        };
        return row;
    }
}
