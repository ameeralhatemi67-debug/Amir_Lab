using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Processing.Pdf;

namespace Toolbox.Processing.Tests;

public sealed class PdfJoinTests : IDisposable
{
    private readonly Workspace _ws = new();

    public void Dispose() => _ws.Dispose();

    private static List<(double Width, double Height)> Sizes(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return doc.Pages.Cast<PdfPage>().Select(p => (Math.Round(p.Width.Point), Math.Round(p.Height.Point))).ToList();
    }

    [Fact]
    public void Two_pdfs_and_a_picture_join_in_the_order_given()
    {
        var first = _ws.Pdf("first.pdf", 1, width: 300, height: 200);
        var second = _ws.Pdf("second.pdf", 2, width: 400, height: 400);
        var photo = _ws.RotatedJpeg("photo.jpg", 300, 200); // upright 200 x 300: a portrait page
        var output = _ws.PathOf("Joined.pdf");

        var result = PdfJoin.Join([second, photo, first], output);

        Assert.Equal(4, result.Pages);
        Assert.Empty(result.Skipped);
        Assert.Equal(output, result.Path);
        var sizes = Sizes(output);
        Assert.Equal([(400.0, 400.0), (400.0, 400.0)], sizes.Take(2).ToList()); // second.pdf, both pages
        Assert.Equal((595.0, 842.0), sizes[2]);                                // the picture: a portrait A4 page
        Assert.Equal((300.0, 200.0), sizes[3]);                                // first.pdf last
        Assert.Empty(_ws.TempLeftovers());
        Assert.Empty(Directory.GetFiles(_ws.Root, "*.tmp"));
    }

    [Fact]
    public void Pictures_and_pdfs_alternate_and_keep_their_places()
    {
        var a = _ws.Png("a.png", 100, 50);
        var pdf = _ws.Pdf("mid.pdf", 1, width: 250, height: 250);
        var b = _ws.Png("b.png", 50, 100);
        var result = PdfJoin.Join([a, pdf, b], _ws.PathOf("mix.pdf"));
        Assert.Equal(3, result.Pages);
        var sizes = Sizes(result.Path);
        Assert.Equal((842.0, 595.0), sizes[0]); // wide picture: landscape
        Assert.Equal((250.0, 250.0), sizes[1]);
        Assert.Equal((595.0, 842.0), sizes[2]);
    }

    [Fact]
    public void A_password_protected_pdf_is_skipped_with_a_note()
    {
        var good = _ws.Pdf("good.pdf", 2);
        var locked = _ws.PathOf("locked.pdf");
        using (var doc = new PdfSharp.Pdf.PdfDocument())
        {
            doc.AddPage();
            doc.SecuritySettings.OwnerPassword = "owner";
            doc.SecuritySettings.UserPassword = "user";
            doc.Save(locked);
        }
        var note = _ws.PathOf("notes.txt");
        File.WriteAllText(note, "hello");

        var result = PdfJoin.Join([good, locked, note], _ws.PathOf("out.pdf"));

        Assert.Equal(2, result.Pages);
        Assert.Equal(2, result.Skipped.Count);
        Assert.Contains(result.Skipped, s => s.StartsWith("locked.pdf"));
        Assert.Contains(result.Skipped, s => s.StartsWith("notes.txt"));
        Assert.Equal(2, Sizes(result.Path).Count);
    }

    [Fact]
    public void Nothing_usable_is_an_error_and_leaves_no_file()
    {
        var note = _ws.PathOf("notes.txt");
        File.WriteAllText(note, "hello");
        var output = _ws.PathOf("none.pdf");
        Assert.Throws<Toolbox.Core.ProcessingException>(() => PdfJoin.Join([note], output));
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(_ws.Root, "*.tmp"));
    }
}
