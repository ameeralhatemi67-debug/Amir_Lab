using NetVips;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Files;
using Toolbox.Processing.Imaging;

namespace Toolbox.Processing.Tests;

/// <summary>Resize file for pictures: every type gives a valid, smaller copy and says what it did.</summary>
public sealed class ImageReducerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ftb-reduce-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string PathOf(string name) => Path.Combine(_dir, name);

    /// <summary>A photograph stand-in: smooth colour with grain, so it does not compress to nothing.</summary>
    private static Image Photo(int width = 640, int height = 480, bool alpha = false)
    {
        using var x = Image.Xyz(width, height);
        using var noise = Image.Gaussnoise(width, height, sigma: 18, mean: 128);
        using var r = x[0] * (255.0 / width) * 0.6 + noise * 0.4;
        using var g = x[1] * (255.0 / height) * 0.6 + noise * 0.4;
        using var b = (x[0] + x[1]) * (255.0 / (width + height)) * 0.6 + noise * 0.4;
        var rgb = r.Bandjoin(g, b).Cast(Enums.BandFormat.Uchar).Copy(interpretation: Enums.Interpretation.Srgb);
        if (!alpha) return rgb;
        using (rgb)
        {
            using var a = Image.Black(width, height).Linear([1.0], [255.0]).Cast(Enums.BandFormat.Uchar);
            using var hole = a.Mutate(m => m.DrawRect([0.0], 0, 0, width / 4, height / 4, fill: true));
            return rgb.Bandjoin(hole);
        }
    }

    private static Image Open(string path, bool allFrames = false)
    {
        var source = Source.NewFromFile(path);
        return Image.NewFromSource(source, "", Enums.Access.Random, Enums.FailOn.Error, allFrames ? new VOption { { "n", -1 } } : null);
    }

    private ReductionResult Reduce(string path, double fraction, out string output, out long original)
    {
        original = new FileInfo(path).Length;
        output = PathOf("out-" + Guid.NewGuid().ToString("N") + ".tmp");
        var probed = FileProbe.Probe(path);
        var result = FileReduction.TryReduce(probed, (long)(original * fraction), output);
        return result;
    }

    [Fact]
    public void Jpeg_fits_by_lowering_quality()
    {
        var path = PathOf("photo.jpg");
        using (var photo = Photo()) photo.Jpegsave(path, q: 95);
        var result = Reduce(path, 0.4, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length <= original * 0.4);
        using var decoded = Open(output);
        Assert.Equal(640, decoded.Width);
    }

    [Fact]
    public void Png_photo_gets_smaller_and_still_decodes()
    {
        var path = PathOf("photo.png");
        using (var photo = Photo()) photo.Pngsave(path);
        var result = Reduce(path, 0.4, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < original);
        Assert.Contains("olour", result.Note); // the palette step worked
        using var decoded = Open(output);
        Assert.True(decoded.Width > 0 && decoded.Height > 0);
    }

    [Fact]
    public void Png_with_transparency_keeps_it()
    {
        var path = PathOf("alpha.png");
        using (var photo = Photo(alpha: true)) photo.Pngsave(path);
        var result = Reduce(path, 0.35, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < original);
        using var decoded = Open(output);
        Assert.True(decoded.HasAlpha());
    }

    [Fact]
    public void Bmp_becomes_a_png_and_says_so()
    {
        var path = PathOf("photo.bmp");
        using (var photo = Photo()) BmpWriter.Write(photo, path);
        var result = Reduce(path, 0.25, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.Equal(".png", result.OutputExtension);
        Assert.Contains("PNG", result.Note);
        Assert.True(new FileInfo(output).Length < original);
        using var decoded = Open(output);
        Assert.True(decoded.Width > 0);
        Assert.Equal(FileKind.Png, FileProbe.Probe(output).Kind);
    }

    [Fact]
    public void Animated_gif_keeps_every_frame()
    {
        var path = PathOf("anim.gif");
        const int frames = 6, w = 200, h = 150;
        var list = new List<Image>();
        for (int i = 0; i < frames; i++)
        {
            using var photo = Photo(w, h);
            list.Add(photo.Linear([1.0, 1.0, 1.0], [i * 8.0, 0.0, 0.0]).Cast(Enums.BandFormat.Uchar).Copy(interpretation: Enums.Interpretation.Srgb));
        }
        using (var strip = Image.Arrayjoin([.. list], across: 1))
        using (var tagged = strip.Mutate(m =>
        {
            m.Set(GValue.GIntType, "page-height", h);
            m.Set(GValue.ArrayIntType, "delay", Enumerable.Repeat(80, frames).ToArray());
            m.Set(GValue.GIntType, "loop", 0);
        }))
        {
            tagged.Gifsave(path);
        }
        foreach (var image in list) image.Dispose();

        var result = Reduce(path, 0.5, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < original);
        using var decoded = Open(output);
        Assert.Equal(frames, (int)decoded.Get("n-pages"));
    }

    [Fact]
    public void Tiff_photo_gets_smaller()
    {
        var path = PathOf("photo.tif");
        using (var photo = Photo()) photo.Tiffsave(path);
        var result = Reduce(path, 0.3, out var output, out var original);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < original);
        using var decoded = Open(output);
        Assert.True(decoded.Width > 0);
    }

    [Fact]
    public void Heic_is_refused_with_a_reason_when_it_cannot_be_read()
    {
        var path = PathOf("shot.heic");
        var bytes = new byte[2048];
        "ftypheic"u8.CopyTo(bytes.AsSpan(4));
        File.WriteAllBytes(path, bytes);
        var previous = ImageLoader.PlatformHeicDecoder;
        ImageLoader.PlatformHeicDecoder = null;
        try
        {
            var probed = FileProbe.Probe(path);
            Assert.Equal(FileKind.Heic, probed.Kind);
            var result = FileReduction.TryReduce(probed, 100, PathOf("heic-out.tmp"));
            Assert.False(result.Produced);
            Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        }
        finally { ImageLoader.PlatformHeicDecoder = previous; }
    }

    [Fact]
    public void Heic_that_can_be_read_is_saved_as_a_jpg()
    {
        var path = PathOf("shot.heic");
        var bytes = new byte[4096];
        "ftypheic"u8.CopyTo(bytes.AsSpan(4));
        File.WriteAllBytes(path, bytes);
        var previous = ImageLoader.PlatformHeicDecoder;
        ImageLoader.PlatformHeicDecoder = _ =>
        {
            using var photo = Photo(320, 240, alpha: false);
            using var rgba = photo.Bandjoin(255.0).Cast(Enums.BandFormat.Uchar);
            return (rgba.WriteToMemory(), 320, 240);
        };
        try
        {
            var probed = FileProbe.Probe(path);
            var output = PathOf("heic-out.tmp");
            var result = FileReduction.TryReduce(probed, 20_000, output);
            Assert.True(result.Produced, result.Reason);
            Assert.Equal(".jpg", result.OutputExtension);
            Assert.Contains("JPG", result.Note);
            Assert.Equal(FileKind.Jpeg, FileProbe.Probe(output).Kind);
        }
        finally { ImageLoader.PlatformHeicDecoder = previous; }
    }

    [Fact]
    public void Corrupt_picture_gives_a_reason_not_an_exception()
    {
        var path = PathOf("broken.png");
        var bytes = new byte[600];
        new Random(3).NextBytes(bytes);
        "\x89PNG\r\n\x1a\n"u8.CopyTo(bytes);
        File.WriteAllBytes(path, bytes);
        var result = FileReduction.TryReduce(FileProbe.Probe(path), 100, PathOf("broken-out.tmp"));
        Assert.False(result.Produced);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }
}
