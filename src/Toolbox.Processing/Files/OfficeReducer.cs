using System.IO.Compression;
using Toolbox.Core.Inputs;

namespace Toolbox.Processing.Files;

/// <summary>Office documents, EPUB and ZIP files: the same entries, packed again at the smallest size.</summary>
public static class OfficeReducer
{
    public static bool Handles(ProbedFile input) =>
        Path.GetExtension(input.Path).ToLowerInvariant() is ".docx" or ".docm" or ".pptx" or ".pptm" or ".ppsx" or ".ppsm" or ".xlsx" or ".xlsm"
            or ".odt" or ".odp" or ".ods" or ".epub" or ".zip";

    public static ReductionResult TryReduce(ProbedFile input, string output)
    {
        using var source = ZipFile.OpenRead(input.Path);
        using var copy = ZipFile.Open(output, ZipArchiveMode.Create);
        foreach (var entry in source.Entries)
        {
            using var from = entry.Open();
            var written = copy.CreateEntry(entry.FullName, entry.FullName == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.SmallestSize);
            written.LastWriteTime = entry.LastWriteTime;
            written.ExternalAttributes = entry.ExternalAttributes;
            using var to = written.Open();
            from.CopyTo(to);
        }
        return ReductionResult.Done;
    }
}
