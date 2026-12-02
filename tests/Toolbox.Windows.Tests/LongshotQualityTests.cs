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
                var (width, height) = CaptureQuality.Size(318, 208, 125, 50);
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
}
