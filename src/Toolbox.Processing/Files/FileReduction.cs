using System.IO.Compression;
using NetVips;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;
using Toolbox.Processing.Studio;

namespace Toolbox.Processing.Files;

public static class FileReduction
{
    public static bool TryReduce(ProbedFile input, long target, string output)
    {
        string extension = Path.GetExtension(input.Path).ToLowerInvariant();
        if (extension is ".docx" or ".docm" or ".pptx" or ".pptm" or ".ppsx" or ".ppsm" or ".xlsx" or ".xlsm"
            or ".odt" or ".odp" or ".ods" or ".epub" or ".zip")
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
            return true;
        }
        if (input.Kind == FileKind.Pdf)
        {
            using var pdf = PdfReader.Open(input.Path, PdfDocumentOpenMode.Modify);
            // Keep signed PDFs byte-for-byte. ZIP can still wrap those files losslessly.
            var objects = pdf.Internals.GetAllObjects().OfType<PdfDictionary>().ToList();
            if (objects.Any(x => x.Elements.ContainsKey("/ByteRange"))) return false;
            pdf.Options.CompressContentStreams = true;
            pdf.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
            VipsRuntime.EnsureInitialized();
            foreach (var image in objects)
            {
                if (image.Elements.GetName("/Subtype") != "/Image" || image.Elements.GetName("/Filter") != "/DCTDecode" ||
                    image.Elements.GetName("/ColorSpace") != "/DeviceRGB" || image.Elements.ContainsKey("/DecodeParms") ||
                    image.Stream?.Value is not { Length: > 20_000 } original) continue;
                try
                {
                    using var decoded = Image.NewFromBuffer(original);
                    if (decoded.Bands != 3) continue;
                    var data = ImageEncoder.SaveToBuffer(decoded, FileKind.Jpeg, new EncodeSettings { Quality = 68, KeepMetadata = false });
                    if (data.Length < original.Length) image.Stream.Value = data;
                }
                catch (VipsException) { } // Leave any JPEG the local decoder cannot read intact.
            }
            pdf.Save(output);
            return true;
        }
        if (input.Kind is not (FileKind.Jpeg or FileKind.WebP or FileKind.Avif or FileKind.Png or FileKind.Bmp)) return false;

        using var loaded = ImageLoader.Load(input);
        var settings = new EncodeSettings { KeepMetadata = false };
        if (input.Kind is FileKind.Jpeg or FileKind.WebP or FileKind.Avif)
        {
            var result = TargetSize.Search(loaded.Image, input.Kind, target, settings, minQuality: 26, minEdge: 64);
            File.WriteAllBytes(output, result.Data);
            return true;
        }

        var imageCopy = loaded.Image.Copy();
        try
        {
            for (int pass = 0; ; pass++)
            {
                var data = ImageEncoder.SaveToBuffer(imageCopy, input.Kind, settings);
                int edge = Math.Max(imageCopy.Width, imageCopy.Height);
                if (data.Length <= target || edge <= 64 || pass == 5)
                {
                    File.WriteAllBytes(output, data);
                    return true;
                }
                double scale = Math.Clamp(Math.Sqrt((double)target / data.Length) * 0.94, 64.0 / edge, Math.Max(0.85, 64.0 / edge));
                var scaled = imageCopy.Resize(scale, kernel: Enums.Kernel.Lanczos3);
                imageCopy.Dispose();
                imageCopy = scaled;
            }
        }
        finally { imageCopy.Dispose(); }
    }

    public static void Archive(string source, string output)
    {
        using var zip = ZipFile.Open(output, ZipArchiveMode.Create);
        zip.CreateEntryFromFile(source, Path.GetFileName(source), CompressionLevel.SmallestSize);
    }
}
