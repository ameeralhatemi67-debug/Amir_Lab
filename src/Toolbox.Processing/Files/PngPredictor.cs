namespace Toolbox.Processing.Files;

/// <summary>Reverses the PNG row filters a PDF /Predictor of 10 to 15 puts on Flate image data.</summary>
internal static class PngPredictor
{
    /// <summary>The raw rows, or null when the data doesn't hold <paramref name="rows"/> well-formed filtered rows.</summary>
    public static byte[]? Reverse(byte[] data, int rowBytes, int bytesPerPixel, int rows)
    {
        if (rowBytes <= 0 || rows <= 0 || bytesPerPixel <= 0) return null;
        long stride = (long)rowBytes + 1;
        if (data.LongLength < stride * rows) return null;
        var output = new byte[(long)rowBytes * rows];
        for (int y = 0; y < rows; y++)
        {
            int src = (int)(y * stride);
            int dst = y * rowBytes;
            int prev = dst - rowBytes; // the row above in the output (unused on row 0)
            byte filter = data[src++];
            for (int x = 0; x < rowBytes; x++)
            {
                int raw = data[src + x];
                int left = x >= bytesPerPixel ? output[dst + x - bytesPerPixel] : 0;
                int up = y > 0 ? output[prev + x] : 0;
                int upLeft = y > 0 && x >= bytesPerPixel ? output[prev + x - bytesPerPixel] : 0;
                int value = filter switch
                {
                    0 => raw,
                    1 => raw + left,
                    2 => raw + up,
                    3 => raw + ((left + up) >> 1),
                    4 => raw + Paeth(left, up, upLeft),
                    _ => -1,
                };
                if (value < 0) return null;
                output[dst + x] = (byte)value;
            }
        }
        return output;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
