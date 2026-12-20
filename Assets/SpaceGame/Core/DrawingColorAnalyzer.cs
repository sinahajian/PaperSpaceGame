using System;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>
    /// Measures the color of a cut-out drawing: every opaque pixel votes for the family of its hue, and the
    /// family that covers the most pixels wins. White, grey and black pixels do not vote for a color, so
    /// a black outline around a blue fill is still a blue drawing.
    /// </summary>
    public static class DrawingColorAnalyzer
    {
        /// <summary>Colored pixels must be at least this share of the drawing, otherwise it is black ink or unclear.</summary>
        public const float MinimumColoredShare = 0.15f;
        /// <summary>Black ink must be at least this share of the drawing.</summary>
        public const float MinimumBlackShare = 0.40f;
        private const int OpaqueAlpha = 128;
        private static readonly int FamilyCount = Enum.GetValues(typeof(ColorFamily)).Length;

        public static ColorProfile Analyze(ImageFrame image)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            var count = new int[FamilyCount];
            var sumR = new long[FamilyCount];
            var sumG = new long[FamilyCount];
            var sumB = new long[FamilyCount];
            var sumSin = new double[FamilyCount];
            var sumCos = new double[FamilyCount];
            int total = 0, colored = 0;
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                var p = image[x, y];
                if (p.A < OpaqueAlpha) continue;
                total++;
                var family = ColorRanges.FamilyOf(p.R, p.G, p.B);
                if (family == ColorFamily.None) continue;
                int i = (int)family;
                count[i]++;
                sumR[i] += p.R; sumG[i] += p.G; sumB[i] += p.B;
                if (family == ColorFamily.Black) continue;
                colored++;
                double angle = ColorRanges.HueOf(p.R, p.G, p.B) * Math.PI / 180.0;
                sumSin[i] += Math.Sin(angle);
                sumCos[i] += Math.Cos(angle);
            }
            if (total == 0) return default;

            float coloredShare = colored / (float)total;
            int black = count[(int)ColorFamily.Black];
            if (coloredShare >= MinimumColoredShare)
            {
                int best = -1;
                for (int i = 0; i < FamilyCount; i++)
                {
                    var family = (ColorFamily)i;
                    if (family == ColorFamily.None || family == ColorFamily.Black) continue;
                    if (best < 0 || count[i] > count[best]) best = i;
                }
                float hue = (float)(Math.Atan2(sumSin[best], sumCos[best]) * 180.0 / Math.PI);
                if (hue < 0f) hue += 360f;
                return new ColorProfile((ColorFamily)best, count[best] / (float)colored, coloredShare, hue,
                    Average(sumR[best], sumG[best], sumB[best], count[best]), total);
            }
            if (black / (float)total >= MinimumBlackShare)
            {
                int ink = black + colored;
                return new ColorProfile(ColorFamily.Black, black / (float)ink, coloredShare, -1f,
                    Average(sumR[(int)ColorFamily.Black], sumG[(int)ColorFamily.Black], sumB[(int)ColorFamily.Black], black), total);
            }
            return new ColorProfile(ColorFamily.None, 0f, coloredShare, -1f, default, total);
        }

        private static RgbaPixel Average(long r, long g, long b, int count) =>
            new RgbaPixel((byte)(r / count), (byte)(g / count), (byte)(b / count));
    }
}
