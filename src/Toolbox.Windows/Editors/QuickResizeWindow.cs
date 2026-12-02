using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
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
    /// <summary>The quick sizes, in bytes.</summary>
    internal static readonly long[] PresetSizes = [500L << 10, 1L << 20, 2L << 20, 5L << 20, 10L << 20, 25L << 20];

    private readonly string[] _files;
    private readonly OutputPolicy _policy;
    private readonly TextBox _amount = new() { Width = 90, FlowDirection = FlowDirection.LeftToRight };
    private readonly ComboBox _unit = new() { Items = { "KB", "MB", "GB" }, Width = 70, Margin = new Thickness(6, 0, 0, 0) };
    private readonly CheckBox _zip = new() { IsChecked = true, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _results = new();
    private readonly List<Button> _presets = [];
    private readonly List<string> _outputs = [];
    private readonly ProgressBar _bar = new() { Height = 6, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _progressText = new() { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _make;
    private readonly Button _cancel;
    private readonly Button _showAll;
    private CancellationTokenSource? _cts;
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
        SetAmount(defaultBytes);
        _amount.Style = SettingsPage.Res("Lap.TextBox");
        AutomationProperties.SetName(_amount, Lang.T("Maximum file size", "الحد الأقصى لحجم الملف"));
        AutomationProperties.SetName(_unit, Lang.T("Size unit", "وحدة الحجم"));
        root.Children.Add(new TextBlock { Text = Lang.T("Maximum size per copy", "الحد الأقصى لكل نسخة"), Margin = new Thickness(0, 0, 0, 4) });
        var size = new StackPanel { Orientation = Orientation.Horizontal };
        size.Children.Add(_amount);
        size.Children.Add(_unit);
        root.Children.Add(size);

        var presets = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (long bytes in PresetSizes)
        {
            var preset = SettingsPage.Button(Bytes.Format(bytes), () => SetAmount(bytes), ghost: true);
            preset.Margin = new Thickness(0, 0, 4, 4);
            AutomationProperties.SetName(preset, Lang.T($"Limit {Bytes.Format(bytes)}", $"الحد {Bytes.Format(bytes)}"));
            _presets.Add(preset);
            presets.Children.Add(preset);
        }
        root.Children.Add(presets);

        _zip.Content = Lang.T("Use ZIP if it makes a smaller copy", "استخدم ZIP إذا كان يجعل النسخة أصغر");
        root.Children.Add(_zip);
        root.Children.Add(new TextBlock
        {
            Text = Lang.T("ZIP preserves the original contents and is useful for text and other files that can’t be reduced in place.",
                "يحفظ ZIP المحتوى الأصلي ويفيد مع النصوص والملفات التي لا يمكن تصغيرها بصيغتها الأصلية."),
            Style = SettingsPage.Res("Lap.Help"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4),
        });
        root.Children.Add(_bar);
        root.Children.Add(_progressText);
        root.Children.Add(new ScrollViewer { Content = _results, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) });

        _make = SettingsPage.Button(Lang.T("Make resized copies", "إنشاء نسخ بالحجم الجديد"), () => _ = MakeCopies(), accent: true);
        _make.IsDefault = true;
        _cancel = SettingsPage.Button(Lang.T("Cancel", "إلغاء"), Cancel, ghost: true);
        _cancel.Visibility = Visibility.Collapsed;
        _showAll = SettingsPage.Button(Lang.T("Show all", "إظهار الكل"), ShowAll, ghost: true);
        _showAll.Visibility = Visibility.Collapsed;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        actions.Children.Add(_showAll);
        actions.Children.Add(_cancel);
        actions.Children.Add(_make);
        root.Children.Add(actions);
        Content = root;
        Closing += (_, e) =>
        {
            if (!_working) return;
            e.Cancel = true;
            Cancel();
        };
        Loaded += (_, _) => { _amount.Focus(); _amount.SelectAll(); };
    }

    private long Multiplier => 1L << (10 * (_unit.SelectedIndex + 1));

    /// <summary>The amount box as it reads now (for tests).</summary>
    internal string AmountText => _amount.Text;

    internal string UnitText => (string)_unit.SelectedItem;

    internal IReadOnlyList<Button> PresetButtons => _presets;

    internal ProgressBar Progress => _bar;

    internal bool IsWorking => _working;

    private void SetAmount(long bytes)
    {
        _unit.SelectedIndex = bytes >= 1L << 30 ? 2 : bytes >= 1L << 20 ? 1 : 0;
        _amount.Text = ((double)bytes / Multiplier).ToString("0.##", CultureInfo.CurrentCulture);
    }

    private static long Size(string file)
    {
        try { return new FileInfo(file).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    private void Cancel()
    {
        if (_cts is null || _cts.IsCancellationRequested) return;
        _cts.Cancel();
        _cancel.IsEnabled = false;
        _progressText.Text = Lang.T("Stopping…", "جارٍ الإيقاف…");
    }

    private void ShowAll()
    {
        foreach (var group in _outputs.GroupBy(o => IOPath.GetDirectoryName(o) ?? "", StringComparer.OrdinalIgnoreCase))
            Reveal(group.First());
    }

    private static void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private async Task MakeCopies()
    {
        if (_working) return;
        _results.Children.Clear();
        _outputs.Clear();
        _showAll.Visibility = Visibility.Collapsed;
        if (!decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) ||
            amount < 1m / Multiplier || amount > long.MaxValue / (decimal)Multiplier)
        {
            Result(Lang.T("Enter a positive size.", "أدخل حجمًا أكبر من صفر."));
            return;
        }
        long target = (long)(amount * Multiplier);
        _working = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        SetBusy(true);
        bool zip = _zip.IsChecked == true;
        int done = 0;
        try
        {
            foreach (var file in _files)
            {
                if (token.IsCancellationRequested) break;
                int index = done;
                string name = IOPath.GetFileName(file);
                var status = Result(Lang.T($"Resizing {name}…", $"جارٍ تغيير حجم {name}…"));
                _progressText.Text = _files.Length > 1
                    ? Lang.T($"File {index + 1} of {_files.Length}", $"الملف {index + 1} من {_files.Length}")
                    : Lang.T("Working…", "جارٍ العمل…");
                _bar.IsIndeterminate = true;
                var progress = new Progress<double>(p =>
                {
                    _bar.IsIndeterminate = false;
                    _bar.Value = Math.Clamp((index + p) / _files.Length, 0, 1);
                });
                try
                {
                    var result = await FileSizeCopy.Make(file, target, zip, _policy, progress, token);
                    status.Text = $"{IOPath.GetFileName(result.Path)}\n{Outcome(result, target)}";
                    _outputs.Add(result.Path);
                    var show = SettingsPage.Button(Lang.T("Show in folder", "إظهار في المجلد"), () => Reveal(result.Path), ghost: true);
                    show.HorizontalAlignment = HorizontalAlignment.Left;
                    _results.Children.Add(show);
                }
                catch (OperationCanceledException)
                {
                    status.Text = $"{name}\n{Lang.T("Cancelled · nothing was saved for this file", "أُلغي · لم يُحفظ شيء لهذا الملف")}";
                }
                catch (Exception ex) { status.Text = $"{name}\n{Lang.T("Couldn't resize", "تعذّر تغيير الحجم")} · {ex.Message}"; }
                done++;
                _bar.IsIndeterminate = false;
                _bar.Value = (double)done / _files.Length;
            }
            if (token.IsCancellationRequested && done < _files.Length)
                Result(Lang.T($"Stopped · {_files.Length - done} file(s) not done.", $"تم الإيقاف · لم يُنجز {_files.Length - done} ملف."));
        }
        finally
        {
            _working = false;
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            _showAll.Visibility = _outputs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void SetBusy(bool busy)
    {
        _make.IsEnabled = _amount.IsEnabled = _unit.IsEnabled = _zip.IsEnabled = !busy;
        foreach (var preset in _presets) preset.IsEnabled = !busy;
        _cancel.IsEnabled = busy;
        _cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = _progressText.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (busy) _bar.Value = 0;
    }

    /// <summary>"Target met · 4.8 MB → 1.9 MB", or "Smaller, still over target · 9 MB → 3.1 MB · Signed PDFs are kept unchanged".</summary>
    internal static string Outcome(SizeCopyResult result, long target)
    {
        string verdict = result.Size <= target ? Lang.T("Target met", "تم بلوغ الحجم المطلوب")
            : result.Size < result.Original ? Lang.T("Smaller, still over target", "أصغر لكنه فوق الحد")
            : Lang.T("Not smaller, target missed", "لم يصغر ولم يتحقق الحد");
        string text = $"{verdict} · {Bytes.Format(result.Original)} → {Bytes.Format(result.Size)}";
        if (!string.IsNullOrWhiteSpace(result.Note)) text += " · " + NoteText(result.Note);
        return text;
    }

    /// <summary>The note in the current language (the processing layers write English; the common ones have an Arabic form).</summary>
    internal static string NoteText(string note)
    {
        if (!Lang.IsArabic) return note;
        return string.Join(" · ", note.Split(" · ").Select(ArabicPart));
    }

    private static readonly (string Pattern, string Arabic)[] ArabicNotes =
    [
        (@"^Already under the limit.*$", "الملف ضمن الحد أصلًا فنُسخ كما هو"),
        (@"^Saved as ZIP.*$", "حُفظ بصيغة ZIP مع بقاء المحتوى كما هو"),
        (@"^Saved as PNG.*$", "حُفظ بصيغة PNG لأنها أصغر بكثير من BMP"),
        (@"^Saved as JPG: HEIC.*$", "حُفظ بصيغة JPG لأن HEIC لا يمكن كتابته هنا"),
        (@"^Saved as MP4$", "حُفظ بصيغة MP4"),
        (@"^Saved as (M4A|MP3) at (\d+) kbps, the lowest quality allowed$", "حُفظ بصيغة $1 بمعدل $2 كيلوبت/ث وهو أدنى جودة مسموحة"),
        (@"^Saved as (M4A|MP3) at (\d+) kbps$", "حُفظ بصيغة $1 بمعدل $2 كيلوبت/ث"),
        (@"^Quality (\d+)$", "الجودة $1"),
        (@"^Resized to (\d+) × (\d+) px$", "غُيّر الحجم إلى $1 × $2 بكسل"),
        (@"^Colours reduced a lot$", "خُفّضت الألوان كثيرًا"),
        (@"^Colours reduced$", "خُفّضت الألوان"),
        (@"^Maximum PNG compression$", "أقصى ضغط لـ PNG"),
        (@"^Deflate compression$", "ضغط Deflate"),
        (@"^JPEG inside the TIFF \(quality (\d+)\)$", "ضغط JPEG داخل TIFF (الجودة $1)"),
        (@"^Re-saved with tighter GIF compression$", "أُعيد حفظه بضغط GIF أشد"),
        (@"^Frames compared and trimmed$", "قُورنت الإطارات وقُصّت"),
        (@"^Fewer colours$", "ألوان أقل"),
        (@"^Far fewer colours$", "ألوان أقل بكثير"),
        (@"^Very few colours$", "ألوان قليلة جدًا"),
        (@"^animation kept$", "بقيت الحركة"),
        (@"^sound kept$", "بقي الصوت"),
        (@"^no sound in the original$", "لا صوت في الأصل"),
        (@"^this is as small as it gets without ruining the picture$", "هذا أصغر ما يمكن دون إفساد الصورة"),
        (@"^Windows can't decode this video here$", "لا يستطيع ويندوز فك ترميز هذا الفيديو هنا"),
        (@"^Windows can't decode this audio here\.?$", "لا يستطيع ويندوز فك ترميز هذا الصوت هنا"),
        (@"^Signed PDFs are kept unchanged\.?$", "ملفات PDF الموقّعة تبقى دون تغيير"),
        (@"^The original size was kept$", "بقي الحجم الأصلي"),
        (@"^It was already about as small as this type can be.*$", "هو أصلًا بأصغر ما يمكن لهذا النوع فبقي الحجم الأصلي"),
        (@"^This file type can't be reduced in place\.?$", "لا يمكن تصغير هذا النوع بصيغته الأصلية"),
    ];

    private static string ArabicPart(string part)
    {
        foreach (var (pattern, arabic) in ArabicNotes)
        {
            var match = Regex.Match(part, pattern);
            if (match.Success) return match.Result(arabic);
        }
        return part;
    }

    private TextBlock Result(string text)
    {
        var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 3) };
        _results.Children.Add(line);
        return line;
    }
}
