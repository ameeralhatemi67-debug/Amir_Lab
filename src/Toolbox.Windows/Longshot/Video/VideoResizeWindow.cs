using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Toolbox.Core.Diagnostics;
using Toolbox.Processing.Studio;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Longshot.Video;

internal sealed class VideoResizeWindow : GlassWindow
{
    private readonly string _path;
    private readonly TextBox _width = Dimension(Lang.T("Width in pixels", "العرض بالبكسل"));
    private readonly TextBox _height = Dimension(Lang.T("Height in pixels", "الارتفاع بالبكسل"));
    private readonly TextBox _limit = Dimension(Lang.T("Limit width in pixels", "حد العرض بالبكسل"));
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _save;
    private VideoFileInfo? _source;
    private (int Width, int Height) _size;
    private int _quality = 100;
    private bool _saving;

    public VideoResizeWindow(string path, Native.POINT? anchor, string? title = null)
    {
        _path = path;
        Title = title ?? Lang.T("Resize video", "تغيير حجم الفيديو");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        if (anchor is { } a) PlaceNear(a, -80);
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(20), FlowDirection = Lang.Flow };
        var close = SettingsPage.Button(Lang.T("Close", "إغلاق"), Close, ghost: true);
        var header = Row(Title, close);
        header.Background = System.Windows.Media.Brushes.Transparent;
        MakeDragHandle(header);
        root.Children.Add(header);
        root.Children.Add(new TextBlock { Text = IOPath.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 14) });
        var presets = SettingsPage.Choice(["original", "1080", "720", "480"], "", choice =>
        {
            // A video is only ever made smaller here: a height of 1080 keeps the proportions.
            _width.Text = "";
            _height.Text = choice == "original" || _source is null || int.Parse(choice, CultureInfo.InvariantCulture) >= _source.Height
                ? "" : choice;
        }, choice => choice == "original" ? Lang.T("Original", "الأصلي") : choice + "p");
        root.Children.Add(Row(Lang.T("Resolution", "الدقة"), presets));
        root.Children.Add(Row(Lang.T("Width (px)", "العرض (بكسل)"), _width));
        root.Children.Add(Row(Lang.T("Height (px)", "الارتفاع (بكسل)"), _height));
        root.Children.Add(Row(Lang.T("Limit width (px)", "حد العرض (بكسل)"), _limit));
        var quality = SettingsPage.Choice(["small", "balanced", "sharp"], "balanced",
            choice => { _quality = choice switch { "small" => 50, "sharp" => 175, _ => 100 }; RefreshSize(); },
            choice => choice switch
            {
                "small" => Lang.T("Smaller file", "ملف أصغر"),
                "sharp" => Lang.T("Sharper", "أوضح"),
                _ => Lang.T("Balanced", "متوازنة"),
            });
        root.Children.Add(Row(Lang.T("Quality", "الجودة"), quality));
        root.Children.Add(new TextBlock
        {
            Text = Lang.T("Leave one field blank to keep proportions. MP4 uses even pixel dimensions.",
                "اترك حقلًا فارغًا للحفاظ على التناسب. يستخدم MP4 أبعادًا زوجية بالبكسل."),
            Style = SettingsPage.Res("Lap.Help"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8),
        });
        _status.Text = Lang.T("Opening video…", "جارٍ فتح الفيديو…");
        root.Children.Add(_status);
        _save = SettingsPage.Button(Lang.T("Save resized copy…", "حفظ نسخة بالحجم الجديد…"), () => _ = Save(), accent: true);
        _save.IsEnabled = false;
        _save.Margin = new Thickness(0, 12, 0, 0);
        _save.HorizontalAlignment = HorizontalAlignment.Right;
        root.Children.Add(_save);
        Content = root;
        _width.TextChanged += (_, _) => RefreshSize();
        _height.TextChanged += (_, _) => RefreshSize();
        _limit.TextChanged += (_, _) => RefreshSize();
        Loaded += async (_, _) =>
        {
            try
            {
                _source = await VideoFiles.DescribeAsync(path);
                RefreshSize();
            }
            catch (Exception ex)
            {
                Log.Error("Video resize could not open the file", ex);
                _status.Text = Lang.T($"The video couldn't be opened: {ex.Message}", $"تعذّر فتح الفيديو: {ex.Message}");
            }
        };
    }

    private static TextBox Dimension(string name)
    {
        var box = new TextBox { Width = 98, Style = SettingsPage.Res("Lap.TextBox"), FlowDirection = FlowDirection.LeftToRight };
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static DockPanel Row(string label, FrameworkElement value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void RefreshSize()
    {
        if (_source is not { } source || _saving) return;
        static bool ReadSize(TextBox box, out int value)
        {
            value = 0;
            return string.IsNullOrWhiteSpace(box.Text) ||
                (int.TryParse(box.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 2);
        }
        _save.IsEnabled = false;
        if (!ReadSize(_width, out int width) || !ReadSize(_height, out int height))
        {
            _status.Text = Lang.T("Enter a whole number of at least 2 pixels.", "أدخل عددًا صحيحًا لا يقل عن بكسلين.");
            return;
        }
        var size = new ExportSettings { Width = width, Height = height }.ResizeDimensions(source.Width, source.Height);
        double fit = int.TryParse(_limit.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int limit) && limit >= 64 && size.Width > limit
            ? (double)limit / size.Width : 1;
        _size = (Math.Max(2, (int)Math.Round(size.Width * fit) & ~1), Math.Max(2, (int)Math.Round(size.Height * fit) & ~1));
        if (_size.Width > 4096 || _size.Height > 4096 || (long)_size.Width * _size.Height > 4096L * 2304)
        {
            _status.Text = Lang.T("Choose a smaller output size. The limit is 4,096 px per side and 9.4 megapixels.", "اختر حجم إخراج أصغر. الحد هو 4,096 بكسل لكل جانب و9.4 ميغابكسل.");
            return;
        }
        double fps = source.FrameRateNumerator > 0 ? (double)source.FrameRateNumerator / Math.Max(1, source.FrameRateDenominator) : 30;
        string weight = CaptureQuality.Bytes(CaptureQuality.EstimateVideoBytes(_size.Width, _size.Height, fps, _quality, source.Duration));
        _status.Text = Lang.T($"Original {CaptureQuality.Pixels(source.Width, source.Height)} · Output {CaptureQuality.Pixels(_size.Width, _size.Height)} · about {weight}",
            $"الأصلي {CaptureQuality.Pixels(source.Width, source.Height)} · الإخراج {CaptureQuality.Pixels(_size.Width, _size.Height)} · ≈ {weight}");
        _save.IsEnabled = true;
    }

    private async Task Save()
    {
        if (_saving || _source is not { } source) return;
        var suggestion = VideoFiles.Beside(_path, " Resized", ".mp4");
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Title, Filter = "MP4|*.mp4", DefaultExt = ".mp4",
            InitialDirectory = IOPath.GetDirectoryName(suggestion), FileName = IOPath.GetFileName(suggestion),
            OverwritePrompt = false,
        };
        if (dialog.ShowDialog(this) != true) return;
        if (File.Exists(dialog.FileName))
        {
            _status.Text = Lang.T("Choose a new file name.", "اختر اسم ملف جديدًا.");
            return;
        }
        _saving = true;
        _save.IsEnabled = _width.IsEnabled = _height.IsEnabled = _limit.IsEnabled = false;
        try
        {
            _status.Text = Lang.T("Saving…", "جارٍ الحفظ…");
            await VideoFiles.ResizeAsync(_path, source, _size.Width, _size.Height, _quality, dialog.FileName,
                new Progress<double>(p =>
                {
                    if (_saving) _status.Text = Lang.T($"Saving… {p:P0}", $"جارٍ الحفظ… {p:P0}");
                }));
            _status.Text = Lang.T($"Saved {IOPath.GetFileName(dialog.FileName)}.", $"حُفظ {IOPath.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            Log.Error("Video resize failed", ex);
            _status.Text = Lang.T($"The resized copy couldn't be saved: {ex.Message}", $"تعذّر حفظ النسخة بالحجم الجديد: {ex.Message}");
        }
        finally
        {
            _saving = false;
            _save.IsEnabled = _width.IsEnabled = _height.IsEnabled = _limit.IsEnabled = true;
        }
    }
}
