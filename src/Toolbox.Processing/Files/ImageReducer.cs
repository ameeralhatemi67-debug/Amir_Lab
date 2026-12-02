using NetVips;
using Toolbox.Core.Inputs;
using Toolbox.Processing.Imaging;
using Toolbox.Processing.Studio;

namespace Toolbox.Processing.Files;

/// <summary>Pictures: lossy formats are searched for the best quality that fits; PNG and BMP are scaled down in steps.</summary>
public static class ImageReducer
{
    public static bool Handles(ProbedFile input) =>
        input.Kind is FileKind.Jpeg or FileKind.WebP or FileKind.Avif or FileKind.Png or FileKind.Bmp;

    public static ReductionResult TryReduce(ProbedFile input, long target, string output)
    {
        if (!Handles(input)) return ReductionResult.None("This file type can't be reduced in place.");

        using var loaded = ImageLoader.Load(input);
        var settings = new EncodeSettings { KeepMetadata = false };
        if (input.Kind is FileKind.Jpeg or FileKind.WebP or FileKind.Avif)
        {
            var result = TargetSize.Search(loaded.Image, input.Kind, target, settings, minQuality: 26, minEdge: 64);
            File.WriteAllBytes(output, result.Data);
            return ReductionResult.Done;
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
                    return ReductionResult.Done;
                }
                double scale = Math.Clamp(Math.Sqrt((double)target / data.Length) * 0.94, 64.0 / edge, Math.Max(0.85, 64.0 / edge));
                var scaled = imageCopy.Resize(scale, kernel: Enums.Kernel.Lanczos3);
                imageCopy.Dispose();
                imageCopy = scaled;
            }
        }
        finally { imageCopy.Dispose(); }
    }
}
