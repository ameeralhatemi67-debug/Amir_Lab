using System.IO.Compression;
using NetVips;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Toolbox.Processing.Files;

/// <summary>
/// Finds the picture objects of a PDF that can be re-encoded safely and rewrites them as JPEG at a ladder step.
/// Anything it doesn't fully understand (1-bit, Indexed, CMYK, masks it can't honour, JPX, /Decode ...) is left exactly as it was.
/// </summary>
internal static class PdfImages
{
    private const int SmallestStream = 6_000;
    private const long LargestRaster = 300_000_000;

    /// <summary>Rewrites every eligible picture in <paramref name="pdf"/>; returns how many were changed.</summary>
    public static int Apply(PdfDocument pdf, Rung rung)
    {
        var dictionaries = pdf.Internals.GetAllObjects().OfType<PdfDictionary>().ToList();
        var masks = MaskObjects(dictionaries);
        int changed = 0;
        foreach (var image in dictionaries)
        {
            if (Name(image.Elements["/Subtype"]) != "/Image" || masks.Contains(image)) continue;
            try
            {
                if (Reencode(image, rung)) changed++;
            }
            catch (VipsException) { } // a picture libvips can't read stays intact
            catch (InvalidDataException) { } // so does a damaged Flate stream
        }
        return changed;
    }

    /// <summary>Soft masks and explicit masks are other pictures' alpha; they are never touched.</summary>
    private static HashSet<PdfObject> MaskObjects(List<PdfDictionary> dictionaries)
    {
        var set = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance as IEqualityComparer<PdfObject> ?? throw new InvalidOperationException());
        foreach (var d in dictionaries)
        {
            foreach (var key in new[] { "/SMask", "/Mask" })
                if (Resolve(d.Elements[key]) is PdfObject mask) set.Add(mask);
        }
        return set;
    }

    private static bool Reencode(PdfDictionary image, Rung rung)
    {
        if (image.Stream?.Value is not { Length: >= SmallestStream } raw) return false;
        var e = image.Elements;
        if (Resolve(e["/ImageMask"]) is PdfBoolean { Value: true }) return false;
        if (e.ContainsKey("/Decode") || e.ContainsKey("/SMaskInData") || e.ContainsKey("/Alternates")) return false;
        if (Resolve(e["/Mask"]) is PdfArray) return false; // colour-key mask
        if (Resolve(e["/SMask"]) is PdfDictionary smask && smask.Elements.ContainsKey("/Matte")) return false;

        int width = Int(e["/Width"]), height = Int(e["/Height"]);
        int comps = Components(image);
        if (width <= 0 || height <= 0 || comps == 0) return false;
        if ((long)width * height * comps > LargestRaster) return false;
        if (!TryFilter(image, out var filter)) return false;
        var parms = Parms(image, out bool parmsOk);
        if (!parmsOk) return false;
        int bpc = Int(e["/BitsPerComponent"]);

        Image? decoded = null;
        bool fromFlate = false;
        try
        {
            if (filter == "/DCTDecode")
            {
                if (bpc is not (0 or 8)) return false;
                if (parms is not null && parms.Elements.ContainsKey("/ColorTransform")) return false;
                decoded = Image.NewFromBuffer(raw);
                if (decoded.Bands != comps || decoded.Width != width || decoded.Height != height) return false;
            }
            else if (filter is null or "/FlateDecode")
            {
                if (bpc != 8) return false;
                fromFlate = true;
                var pixels = Pixels(raw, filter is not null, parms, width, height, comps);
                if (pixels is null || !Photographic(pixels, comps, width * height)) return false;
                decoded = Image.NewFromMemoryCopy<byte>(pixels, width, height, comps, Enums.BandFormat.Uchar)
                    .Copy(interpretation: comps == 3 ? Enums.Interpretation.Srgb : Enums.Interpretation.Bw);
            }
            else return false;

            using var shrunk = ReductionLadder.Shrunk(decoded, rung.MaxEdge);
            var working = shrunk ?? decoded;
            var jpeg = ReductionLadder.EncodeJpeg(working, rung.Quality, keepProfile: false);
            // A re-encode must pay for itself; pictures that were raw pixels must pay clearly (flat graphics stay lossless).
            bool pays = fromFlate ? jpeg.Length < raw.Length * 0.6 : jpeg.Length < raw.Length;
            if (!pays) return false;

            image.Stream.Value = jpeg;
            e.SetName("/Filter", "/DCTDecode");
            e.Remove("/DecodeParms");
            e.Remove("/DP");
            if (shrunk is not null)
            {
                e.SetInteger("/Width", working.Width);
                e.SetInteger("/Height", working.Height);
            }
            return true;
        }
        finally { decoded?.Dispose(); }
    }

    /// <summary>The raw 8-bit samples of a Flate (or unfiltered) picture, width*height*comps bytes, or null when not sure.</summary>
    private static byte[]? Pixels(byte[] stream, bool flate, PdfDictionary? parms, int width, int height, int comps)
    {
        long expected = (long)width * height * comps;
        byte[] data = stream;
        if (flate)
        {
            using var input = new MemoryStream(stream);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            long limit = expected + height + 16; // predictor tags add one byte per row
            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
                if (output.Length > limit) break;
            }
            data = output.ToArray();
        }

        int predictor = parms is null ? 1 : Int(parms.Elements["/Predictor"], 1);
        if (predictor == 1)
        {
            if (data.LongLength < expected) return null;
            return data.LongLength == expected ? data : data.AsSpan(0, (int)expected).ToArray();
        }
        if (predictor < 10 || parms is null) return null; // TIFF predictor 2 and the like: skipped
        int colors = Int(parms.Elements["/Colors"], 1), bits = Int(parms.Elements["/BitsPerComponent"], 8), columns = Int(parms.Elements["/Columns"], 1);
        if (colors != comps || bits != 8 || columns != width) return null;
        return PngPredictor.Reverse(data, width * comps, comps, height);
    }

    /// <summary>Photographs have many colours; logos, charts and scans of text have few and are better left lossless.</summary>
    private static bool Photographic(byte[] pixels, int comps, int count)
    {
        int step = Math.Max(1, count / 40_000);
        if (comps == 3)
        {
            var colours = new HashSet<int>();
            for (int p = 0; p < count; p += step)
            {
                int i = p * 3;
                colours.Add(pixels[i] << 16 | pixels[i + 1] << 8 | pixels[i + 2]);
            }
            return colours.Count >= 1500;
        }
        var seen = new bool[256];
        int levels = 0;
        for (int p = 0; p < count; p += step)
            if (!seen[pixels[p]]) { seen[pixels[p]] = true; levels++; }
        return levels >= 100;
    }

    private static int Components(PdfDictionary image)
    {
        var colourSpace = Resolve(image.Elements["/ColorSpace"]);
        if (colourSpace is PdfName name)
            return name.Value switch { "/DeviceRGB" => 3, "/DeviceGray" => 1, _ => 0 };
        if (colourSpace is PdfArray array && array.Elements.Count >= 2 && Name(array.Elements[0]) == "/ICCBased"
            && Resolve(array.Elements[1]) is PdfDictionary profile)
        {
            int n = Int(profile.Elements["/N"]);
            return n is 1 or 3 ? n : 0;
        }
        return 0; // Indexed, CMYK, Cal*, Lab, Separation, named resources: not touched
    }

    /// <summary>The single filter of the stream: null for none; false for a chain or anything unreadable.</summary>
    private static bool TryFilter(PdfDictionary image, out string? filter)
    {
        filter = null;
        var item = Resolve(image.Elements["/Filter"]);
        switch (item)
        {
            case null or PdfNull: return true;
            case PdfName n: filter = n.Value; return true;
            case PdfArray { Elements.Count: 0 }: return true;
            case PdfArray { Elements.Count: 1 } a when Name(a.Elements[0]) is { Length: > 0 } single: filter = single; return true;
            default: return false;
        }
    }

    private static PdfDictionary? Parms(PdfDictionary image, out bool ok)
    {
        ok = true;
        var item = Resolve(image.Elements["/DecodeParms"] ?? image.Elements["/DP"]);
        if (item is PdfArray array)
        {
            if (array.Elements.Count == 0) return null;
            if (array.Elements.Count > 1) { ok = false; return null; }
            item = Resolve(array.Elements[0]);
        }
        if (item is null or PdfNull) return null;
        if (item is PdfDictionary d) return d;
        ok = false;
        return null;
    }

    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference r ? r.Value : item;

    private static string Name(PdfItem? item) => Resolve(item) is PdfName n ? n.Value : "";

    private static int Int(PdfItem? item, int fallback = 0) => Resolve(item) switch
    {
        PdfInteger i => i.Value,
        PdfReal r => (int)r.Value,
        _ => fallback,
    };
}
