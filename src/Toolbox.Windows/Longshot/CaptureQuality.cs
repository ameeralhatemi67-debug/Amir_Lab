using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Toolbox.Core.Settings;
using Toolbox.Windows.Home;
using Toolbox.Windows.Theme;

namespace Toolbox.Windows.Longshot;

internal static class CaptureQuality
{
    internal static uint VideoBitrate(int width, int height, double fps, int quality)
    {
        // About 0.1 bit per pixel per frame at the balanced setting.
        var balanced = Math.Clamp(width * (long)height * fps / 10, 1_500_000, 24_000_000);
        return (uint)(balanced * Math.Clamp(quality, 50, 175) / 100);
    }

    internal static (int Width, int Height) Size(int width, int height, int widthPercent, int heightPercent, bool video = false)
    {
        double x = width * Math.Clamp(widthPercent, 25, 200) / 100.0;
        double y = height * Math.Clamp(heightPercent == 0 ? widthPercent : heightPercent, 25, 200) / 100.0;
        if (widthPercent != 100 || heightPercent is not (0 or 100))
        {
            double edge = video ? Math.Max(4096, Math.Max(width, height)) : 65_535;
            double area = Math.Max((long)width * height, video ? 4096L * 2304 : 100_000_000);
            double fit = Math.Min(1, Math.Min(edge / Math.Max(x, y), Math.Sqrt(area / (x * y))));
            x *= fit;
            y *= fit;
        }
        return video
            ? (Math.Max(2, (int)Math.Round(x) & ~1), Math.Max(2, (int)Math.Round(y) & ~1))
            : (Math.Max(1, (int)Math.Round(x)), Math.Max(1, (int)Math.Round(y)));
    }

    internal static Button Picker(Func<LongshotSettings> settings, Action<Action<LongshotSettings>> save, bool video)
    {
        var button = new Button
        {
            Content = Lang.T("Quality", "الجودة"),
            Style = SettingsPage.Res("Lap.Button.Ghost"),
            MinHeight = 30,
            ToolTip = Lang.T("Set output size and compression", "اضبط حجم الإخراج والضغط"),
        };
        button.Click += (_, _) => Open();
        return button;

        void Open()
        {
            var current = settings();
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom, FlowDirection = Lang.Flow };
            int[] scales = [25, 50, 75, 100, 125, 150, 200];
            var widths = scales.Select(p => (p, p == 100 ? Lang.T("100% (original)", "100% (الأصلي)") : $"{p}%")).ToArray();
            var heights = new[] { (0, Lang.T("Scale with width", "يتناسب مع العرض")) }.Concat(widths);

            Add(Lang.T("Width scale", "مقياس العرض"), widths, video ? current.VideoWidthPercent : current.ImageWidthPercent,
                (s, p) => { if (video) s.VideoWidthPercent = p; else s.ImageWidthPercent = p; });
            Add(Lang.T("Height scale", "مقياس الارتفاع"), heights, video ? current.VideoHeightPercent : current.ImageHeightPercent,
                (s, p) => { if (video) s.VideoHeightPercent = p; else s.ImageHeightPercent = p; });
            if (video)
            {
                Add(Lang.T("MP4 quality", "جودة MP4"),
                    [(50, Lang.T("Smaller file", "ملف أصغر")), (100, Lang.T("Balanced", "متوازنة")), (175, Lang.T("Sharper", "أوضح"))],
                    current.VideoBitratePercent, (s, p) => s.VideoBitratePercent = p);
            }
            else
            {
                Add(Lang.T("Format", "الصيغة"), [(0, "PNG"), (1, "JPG")], current.Format == "jpg" ? 1 : 0,
                    (s, p) => s.Format = p == 1 ? "jpg" : "png");
                Add(Lang.T("JPG quality", "جودة JPG"),
                    [(70, Lang.T("Smaller file", "ملف أصغر")), (92, Lang.T("Balanced", "متوازنة")), (100, Lang.T("Sharper", "أوضح"))],
                    current.ImageJpegQuality, (s, p) => s.ImageJpegQuality = p, enabled: current.Format == "jpg");
            }
            button.ContextMenu = menu;
            menu.IsOpen = true;

            void Add(string title, IEnumerable<(int Value, string Label)> choices, int selected, Action<LongshotSettings, int> update, bool enabled = true)
            {
                var group = new MenuItem { Header = title, IsEnabled = enabled };
                foreach (var (value, label) in choices)
                {
                    var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = value == selected };
                    item.Click += (_, _) => save(s => update(s, value));
                    group.Items.Add(item);
                }
                menu.Items.Add(group);
            }
        }
    }
}
