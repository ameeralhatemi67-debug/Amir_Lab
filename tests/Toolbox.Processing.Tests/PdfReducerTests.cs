using NetVips;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Files;
using PdfiumDocument = Toolbox.Processing.Pdf.PdfDocument;

namespace Toolbox.Processing.Tests;

/// <summary>Resizing PDFs: eligible pictures become smaller JPEGs, everything else is left exactly as it was, pages never change.</summary>
public sealed class PdfReducerTests : IDisposable
{
    private const int W = 700, H = 500;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "amirlap-pdfreduce-" + Guid.NewGuid().ToString("N"));

    public PdfReducerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string P(string name) => Path.Combine(_dir, name);

    private static string Dict(int w, int h, string cs, int bpc, string? filter, string extra = "") =>
        $"/Width {w} /Height {h} /ColorSpace {cs} /BitsPerComponent {bpc} {(filter is null ? "" : $"/Filter {filter}")} {extra}";

    private static (string, byte[]) RgbJpeg() => (Dict(W, H, "/DeviceRGB", 8, "/DCTDecode"), ReducerFixtures.Jpeg(W, H, 3, 96));
    private static (string, byte[]) GrayJpeg() => (Dict(W, H, "/DeviceGray", 8, "/DCTDecode"), ReducerFixtures.Jpeg(W, H, 1, 96));
    private static (string, byte[]) FlateRgb() => (Dict(W, H, "/DeviceRGB", 8, "/FlateDecode"), ReducerFixtures.Zlib(ReducerFixtures.PhotoPixels(W, H, 3, 3)));

    private static (string, byte[]) FlateRgbPredicted() =>
        (Dict(W, H, "/DeviceRGB", 8, "/FlateDecode", $"/DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {W} >>"),
         ReducerFixtures.Zlib(ReducerFixtures.PngPredict(ReducerFixtures.PhotoPixels(W, H, 3, 5), W, H, 3)));

    private string Make(string name, IReadOnlyList<(string, byte[])> images, string extra = "")
    {
        var path = P(name);
        File.WriteAllBytes(path, ReducerFixtures.RawPdf(images, 2, extra));
        return path;
    }

    private static List<PdfDictionary> ImagesOf(string path)
    {
        using var pdf = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        // The dictionaries stay readable after the document is disposed because PDFsharp keeps its objects in memory.
        return pdf.Internals.GetAllObjects().OfType<PdfDictionary>().Where(d => d.Elements.GetName("/Subtype") == "/Image")
            .OrderBy(d => d.Elements.GetInteger("/Height")).ThenBy(d => d.Elements.GetInteger("/Width")).ThenBy(d => d.Elements.GetInteger("/BitsPerComponent")).ToList();
    }

    private static void AssertSamePages(string input, string output)
    {
        using var a = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        using var b = PdfReader.Open(output, PdfDocumentOpenMode.Import);
        Assert.Equal(a.PageCount, b.PageCount);
        using var pdfium = PdfiumDocument.Open(output);
        Assert.Equal(a.PageCount, pdfium.PageCount);
        using var rendered = pdfium.RenderPage(1, 72, out _);
        Assert.True(rendered.Width > 100);
    }

    private ReductionResult Reduce(string input, string output, long target = 1) => PdfReducer.TryReduce(FileProbe.Probe(input), output, target);

    [Fact]
    public void Rgb_and_gray_jpegs_and_flate_pictures_all_shrink_and_pages_stay()
    {
        var input = Make("all.pdf", [RgbJpeg(), GrayJpeg(), FlateRgb(), FlateRgbPredicted()]);
        var output = P("all.out.pdf");
        var result = Reduce(input, output);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < new FileInfo(input).Length * 0.5);
        AssertSamePages(input, output);
        foreach (var image in ImagesOf(output))
        {
            Assert.Equal("/DCTDecode", image.Elements.GetName("/Filter"));
            Assert.False(image.Elements.ContainsKey("/DecodeParms"));
            using var decoded = Image.NewFromBuffer(image.Stream.Value);
            Assert.Equal(image.Elements.GetInteger("/Width"), decoded.Width);
            Assert.Equal(image.Elements.GetInteger("/Height"), decoded.Height);
        }
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Flate_picture_keeps_its_pixels_with_and_without_a_predictor(bool predicted)
    {
        var (dict, stream) = predicted ? FlateRgbPredicted() : FlateRgb();
        var input = Make("flate.pdf", [(dict, stream)]);
        var output = P("flate.out.pdf");
        Assert.True(PdfReducer.TryReduce(FileProbe.Probe(input), output, target: 0).Produced);
        var image = ImagesOf(output).Single();
        Assert.Equal("/DCTDecode", image.Elements.GetName("/Filter"));
        using var decoded = Image.NewFromBuffer(image.Stream.Value);
        var expected = ReducerFixtures.PhotoPixels(W, H, 3, predicted ? 5 : 3);
        var actual = decoded.WriteToMemory<byte>();
        double error = 0;
        for (int i = 0; i < expected.Length; i++) error += Math.Abs(expected[i] - actual[i]);
        Assert.True(error / expected.Length < 10, $"mean error {error / expected.Length:F1}: the predictor was reversed wrongly");
    }

    [Fact]
    public void One_bit_indexed_cmyk_masks_and_decode_arrays_are_left_untouched()
    {
        var rng = new Random(1);
        byte[] Random(int n) { var b = new byte[n]; rng.NextBytes(b); return b; }
        var oneBit = Random(100 * 100 / 8 * 8); // 1-bit gray, noisy so it is big enough to be considered
        var indexed = Random(W * H / 4);
        var cmyk = ReducerFixtures.Zlib(Random(200 * 150 * 4));
        var mask = Random(20_000);
        var decode = ReducerFixtures.Zlib(ReducerFixtures.PhotoPixels(W, H, 3, 9));
        var colourKey = ReducerFixtures.Zlib(ReducerFixtures.PhotoPixels(W, H, 3, 13));
        var images = new List<(string, byte[])>
        {
            (Dict(800, 100, "/DeviceGray", 1, null), oneBit),
            (Dict(W, H / 4, "[/Indexed /DeviceRGB 255 <" + new string('A', 1536).Replace("AA", "0F") + ">]", 8, null), indexed),
            (Dict(200, 150, "/DeviceCMYK", 8, "/FlateDecode"), cmyk),
            (Dict(300, 200, "/DeviceGray", 1, null, "/ImageMask true"), mask),
            (Dict(W, H, "/DeviceRGB", 8, "/FlateDecode", "/Decode [1 0 1 0 1 0]"), decode),
            (Dict(W, H + 1, "/DeviceRGB", 8, "/FlateDecode", "/Mask [0 5 0 5 0 5]"), colourKey),
        };
        // The key-masked picture has the wrong length on purpose (height+1) only in its dictionary; fix it by providing matching data.
        images[5] = (Dict(W, H, "/DeviceRGB", 8, "/FlateDecode", "/Mask [0 5 0 5 0 5]"), colourKey);
        var input = Make("skip.pdf", images);
        var output = P("skip.out.pdf");
        Assert.True(Reduce(input, output).Produced);
        AssertSamePages(input, output);
        var before = ImagesOf(input);
        var after = ImagesOf(output);
        Assert.Equal(before.Count, after.Count);
        for (int i = 0; i < before.Count; i++)
        {
            Assert.Equal(before[i].Stream.Value, after[i].Stream.Value);
            Assert.Equal(before[i].Elements.GetName("/Filter"), after[i].Elements.GetName("/Filter"));
        }
    }

    [Fact]
    public void Soft_mask_pictures_are_not_converted_but_their_owner_is()
    {
        var alpha = ReducerFixtures.Zlib(ReducerFixtures.PhotoPixels(W, H, 1, 21));
        var images = new List<(string, byte[])>
        {
            (Dict(W, H, "/DeviceRGB", 8, "/FlateDecode", "/SMask 6 0 R"), FlateRgb().Item2),
            (Dict(W, H, "/DeviceGray", 8, "/FlateDecode"), alpha),
        };
        // Object numbers: pictures start at 5 for a two page file, so the owner is 5 and the soft mask 6.
        var input = Make("smask.pdf", images);
        var output = P("smask.out.pdf");
        Assert.True(PdfReducer.TryReduce(FileProbe.Probe(input), output, 0).Produced);
        var filters = ImagesOf(output).Select(i => i.Elements.GetName("/Filter")).OrderBy(x => x).ToArray();
        Assert.Equal(["/DCTDecode", "/FlateDecode"], filters);
        AssertSamePages(input, output);
    }

    [Fact]
    public void Signed_pdf_is_refused_with_a_reason()
    {
        var input = Make("signed.pdf", [RgbJpeg()], "<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 10 20 30] /Contents <00> >>");
        var output = P("signed.out.pdf");
        var result = Reduce(input, output);
        Assert.False(result.Produced);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void Garbage_file_gets_a_reason_instead_of_an_exception()
    {
        var input = P("junk.pdf");
        File.WriteAllText(input, "%PDF-1.4 this is not a pdf");
        var result = Reduce(input, P("junk.out.pdf"));
        Assert.False(result.Produced);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void Easy_target_keeps_the_pictures_and_hard_target_goes_down_the_ladder()
    {
        var input = Make("ladder.pdf", [RgbJpeg(), FlateRgb()]);
        var easy = P("easy.out.pdf");
        Assert.True(Reduce(input, easy, long.MaxValue).Produced);
        Assert.Equal(ImagesOf(input).Select(i => i.Stream.Value.Length), ImagesOf(easy).Select(i => i.Stream.Value.Length));

        var hard = P("hard.out.pdf");
        Assert.True(Reduce(input, hard, 1).Produced);
        var capped = ImagesOf(hard).Max(i => Math.Max(i.Elements.GetInteger("/Width"), i.Elements.GetInteger("/Height")));
        Assert.True(capped <= 700); // the ladder's last steps never enlarge, and small pictures are never scaled up
        Assert.True(new FileInfo(hard).Length < new FileInfo(easy).Length);

        // A target between the two is met by an early step: bigger than the hardest result, no larger than the target.
        long target = (new FileInfo(easy).Length + new FileInfo(hard).Length) / 2;
        var middle = P("middle.out.pdf");
        Assert.True(Reduce(input, middle, target).Produced);
        Assert.True(new FileInfo(middle).Length <= target);
        Assert.True(new FileInfo(middle).Length >= new FileInfo(hard).Length);
    }

    [Fact]
    public void Large_photo_is_downsampled_on_the_last_steps_and_dimensions_follow()
    {
        var (dict, stream) = (Dict(2600, 1000, "/DeviceRGB", 8, "/DCTDecode"), ReducerFixtures.Jpeg(2600, 1000, 3, 98));
        var input = Make("big.pdf", [(dict, stream)]);
        var output = P("big.out.pdf");
        Assert.True(Reduce(input, output, 10).Produced);
        var image = ImagesOf(output).Single();
        Assert.Equal(1000, image.Elements.GetInteger("/Width"));
        Assert.Equal(385, image.Elements.GetInteger("/Height"));
        using var decoded = Image.NewFromBuffer(image.Stream.Value);
        Assert.Equal(1000, decoded.Width);
        AssertSamePages(input, output);
    }

    [Fact]
    public void Png_predictor_reversal_roundtrips_every_filter_type()
    {
        var raw = ReducerFixtures.PhotoPixels(37, 11, 3, 2);
        var back = PngPredictor.Reverse(ReducerFixtures.PngPredict(raw, 37, 11, 3), 37 * 3, 3, 11);
        Assert.Equal(raw, back);
        Assert.Null(PngPredictor.Reverse([9, 1, 2, 3], 3, 1, 1)); // unknown filter byte
        Assert.Null(PngPredictor.Reverse([0, 1], 3, 1, 1)); // too short
    }
}
