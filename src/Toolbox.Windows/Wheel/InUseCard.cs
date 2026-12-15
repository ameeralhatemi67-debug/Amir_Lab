using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Toolbox.Core.Processes;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Wheel;

/// <summary>
/// What the card does to a holder. The real ones act on Windows; tests pass their own, so the
/// card can be built and clicked through without touching another program.
/// </summary>
internal sealed record HolderOps(
    Func<IReadOnlyList<string>, IReadOnlyList<HolderProcess>> Find,
    Func<HolderProcess, bool> HasWindow,
    Func<HolderProcess, bool> Show,
    Func<HolderProcess, bool> Close,
    Func<HolderProcess, bool> End,
    Func<HolderProcess, Task<bool>> RestartExplorer,
    Action OpenServices,
    Func<string, ImageSource?> Icon)
{
    public static readonly HolderOps Real = new(
        paths => FileLocks.Find(paths),
        HolderControl.HasWindow,
        HolderControl.Show,
        HolderControl.Close,
        HolderControl.End,
        HolderControl.RestartExplorer,
        HolderControl.OpenServices,
        ProgramIcon);

    private static ImageSource? ProgramIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;
            var bitmap = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}

/// <summary>
/// "Who has it?": opened by dropping files on the wheel's In use bubble, or from a job that failed
/// on a locked file. It names each program holding the files, with what can be done about each:
/// Show it, Close it (it may ask to save), End it (only after Close, or at once for a program with
/// no window, and only after asking), Restart Explorer, or Open Services. After every action it
/// looks again, and says "Free now" once nothing holds the files.
/// </summary>
internal sealed class InUseCard : FrostedWindow
{
    /// <summary>How long after Close the card waits before it offers End.</summary>
    internal static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(3);

    private readonly IReadOnlyList<string> _paths;
    private readonly HolderOps _ops;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _headline = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 2) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(2, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly StackPanel _footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Border _tile = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly HashSet<int> _closeTried = [];
    private readonly Dictionary<int, bool> _windows = [];
    private int? _confirming;
    private IReadOnlyList<HolderProcess> _holders;

    public InUseCard(IReadOnlyList<string> paths, IReadOnlyList<HolderProcess> holders, Native.POINT? anchor, HolderOps? ops = null)
    {
        _paths = paths;
        _holders = holders;
        _ops = ops ?? HolderOps.Real;
        Title = Lang.T("Who has it?", "من يستخدمه؟");
        Width = 430 + 2 * Shadow;
        SizeToContent = SizeToContent.Height;
        Topmost = true;
        ShowInTaskbar = true;
        if (anchor is { } point) PlaceNear(point, -60);
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };

        // The header: what it is, the file, and X. Drag it anywhere but the X to move the card.
        var header = new DockPanel { Background = Brushes.Transparent };
        var close = new Button { Style = SettingsPage.Res("Lap.Caption.Close"), Width = 32, Height = 30, Content = SettingsPage.Glyph("close", 12, stroke: 2.2), ToolTip = Lang.T("Close (Esc)", "إغلاق (Esc)"), VerticalAlignment = VerticalAlignment.Top };
        close.Click += (_, _) => Close();
        AutomationProperties.SetName(close, Lang.T("Close", "إغلاق"));
        AutomationProperties.SetAutomationId(close, "Close");
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        DockPanel.SetDock(_tile, Dock.Left);
        header.Children.Add(_tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = Title, FontSize = 15, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock { Text = FileName, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = _paths.Count == 1 ? _paths[0] : null }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text3")));
        header.Children.Add(titles);
        MakeDragHandle(header);
        root.Children.Add(header);
        root.Children.Add(_headline);
        root.Children.Add(_rows);
        _status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        root.Children.Add(_status);
        root.Children.Add(_footer);
        Body = root;
        Build();
    }

    /// <summary>Opens the card for <paramref name="paths"/>, looking for holders first (off the UI thread).</summary>
    public static async void Open(IReadOnlyList<string> paths, Native.POINT? anchor)
    {
        var holders = await Task.Run(() => FileLocks.Find(paths));
        var card = new InUseCard(paths, holders, anchor);
        card.Show();
        Shell.Foreground.Activate(card);
    }

    /// <summary>The holders the card shows now (for tests).</summary>
    internal IReadOnlyList<HolderProcess> Holders => _holders;

    /// <summary>The buttons shown for a holder, by their accessible names (for tests).</summary>
    internal IReadOnlyList<Button> ButtonsFor(int pid) =>
        _rows.Children.OfType<FrameworkElement>().Where(r => r.Tag is int p && p == pid)
            .SelectMany(r => Descendants(r).OfType<Button>()).ToList();

    internal string Headline => _headline.Text;

    internal string StatusText => _status.Visibility == Visibility.Visible ? _status.Text : "";

    private string FileName => _paths.Count == 1 ? IOPath.GetFileName(_paths[0]) : Lang.T($"{_paths.Count} files", $"{_paths.Count} ملفات");

    private void Build()
    {
        _rows.Children.Clear();
        _footer.Children.Clear();
        bool free = _holders.Count == 0;
        _tile.Child = free ? SettingsPage.Glyph("lap-check", 17, "Brush.Success", stroke: 2.2) : new Path
        {
            Data = Icons.Get("lap-lock"), Stroke = new SolidColorBrush(RadialMenu.InUseAmber), StrokeThickness = 1.9, Width = 17, Height = 17, Stretch = Stretch.Uniform,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        var wash = free ? (TryFindResource("Brush.Success") as SolidColorBrush)?.Color ?? Colors.SeaGreen : RadialMenu.InUseAmber;
        _tile.Background = new SolidColorBrush(Color.FromArgb(0x2E, wash.R, wash.G, wash.B));
        if (free)
        {
            _headline.Text = Lang.T($"{FileName} is free now", $"{FileName} متاح الآن");
            _headline.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Success");
            _rows.Children.Add(new TextBlock { Text = Lang.T("No program has it open. You can move, rename or delete it.", "لا يوجد برنامج يفتحه. يمكنك نقله أو إعادة تسميته أو حذفه."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), FontSize = 12.5 }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));
            if (_paths.FirstOrDefault(File.Exists) is { } first)
                _footer.Children.Add(ActionButton("lap-folder", Lang.T("Show in folder", "إظهار في المجلد"), () => Reveal(first), accent: true));
            return;
        }
        _headline.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        _headline.Text = _holders.Count == 1
            ? Lang.T($"{FileName} is open in {_holders[0].Name}", $"{FileName} مفتوح في {_holders[0].Name}")
            : Lang.T($"{FileName} is open in {_holders.Count} programs", $"{FileName} مفتوح في {_holders.Count} برامج");
        foreach (var holder in _holders) _rows.Children.Add(Row(holder));
        _footer.Children.Add(ActionButton("lap-refresh", Lang.T("Check again", "تحقق مرة أخرى"), () => _ = Recheck(), ghost: true));
    }

    /// <summary>A button with its icon, on the glass (accent for the one to press).</summary>
    private static Button ActionButton(string icon, string label, Action click, bool accent = false, bool ghost = false)
    {
        var button = SettingsPage.Button("", click, accent: accent, ghost: ghost);
        if (!accent && !ghost) button.SetResourceReference(Control.BackgroundProperty, "Brush.Pill");
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(SettingsPage.Glyph(icon, 13, stroke: 2).With(g => g.VerticalAlignment = VerticalAlignment.Center));
        content.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        button.Content = content;
        button.Height = 30;
        button.FontSize = 12.5;
        button.Padding = new Thickness(10, 0, 12, 0);
        AutomationProperties.SetName(button, label);
        return button;
    }

    private FrameworkElement Row(HolderProcess holder)
    {
        bool hasWindow = _windows.TryGetValue(holder.Pid, out var known) ? known : _windows[holder.Pid] = _ops.HasWindow(holder);
        var actions = HolderChoices.For(holder, hasWindow, _closeTried.Contains(holder.Pid));

        // A faint wash, not a box: the glass shows through.
        var row = new Border { Tag = holder.Pid, Padding = new Thickness(12, 11, 12, 11), Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(12) };
        row.SetResourceReference(Border.BackgroundProperty, "Brush.Line");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = holder.ImagePath is { } exe ? _ops.Icon(exe) : null;
        FrameworkElement picture = icon is not null
            ? new Image { Source = icon, Width = 30, Height = 30 }
            : new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Child = new TextBlock { Text = holder.Name[..1].ToUpperInvariant(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold } };
        if (picture is Border letter) letter.SetResourceReference(Border.BackgroundProperty, "Brush.AccentWash");
        picture.Margin = new Thickness(0, 1, 12, 0);
        picture.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(picture);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = holder.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = Note(holder, hasWindow), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }.With(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2")));

        if (_confirming == holder.Pid)
        {
            text.Children.Add(new TextBlock
            {
                Text = Lang.T($"Unsaved work in {holder.Name} will be lost.", $"سيضيع العمل غير المحفوظ في {holder.Name}."),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontWeight = FontWeights.SemiBold, FontSize = 12.5,
            });
            var confirm = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            confirm.Children.Add(Named(ActionButton("lap-x", Lang.T("End now", "إنهاء الآن"), () => _ = Act(holder, HolderAction.End, confirmed: true), accent: true), "End now").With(b => b.Margin = new Thickness(0, 0, 6, 0)));
            confirm.Children.Add(Named(ActionButton("lap-undo", Lang.T("Keep it", "إبقاؤه"), () => { _confirming = null; Build(); }, ghost: true), "Keep it"));
            text.Children.Add(confirm);
        }
        else if (actions.Count > 0)
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
            foreach (var action in actions)
            {
                var (label, name, glyph) = Label(action);
                var button = Named(ActionButton(glyph, label, () => _ = Act(holder, action, confirmed: false), accent: action == HolderAction.Close || (action == HolderAction.End && !hasWindow)), name);
                button.Margin = new Thickness(0, 0, 6, 0);
                buttons.Children.Add(button);
            }
            text.Children.Add(buttons);
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        row.Child = grid;
        return row;
    }

    /// <summary>The line under a holder's name: what it is, or why there is nothing to press.</summary>
    internal static string Note(HolderProcess holder, bool hasWindow)
    {
        if (holder.Kind == HolderKind.ImpLab) return Lang.T("Imp Lab itself. Finish or cancel what it is doing with this file.", "إمب لاب نفسه. أنهِ أو ألغِ ما يفعله بهذا الملف.");
        if (holder.IsCritical) return Lang.T("Part of Windows. Restarting the PC frees the file.", "جزء من ويندوز. إعادة تشغيل الحاسوب تحرر الملف.");
        if (holder.Kind == HolderKind.Service)
            return Lang.T($"A Windows service{(holder.ServiceName is { } s ? $" ({s})" : "")}. Imp Lab can't stop a service without administrator rights.",
                $"خدمة ويندوز{(holder.ServiceName is { } s2 ? $" ({s2})" : "")}. لا يستطيع إمب لاب إيقاف خدمة دون صلاحيات المسؤول.");
        if (holder.Elevated) return Lang.T("Runs as administrator: close it from its own window.", "يعمل كمسؤول: أغلقه من نافذته.");
        if (holder.Kind == HolderKind.Explorer) return Lang.T("File Explorer, often its preview pane. Restarting Explorer frees the file; your folders reopen.", "مستكشف الملفات، غالبًا جزء المعاينة. إعادة تشغيله تحرر الملف.");
        if (!hasWindow) return Lang.T("Runs in the background, with no window to close.", "يعمل في الخلفية دون نافذة لإغلاقها.");
        return Lang.T("Close it to free the file. It may ask you to save first.", "أغلقه لتحرير الملف. قد يطلب منك الحفظ أولًا.");
    }

    private static (string Label, string Name, string Icon) Label(HolderAction action) => action switch
    {
        HolderAction.Show => (Lang.T("Show it", "إظهاره"), "Show it", "lap-window"),
        HolderAction.Close => (Lang.T("Close it", "إغلاقه"), "Close it", "close"),
        HolderAction.End => (Lang.T("End it", "إنهاؤه"), "End it", "lap-x"),
        HolderAction.RestartExplorer => (Lang.T("Restart Explorer", "إعادة تشغيل المستكشف"), "Restart Explorer", "lap-refresh"),
        _ => (Lang.T("Open Services", "فتح الخدمات"), "Open Services", "lap-system"),
    };

    private static Button Named(Button button, string name)
    {
        button.Tag = name;
        AutomationProperties.SetAutomationId(button, name);
        return button;
    }

    private async Task Act(HolderProcess holder, HolderAction action, bool confirmed)
    {
        switch (action)
        {
            case HolderAction.Show:
                if (!_ops.Show(holder)) Say(Lang.T($"{holder.Name} has no window to show.", $"لا توجد نافذة لـ {holder.Name}."));
                return;
            case HolderAction.OpenServices:
                _ops.OpenServices();
                return;
            case HolderAction.End when !confirmed:
                _confirming = holder.Pid;
                Build();
                return;
            case HolderAction.End:
                _confirming = null;
                if (!_ops.End(holder)) Say(Lang.T($"{holder.Name} could not be ended. It may have closed already, or it needs administrator rights.", $"تعذّر إنهاء {holder.Name}. ربما أُغلق، أو يحتاج صلاحيات المسؤول."));
                await Recheck();
                return;
            case HolderAction.RestartExplorer:
                Say(Lang.T("Restarting Explorer…", "جارٍ إعادة تشغيل المستكشف…"));
                await _ops.RestartExplorer(holder);
                await Recheck();
                return;
            case HolderAction.Close:
                if (!_ops.Close(holder)) { Say(Lang.T($"{holder.Name} could not be asked to close.", $"تعذّر طلب إغلاق {holder.Name}.")); return; }
                _closeTried.Add(holder.Pid);
                Say(Lang.T($"Asked {holder.Name} to close. If it asks to save, answer it there.", $"طُلب من {holder.Name} الإغلاق. إن طلب الحفظ فأجبه هناك."));
                // Give it time to close (or to ask about saving), then look again; End is offered after this.
                await Task.Delay(CloseGrace);
                await Recheck();
                return;
        }
    }

    /// <summary>Looks for holders again and rebuilds the card ("Free now" when there are none).</summary>
    internal async Task Recheck()
    {
        var paths = _paths;
        Reload(await Task.Run(() => _ops.Find(paths)));
    }

    /// <summary>Shows a fresh list of holders (what <see cref="Recheck"/> found).</summary>
    internal void Reload(IReadOnlyList<HolderProcess> holders)
    {
        _holders = holders;
        _windows.Clear();
        if (_holders.Count == 0) _status.Visibility = Visibility.Collapsed;
        Build();
    }

    private void Say(string text)
    {
        _status.Text = text;
        _status.Visibility = Visibility.Visible;
    }

    private static void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }
}
