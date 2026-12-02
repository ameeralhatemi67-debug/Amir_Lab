using NetVips;

namespace Toolbox.Processing.Files;

/// <summary>One step of the resize ladder: a JPEG quality and an optional cap on the long edge (0 = no cap). Quality 0 means "change no picture".</summary>
internal readonly record struct Rung(int Quality, int MaxEdge)
{
    public bool IsLossless => Quality == 0;
}

/// <summary>The steps Office and PDF reduction walk through, gentlest first, until the output fits the target.</summary>
internal static class ReductionLadder
{
    private static readonly Rung[] Full =
    [
        new(0, 0),
        new(82, 0), new(72, 0), new(62, 0), new(52, 0), new(42, 0),
        new(42, 2400), new(42, 1800), new(42, 1400), new(42, 1000),
    ];

    /// <summary>With a known target the whole ladder; without one a single moderate step, so nothing is crushed for no reason.</summary>
    public static IReadOnlyList<Rung> For(long target) => target > 0 ? Full : [Full[0], Full[3]];

    /// <summary>A copy scaled so its long edge is at most <paramref name="maxEdge"/>; null when no scaling is needed.</summary>
    public static Image? Shrunk(Image image, int maxEdge)
    {
        int edge = Math.Max(image.Width, image.Height);
        if (maxEdge <= 0 || edge <= maxEdge) return null;
        return image.Resize((double)maxEdge / edge, kernel: Enums.Kernel.Lanczos3);
    }

    public static byte[] EncodeJpeg(Image image, int quality, bool keepProfile) =>
        image.JpegsaveBuffer(q: quality, optimizeCoding: true, keep: keepProfile ? Enums.ForeignKeep.Icc : Enums.ForeignKeep.None);
}
