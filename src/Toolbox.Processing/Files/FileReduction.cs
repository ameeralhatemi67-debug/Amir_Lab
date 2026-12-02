using System.IO.Compression;
using Toolbox.Core.Inputs;

namespace Toolbox.Processing.Files;

/// <summary>What a reduction attempt did: <see cref="Produced"/> when the output file was written, otherwise <see cref="Reason"/> says why in plain English.</summary>
public sealed record ReductionResult(bool Produced, string? Reason = null)
{
    public static ReductionResult Done { get; } = new(true);

    public static ReductionResult None(string reason) => new(false, reason);
}

public static class FileReduction
{
    public static ReductionResult TryReduce(ProbedFile input, long target, string output)
    {
        if (OfficeReducer.Handles(input)) return OfficeReducer.TryReduce(input, output);
        if (input.Kind == FileKind.Pdf) return PdfReducer.TryReduce(input, output);
        if (ImageReducer.Handles(input)) return ImageReducer.TryReduce(input, target, output);
        return ReductionResult.None("This file type can't be reduced in place.");
    }

    public static void Archive(string source, string output)
    {
        using var zip = ZipFile.Open(output, ZipArchiveMode.Create);
        zip.CreateEntryFromFile(source, Path.GetFileName(source), CompressionLevel.SmallestSize);
    }
}
