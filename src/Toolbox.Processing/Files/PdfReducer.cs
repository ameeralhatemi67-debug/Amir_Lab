using NetVips;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;

namespace Toolbox.Processing.Files;

/// <summary>PDF files: streams packed at the best Flate level, large RGB JPEG pictures re-encoded.</summary>
public static class PdfReducer
{
    public static ReductionResult TryReduce(ProbedFile input, string output)
    {
        using var pdf = PdfReader.Open(input.Path, PdfDocumentOpenMode.Modify);
        // Keep signed PDFs byte-for-byte. ZIP can still wrap those files losslessly.
        var objects = pdf.Internals.GetAllObjects().OfType<PdfDictionary>().ToList();
        if (objects.Any(x => x.Elements.ContainsKey("/ByteRange"))) return ReductionResult.None("Signed PDFs are kept unchanged.");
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
        return ReductionResult.Done;
    }
}
