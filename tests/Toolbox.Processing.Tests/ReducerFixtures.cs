using System.IO.Compression;
using System.Text;
using NetVips;

namespace Toolbox.Processing.Tests;

/// <summary>Pictures, zip packages and hand-built PDFs for the resize tests, all made in code.</summary>
internal static class ReducerFixtures
{
    /// <summary>Smooth colour with a little noise: compresses well as JPEG, badly as Flate. Interleaved, <paramref name="bands"/> bytes per pixel.</summary>
    public static byte[] PhotoPixels(int width, int height, int bands, int seed = 7)
    {
        var rng = new Random(seed);
        var data = new byte[width * height * bands];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int b = 0; b < bands; b++)
                {
                    double v = 128 + 70 * Math.Sin((x + b * 40) / 37.0) + 50 * Math.Cos((y - b * 25) / 29.0) + rng.Next(-4, 5);
                    data[(y * width + x) * bands + b] = (byte)Math.Clamp((int)v, 0, 255);
                }
        return data;
    }

    private static Image FromPixels(byte[] pixels, int width, int height, int bands) =>
        Image.NewFromMemoryCopy<byte>(pixels, width, height, bands, Enums.BandFormat.Uchar)
            .Copy(interpretation: bands == 1 ? Enums.Interpretation.Bw : Enums.Interpretation.Srgb);

    public static byte[] Jpeg(int width, int height, int bands, int quality = 95)
    {
        using var image = FromPixels(PhotoPixels(width, height, bands), width, height, bands);
        return image.JpegsaveBuffer(q: quality, keep: Enums.ForeignKeep.None);
    }

    public static byte[] Png(int width, int height, bool alpha)
    {
        using var rgb = FromPixels(PhotoPixels(width, height, 3, 11), width, height, 3);
        if (!alpha) return rgb.PngsaveBuffer(keep: Enums.ForeignKeep.None);
        using var a = Image.Black(width, height).Linear([1.0], [255.0]).Cast(Enums.BandFormat.Uchar);
        using var hole = a.Mutate(m => m.DrawRect([0.0], 0, 0, width / 4, height / 4, fill: true));
        using var rgba = rgb.Bandjoin(hole);
        return rgba.PngsaveBuffer(keep: Enums.ForeignKeep.None);
    }

    public static byte[] Zlib(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw);
        return ms.ToArray();
    }

    public static void WriteZip(string path, IEnumerable<(string Name, byte[] Data, bool Stored)> entries)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (name, data, stored) in entries)
        {
            var e = zip.CreateEntry(name, stored ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            using var s = e.Open();
            s.Write(data);
        }
    }

    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>The compression method (0 = stored) of each entry, read straight from the central directory.</summary>
    public static Dictionary<string, int> Methods(string path)
    {
        var bytes = File.ReadAllBytes(path);
        int eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int count = BitConverter.ToUInt16(bytes, eocd + 10);
        int pos = (int)BitConverter.ToUInt32(bytes, eocd + 16);
        var result = new Dictionary<string, int>();
        for (int i = 0; i < count; i++)
        {
            int method = BitConverter.ToUInt16(bytes, pos + 10);
            int nameLength = BitConverter.ToUInt16(bytes, pos + 28), extra = BitConverter.ToUInt16(bytes, pos + 30), comment = BitConverter.ToUInt16(bytes, pos + 32);
            result[Encoding.UTF8.GetString(bytes, pos + 46, nameLength)] = method;
            pos += 46 + nameLength + extra + comment;
        }
        return result;
    }

    /// <summary>A PDF written by hand so each picture's dictionary is exactly what a test needs. Every page draws every picture.</summary>
    public static byte[] RawPdf(IReadOnlyList<(string Dict, byte[] Stream)> images, int pages = 2, string extraObject = "")
    {
        var objects = new List<byte[]>();
        int first = 3 + pages; // objects: 1 catalog, 2 pages, 3.. pages, then pictures, then content, then extra
        int content = first + images.Count;
        var xobjects = string.Join(" ", images.Select((_, i) => $"/Im{i} {first + i} 0 R"));
        objects.Add(Text("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Text($"<< /Type /Pages /Count {pages} /Kids [{string.Join(" ", Enumerable.Range(0, pages).Select(p => $"{3 + p} 0 R"))}] >>"));
        for (int p = 0; p < pages; p++)
            objects.Add(Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /XObject << {xobjects} >> >> /Contents {content} 0 R >>"));
        foreach (var (dict, stream) in images)
            objects.Add(Concat(Text($"<< /Type /XObject /Subtype /Image {dict} /Length {stream.Length} >>\nstream\n"), stream, Text("\nendstream")));
        var draw = new StringBuilder();
        for (int i = 0; i < images.Count; i++) draw.Append($"q 80 0 0 80 {10 + i % 6 * 90} {700 - i / 6 * 90} cm /Im{i} Do Q\n");
        objects.Add(Concat(Text($"<< /Length {draw.Length} >>\nstream\n{draw}endstream"), []));
        if (extraObject.Length > 0) objects.Add(Text(extraObject));

        using var ms = new MemoryStream();
        void Put(byte[] b) => ms.Write(b);
        Put(Text("%PDF-1.5\n"));
        var offsets = new List<long>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            Put(Text($"{i + 1} 0 obj\n"));
            Put(objects[i]);
            Put(Text("\nendobj\n"));
        }
        long xref = ms.Position;
        var table = new StringBuilder($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) table.Append($"{o:D10} 00000 n \n");
        table.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Put(Text(table.ToString()));
        return ms.ToArray();
    }

    public static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    /// <summary>PNG-filter every row (filters 1 to 4 in turn) the way a PDF producer does for /Predictor 15.</summary>
    public static byte[] PngPredict(byte[] raw, int width, int height, int bands)
    {
        int row = width * bands;
        var output = new byte[(row + 1) * height];
        for (int y = 0; y < height; y++)
        {
            byte filter = (byte)(1 + y % 4);
            output[y * (row + 1)] = filter;
            for (int x = 0; x < row; x++)
            {
                int cur = raw[y * row + x];
                int a = x >= bands ? raw[y * row + x - bands] : 0;
                int b = y > 0 ? raw[(y - 1) * row + x] : 0;
                int c = y > 0 && x >= bands ? raw[(y - 1) * row + x - bands] : 0;
                int predicted = filter switch
                {
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    _ => Paeth(a, b, c),
                };
                output[y * (row + 1) + 1 + x] = (byte)(cur - predicted);
            }
        }
        return output;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
