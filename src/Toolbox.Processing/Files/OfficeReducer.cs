using System.IO.Compression;
using NetVips;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;

namespace Toolbox.Processing.Files;

/// <summary>
/// Office documents, EPUB and ZIP files: the same entries (same names, same extensions, so no relationship breaks),
/// packed at the smallest size, with the pictures in the media folders re-encoded step by step until the file fits the target.
/// </summary>
public static class OfficeReducer
{
    private const long LargestPicture = 120L * 1024 * 1024;
    private const long LargestPixels = 150_000_000;

    public static bool Handles(ProbedFile input) =>
        Path.GetExtension(input.Path).ToLowerInvariant() is ".docx" or ".docm" or ".pptx" or ".pptm" or ".ppsx" or ".ppsm" or ".xlsx" or ".xlsm"
            or ".odt" or ".odp" or ".ods" or ".epub" or ".zip";

    /// <param name="target">Wanted size in bytes. Zero or less means unknown: one moderate step is taken.</param>
    public static ReductionResult TryReduce(ProbedFile input, string output, long target = 0)
    {
        ZipArchive source;
        try { source = ZipFile.OpenRead(input.Path); }
        catch (InvalidDataException) { return ReductionResult.None("This file isn't a readable zip-based document (it may be damaged or password protected)."); }
        catch (IOException ex) { return ReductionResult.None($"The file couldn't be read: {ex.Message}"); }

        using (source)
        {
            var extension = Path.GetExtension(input.Path).ToLowerInvariant();
            var scope = ScopeOf(extension);
            var entries = Ordered(source, extension);
            bool anyPicture = scope != PictureScope.None && entries.Any(e => IsPicture(e.FullName, scope));
            VipsRuntime.EnsureInitialized();

            string? best = null;
            long bestSize = long.MaxValue;
            var rungs = ReductionLadder.For(target);
            try
            {
                for (int i = 0; i < rungs.Count; i++)
                {
                    if (i > 0 && !anyPicture) break; // nothing but packing can change
                    var candidate = $"{output}.step{i}.tmp";
                    try
                    {
                        Write(entries, candidate, rungs[i], scope);
                        if (!SameEntries(candidate, entries)) { TryDelete(candidate); continue; }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or VipsException or UnauthorizedAccessException)
                    {
                        TryDelete(candidate);
                        if (i == 0) return ReductionResult.None($"The document couldn't be repacked: {ex.Message.Split('\n')[0]}");
                        continue;
                    }
                    long size = new FileInfo(candidate).Length;
                    if (size < bestSize)
                    {
                        if (best is not null) TryDelete(best);
                        best = candidate;
                        bestSize = size;
                    }
                    else TryDelete(candidate);
                    if (target > 0 && bestSize <= target) break;
                }
                if (best is null) return ReductionResult.None("The document couldn't be repacked.");
                File.Move(best, output, overwrite: true);
                best = null;
                return ReductionResult.Done;
            }
            finally
            {
                if (best is not null) TryDelete(best);
            }
        }
    }

    private enum PictureScope { None, Media, OdfPictures, Epub }

    private static PictureScope ScopeOf(string extension) => extension switch
    {
        ".zip" => PictureScope.None,
        ".odt" or ".odp" or ".ods" => PictureScope.OdfPictures,
        ".epub" => PictureScope.Epub,
        _ => PictureScope.Media,
    };

    private static List<ZipArchiveEntry> Ordered(ZipArchive source, string extension)
    {
        var list = source.Entries.ToList();
        if (extension is ".odt" or ".odp" or ".ods" or ".epub")
        {
            var mimetype = list.FirstOrDefault(e => e.FullName == "mimetype");
            if (mimetype is not null) { list.Remove(mimetype); list.Insert(0, mimetype); }
        }
        return list;
    }

    private static bool IsPicture(string name, PictureScope scope)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png")) return false;
        var lower = name.Replace('\\', '/').ToLowerInvariant();
        return scope switch
        {
            PictureScope.Media => lower.Contains("/media/"),
            PictureScope.OdfPictures => lower.StartsWith("pictures/", StringComparison.Ordinal),
            PictureScope.Epub => !lower.StartsWith("meta-inf/", StringComparison.Ordinal),
            _ => false,
        };
    }

    private static void Write(List<ZipArchiveEntry> entries, string path, Rung rung, PictureScope scope)
    {
        using var stream = File.Create(path);
        using var copy = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            var written = copy.CreateEntry(entry.FullName, entry.FullName == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.SmallestSize);
            written.LastWriteTime = entry.LastWriteTime;
            written.ExternalAttributes = entry.ExternalAttributes;
            using var to = written.Open();
            if (!rung.IsLossless && entry.Length is > 0 and <= LargestPicture && IsPicture(entry.FullName, scope))
            {
                byte[] data;
                using (var from = entry.Open())
                using (var buffer = new MemoryStream((int)entry.Length))
                {
                    from.CopyTo(buffer);
                    data = buffer.ToArray();
                }
                var smaller = Reencode(data, Path.GetExtension(entry.FullName).Equals(".png", StringComparison.OrdinalIgnoreCase), rung);
                to.Write(smaller ?? data);
            }
            else
            {
                using var from = entry.Open();
                from.CopyTo(to);
            }
        }
    }

    /// <summary>The picture re-encoded in the same format, or null when that isn't clearly smaller (or isn't safe).</summary>
    internal static byte[]? Reencode(byte[] data, bool png, Rung rung)
    {
        try
        {
            using var image = Image.NewFromBuffer(data);
            if ((long)image.Width * image.Height > LargestPixels) return null;
            // An orientation tag changes how the picture is shown; dropping it would turn the picture, so leave those alone.
            if (image.GetTypeOf("orientation") != 0 && image.Get("orientation") is int o && o > 1) return null;
            using var shrunk = ReductionLadder.Shrunk(image, rung.MaxEdge);
            var working = shrunk ?? image;
            byte[]? result = png ? EncodePng(working, rung) : EncodeJpegPicture(working, rung);
            return result is not null && result.Length < data.Length ? result : null;
        }
        catch (VipsException) { return null; } // a picture libvips can't read stays exactly as it was
    }

    private static byte[]? EncodeJpegPicture(Image image, Rung rung)
    {
        if (image.Bands is not (1 or 3)) return null; // CMYK and the like are left alone
        if (image.Format != Enums.BandFormat.Uchar) return null;
        return ReductionLadder.EncodeJpeg(image, rung.Quality, keepProfile: true);
    }

    private static byte[]? EncodePng(Image image, Rung rung)
    {
        var lossless = image.PngsaveBuffer(compression: 9, keep: Enums.ForeignKeep.Icc);
        bool colour = image.Bands is 3 or 4;
        if (rung.Quality >= 82 || !colour) return lossless;
        try
        {
            // Quantised to a palette (with alpha where there is some): still a PNG with the same name.
            var palette = image.PngsaveBuffer(compression: 9, palette: true, q: rung.Quality, effort: 7, dither: 0.6, keep: Enums.ForeignKeep.Icc);
            return palette.Length < lossless.Length ? palette : lossless;
        }
        catch (VipsException) { return lossless; } // no quantiser in this libvips build
    }

    private static bool SameEntries(string path, List<ZipArchiveEntry> expected)
    {
        using var check = ZipFile.OpenRead(path);
        if (check.Entries.Count != expected.Count) return false;
        var names = check.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
        return expected.All(e => names.Contains(e.FullName));
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
