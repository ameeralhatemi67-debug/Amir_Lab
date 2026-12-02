using System.IO;
using System.Windows.Media.Imaging;
using Toolbox.Windows.Longshot;

namespace Toolbox.Windows.Tests;

public sealed class LongshotQualityTests
{
    [Fact]
    public async Task Resizes_full_image_and_writes_the_requested_jpeg_quality()
    {
        var folder = Path.Combine(Path.GetTempPath(), "amirlap-image-" + Guid.NewGuid().ToString("N"));
        try
        {
            await LongshotOutput.OnStaThread(() =>
            {
                var pixels = new byte[318 * 208 * 4];
                new Random(42).NextBytes(pixels);
                var original = LongshotOutput.ToBitmap(318, 208, pixels);
                var proportional = CaptureQuality.Size(318, 208, 50, 0);
                Assert.Equal((159, 104), proportional);
                var (width, height) = CaptureQuality.Plan(318, 208, 50, CaptureQuality.ShrinkHeightMore, 0);
                Assert.Equal((225, 104), (width, height));
                var image = LongshotOutput.Resize(original, width, height);
                var light = Path.Combine(folder, "light.jpg");
                var sharp = Path.Combine(folder, "sharp.jpg");
                LongshotOutput.Save(image, light, jpegQuality: 70);
                LongshotOutput.Save(image, sharp, jpegQuality: 100);
                using var stream = File.OpenRead(sharp);
                var decoded = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert.Equal((width, height), (decoded.PixelWidth, decoded.PixelHeight));
                Assert.True(new FileInfo(light).Length < new FileInfo(sharp).Length);
                return true;
            });
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Keeping_proportions_scales_both_sides_the_same()
    {
        Assert.Equal((720, 9100), CaptureQuality.Plan(1440, 18200, 50, 0, 0));
        Assert.Equal((1440, 18200), CaptureQuality.Plan(1440, 18200, 100, 0, 0));
        Assert.Equal((2160, 27300), CaptureQuality.Plan(1440, 18200, 150, 0, 0));
        // The two-scale call every other caller uses still works as before.
        Assert.Equal((159, 104), CaptureQuality.Size(318, 208, 50, 0));
        Assert.Equal((160, 180), CaptureQuality.Size(320, 240, 50, 75, video: true));
        Assert.Equal(2_764_800u, CaptureQuality.VideoBitrate(1280, 720, 30, 100));
    }

    [Fact]
    public void Shrinking_the_height_more_takes_the_square_root_for_the_width()
    {
        Assert.Equal((707, 5000), CaptureQuality.Plan(1000, 10000, 50, CaptureQuality.ShrinkHeightMore, 0));
        Assert.Equal((500, 2500), CaptureQuality.Plan(1000, 10000, 25, CaptureQuality.ShrinkHeightMore, 0));
        Assert.Equal((866, 7500), CaptureQuality.Plan(1000, 10000, 75, CaptureQuality.ShrinkHeightMore, 0));
        Assert.Equal((1000, 10000), CaptureQuality.Plan(1000, 10000, 100, CaptureQuality.ShrinkHeightMore, 0));
    }

    [Fact]
    public void Going_above_100_percent_always_keeps_proportions()
    {
        Assert.Equal((1500, 3000), CaptureQuality.Plan(1000, 2000, 150, CaptureQuality.ShrinkHeightMore, 0));
        Assert.Equal((2000, 4000), CaptureQuality.Plan(1000, 2000, 200, CaptureQuality.ShrinkHeightMore, 0));
    }

    [Fact]
    public void A_width_limit_scales_both_sides_down_and_never_up()
    {
        Assert.Equal((1080, 13650), CaptureQuality.Plan(1440, 18200, 100, 0, 1080));
        Assert.Equal((800, 1200), CaptureQuality.Plan(800, 1200, 100, 0, 1080));
        // The limit applies after the scale: 150% of 1000 is 1500, held to 1080.
        Assert.Equal((1080, 2160), CaptureQuality.Plan(1000, 2000, 150, 0, 1080));
        // With the shrink shape the limit still holds.
        var (width, _) = CaptureQuality.Plan(4000, 30000, 75, CaptureQuality.ShrinkHeightMore, 1080);
        Assert.Equal(1080, width);
    }

    [Fact]
    public void Video_sizes_are_even_and_stay_inside_the_limits()
    {
        foreach (var (w, h, p, shape, limit) in new[] { (1921, 1081, 50, 0, 0), (1920, 1080, 100, 0, 1001), (1366, 768, 75, CaptureQuality.ShrinkHeightMore, 0), (333, 777, 25, 0, 99), (3841, 2161, 100, 0, 0) })
        {
            var (vw, vh) = CaptureQuality.Plan(w, h, p, shape, limit, video: true);
            Assert.True(vw % 2 == 0 && vh % 2 == 0 && vw >= 2 && vh >= 2, $"{w}x{h} {p}% -> {vw}x{vh} is even");
            if (limit > 0) Assert.True(vw <= limit, $"{vw} within the limit {limit}");
        }
        Assert.Equal((960, 540), CaptureQuality.Plan(1920, 1080, 50, 0, 0, video: true));
        Assert.Equal(75, CaptureQuality.PercentForHeight(1440, 1080));
        Assert.Equal(0, CaptureQuality.PercentForHeight(1080, 1080)); // not smaller: no preset
        Assert.Equal(0, CaptureQuality.PercentForHeight(2160, 480)); // under 25%: no preset
        Assert.Equal((1280, 720), CaptureQuality.Plan(1920, 1080, CaptureQuality.PercentForHeight(1080, 720), 0, 0, video: true));
    }

    [Fact]
    public void Huge_outputs_are_clamped_to_what_the_encoders_take()
    {
        var (width, height) = CaptureQuality.Plan(3000, 20000, 200, 0, 0);
        Assert.True(width <= 65_535 && height <= 65_535 && (long)width * height <= 100_100_000, $"{width} x {height}");
        Assert.True(Math.Abs((double)width / height - 3000.0 / 20000) < 0.001, "the shape is kept when it is held back");
        var (vw, vh) = CaptureQuality.Plan(3840, 2160, 200, 0, 0, video: true);
        Assert.True(vw <= 4096 + 2 && (long)vw * vh <= 4096L * 2304, $"{vw} x {vh}");
    }

    [Fact]
    public async Task The_size_estimate_stays_within_a_sane_band_of_the_real_file()
    {
        await LongshotOutput.OnStaThread(() =>
        {
            // A made-up screenshot: bands of colour and thin text-like lines.
            const int w = 900, h = 1600;
            var pixels = new byte[w * h * 4];
            var rng = new Random(7);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    bool ink = y % 24 < 3 && x % 11 < 7 && x > 40 && x < 800;
                    byte v = ink ? (byte)30 : (byte)(235 + (y / 200) % 3 * 6);
                    if (ink && rng.Next(5) == 0) v = 120;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = v;
                }
            var original = LongshotOutput.ToBitmap(w, h, pixels);
            foreach (var (percent, format) in new[] { (100, "png"), (50, "png"), (100, "jpg"), (50, "jpg") })
            {
                var (ow, oh) = CaptureQuality.Plan(w, h, percent, 0, 0);
                long estimate = CaptureQuality.EstimateImageBytes(original, ow, oh, format, 92);
                var full = LongshotOutput.Resize(original, ow, oh);
                var folder = Path.Combine(Path.GetTempPath(), "amirlap-est-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var file = Path.Combine(folder, "x." + format);
                    LongshotOutput.Save(full, file, 92);
                    long real = new FileInfo(file).Length;
                    Assert.InRange(estimate, real / 2.5, real * 2.5);
                }
                finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                long guess = CaptureQuality.GuessImageBytes(ow, oh, format, 92);
                Assert.InRange(guess, ow * (long)oh / 40, ow * (long)oh * 2);
            }
            return true;
        });
    }

    [Fact]
    public async Task Lanczos_resize_gives_the_exact_size_and_keeps_the_colours()
    {
        await LongshotOutput.OnStaThread(() =>
        {
            var pixels = new byte[200 * 300 * 4];
            for (int y = 0; y < 300; y++)
                for (int x = 0; x < 200; x++)
                {
                    int i = (y * 200 + x) * 4;
                    if (y < 150) { pixels[i + 2] = 255; } else { pixels[i + 1] = 255; }
                }
            var original = LongshotOutput.ToBitmap(200, 300, pixels);
            foreach (var (w, h) in new[] { (100, 150), (141, 150), (113, 75), (300, 450) })
            {
                var scaled = LongshotOutput.Resize(original, w, h);
                Assert.Equal((w, h), (scaled.PixelWidth, scaled.PixelHeight));
                var px = new byte[4 * 4];
                var bgr = new System.Windows.Media.Imaging.FormatConvertedBitmap(scaled, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                bgr.CopyPixels(new System.Windows.Int32Rect(w / 2, h / 10, 1, 1), px, 4, 0);
                Assert.True(px[2] > 240 && px[1] < 15, "the top stays red");
                bgr.CopyPixels(new System.Windows.Int32Rect(w / 2, h * 9 / 10, 1, 1), px, 4, 0);
                Assert.True(px[1] > 240 && px[2] < 15, "the bottom stays green");
            }
            return true;
        });
    }

    [Fact]
    public void Read_outs_use_plain_units()
    {
        Assert.Equal("1\u00A0440 \u00D7 18\u00A0200 px", CaptureQuality.Pixels(1440, 18200));
        Assert.Equal("4.2 MB", CaptureQuality.Bytes(4_400_000));
        Assert.Equal("850 KB", CaptureQuality.Bytes(870_400));
        Assert.Equal(7_776_000L, CaptureQuality.EstimateVideoBytes(1920, 1080, 30, 100, TimeSpan.FromSeconds(10)));
    }
}
