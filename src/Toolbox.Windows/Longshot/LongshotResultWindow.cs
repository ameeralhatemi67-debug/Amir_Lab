using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Toolbox.Core.Settings;
using Toolbox.Windows.Home;
using Toolbox.Windows.Interop;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Longshot;

/// <summary>The finished long screenshot: preview, where it was saved, and what to do with it next.</summary>
internal sealed class LongshotResultWindow : GlassWindow
{
    private readonly BitmapSource _image;
    private readonly BitmapSource _original;
    private readonly string _path;
    private readonly LongshotSettings _quality;
    private bool _qualityChanged;
    private bool _exporting;
    private readonly TextBlock _sub = new() { TextWrapping = TextWrapping.Wrap };

    public LongshotResultWindow(BitmapSource image, BitmapSource preview, string path, bool copied, Action newCapture, bool fileToolboxOn,
        BitmapSource? original = null, LongshotSettings? settings = null)
    {
        _image = image;
        _original = original ?? image;
        _path = path;
        _quality = new LongshotSettings
        {
            Format = IOPath.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png",
            ImageJpegQuality = settings?.ImageJpegQuality ?? 92,
            ImageWidthPercent = settings?.ImageWidthPercent ?? 100,
            ImageHeightPercent = settings?.ImageHeightPercent ?? 0,
            ImageLimitWidth = settings?.ImageLimitWidth ?? 0,
        };
        Title = $"Longshot · {image.PixelWidth} × {image.PixelHeight}";
        Resizable = true;
        Width = 760;
        MinWidth = 560;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid { Margin = new Thickness(20, 14, 12, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 8, 10) };
        var close = new Button { Style = SettingsPage.Res("Toolbox.Button.Icon"), Content = SettingsPage.Icon("close", 12), ToolTip = Lang.T("Close (Esc)", "إغلاق (Esc)") };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = Lang.T("Long screenshot ready", "لقطة الشاشة الطويلة جاهزة"), Style = SettingsPage.Res("Text.Title"), FontSize = 17 });
        _sub.Style = SettingsPage.Res("Text.Caption");
        _sub.FontSize = 12;
        _sub.Text = CaptureQuality.Pixels(image.PixelWidth, image.PixelHeight) + "   ·   " + Lang.T($"saved as {IOPath.GetFileName(path)}", $"حُفظت باسم {IOPath.GetFileName(path)}")
            + (copied ? "   ·   " + Lang.T("copied, paste it anywhere with Ctrl+V", "نُسخت، الصقها في أي مكان بـ Ctrl+V") : "");
        titles.Children.Add(_sub);
        head.Children.Add(titles);
        MakeDragHandle(head);
        root.Children.Add(head);

        var picture = new Image { Source = preview, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var frame = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(8), Child = picture, Margin = new Thickness(0, 0, 8, 0) };
        frame.SetResourceReference(Border.BackgroundProperty, "Brush.Checker");
        var scroll = new ScrollViewer { Content = frame, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        // Shown at its real width when it fits, never wider than the window.
        double scale = ScreenGeometry.MonitorAt(ScreenGeometry.CursorPosition()).Scale;
        picture.MaxWidth = image.PixelWidth / scale;

        var bar = new WrapPanel { Margin = new Thickness(0, 14, 8, 0) };
        void Add(Button b) { b.Margin = new Thickness(0, 0, 6, 6); bar.Children.Add(b); }
        Add(SettingsPage.Button(Lang.T("New capture", "لقطة جديدة"), () => { Close(); newCapture(); }, accent: true));
        Add(SettingsPage.Button(Lang.T("Copy", "نسخ"), () => _ = Copy()));
        var blur = SettingsPage.Button(Lang.T("Blur…", "تمويه…"), () => { App.Actions.Editors?.OpenBlur(path, false, ScreenGeometry.CursorPosition()); Close(); });
        blur.ToolTip = Lang.T("Blur, pixelate or cover parts of it: click words, drag across text or areas. Saves a new copy.", "موّه أجزاء منها أو بكسِلها أو غطّها: انقر على الكلمات أو اسحب على النص أو المناطق. تُحفظ نسخة جديدة.");
        Add(blur);
        var personal = SettingsPage.Button(Lang.T("Hide personal info", "إخفاء المعلومات الشخصية"), () => { App.Actions.Editors?.OpenBlur(path, true, ScreenGeometry.CursorPosition()); Close(); });
        personal.ToolTip = Lang.T("Finds e-mails, phone numbers, card numbers, IBANs, IP addresses and keys in it, for you to check and hide.", "يبحث فيها عن البريد وأرقام الهواتف والبطاقات وIBAN وعناوين IP والمفاتيح لتراجعها وتخفيها.");
        Add(personal);
        if (fileToolboxOn) Add(SettingsPage.Button(Lang.T("Open in File Toolbox", "فتح في File Toolbox"), () => { Close(); App.ShowPalette([path]); }));
        Add(CaptureQuality.Picker(() => _quality, edit =>
        {
            edit(_quality);
            _qualityChanged = true;
            var (width, height) = ChosenSize();
            Say(Lang.T($"Next copy: {CaptureQuality.Pixels(width, height)} · {_quality.Format.ToUpperInvariant()} · use Save as… to export. The original stays.",
                $"النسخة التالية: {CaptureQuality.Pixels(width, height)} · {_quality.Format.ToUpperInvariant()} · استخدم «حفظ باسم…» للتصدير. يبقى الأصل كما هو.")
                + TallNote(height));
        }, video: false, () => new ResolutionSource(_original.PixelWidth, _original.PixelHeight, _original)));
        Add(SettingsPage.Button(Lang.T("Save as…", "حفظ باسم…"), () => _ = SaveAs()));
        Add(SettingsPage.Button(Lang.T("Open", "فتح"), () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })));
        Add(SettingsPage.Button(Lang.T("Show in folder", "إظهار في المجلد"), () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })));
        Add(SettingsPage.Button(Lang.T("Keep in Holder", "حفظ في الحافظة"), () => KeepInHolder()));
        Grid.SetRow(bar, 2);
        root.Children.Add(bar);

        var border = new Border { Child = root };
        border.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        Content = border;

        var work = ScreenGeometry.MonitorAt(ScreenGeometry.CursorPosition()).WorkArea;
        Height = Math.Min(work.Height / scale * 0.85, preview.PixelHeight / scale + 230);
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C) { _ = Copy(); e.Handled = true; }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) { _ = SaveAs(); e.Handled = true; }
        };
    }

    private (int Width, int Height) ChosenSize() =>
        CaptureQuality.Plan(_original.PixelWidth, _original.PixelHeight, _quality.ImageWidthPercent, _quality.ImageHeightPercent, _quality.ImageLimitWidth);

    private static string TallNote(int height) => height > CaptureQuality.TallImageLimit
        ? "  " + Lang.T("It is taller than 16 384 px: some viewers can't open it, so split it into parts.", "ارتفاعها أكثر من 16 384 بكسل: قد لا تفتحها بعض البرامج، لذا قسّمها إلى أجزاء.")
        : "";

    private async Task Copy()
    {
        try
        {
            var (width, height) = ChosenSize();
            var bitmap = _qualityChanged
                ? await LongshotOutput.OnStaThread(() => LongshotOutput.Resize(_original, width, height))
                : _image;
            Say(LongshotOutput.CopyToClipboard(bitmap) ? Lang.T("Copied. Paste it anywhere with Ctrl+V.", "تم النسخ. الصقها في أي مكان بـ Ctrl+V.") : Lang.T("The clipboard is busy. Try again in a moment.", "الحافظة مشغولة. حاول بعد لحظة."));
        }
        catch (Exception ex) { Say(Lang.T($"Couldn't copy the screenshot: {ex.Message}", $"تعذّر نسخ اللقطة: {ex.Message}")); }
    }

    private async Task SaveAs()
    {
        if (_exporting) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Lang.T("Save long screenshot", "حفظ لقطة الشاشة الطويلة"),
            InitialDirectory = IOPath.GetDirectoryName(_path),
            FileName = IOPath.GetFileNameWithoutExtension(_path) + Lang.T(" Copy", " نسخة"),
            Filter = Lang.T("PNG image|*.png|JPEG image|*.jpg", "صورة PNG|*.png|صورة JPEG|*.jpg"),
            FilterIndex = _quality.Format == "jpg" ? 2 : 1,
        };
        if (dialog.ShowDialog(this) != true) return;
        if (string.Equals(IOPath.GetFullPath(dialog.FileName), IOPath.GetFullPath(_path), StringComparison.OrdinalIgnoreCase))
        {
            Say(Lang.T("Choose a new name for the copy.", "اختر اسمًا جديدًا للنسخة."));
            return;
        }
        var (width, height) = ChosenSize();
        int jpegQuality = _quality.ImageJpegQuality;
        bool useQuality = _qualityChanged;
        _exporting = true;
        try
        {
            await LongshotOutput.OnStaThread(() =>
            {
                var bitmap = useQuality ? LongshotOutput.Resize(_original, width, height) : _image;
                LongshotOutput.Save(bitmap, dialog.FileName, jpegQuality, overwrite: true);
                return true;
            });
            Say(Lang.T($"Saved to {dialog.FileName}", $"حُفظت في {dialog.FileName}") + TallNote(height));
        }
        catch (Exception ex)
        {
            Say(Lang.T($"Couldn't save there: {ex.Message}", $"تعذّر الحفظ هناك: {ex.Message}"));
        }
        finally { _exporting = false; }
    }

    /// <summary>Puts the saved screenshot into the File Holder.</summary>
    internal void KeepInHolder()
    {
        if (!File.Exists(_path)) { Say(Lang.T("The file is no longer there.", "الملف لم يعد موجودًا.")); return; }
        Holder.HolderService.Keep([_path]);
    }

    private void Say(string text) => _sub.Text = text;
}
