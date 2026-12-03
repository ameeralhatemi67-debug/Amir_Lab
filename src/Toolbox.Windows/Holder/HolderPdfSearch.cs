using Toolbox.Core;
using Toolbox.Core.Diagnostics;
using Toolbox.Processing.Pdf;

namespace Toolbox.Windows.Holder;

/// <summary>One place a word was found inside a kept PDF.</summary>
internal sealed record PdfHit(string Path, int Page, string Snippet);

/// <summary>
/// Search inside kept PDFs: the text layer of each page is read on demand (no index, nothing stored),
/// page by page, and can be cancelled between pages. PDFs without a text layer (scans) simply find nothing.
/// </summary>
internal static class HolderPdfSearch
{
    public const int MaxPerFile = 5;
    public const int MaxTotal = 200;

    /// <summary>Searches the PDFs in order; <paramref name="found"/> is called for each hit as it turns up. Throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    public static IReadOnlyList<PdfHit> Search(IEnumerable<string> pdfs, string query, CancellationToken cancel, Action<PdfHit>? found = null)
    {
        var hits = new List<PdfHit>();
        query = query.Trim();
        if (query.Length == 0) return hits;
        foreach (var path in pdfs)
        {
            cancel.ThrowIfCancellationRequested();
            int inFile = 0;
            try
            {
                using var doc = PdfDocument.Open(path);
                for (int page = 1; page <= doc.PageCount && inFile < MaxPerFile; page++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var text = doc.GetText(page);
                    int at = text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
                    if (at < 0) continue;
                    var hit = new PdfHit(path, page, Snippet(text, at, query.Length));
                    hits.Add(hit);
                    found?.Invoke(hit);
                    inFile++;
                    if (hits.Count >= MaxTotal) return hits;
                }
            }
            catch (Exception ex) when (ex is ProcessingException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Log.Warn($"Holder: could not search inside {IOPath.GetFileName(path)}: {ex.Message}");
            }
        }
        return hits;
    }

    /// <summary>The words around a match on one line, with "…" where it was cut.</summary>
    public static string Snippet(string text, int index, int length, int around = 42)
    {
        int from = Math.Max(0, index - around);
        int to = Math.Min(text.Length, index + length + around);
        var piece = string.Join(' ', text[from..to].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return (from > 0 ? "…" : "") + piece + (to < text.Length ? "…" : "");
    }

    public static bool IsPdf(string path) => string.Equals(IOPath.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
}
