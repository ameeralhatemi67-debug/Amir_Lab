using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Toolbox.Core.Settings;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Longshot;

/// <summary>
/// The one resolution control, shown as a glass flyout from the Quality button: a size step, a shape
/// (keep proportions, or shrink the height more), an optional width limit, and a live read-out of the
/// output size and weight. Pictures also choose PNG or JPG; videos choose the MP4 quality.
/// </summary>
internal sealed class ResolutionPanel : Border
{
    private readonly bool _video;
    private readonly ResolutionSource? _source;
    private readonly Action<Action<LongshotSettings>> _save;
    private readonly TextBlock _readout = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warning = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly List<Action> _sync = [];
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private FrameworkElement? _shapeRow;
    private FrameworkElement? _jpegRow;
    private int _percent;
    private int _shape;
    private string _format;
    private int _jpeg;
    private int _bitrate;
    private int _limit;
    private int _version;
    private bool _syncing;

    public ResolutionPanel(LongshotSettings settings, Action<Action<LongshotSettings>> save, bool video, ResolutionSource? source)
    {
        _video = video;
        _source = source;
        _save = save;
        _percent = video ? settings.VideoWidthPercent : settings.ImageWidthPercent;
        _shape = video ? settings.VideoHeightPercent : settings.ImageHeightPercent;
        _format = settings.Format == "jpg" ? "jpg" : "png";
        _jpeg = settings.ImageJpegQuality;
        _bitrate = settings.VideoBitratePercent;
        _limit = video ? settings.VideoLimitWidth : settings.ImageLimitWidth;
        if (_shape is not (0 or CaptureQuality.ShrinkHeightMore))
        {
            // An old two-scale choice: this control has one scale and two shapes.
            _shape = 0;
            Save(s => { if (video) s.VideoHeightPercent = 0; else s.ImageHeightPercent = 0; });
        }

        FlowDirection = Lang.Flow;
        Width = 440;
        Margin = new Thickness(10);
        Padding = new Thickness(16, 14, 16, 14);
        CornerRadius = new CornerRadius(14);
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "Brush.SurfaceSolid");
        SetResourceReference(BorderBrushProperty, "Brush.BorderStrong");
        Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.28, Direction = 270 };

        var stack = new StackPanel();
        stack.Children.Add(Label(Lang.T("Resolution", "الدقة")));
        _readout.FlowDirection = FlowDirection.LeftToRight;
        _readout.HorizontalAlignment = Lang.IsArabic ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _readout.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        _readout.Margin = new Thickness(0, 2, 0, 2);
        stack.Children.Add(_readout);
        _note.Style = SettingsPage.Res("Lap.Help");
        stack.Children.Add(_note);
        _warning.Style = SettingsPage.Res("Lap.Help");
        _warning.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        _warning.FontWeight = FontWeights.SemiBold;
        _warning.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(_warning);

        // Size: presets for a video, then the steps.
        if (_video && _source is { } known)
        {
            var presets = new List<(string Label, int Value)> { (Lang.T("Original", "الأصلي"), 100) };
            foreach (int lines in new[] { 1080, 720, 480 })
            {
                int p = CaptureQuality.PercentForHeight(known.Height, lines);
                if (p > 0) presets.Add(($"{lines}p", p));
            }
            stack.Children.Add(Space(Segments(presets, () => _percent, p => SetPercent(p)), 10));
        }
        var steps = (_video ? CaptureQuality.VideoSteps : CaptureQuality.ImageSteps)
            .Select(p => ($"‎{p}%‎", p)).ToList();
        stack.Children.Add(Space(Segments(steps, () => _percent, p => SetPercent(p)), _video && _source is not null ? 6 : 10));

        // Shape.
        stack.Children.Add(Space(Label(Lang.T("Shape", "الشكل")), 14));
        _shapeRow = Segments(
            [(Lang.T("Keep proportions", "إبقاء التناسب"), 0), (Lang.T("Shrink height more", "تقليص الارتفاع أكثر"), CaptureQuality.ShrinkHeightMore)],
            () => _shape, s => { _shape = s; Save(x => { if (_video) x.VideoHeightPercent = s; else x.ImageHeightPercent = s; }); Refresh(); });
        stack.Children.Add(Space(_shapeRow, 4));

        // Width limit.
        var limitRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var limit = new TextBox
        {
            Width = 84,
            Style = SettingsPage.Res("Lap.TextBox"),
            FlowDirection = FlowDirection.LeftToRight,
            Text = CurrentLimit() is > 0 and var l ? l.ToString(CultureInfo.InvariantCulture) : "",
            ToolTip = Lang.T("Never wider than this, for messengers and upload portals. Leave empty for no limit.",
                "لا أعرض من هذا، للتطبيقات ومواقع الرفع. اتركه فارغًا بلا حد."),
        };
        System.Windows.Automation.AutomationProperties.SetName(limit, Lang.T("Limit width (px)", "حد العرض (بكسل)"));
        limit.TextChanged += (_, _) =>
        {
            int value = int.TryParse(limit.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, 64, 30_000) : 0;
            _limit = value;
            Save(x => { if (_video) x.VideoLimitWidth = value; else x.ImageLimitWidth = value; });
            Refresh();
        };
        DockPanel.SetDock(limit, Dock.Right);
        limitRow.Children.Add(limit);
        limitRow.Children.Add(new TextBlock { Text = Lang.T("Limit width (px)", "حد العرض (بكسل)"), VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(limitRow);

        // Format and compression.
        if (_video)
        {
            stack.Children.Add(Space(Label(Lang.T("MP4 quality", "جودة MP4")), 14));
            stack.Children.Add(Space(Segments(
                [(Lang.T("Smaller file", "ملف أصغر"), 50), (Lang.T("Balanced", "متوازنة"), 100), (Lang.T("Sharper", "أوضح"), 175)],
                () => _bitrate, b => { _bitrate = b; Save(x => x.VideoBitratePercent = b); Refresh(); }), 4));
        }
        else
        {
            stack.Children.Add(Space(Label(Lang.T("Format", "الصيغة")), 14));
            stack.Children.Add(Space(Segments([("PNG", 0), ("JPG", 1)], () => _format == "jpg" ? 1 : 0, f =>
            {
                _format = f == 1 ? "jpg" : "png";
                Save(x => x.Format = _format);
                if (_jpegRow is not null) { _jpegRow.IsEnabled = _format == "jpg"; _jpegRow.Opacity = _format == "jpg" ? 1 : 0.45; }
                Refresh();
            }), 4));
            _jpegRow = Segments(
                [(Lang.T("Smaller file", "ملف أصغر"), 70), (Lang.T("Balanced", "متوازنة"), 92), (Lang.T("Sharper", "أوضح"), 100)],
                () => _jpeg, q => { _jpeg = q; Save(x => x.ImageJpegQuality = q); Refresh(); });
            _jpegRow.IsEnabled = _format == "jpg";
            _jpegRow.Opacity = _format == "jpg" ? 1 : 0.45;
            stack.Children.Add(Space(_jpegRow, 6));
        }

        Child = stack;
        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = RefineEstimate(); };
        Unloaded += (_, _) => { _debounce.Stop(); _version++; };
        Refresh();
    }

    /// <summary>For tests: the output line ("1 440 × 18 200 px · about 4.2 MB").</summary>
    internal string ReadoutText => _readout.Text;

    /// <summary>For tests: the line under it about the chosen shape and direction.</summary>
    internal string NoteText => _note.Text;

    /// <summary>For tests: the tall-image warning, empty when not shown.</summary>
    internal string WarningText => _warning.Visibility == Visibility.Visible ? _warning.Text : "";

    /// <summary>For tests: whether the shape choice can be used.</summary>
    internal bool ShapeEnabled => _shapeRow?.IsEnabled ?? false;

    /// <summary>For tests: choose a step as a click would.</summary>
    internal void Choose(int percent) => SetPercent(percent);

    internal void ChooseShape(int shape)
    {
        _shape = shape;
        Save(x => { if (_video) x.VideoHeightPercent = shape; else x.ImageHeightPercent = shape; });
        Refresh();
    }

    private int CurrentLimit() => _limit;

    private void Save(Action<LongshotSettings> edit) => _save(edit);

    private void SetPercent(int percent)
    {
        _percent = percent;
        Save(s => { if (_video) s.VideoWidthPercent = percent; else s.ImageWidthPercent = percent; });
        Refresh();
    }

    private (int Width, int Height)? Output() => _source is { } s
        ? CaptureQuality.Plan(s.Width, s.Height, _percent, _shape, CurrentLimit(), _video)
        : null;

    private void Refresh()
    {
        foreach (var sync in _sync) sync();
        bool bigger = _percent > 100;
        if (_shapeRow is not null)
        {
            _shapeRow.IsEnabled = !bigger;
            _shapeRow.Opacity = bigger ? 0.45 : 1;
        }
        _note.Text = bigger
            ? Lang.T("Bigger, no extra detail", "أكبر دون تفاصيل إضافية")
            : _shape == CaptureQuality.ShrinkHeightMore && _percent < 100
                ? Lang.T("Text gets flatter in this mode", "يصبح النص أكثر تسطحًا في هذا الوضع")
                : _percent < 100
                    ? Lang.T("Text keeps its shape (recommended)", "يحافظ النص على شكله (موصى به)")
                    : Lang.T("The original size", "الحجم الأصلي");

        var output = Output();
        if (output is not { } size)
        {
            _readout.Text = Lang.T($"{_percent}% of the captured size", $"{_percent}% من حجم الالتقاط");
            _warning.Visibility = Visibility.Collapsed;
            return;
        }
        _readout.Text = CaptureQuality.Pixels(size.Width, size.Height) + " · " + Weight(size.Width, size.Height, null);
        bool tall = !_video && size.Height > CaptureQuality.TallImageLimit;
        _warning.Visibility = tall ? Visibility.Visible : Visibility.Collapsed;
        if (tall)
        {
            _warning.Text = Lang.T(
                $"Taller than {CaptureQuality.TallImageLimit.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ')} px: some viewers can't open it. Split it into parts to share.",
                $"أطول من {CaptureQuality.TallImageLimit.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ')} بكسل: قد لا تفتحها بعض البرامج. قسّمها إلى أجزاء للمشاركة.");
        }
        if (!_video && _source?.Image is not null)
        {
            _debounce.Stop();
            _debounce.Start();
        }
    }

    private string Weight(int width, int height, long? measured)
    {
        string about = Lang.T("about ", "≈ ");
        if (_video)
        {
            double fps = _source?.Fps ?? 30;
            if (_source?.Duration is { } length && length > TimeSpan.Zero)
                return about + CaptureQuality.Bytes(CaptureQuality.EstimateVideoBytes(width, height, fps, _bitrate, length));
            return about + CaptureQuality.Bytes(CaptureQuality.EstimateVideoBytes(width, height, fps, _bitrate, TimeSpan.FromMinutes(1))) + Lang.T(" per minute", " في الدقيقة");
        }
        return about + CaptureQuality.Bytes(measured ?? CaptureQuality.GuessImageBytes(width, height, _format, _jpeg));
    }

    /// <summary>Encodes a slice at the chosen size off the UI thread, then replaces the quick guess with the measured weight.</summary>
    private async Task RefineEstimate()
    {
        if (_source?.Image is not { } image || Output() is not { } size) return;
        int version = ++_version;
        string format = _format;
        int jpeg = _jpeg;
        try
        {
            long bytes = await LongshotOutput.OnStaThread(() => CaptureQuality.EstimateImageBytes(image, size.Width, size.Height, format, jpeg));
            if (version == _version && IsLoaded)
                _readout.Text = CaptureQuality.Pixels(size.Width, size.Height) + " · " + Weight(size.Width, size.Height, bytes);
        }
        catch (Exception) { /* the quick guess stays */ }
    }

    private static TextBlock Label(string text)
    {
        var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text2");
        return t;
    }

    private static FrameworkElement Space(FrameworkElement element, double top)
    {
        element.Margin = new Thickness(0, top, 0, 0);
        return element;
    }

    /// <summary>A segmented row that follows <paramref name="current"/> when something else changes it.</summary>
    private FrameworkElement Segments(IReadOnlyList<(string Label, int Value)> items, Func<int> current, Action<int> pick)
    {
        var bar = new Border { Style = SettingsPage.Res("Lap.SegmentBar"), HorizontalAlignment = HorizontalAlignment.Left };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var group = Guid.NewGuid().ToString("N");
        var buttons = new List<(RadioButton Button, int Value)>();
        foreach (var (label, value) in items)
        {
            var rb = new RadioButton { Content = label, Style = SettingsPage.Res("Lap.Segment"), GroupName = group, IsChecked = value == current() };
            rb.Checked += (_, _) => { if (!_syncing) pick(value); };
            row.Children.Add(rb);
            buttons.Add((rb, value));
        }
        if (row.Children.Count > 0 && row.Children[^1] is FrameworkElement last) last.Margin = new Thickness(0);
        bar.Child = row;
        _sync.Add(() =>
        {
            _syncing = true;
            try { foreach (var (button, value) in buttons) button.IsChecked = value == current(); }
            finally { _syncing = false; }
        });
        return bar;
    }
}
