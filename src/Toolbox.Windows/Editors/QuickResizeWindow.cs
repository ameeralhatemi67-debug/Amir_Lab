using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Toolbox.Core;
using Toolbox.Core.Output;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Editors;

internal sealed class QuickResizeWindow : GlassWindow
{
    private readonly string[] _files;
    private readonly OutputPolicy _policy;
    private readonly TextBox _amount = new() { Width = 90, FlowDirection = FlowDirection.LeftToRight };
    private readonly ComboBox _unit = new() { Items = { "KB", "MB", "GB" }, Width = 70, Margin = new Thickness(6, 0, 0, 0) };
    private readonly CheckBox _zip = new() { IsChecked = true, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _results = new();
    private readonly Button _make;
    private bool _working;

    public QuickResizeWindow(string[] files, OutputPolicy policy, Native.POINT? anchor)
    {
        _files = files;
        _policy = policy;
        Title = Lang.T("Resize file", "تغيير حجم الملف");
        Width = 485;
        SizeToContent = SizeToContent.Height;
        if (anchor is { } point) PlaceNear(point, -75);
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(20), FlowDirection = Lang.Flow };
        var header = new DockPanel { Background = System.Windows.Media.Brushes.Transparent };
        var close = SettingsPage.Button(Lang.T("Close", "إغلاق"), Close, ghost: true);
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock { Text = Title, Style = SettingsPage.Res("Text.Title") });
        MakeDragHandle(header);
        root.Children.Add(header);
        string summary = files.Length == 1 ? $"{IOPath.GetFileName(files[0])} · {Bytes.Format(Size(files[0]))}"
            : Lang.T($"{files.Length} files · limit applies to each copy", $"{files.Length} ملفات · الحد لكل نسخة");
        root.Children.Add(new TextBlock { Text = summary, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 14) });

        long defaultBytes = Math.Max(1024, (long)(files.Max(Size) * 0.75));
        _unit.SelectedIndex = defaultBytes >= 1L << 30 ? 2 : defaultBytes >= 1L << 20 ? 1 : 0;
        _amount.Text = ((double)defaultBytes / Multiplier).ToString("0.##", CultureInfo.CurrentCulture);
        _amount.Style = SettingsPage.Res("Lap.TextBox");
        AutomationProperties.SetName(_amount, Lang.T("Maximum file size", "الحد الأقصى لحجم الملف"));
        AutomationProperties.SetName(_unit, Lang.T("Size unit", "وحدة الحجم"));
        root.Children.Add(new TextBlock { Text = Lang.T("Maximum size per copy", "الحد الأقصى لكل نسخة"), Margin = new Thickness(0, 0, 0, 4) });
        var size = new StackPanel { Orientation = Orientation.Horizontal };
        size.Children.Add(_amount);
        size.Children.Add(_unit);
        root.Children.Add(size);
        _zip.Content = Lang.T("Use ZIP if it makes a smaller copy", "استخدم ZIP إذا كان يجعل النسخة أصغر");
        root.Children.Add(_zip);
        root.Children.Add(new TextBlock
        {
            Text = Lang.T("ZIP preserves the original contents and is useful for text and other files that can’t be reduced in place.",
                "يحفظ ZIP المحتوى الأصلي ويفيد مع النصوص والملفات التي لا يمكن تصغيرها بصيغتها الأصلية."),
            Style = SettingsPage.Res("Lap.Help"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10),
        });
        root.Children.Add(new ScrollViewer { Content = _results, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _make = SettingsPage.Button(Lang.T("Make resized copies", "إنشاء نسخ بالحجم الجديد"), () => _ = MakeCopies(), accent: true);
        _make.IsDefault = true;
        _make.HorizontalAlignment = HorizontalAlignment.Right;
        _make.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(_make);
        Content = root;
        Closing += (_, e) => e.Cancel = _working;
        Loaded += (_, _) => { _amount.Focus(); _amount.SelectAll(); };
    }

    private long Multiplier => 1L << (10 * (_unit.SelectedIndex + 1));

    private static long Size(string file)
    {
        try { return new FileInfo(file).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    private async Task MakeCopies()
    {
        if (_working) return;
        _results.Children.Clear();
        if (!decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) ||
            amount < 1m / Multiplier || amount > long.MaxValue / (decimal)Multiplier)
        {
            Result(Lang.T("Enter a positive size.", "أدخل حجمًا أكبر من صفر."));
            return;
        }
        long target = (long)(amount * Multiplier);
        _working = true;
        _make.IsEnabled = _amount.IsEnabled = _unit.IsEnabled = _zip.IsEnabled = false;
        bool zip = _zip.IsChecked == true;
        try
        {
            foreach (var file in _files)
            {
                var status = Result(Lang.T($"Resizing {IOPath.GetFileName(file)}…", $"جارٍ تغيير حجم {IOPath.GetFileName(file)}…"));
                try
                {
                    var result = await FileSizeCopy.Make(file, target, zip, _policy);
                    string outcome = result.Size <= target ? Lang.T("Target met", "تم بلوغ الحجم المطلوب") :
                        result.Size < result.Original ? Lang.T("Smaller copy, still over target", "نسخة أصغر لكنها فوق الحد") :
                        Lang.T("Original size kept, target missed", "بقي الحجم الأصلي ولم يتحقق الحد");
                    status.Text = $"{IOPath.GetFileName(result.Path)} · {Bytes.Format(result.Original)} → {Bytes.Format(result.Size)} · {outcome}";
                    var show = SettingsPage.Button(Lang.T("Show in folder", "إظهار في المجلد"), () =>
                        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{result.Path}\"") { UseShellExecute = true }), ghost: true);
                    show.HorizontalAlignment = HorizontalAlignment.Left;
                    _results.Children.Add(show);
                }
                catch (Exception ex) { status.Text = $"{IOPath.GetFileName(file)} · {ex.Message}"; }
            }
        }
        finally
        {
            _working = false;
            _make.IsEnabled = _amount.IsEnabled = _unit.IsEnabled = _zip.IsEnabled = true;
        }
    }

    private TextBlock Result(string text)
    {
        var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 3) };
        _results.Children.Add(line);
        return line;
    }
}
