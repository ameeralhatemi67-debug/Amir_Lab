using System.IO.Compression;
using NetVips;
using Toolbox.Core;
using Toolbox.Core.Inputs;

namespace Toolbox.Processing.Files;

/// <summary>
/// What a reduction attempt did: <see cref="Produced"/> when the output file was written, otherwise
/// <see cref="Reason"/> says why in plain English. <see cref="Note"/> says what was changed to get
/// there ("Saved as PNG", "Colours reduced") and <see cref="OutputExtension"/> is set when the copy
/// is a different format from the original (with the dot, e.g. ".png").
/// </summary>
public sealed record ReductionResult(bool Produced, string? Reason = null, string? Note = null, string? OutputExtension = null)
{
    public static ReductionResult Done { get; } = new(true);

    public static ReductionResult None(string reason) => new(false, reason);

    public static ReductionResult Saved(string? note, string? outputExtension = null) => new(true, null, note, outputExtension);
}

public static class FileReduction
{
    public static ReductionResult TryReduce(ProbedFile input, long target, string output, CancellationToken cancel = default)
    {
        if (OfficeReducer.Handles(input)) return OfficeReducer.TryReduce(input, output, target);
        if (input.Kind == FileKind.Pdf) return PdfReducer.TryReduce(input, output, target);
        if (ImageReducer.Handles(input))
        {
            try { return ImageReducer.TryReduce(input, target, output, cancel); }
            catch (ProcessingException ex) { return ReductionResult.None(ex.Message); }
            catch (VipsException ex) { return ReductionResult.None($"The picture couldn't be processed ({FirstLine(ex.Message)})."); }
        }
        return ReductionResult.None("This file type can't be reduced in place.");
    }

    private static string FirstLine(string message) =>
        (message.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? message).Trim().TrimEnd(':');

    public static void Archive(string source, string output)
    {
        using var zip = ZipFile.Open(output, ZipArchiveMode.Create);
        zip.CreateEntryFromFile(source, Path.GetFileName(source), CompressionLevel.SmallestSize);
    }
}
