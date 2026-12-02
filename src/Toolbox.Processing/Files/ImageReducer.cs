using NetVips;
using Toolbox.Core;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;
using Toolbox.Processing.Studio;

namespace Toolbox.Processing.Files;

/// <summary>
/// Pictures, each in the way that suits its type. JPEG, WebP and AVIF search for the best quality that
/// fits. PNG tries maximum compression, then a reduced palette, then smaller sizes. BMP becomes a PNG.
/// GIF keeps its animation and loses colours, then size. TIFF tries deflate, then JPEG inside the
/// TIFF for photographs, then size. HEIC can only be read here, so it is saved as a JPG. The smallest
/// valid result is always the one written.
/// </summary>
public static class ImageReducer
{
    private const int MinEdge = 64;

    public static bool Handles(ProbedFile input) =>
        input.Kind is FileKind.Jpeg or FileKind.WebP or FileKind.Avif or FileKind.Png or FileKind.Bmp
            or FileKind.Gif or FileKind.Tiff or FileKind.Heic;

    public static ReductionResult TryReduce(ProbedFile input, long target, string output, CancellationToken cancel = default)
    {
        if (!Handles(input)) return ReductionResult.None("This file type can't be reduced in place.");
        VipsRuntime.EnsureInitialized();

        if (input.Kind == FileKind.Heic) return ReduceHeic(input, target, output);

        using var frames = LoadFrames(input);
        if (frames is null) return ReduceStill(input, target, output, cancel);
        return input.Kind switch
        {
            FileKind.Gif => ReduceGif(frames, target, output, cancel),
            FileKind.Tiff => ReduceTiff(frames, target, output, cancel),
            _ => ReduceAnimatedWebP(frames, target, output, cancel),
        };
    }

    // ---------------------------------------------------------------- single pictures

    private static ReductionResult ReduceStill(ProbedFile input, long target, string output, CancellationToken cancel)
    {
        if (input.Kind == FileKind.Bmp)
            return ReducePng(new Frames(LoadBmp(input.Path)), target, output, "Saved as PNG: it holds the same picture in far less space than BMP", ".png", cancel);

        using var loaded = ImageLoader.Load(input);
        var settings = new EncodeSettings { KeepMetadata = false };
        switch (input.Kind)
        {
            case FileKind.Jpeg or FileKind.WebP or FileKind.Avif:
                return Lossy(loaded.Image, input.Kind, target, output, settings, null, null, cancel);
            case FileKind.Png:
                return ReducePng(new Frames(loaded.Image.Copy()), target, output, null, null, cancel);
            case FileKind.Gif:
                return ReduceGif(new Frames(loaded.Image.Copy()), target, output, cancel);
            default:
                return ReduceTiff(new Frames(loaded.Image.Copy()), target, output, cancel);
        }
    }

    /// <summary>The bundled libvips cannot read BMP, so Windows-independent SkiaSharp decodes it (opaque RGB).</summary>
    private static Image LoadBmp(string path)
    {
        using var decoded = SkiaSharp.SKBitmap.Decode(path)
            ?? throw new ProcessingException("The BMP picture could not be read. It may be damaged or use an unsupported variant.");
        using var rgba = decoded.Copy(SkiaSharp.SKColorType.Rgba8888);
        var image = Image.NewFromMemoryCopy<byte>(rgba.GetPixelSpan().ToArray(), rgba.Width, rgba.Height, 4, Enums.BandFormat.Uchar);
        using (image) return image.ExtractBand(0, n: 3).Copy(interpretation: Enums.Interpretation.Srgb);
    }

    private static ReductionResult Lossy(Image image, FileKind kind, long target, string output, EncodeSettings settings, string? leadNote, string? extension, CancellationToken cancel)
    {
        var result = TargetSize.Search(image, kind, target, settings, minQuality: 26, minEdge: MinEdge, cancellation: cancel);
        File.WriteAllBytes(output, result.Data);
        var notes = new List<string>();
        if (leadNote is not null) notes.Add(leadNote);
        notes.Add($"Quality {result.Quality}" + (result.Width != image.Width ? $", resized to {result.Width} × {result.Height} px" : ""));
        if (!result.Met) notes.Add("this is as small as it gets without ruining the picture");
        return ReductionResult.Saved(string.Join(" · ", notes), extension);
    }

    private static ReductionResult ReduceHeic(ProbedFile input, long target, string output)
    {
        LoadedImage loaded;
        try { loaded = ImageLoader.Load(input); }
        catch (ProcessingException)
        {
            return ReductionResult.None("Windows can't open this HEIC picture here, so it can't be made smaller. Try ZIP instead.");
        }
        using (loaded)
        {
            return Lossy(loaded.Image, FileKind.Jpeg, target, output, new EncodeSettings { KeepMetadata = false },
                "Saved as JPG: HEIC can't be written here", ".jpg", CancellationToken.None);
        }
    }

    // ---------------------------------------------------------------- PNG

    private static ReductionResult ReducePng(Frames frames, long target, string output, string? leadNote, string? extension, CancellationToken cancel)
    {
        using var owned = frames;
        var settings = new EncodeSettings { KeepMetadata = false };
        var best = new Best();

        byte[] Plain(Frames f)
        {
            using var prepared = ImageEncoder.Prepare(f.Strip, FileKind.Png, settings);
            return prepared.PngsaveBuffer(compression: 9, keep: Enums.ForeignKeep.Icc);
        }

        byte[]? Palette(Frames f, int quality)
        {
            try
            {
                using var prepared = ImageEncoder.Prepare(f.Strip, FileKind.Png, settings);
                using var eight = ToEightBit(prepared);
                return eight.PngsaveBuffer(compression: 9, palette: true, q: quality, dither: 1.0, effort: 7, keep: Enums.ForeignKeep.Icc);
            }
            catch (VipsException) { return null; }
        }

        best.Offer(Plain(frames), frames, "Maximum PNG compression");
        bool paletteWorks = false;
        if (best.Size > target)
        {
            cancel.ThrowIfCancellationRequested();
            if (Palette(frames, 100) is { } p256) { paletteWorks = true; best.Offer(p256, frames, "Colours reduced"); }
        }
        if (best.Size > target && paletteWorks)
        {
            cancel.ThrowIfCancellationRequested();
            if (Palette(frames, 55) is { } p64) best.Offer(p64, frames, "Colours reduced a lot");
        }
        ScaleDown(best, frames, target, paletteWorks ? f => Palette(f, 80) ?? Plain(f) : Plain, cancel);
        return Finish(best, frames, output, target, leadNote, extension);
    }

    private static Image ToEightBit(Image image)
    {
        if (image.Format != Enums.BandFormat.Ushort) return image.Copy();
        using var scaled = image / 256.0;
        return scaled.Cast(Enums.BandFormat.Uchar);
    }

    // ---------------------------------------------------------------- GIF

    private static ReductionResult ReduceGif(Frames frames, long target, string output, CancellationToken cancel)
    {
        using var owned = frames;
        var best = new Best();

        byte[] Gif(Frames f, int bitdepth, double maxError)
        {
            using var tagged = f.Tagged();
            return tagged.GifsaveBuffer(effort: 7, bitdepth: bitdepth, interframeMaxerror: maxError, interpaletteMaxerror: Math.Max(3, maxError),
                dither: bitdepth >= 7 ? 1.0 : 0.6, keep: Enums.ForeignKeep.None);
        }

        (int Depth, double Error, string Note)[] ladder =
        [
            (8, 0, "Re-saved with tighter GIF compression"),
            (8, 6, "Frames compared and trimmed"),
            (6, 10, "Fewer colours"),
            (5, 14, "Far fewer colours"),
            (4, 18, "Very few colours"),
        ];
        foreach (var (depth, error, note) in ladder)
        {
            cancel.ThrowIfCancellationRequested();
            best.Offer(Gif(frames, depth, error), frames, note);
            if (best.Size <= target) break;
        }
        ScaleDown(best, frames, target, f => Gif(f, 5, 14), cancel);
        return Finish(best, frames, output, target, null, null, animated: frames.Pages > 1);
    }

    // ---------------------------------------------------------------- TIFF

    private static ReductionResult ReduceTiff(Frames frames, long target, string output, CancellationToken cancel)
    {
        using var owned = frames;
        var settings = new EncodeSettings { KeepMetadata = false };
        var best = new Best();

        byte[] Deflate(Frames f)
        {
            using var prepared = f.PrepareTagged(settings, FileKind.Tiff);
            return prepared.TiffsaveBuffer(compression: Enums.ForeignTiffCompression.Deflate, level: 9, predictor: Enums.ForeignTiffPredictor.Horizontal,
                keep: Enums.ForeignKeep.Icc, pageHeight: f.Pages > 1 ? f.PageHeight : null);
        }

        byte[]? Jpeg(Frames f, int quality)
        {
            try
            {
                using var prepared = f.PrepareTagged(settings, FileKind.Tiff);
                if (prepared.HasAlpha() || prepared.Format != Enums.BandFormat.Uchar || prepared.Bands is not (1 or 3)) return null;
                return prepared.TiffsaveBuffer(compression: Enums.ForeignTiffCompression.Jpeg, q: quality,
                    keep: Enums.ForeignKeep.Icc, pageHeight: f.Pages > 1 ? f.PageHeight : null);
            }
            catch (VipsException) { return null; }
        }

        var deflated = Deflate(frames);
        best.Offer(deflated, frames, "Deflate compression");
        double rawBytes = (double)frames.Strip.Width * frames.Strip.Height * frames.Strip.Bands;
        bool photographic = deflated.Length > rawBytes * 0.3;
        int jpegQuality = 0;
        if (best.Size > target && photographic)
        {
            foreach (int quality in new[] { 90, 78, 65, 50, 35 })
            {
                cancel.ThrowIfCancellationRequested();
                if (Jpeg(frames, quality) is not { } data) break;
                if (best.Offer(data, frames, $"JPEG inside the TIFF (quality {quality})")) jpegQuality = quality;
                if (best.Size <= target) break;
            }
        }
        ScaleDown(best, frames, target, jpegQuality > 0 ? f => Jpeg(f, Math.Min(jpegQuality, 70)) ?? Deflate(f) : Deflate, cancel);
        return Finish(best, frames, output, target, null, null);
    }

    // ---------------------------------------------------------------- animated WebP

    private static ReductionResult ReduceAnimatedWebP(Frames frames, long target, string output, CancellationToken cancel)
    {
        using var owned = frames;
        var best = new Best();
        byte[] Encode(Frames f, int quality)
        {
            using var tagged = f.Tagged();
            return tagged.WebpsaveBuffer(q: quality, effort: 4, smartSubsample: true, keep: Enums.ForeignKeep.Icc);
        }
        foreach (int quality in new[] { 85, 70, 55, 40 })
        {
            cancel.ThrowIfCancellationRequested();
            best.Offer(Encode(frames, quality), frames, $"Quality {quality}");
            if (best.Size <= target) break;
        }
        ScaleDown(best, frames, target, f => Encode(f, 50), cancel);
        return Finish(best, frames, output, target, null, null, animated: true);
    }

    // ---------------------------------------------------------------- shared

    /// <summary>Scales down in steps (each sized from the last overshoot) until the target is met or the picture is tiny.</summary>
    private static void ScaleDown(Best best, Frames start, long target, Func<Frames, byte[]> encode, CancellationToken cancel)
    {
        if (best.Size <= target) return;
        var current = start;
        long lastSize = best.Size;
        try
        {
            for (int pass = 0; pass < 6 && lastSize > target; pass++)
            {
                cancel.ThrowIfCancellationRequested();
                int edge = Math.Max(current.Width, current.Height);
                if (edge <= MinEdge) break;
                double floor = (double)MinEdge / edge;
                double factor = Math.Clamp(Math.Sqrt((double)target / lastSize) * 0.94, floor, Math.Max(0.85, floor));
                var next = current.Scale(factor);
                if (!ReferenceEquals(current, start)) current.Dispose();
                current = next;
                var data = encode(current);
                lastSize = data.Length;
                best.Offer(data, current, $"Resized to {current.Width} × {current.Height} px");
            }
        }
        finally
        {
            if (!ReferenceEquals(current, start)) current.Dispose();
        }
    }

    private static ReductionResult Finish(Best best, Frames original, string output, long target, string? leadNote, string? extension, bool animated = false)
    {
        File.WriteAllBytes(output, best.Data!);
        var notes = new List<string>();
        if (leadNote is not null) notes.Add(leadNote);
        if (best.Note is not null) notes.Add(best.Note);
        if (animated) notes.Add("animation kept");
        if (best.Size > target) notes.Add("this is as small as it gets without ruining the picture");
        return ReductionResult.Saved(string.Join(" · ", notes), extension);
    }

    /// <summary>The pictures of a GIF, TIFF or WebP that has more than one; null when it is a single picture.</summary>
    private static Frames? LoadFrames(ProbedFile input)
    {
        if (input.Kind is not (FileKind.Gif or FileKind.Tiff or FileKind.WebP)) return null;
        try
        {
            using var source = Source.NewFromFile(input.Path);
            using var probe = Image.NewFromSource(source, "", Enums.Access.Random, Enums.FailOn.Error);
            if (!(probe.Contains("n-pages") && probe.Get("n-pages") is int pages && pages > 1)) return null;
            var second = Source.NewFromFile(input.Path);
            var all = Image.NewFromSource(second, "", Enums.Access.Random, Enums.FailOn.Error, new VOption { { "n", -1 } });
            int pageHeight = all.Contains("page-height") && all.Get("page-height") is int ph && ph > 0 ? ph : all.Height / pages;
            int[]? delay = all.Contains("delay") && all.Get("delay") is int[] d ? d : null;
            int loop = all.Contains("loop") && all.Get("loop") is int l ? l : 0;
            return new Frames(all, pages, pageHeight, delay, loop, second);
        }
        catch (VipsException ex)
        {
            throw new ProcessingException($"The picture could not be read ({ImageLoader.FirstLine(ex.Message)}). It may be damaged or use an unsupported variant.", ex);
        }
    }

    /// <summary>The smallest encoding offered so far, with what was done to get it.</summary>
    private sealed class Best
    {
        public byte[]? Data { get; private set; }
        public string? Note { get; private set; }
        public long Size => Data?.LongLength ?? long.MaxValue;

        public bool Offer(byte[] data, Frames frames, string note)
        {
            if (Data is not null && data.LongLength >= Data.LongLength) return false;
            Data = data;
            Note = note;
            return true;
        }
    }

    /// <summary>One picture, or the stacked frames of an animation or multi-page file, with what is needed to write them back.</summary>
    private sealed class Frames : IDisposable
    {
        private readonly IDisposable? _owner;

        public Frames(Image strip, int pages = 1, int pageHeight = 0, int[]? delay = null, int loop = 0, IDisposable? owner = null)
        {
            _owner = owner;
            Strip = strip;
            Pages = pages;
            PageHeight = pageHeight > 0 ? pageHeight : strip.Height;
            Delay = delay;
            Loop = loop;
        }

        public Image Strip { get; }
        public int Pages { get; }
        public int PageHeight { get; }
        public int[]? Delay { get; }
        public int Loop { get; }
        public int Width => Strip.Width;
        public int Height => PageHeight;

        public void Dispose()
        {
            Strip.Dispose();
            _owner?.Dispose();
        }

        /// <summary>The strip with its page height, delays and loop count set, ready for a multi-frame saver.</summary>
        public Image Tagged()
        {
            if (Pages <= 1) return Strip.Copy();
            return Strip.Mutate(m =>
            {
                m.Set(GValue.GIntType, "page-height", PageHeight);
                if (Delay is { Length: > 0 }) m.Set(GValue.ArrayIntType, "delay", Delay);
                m.Set(GValue.GIntType, "loop", Loop);
            });
        }

        public Image PrepareTagged(EncodeSettings settings, FileKind kind)
        {
            using var tagged = Tagged();
            return ImageEncoder.Prepare(tagged, kind, settings);
        }

        public Frames Scale(double factor)
        {
            if (Pages <= 1) return new Frames(Strip.Resize(factor, kernel: Enums.Kernel.Lanczos3));
            var scaled = new List<Image>();
            try
            {
                for (int i = 0; i < Pages; i++)
                {
                    using var frame = Strip.Crop(0, i * PageHeight, Strip.Width, PageHeight);
                    scaled.Add(frame.Resize(factor, kernel: Enums.Kernel.Lanczos3));
                }
                var joined = Image.Arrayjoin([.. scaled], across: 1);
                return new Frames(joined, Pages, scaled[0].Height, Delay, Loop);
            }
            finally
            {
                foreach (var image in scaled) image.Dispose();
            }
        }
    }
}
