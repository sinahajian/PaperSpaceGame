using System;
using System.Threading;

namespace PaperToWorld.Processing
{
    /// <summary>Separable grayscale morphology and smoothing on row-major planes (any origin).
    /// Morphology uses the van Herk / Gil-Werman running extreme: constant cost per pixel for any radius.</summary>
    internal static class ImageFilters
    {
        /// <summary>Square maximum filter of side 2*radius+1. Samples outside the image are ignored.</summary>
        public static byte[] Dilate(byte[] source, int width, int height, int radius, CancellationToken token) =>
            Extreme(source, width, height, radius, true, token);

        /// <summary>Square minimum filter of side 2*radius+1. Samples outside the image are ignored.</summary>
        public static byte[] Erode(byte[] source, int width, int height, int radius, CancellationToken token) =>
            Extreme(source, width, height, radius, false, token);

        /// <summary>Closing removes dark features narrower than 2*radius+1 and keeps straight edges and ramps exactly.</summary>
        public static byte[] Close(byte[] source, int width, int height, int radius, CancellationToken token) =>
            Erode(Dilate(source, width, height, radius, token), width, height, radius, token);

        /// <summary>Opening removes bright features narrower than 2*radius+1 (for 0/1 masks: thin bridges).</summary>
        public static byte[] Open(byte[] source, int width, int height, int radius, CancellationToken token) =>
            Dilate(Erode(source, width, height, radius, token), width, height, radius, token);

        private static byte[] Extreme(byte[] source, int width, int height, int radius, bool maximum, CancellationToken token)
        {
            if (radius <= 0) return (byte[])source.Clone();
            int longest = Math.Max(width, height);
            var rows = new byte[source.Length];
            var output = new byte[source.Length];
            var line = new byte[longest];
            var result = new byte[longest];
            var forward = new byte[longest + 2 * radius];
            var backward = new byte[forward.Length];
            for (int y = 0; y < height; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                Array.Copy(source, y * width, line, 0, width);
                RunningExtreme(line, result, width, radius, maximum, forward, backward);
                Array.Copy(result, 0, rows, y * width, width);
            }
            for (int x = 0; x < width; x++)
            {
                if ((x & 63) == 0) token.ThrowIfCancellationRequested();
                for (int y = 0, i = x; y < height; y++, i += width) line[y] = rows[i];
                RunningExtreme(line, result, height, radius, maximum, forward, backward);
                for (int y = 0, i = x; y < height; y++, i += width) output[i] = result[y];
            }
            return output;
        }

        // The window of output i covers padded samples [i, i + 2r]. It spans at most two blocks of
        // length 2r+1, so it is the combination of a suffix extreme and a prefix extreme.
        private static void RunningExtreme(byte[] line, byte[] result, int length, int radius, bool maximum,
            byte[] forward, byte[] backward)
        {
            int block = 2 * radius + 1, padded = length + 2 * radius;
            byte neutral = maximum ? (byte)0 : (byte)255;
            for (int start = 0; start < padded; start += block)
            {
                int end = Math.Min(padded, start + block);
                byte value = neutral;
                for (int p = start; p < end; p++)
                {
                    int i = p - radius;
                    byte sample = (uint)i < (uint)length ? line[i] : neutral;
                    value = p == start ? sample : maximum ? (sample > value ? sample : value) : (sample < value ? sample : value);
                    forward[p] = value;
                }
                for (int p = end - 1; p >= start; p--)
                {
                    int i = p - radius;
                    byte sample = (uint)i < (uint)length ? line[i] : neutral;
                    value = p == end - 1 ? sample : maximum ? (sample > value ? sample : value) : (sample < value ? sample : value);
                    backward[p] = value;
                }
            }
            for (int i = 0; i < length; i++)
            {
                byte a = backward[i], b = forward[i + 2 * radius];
                result[i] = maximum ? (a > b ? a : b) : (a < b ? a : b);
            }
        }

        /// <summary>3x3 median with clamped borders. Removes speckle noise and keeps step edges in place.</summary>
        public static byte[] Median3(byte[] source, int width, int height, CancellationToken token)
        {
            var output = new byte[source.Length];
            for (int y = 0; y < height; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                int up = Math.Max(0, y - 1) * width, row = y * width, down = Math.Min(height - 1, y + 1) * width;
                for (int x = 0; x < width; x++)
                {
                    int left = Math.Max(0, x - 1), right = Math.Min(width - 1, x + 1);
                    byte p0 = source[up + left], p1 = source[up + x], p2 = source[up + right];
                    byte p3 = source[row + left], p4 = source[row + x], p5 = source[row + right];
                    byte p6 = source[down + left], p7 = source[down + x], p8 = source[down + right];
                    // 19-exchange median network (Paeth / Devillard).
                    Sort(ref p1, ref p2); Sort(ref p4, ref p5); Sort(ref p7, ref p8);
                    Sort(ref p0, ref p1); Sort(ref p3, ref p4); Sort(ref p6, ref p7);
                    Sort(ref p1, ref p2); Sort(ref p4, ref p5); Sort(ref p7, ref p8);
                    Sort(ref p0, ref p3); Sort(ref p5, ref p8); Sort(ref p4, ref p7);
                    Sort(ref p3, ref p6); Sort(ref p1, ref p4); Sort(ref p2, ref p5);
                    Sort(ref p4, ref p7); Sort(ref p4, ref p2); Sort(ref p6, ref p4);
                    Sort(ref p4, ref p2);
                    output[row + x] = p4;
                }
            }
            return output;
        }

        private static void Sort(ref byte a, ref byte b)
        {
            if (a <= b) return;
            byte t = a; a = b; b = t;
        }
    }
}
