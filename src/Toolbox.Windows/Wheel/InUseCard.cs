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
internal sealed class InUseCard : GlassWindow
{
    /// <summary>How long after Close the card waits before it offers End.</summary>
    internal static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(3);

    private readonly IReadOnlyList<string> _paths;
    private readonly HolderOps _ops;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _headline = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly StackPanel _footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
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
        Width = 430;
        SizeToContent = SizeToContent.Height;
        Topmost = true;
        if (anchor is { } point) PlaceNear(point, -60);
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(18), FlowDirection = Lang.Flow };
        var header = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 10) };
        var close = SettingsPage.Button(Lang.T("Close", "إغلاق"), Close, ghost: true);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        var lockIcon = new Path { Data = Icons.Get("lap-lock"), Stroke = new SolidColorBrush(RadialMenu.InUseAmber), StrokeThickness = 1.8, Width = 18, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(lockIcon);
        header.Children.Add(new TextBlock { Text = Title, Style = SettingsPage.Res("Text.Title"), VerticalAlignment = VerticalAlignment.Center });
        MakeDragHandle(header);
        root.Children.Add(header);
        root.Children.Add(_headline);
        root.Children.Add(_rows);
        root.Children.Add(_status);
        root.Children.Add(_footer);
        Content = root;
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
        if (_holders.Count == 0)
        {
            _headline.Text = Lang.T($"{FileName} is free now", $"{FileName} متاح الآن");
            _headline.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Success");
            _rows.Children.Add(new TextBlock { Text = Lang.T("No program has it open. You can move, rename or delete it.", "لا يوجد برنامج يفتحه. يمكنك نقله أو إعادة تسميته أو حذفه."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Style = SettingsPage.Res("Lap.Help") });
            if (_paths.FirstOrDefault(File.Exists) is { } first)
                _footer.Children.Add(SettingsPage.Button(Lang.T("Show in folder", "إظهار في المجلد"), () => Reveal(first), accent: true));
            return;
        }
        _headline.ClearValue(TextBlock.ForegroundProperty);
        _headline.Text = _holders.Count == 1
            ? Lang.T($"{FileName} is open in {_holders[0].Name}", $"{FileName} مفتوح في {_holders[0].Name}")
            : Lang.T($"{FileName} is open in {_holders.Count} programs", $"{FileName} مفتوح في {_holders.Count} برامج");
        foreach (var holder in _holders) _rows.Children.Add(Row(holder));
        _footer.Children.Add(SettingsPage.Button(Lang.T("Check again", "تحقق مرة أخرى"), () => _ = Recheck(), ghost: true));
    }

    private FrameworkElement Row(HolderProcess holder)
    {
        bool hasWindow = _windows.TryGetValue(holder.Pid, out var known) ? known : _windows[holder.Pid] = _ops.HasWindow(holder);
        var actions = HolderChoices.For(holder, hasWindow, _closeTried.Contains(holder.Pid));

        var row = new Border { Tag = holder.Pid, Padding = new Thickness(10), Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        row.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        row.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = holder.ImagePath is { } exe ? _ops.Icon(exe) : null;
        FrameworkElement picture = icon is not null
            ? new Image { Source = icon, Width = 28, Height = 28 }
            : new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Child = new TextBlock { Text = holder.Name[..1].ToUpperInvariant(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold } };
        if (picture is Border letter) letter.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        picture.Margin = new Thickness(0, 0, 10, 0);
        picture.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(picture);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = holder.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = Note(holder, hasWindow), Style = SettingsPage.Res("Lap.Help"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

        if (_confirming == holder.Pid)
        {
            text.Children.Add(new TextBlock
            {
                Text = Lang.T($"Unsaved work in {holder.Name} will be lost.", $"سيضيع العمل غير المحفوظ في {holder.Name}."),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontWeight = FontWeights.SemiBold,
            });
            var confirm = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            confirm.Children.Add(Named(SettingsPage.Button(Lang.T("End now", "إنهاء الآن"), () => _ = Act(holder, HolderAction.End, confirmed: true), accent: true), "End now"));
            confirm.Children.Add(Named(SettingsPage.Button(Lang.T("Keep it", "إبقاؤه"), () => { _confirming = null; Build(); }, ghost: true), "Keep it"));
            text.Children.Add(confirm);
        }
        else if (actions.Count > 0)
        {
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var action in actions)
            {
                var (label, name) = Label(action);
                var button = Named(SettingsPage.Button(label, () => _ = Act(holder, action, confirmed: false), accent: action == HolderAction.Close || (action == HolderAction.End && !hasWindow), ghost: action == HolderAction.Show), name);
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

    private static (string Label, string Name) Label(HolderAction action) => action switch
    {
        HolderAction.Show => (Lang.T("Show it", "إظهاره"), "Show it"),
        HolderAction.Close => (Lang.T("Close it", "إغلاقه"), "Close it"),
        HolderAction.End => (Lang.T("End it", "إنهاؤه"), "End it"),
        HolderAction.RestartExplorer => (Lang.T("Restart Explorer", "إعادة تشغيل المستكشف"), "Restart Explorer"),
        _ => (Lang.T("Open Services", "فتح الخدمات"), "Open Services"),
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
