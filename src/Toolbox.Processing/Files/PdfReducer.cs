using PdfSharp;
using NetVips;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;

namespace Toolbox.Processing.Files;

/// <summary>
/// PDF files: streams packed at the best Flate level, unused objects dropped, and the pictures re-encoded as JPEG
/// step by step (quality, then a smaller long edge) until the file fits the target.
/// </summary>
public static class PdfReducer
{
    /// <param name="target">Wanted size in bytes. Zero or less means unknown: one moderate step is taken.</param>
    public static ReductionResult TryReduce(ProbedFile input, string output, long target = 0)
    {
        int pages;
        try
        {
            using var probe = PdfReader.Open(input.Path, PdfDocumentOpenMode.Import);
            // Keep signed PDFs byte-for-byte. ZIP can still wrap those files losslessly.
            if (probe.Internals.GetAllObjects().OfType<PdfDictionary>().Any(x => x.Elements.ContainsKey("/ByteRange")))
                return ReductionResult.None("Signed PDFs are kept unchanged.");
            pages = probe.PageCount;
        }
        catch (Exception ex) when (ex is PdfReaderException or IOException or InvalidOperationException or NotImplementedException or ArgumentException)
        {
            return ReductionResult.None("This PDF can't be opened here (it may be password protected or damaged).");
        }

        VipsRuntime.EnsureInitialized();
        string? best = null;
        long bestSize = long.MaxValue;
        var rungs = ReductionLadder.For(target);
        try
        {
            for (int i = 0; i < rungs.Count; i++)
            {
                var candidate = $"{output}.step{i}.tmp";
                int changed;
                try
                {
                    using var pdf = PdfReader.Open(input.Path, PdfDocumentOpenMode.Modify);
                    pdf.Options.CompressContentStreams = true;
                    pdf.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
                    changed = rungs[i].IsLossless ? 0 : PdfImages.Apply(pdf, rungs[i]);
                    // A step that changes no picture can only repeat the previous one.
                    if (i > 0 && changed == 0) break;
                    pdf.Save(candidate);
                }
                catch (Exception ex) when (ex is PdfSharpException or IOException or InvalidOperationException or NotImplementedException or UnauthorizedAccessException or VipsException)
                {
                    TryDelete(candidate);
                    if (i == 0) return ReductionResult.None($"The PDF couldn't be rewritten: {ex.Message.Split('\n')[0]}");
                    continue;
                }
                if (!PageCountIs(candidate, pages)) { TryDelete(candidate); continue; }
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
            if (best is null) return ReductionResult.None("The PDF couldn't be rewritten without risking its pages.");
            File.Move(best, output, overwrite: true);
            best = null;
            return ReductionResult.Done;
        }
        finally
        {
            if (best is not null) TryDelete(best);
        }
    }

    private static bool PageCountIs(string path, int pages)
    {
        try
        {
            using var check = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            return check.PageCount == pages;
        }
        catch (Exception ex) when (ex is PdfSharpException or IOException or InvalidOperationException) { return false; }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
