using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace Toolbox.Windows.Longshot;

/// <summary>What the flyout knows about the thing being resized: its size, and for a picture the picture itself (to sample), for a video its length.</summary>
internal sealed record ResolutionSource(int Width, int Height, BitmapSource? Image = null, TimeSpan? Duration = null, double Fps = 30);

internal static partial class CaptureQuality
{
    /// <summary>A rough size with no sample: screenshots are mostly flat colour and text, so they compress well.</summary>
    internal static long GuessImageBytes(int width, int height, string format, int jpegQuality)
    {
        double q = Math.Clamp(jpegQuality, 1, 100) / 100.0;
        double perPixel = format == "jpg" ? 0.06 + 0.30 * q * q : 0.55;
        return (long)(width * (double)height * perPixel);
    }

    /// <summary>
    /// What the output file will weigh: a slice of the picture is scaled and encoded the way the real one
    /// will be, and its bytes per pixel are carried over to the whole. Call off the UI thread (STA).
    /// </summary>
    internal static long EstimateImageBytes(BitmapSource original, int outWidth, int outHeight, string format, int jpegQuality)
    {
        try
        {
            int rows = Math.Min(original.PixelHeight, 400);
            int top = (original.PixelHeight - rows) / 2;
            var slice = new CroppedBitmap(original, new System.Windows.Int32Rect(0, top, original.PixelWidth, rows));
            int sampleWidth = outWidth;
            int sampleHeight = Math.Max(1, (int)Math.Round(rows * (double)outHeight / original.PixelHeight));
            var scaled = LongshotOutput.Resize(slice, sampleWidth, sampleHeight);
            BitmapEncoder encoder = format == "jpg"
                ? new JpegBitmapEncoder { QualityLevel = Math.Clamp(jpegQuality, 1, 100) }
                : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(scaled));
            using var memory = new MemoryStream();
            encoder.Save(memory);
            double perPixel = memory.Length / (double)Math.Max(1, sampleWidth * (long)sampleHeight);
            return (long)(perPixel * outWidth * (double)outHeight);
        }
        catch (Exception)
        {
            return GuessImageBytes(outWidth, outHeight, format, jpegQuality);
        }
    }

    /// <summary>A recording's size: the bitrate the encoder is asked for, over the length.</summary>
    internal static long EstimateVideoBytes(int width, int height, double fps, int quality, TimeSpan duration) =>
        (long)(VideoBitrate(width, height, fps, quality) / 8.0 * duration.TotalSeconds);

    /// <summary>"4.2 MB", "850 KB".</summary>
    internal static string Bytes(long bytes)
    {
        if (bytes >= 10L << 30) return (bytes / (double)(1L << 30)).ToString("0", CultureInfo.InvariantCulture) + " GB";
        if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        if (bytes >= 10L << 20) return (bytes / (double)(1L << 20)).ToString("0", CultureInfo.InvariantCulture) + " MB";
        if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        return Math.Max(1, bytes / 1024).ToString("0", CultureInfo.InvariantCulture) + " KB";
    }
}
