using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Core;
using Toolbox.Core.Actions;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;

namespace Toolbox.Processing.Pdf;

/// <summary>What <see cref="PdfJoin.Join"/> made: the file, its page count, and the inputs it left out (with the reason, in plain English).</summary>
public sealed record PdfJoinResult(string Path, int Pages, IReadOnlyList<string> Skipped);

/// <summary>
/// Joins PDFs and pictures, in the order given, into one PDF (PDFsharp, pinned 6.2.x). PDF pages are
/// imported as they are; each run of pictures becomes pages the way Images to PDF makes them. The file
/// is written beside its final name, opened again and its page count checked before it is moved into place.
/// </summary>
public static class PdfJoin
{
    /// <summary>
    /// Joins <paramref name="files"/> into <paramref name="output"/> (which must not exist yet). Files that cannot be
    /// joined (password protected, signed, damaged, or not a PDF or picture) are skipped and named in
    /// <see cref="PdfJoinResult.Skipped"/>. Throws <see cref="ProcessingException"/> when nothing is left to join or the result fails its check.
    /// </summary>
    public static PdfJoinResult Join(IReadOnlyList<string> files, string output, CancellationToken cancellation = default)
    {
        VipsRuntime.EnsureInitialized();
        var imageKinds = CapabilityMap.Get(CapabilityMap.Ids.ImagesToPdf).Inputs;
        var skipped = new List<string>();
        var parts = new List<Part>();
        foreach (var path in files)
        {
            var probed = FileProbe.Probe(path);
            string name = System.IO.Path.GetFileName(path);
            if (!probed.IsUsable) { skipped.Add($"{name}: {probed.Problem ?? "it can't be read"}"); continue; }
            if (probed.Kind == FileKind.Pdf) parts.Add(new Part(probed, null));
            else if (imageKinds.Contains(probed.Kind))
            {
                // Pictures next to each other are made into pages together.
                if (parts.Count > 0 && parts[^1].Images is { } run) run.Add(probed);
                else parts.Add(new Part(probed, [probed]));
            }
            else skipped.Add($"{name}: only PDFs and pictures can be joined");
        }

        var opened = new List<PdfSharp.Pdf.PdfDocument>();
        var temporary = new List<string>();
        var tempOutput = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var joined = new PdfSharp.Pdf.PdfDocument();
            joined.Info.Creator = "File Toolbox";
            int expected = 0;
            foreach (var part in parts)
            {
                cancellation.ThrowIfCancellationRequested();
                string source;
                string label = part.Images is null ? part.File.Name : "pictures";
                if (part.Images is { } images)
                {
                    source = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"amirlap-join-{Guid.NewGuid():N}.pdf");
                    temporary.Add(source);
                    try { PdfComposer.ImagesToPdf(images, new PdfPageOptions(), source, null, cancellation); }
                    catch (Exception ex) when (ex is ProcessingException or NetVips.VipsException or IOException)
                    {
                        skipped.Add($"{string.Join(", ", images.Select(i => i.Name))}: the picture(s) could not be read");
                        continue;
                    }
                }
                else source = part.File.Path;

                PdfSharp.Pdf.PdfDocument document;
                try { document = PdfReader.Open(source, PdfDocumentOpenMode.Import); }
                catch (Exception ex) when (ex is PdfReaderException or IOException or InvalidOperationException or NotImplementedException or ArgumentException)
                {
                    skipped.Add($"{label}: it can't be opened (it may be password protected or damaged)");
                    continue;
                }
                opened.Add(document);
                if (part.Images is null)
                {
                    if (IsEncrypted(source)) { skipped.Add($"{label}: it is password protected"); continue; }
                    if (document.Internals.GetAllObjects().OfType<PdfDictionary>().Any(x => x.Elements.ContainsKey("/ByteRange")))
                    {
                        skipped.Add($"{label}: it is signed, and joining would break the signature");
                        continue;
                    }
                }
                foreach (var page in document.Pages) joined.AddPage(page);
                expected += document.PageCount;
            }

            if (expected == 0) throw new ProcessingException("There is nothing to join: none of the files could be used.");
            cancellation.ThrowIfCancellationRequested();
            joined.Save(tempOutput);

            // Check: it opens again and has every page.
            using (var check = PdfReader.Open(tempOutput, PdfDocumentOpenMode.Import))
                if (check.PageCount != expected)
                    throw new ProcessingException($"The joined PDF has {check.PageCount} pages but {expected} were expected, so it was not kept.");
            File.Move(tempOutput, output, overwrite: false);
            return new PdfJoinResult(output, expected, skipped);
        }
        finally
        {
            foreach (var document in opened) document.Dispose();
            foreach (var path in temporary) TryDelete(path);
            TryDelete(tempOutput);
        }
    }

    /// <summary>True when the file's last trailer (or cross-reference stream) names an /Encrypt entry.</summary>
    private static bool IsEncrypted(string path)
    {
        using var stream = File.OpenRead(path);
        int length = (int)Math.Min(stream.Length, 65536);
        stream.Seek(-length, SeekOrigin.End);
        var tail = new byte[length];
        stream.ReadExactly(tail);
        return System.Text.Encoding.Latin1.GetString(tail).Contains("/Encrypt", StringComparison.Ordinal);
    }

    private sealed record Part(ProbedFile File, List<ProbedFile>? Images);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
