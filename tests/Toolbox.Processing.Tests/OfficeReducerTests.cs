using System.IO.Compression;
using NetVips;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Files;

namespace Toolbox.Processing.Tests;

/// <summary>Resizing Office, ODF and EPUB packages: pictures shrink, names and ordering stay, the ladder stops when the target is met.</summary>
public sealed class OfficeReducerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "amirlap-office-" + Guid.NewGuid().ToString("N"));

    public OfficeReducerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string P(string name) => Path.Combine(_dir, name);

    private static byte[] Entry(string path, string name)
    {
        using var zip = ZipFile.OpenRead(path);
        using var s = zip.GetEntry(name)!.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string[] Names(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.Select(e => e.FullName).ToArray();
    }

    private string MakeDocx(string name, string folder = "word")
    {
        var path = P(name);
        ReducerFixtures.WriteZip(path,
        [
            ("[Content_Types].xml", ReducerFixtures.Text("<Types/>"), false),
            ($"{folder}/document.xml", ReducerFixtures.Text("<doc/>"), false),
            ($"{folder}/media/image1.jpeg", ReducerFixtures.Jpeg(1600, 1200, 3), false),
            ($"{folder}/media/image2.jpg", ReducerFixtures.Jpeg(1400, 1000, 3, 97), false),
            ($"{folder}/media/image3.png", ReducerFixtures.Png(600, 400, alpha: true), false),
            ($"{folder}/media/image4.gif", ReducerFixtures.Text("GIF89a-not-touched"), false),
            ($"{folder}/media/image5.emf", ReducerFixtures.Text("emf-not-touched"), false),
            ($"{folder}/_rels/document.xml.rels", ReducerFixtures.Text("<Relationships/>"), false),
        ]);
        return path;
    }

    private static void AssertDecodes(string path, string name, int minWidth = 1)
    {
        using var image = Image.NewFromBuffer(Entry(path, name));
        Assert.True(image.Width >= minWidth && image.Height > 0);
    }

    [Fact]
    public void Docx_with_two_photos_gets_smaller_and_keeps_every_name()
    {
        var input = MakeDocx("a.docx");
        var output = P("a.out.docx");
        var result = OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 1);
        Assert.True(result.Produced, result.Reason);
        Assert.True(new FileInfo(output).Length < new FileInfo(input).Length * 0.6);
        Assert.Equal(Names(input), Names(output));
        Assert.Contains("[Content_Types].xml", Names(output));
        foreach (var n in new[] { "word/media/image1.jpeg", "word/media/image2.jpg", "word/media/image3.png" }) AssertDecodes(output, n);
        Assert.Equal(Entry(input, "word/media/image4.gif"), Entry(output, "word/media/image4.gif"));
        Assert.Equal(Entry(input, "word/media/image5.emf"), Entry(output, "word/media/image5.emf"));
        Assert.Equal(Entry(input, "word/document.xml"), Entry(output, "word/document.xml"));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public void Png_with_alpha_stays_a_png_with_transparency()
    {
        var input = MakeDocx("alpha.docx");
        var output = P("alpha.out.docx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 1).Produced);
        using var image = Image.NewFromBuffer(Entry(output, "word/media/image3.png"));
        Assert.True(image.HasAlpha());
        Assert.Equal(600, image.Width);
        using var corner = image.ExtractBand(image.Bands - 1).Crop(2, 2, 4, 4);
        Assert.Equal(0, corner.Avg());
    }

    [Fact]
    public void Pptx_pictures_under_ppt_media_shrink()
    {
        var input = P("s.pptx");
        ReducerFixtures.WriteZip(input,
        [
            ("[Content_Types].xml", ReducerFixtures.Text("<Types/>"), false),
            ("ppt/slides/slide1.xml", ReducerFixtures.Text("<sld/>"), false),
            ("ppt/media/image1.jpeg", ReducerFixtures.Jpeg(1800, 1200, 3), false),
            ("ppt/media/image2.png", ReducerFixtures.Png(900, 600, alpha: false), false),
        ]);
        var output = P("s.out.pptx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 1).Produced);
        Assert.True(new FileInfo(output).Length < new FileInfo(input).Length);
        Assert.Equal(Names(input), Names(output));
        AssertDecodes(output, "ppt/media/image1.jpeg");
        AssertDecodes(output, "ppt/media/image2.png");
        Assert.True(Entry(output, "ppt/media/image1.jpeg").Length < Entry(input, "ppt/media/image1.jpeg").Length / 2);
    }

    [Fact]
    public void Odt_keeps_mimetype_first_and_stored_and_shrinks_Pictures()
    {
        var input = P("t.odt");
        ReducerFixtures.WriteZip(input,
        [
            ("mimetype", ReducerFixtures.Text("application/vnd.oasis.opendocument.text"), true),
            ("content.xml", ReducerFixtures.Text("<content/>"), false),
            ("Pictures/100000.jpg", ReducerFixtures.Jpeg(1600, 1200, 3), false),
            ("META-INF/manifest.xml", ReducerFixtures.Text("<manifest/>"), false),
        ]);
        var output = P("t.out.odt");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 1).Produced);
        Assert.Equal("mimetype", Names(output)[0]);
        Assert.Equal(0, ReducerFixtures.Methods(output)["mimetype"]);
        Assert.Equal(Names(input), Names(output));
        Assert.True(new FileInfo(output).Length < new FileInfo(input).Length * 0.6);
        AssertDecodes(output, "Pictures/100000.jpg");
    }

    [Fact]
    public void Epub_images_shrink_and_mimetype_stays_stored()
    {
        var input = P("b.epub");
        ReducerFixtures.WriteZip(input,
        [
            ("mimetype", ReducerFixtures.Text("application/epub+zip"), true),
            ("META-INF/container.xml", ReducerFixtures.Text("<container/>"), false),
            ("OEBPS/images/cover.jpg", ReducerFixtures.Jpeg(1500, 1000, 3), false),
            ("OEBPS/content.opf", ReducerFixtures.Text("<package/>"), false),
        ]);
        var output = P("b.out.epub");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 1).Produced);
        Assert.Equal("mimetype", Names(output)[0]);
        Assert.Equal(0, ReducerFixtures.Methods(output)["mimetype"]);
        Assert.True(Entry(output, "OEBPS/images/cover.jpg").Length < Entry(input, "OEBPS/images/cover.jpg").Length);
    }

    [Fact]
    public void Easy_target_stops_at_the_lossless_repack_and_leaves_pictures_alone()
    {
        var input = MakeDocx("easy.docx");
        var output = P("easy.out.docx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: long.MaxValue).Produced);
        Assert.Equal(Entry(input, "word/media/image1.jpeg"), Entry(output, "word/media/image1.jpeg"));
    }

    [Fact]
    public void Middle_target_is_met_with_less_damage_than_the_smallest_possible()
    {
        var input = MakeDocx("mid.docx");
        var smallest = P("mid.min.docx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), smallest, target: 1).Produced);
        long target = (new FileInfo(input).Length + new FileInfo(smallest).Length) / 2;
        var output = P("mid.out.docx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target).Produced);
        Assert.True(new FileInfo(output).Length <= target);
        Assert.True(new FileInfo(output).Length >= new FileInfo(smallest).Length);
        using var image = Image.NewFromBuffer(Entry(output, "word/media/image1.jpeg"));
        Assert.Equal(1600, image.Width); // the long edge wasn't capped, quality alone was enough
    }

    [Fact]
    public void Hopeless_target_returns_the_smallest_output_and_caps_the_edge()
    {
        var input = MakeDocx("tiny.docx");
        var output = P("tiny.out.docx");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(input), output, target: 10).Produced);
        using var image = Image.NewFromBuffer(Entry(output, "word/media/image1.jpeg"));
        Assert.Equal(1000, Math.Max(image.Width, image.Height));
    }

    [Fact]
    public void Zip_without_pictures_is_just_repacked_and_a_damaged_file_gets_a_reason()
    {
        var zip = P("plain.zip");
        ReducerFixtures.WriteZip(zip, [("a.txt", ReducerFixtures.Text(new string('x', 5000)), true)]);
        var output = P("plain.out.zip");
        Assert.True(OfficeReducer.TryReduce(FileProbe.Probe(zip), output, 1).Produced);
        Assert.True(new FileInfo(output).Length < new FileInfo(zip).Length);

        var bad = P("bad.docx");
        File.WriteAllText(bad, "this is not a zip file at all");
        var result = OfficeReducer.TryReduce(FileProbe.Probe(bad), P("bad.out.docx"), 1);
        Assert.False(result.Produced);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.False(File.Exists(P("bad.out.docx")));
    }
}
