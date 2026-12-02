using System.Globalization;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Toolbox.Core.Settings;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Longshot;

/// <summary>The size math for screenshots and recordings, and the Quality button that opens the resolution control.</summary>
internal static partial class CaptureQuality
{
    /// <summary>The height field holds the shape: 0 keeps proportions, this shrinks the height more than the width.</summary>
    internal const int ShrinkHeightMore = -1;

    /// <summary>Some viewers and upload portals refuse images taller than this.</summary>
    internal const int TallImageLimit = 16_384;

    /// <summary>The optional "Limit width" for images (0 = none). Kept for the session: settings have no field for it.</summary>
    internal static int ImageLimitWidth { get; set; }

    /// <summary>The optional "Limit width" for videos (0 = none).</summary>
    internal static int VideoLimitWidth { get; set; }

    /// <summary>The scale steps for pictures.</summary>
    internal static readonly int[] ImageSteps = [25, 50, 75, 100, 125, 150, 200];

    /// <summary>The scale steps for videos (a recording is never made bigger than the screen).</summary>
    internal static readonly int[] VideoSteps = [25, 50, 75, 100];

    internal static uint VideoBitrate(int width, int height, double fps, int quality)
    {
        // About 0.1 bit per pixel per frame at the balanced setting.
        var balanced = Math.Clamp(width * (long)height * fps / 10, 1_500_000, 24_000_000);
        return (uint)(balanced * Math.Clamp(quality, 50, 175) / 100);
    }

    /// <summary>
    /// The older rule, kept for callers that pass two scales: a height scale of 0 follows the width, and
    /// <see cref="ShrinkHeightMore"/> makes the width shrink by the square root of the scale.
    /// </summary>
    internal static (int Width, int Height) Size(int width, int height, int widthPercent, int heightPercent, bool video = false) =>
        Plan(width, height, widthPercent, heightPercent, 0, video);

    /// <summary>
    /// The output size for one resolution choice: <paramref name="percent"/> of the source in the shape
    /// <paramref name="shape"/> (0 keeps proportions, <see cref="ShrinkHeightMore"/>, or an old height scale),
    /// then no wider than <paramref name="limitWidth"/> when that is set. Videos get even sizes.
    /// </summary>
    internal static (int Width, int Height) Plan(int width, int height, int percent, int shape, int limitWidth, bool video = false)
    {
        double sx, sy;
        if (shape == ShrinkHeightMore)
        {
            sy = Math.Clamp(percent, 25, 200) / 100.0;
            sx = sy < 1 ? Math.Sqrt(sy) : sy; // bigger always keeps proportions
        }
        else
        {
            sx = Math.Clamp(percent, 25, 200) / 100.0;
            sy = Math.Clamp(shape == 0 ? percent : shape, 25, 200) / 100.0;
        }
        double x = width * sx;
        double y = height * sy;
        if (sx != 1 || sy != 1)
        {
            double edge = video ? Math.Max(4096, Math.Max(width, height)) : 65_535;
            double area = Math.Max((long)width * height, video ? 4096L * 2304 : 100_000_000);
            double fit = Math.Min(1, Math.Min(edge / Math.Max(x, y), Math.Sqrt(area / (x * y))));
            x *= fit;
            y *= fit;
        }
        if (video && sx == sy)
        {
            // A whole percent can miss 720p by a few pixels: land on the named sizes when it is that close.
            foreach (int lines in new[] { 1080, 720, 480, 360 })
                if (Math.Abs(y - lines) <= lines * 0.007 && y != lines)
                {
                    x *= lines / y;
                    y = lines;
                    break;
                }
        }
        if (limitWidth > 0 && x > limitWidth)
        {
            double f = Math.Max(limitWidth, video ? 2 : 1) / x;
            x *= f;
            y *= f;
        }
        return video
            ? (Math.Max(2, (int)Math.Round(x) & ~1), Math.Max(2, (int)Math.Round(y) & ~1))
            : (Math.Max(1, (int)Math.Round(x)), Math.Max(1, (int)Math.Round(y)));
    }

    /// <summary>The percent that makes a video <paramref name="targetHeight"/> pixels tall (0 when that is not smaller, or under 25%).</summary>
    internal static int PercentForHeight(int sourceHeight, int targetHeight)
    {
        if (sourceHeight <= 0 || targetHeight >= sourceHeight) return 0;
        int p = (int)Math.Round(targetHeight * 100.0 / sourceHeight);
        return p < 25 ? 0 : p;
    }

    /// <summary>"1 440 × 18 200 px": no-break gaps in the thousands.</summary>
    internal static string Pixels(int width, int height)
    {
        var format = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        format.NumberGroupSeparator = " ";
        return $"{width.ToString("N0", format)} × {height.ToString("N0", format)} px";
    }

    /// <summary>The Quality button: opens the resolution flyout above or below it.</summary>
    internal static Button Picker(Func<LongshotSettings> settings, Action<Action<LongshotSettings>> save, bool video,
        Func<ResolutionSource?>? source = null)
    {
        var button = new Button
        {
            Content = Lang.T("Quality", "الجودة"),
            Style = SettingsPage.Res("Lap.Button.Ghost"),
            MinHeight = 30,
            ToolTip = Lang.T("Set resolution, format and compression", "اضبط الدقة والصيغة والضغط"),
        };
        Popup? popup = null;
        button.Click += (_, _) =>
        {
            if (popup is { IsOpen: true }) { popup.IsOpen = false; return; }
            popup = new Popup
            {
                PlacementTarget = button,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                Child = new ResolutionPanel(settings(), save, video, source?.Invoke()),
            };
            popup.IsOpen = true;
        };
        return button;
    }
}
