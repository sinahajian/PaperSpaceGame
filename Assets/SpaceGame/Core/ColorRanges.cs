using System;

namespace SpaceGame.Core
{
    /// <summary>
    /// Which hues belong to which color name. Hue is the angle on the color wheel (0-360 degrees), so a
    /// family covers every shade of its color, from pale to dark:
    /// <code>
    /// Red 338-18   Orange 18-45   Yellow 45-70   Green 70-165
    /// Blue 165-270 (sky blue, cyan and indigo included)   Purple 270-300   Pink 300-338
    /// </code>
    /// A pixel only has a color when its R, G and B differ enough (<see cref="MinimumChroma"/>, or less in dim light, see <see cref="HasColor"/>). Pixels
    /// without color are black ink when dark (<see cref="BlackBrightness"/>), otherwise plain white or grey.
    /// This is the one place that defines the ranges; the README table must match it.
    /// </summary>
    public static class ColorRanges
    {
        /// <summary>Colored enough: largest minus smallest of R, G, B (0-255).</summary>
        public const int MinimumChroma = 30;
        /// <summary>
        /// In dim light every channel is small, so the difference is small too. A pixel with at least this difference
        /// still has a color when the difference is also <see cref="DimSaturation"/> of its brightest channel.
        /// </summary>
        public const int DimMinimumChroma = 20;
        public const float DimSaturation = 0.35f;
        /// <summary>Pixels without color and with an average brightness up to this (0-255) are black ink.</summary>
        public const int BlackBrightness = 100;

        // Each range starts at the angle below and ends where the next one starts; red wraps around 0.
        private static readonly float[] Starts = { 0f, 18f, 45f, 70f, 165f, 270f, 300f, 338f };
        private static readonly ColorFamily[] Families =
        {
            ColorFamily.Red, ColorFamily.Orange, ColorFamily.Yellow, ColorFamily.Green,
            ColorFamily.Blue, ColorFamily.Purple, ColorFamily.Pink, ColorFamily.Red
        };

        /// <summary>The family that owns a hue angle. Angles outside 0-360 wrap around.</summary>
        public static ColorFamily FamilyOfHue(float degrees)
        {
            degrees %= 360f;
            if (degrees < 0f) degrees += 360f;
            for (int i = Starts.Length - 1; i > 0; i--)
                if (degrees >= Starts[i]) return Families[i];
            return Families[0];
        }

        /// <summary>Largest minus smallest of R, G, B: 0 for grey, 255 for a pure color.</summary>
        public static int ChromaOf(int r, int g, int b) => Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));

        /// <summary>Hue angle in degrees (0-360), or -1 for a grey that has no hue.</summary>
        public static float HueOf(int r, int g, int b)
        {
            int chroma = ChromaOf(r, g, b);
            if (chroma == 0) return -1f;
            int max = Math.Max(r, Math.Max(g, b));
            float sector;
            if (max == r) sector = (g - b) / (float)chroma % 6f;
            else if (max == g) sector = (b - r) / (float)chroma + 2f;
            else sector = (r - g) / (float)chroma + 4f;
            float hue = sector * 60f;
            return hue < 0f ? hue + 360f : hue;
        }

        /// <summary>True when the pixel is colored enough: clearly so, or in a dim pixel, strongly so for its brightness.</summary>
        public static bool HasColor(int r, int g, int b)
        {
            int chroma = ChromaOf(r, g, b);
            if (chroma >= MinimumChroma) return true;
            return chroma >= DimMinimumChroma && chroma >= DimSaturation * Math.Max(r, Math.Max(g, b));
        }

        /// <summary>The family of a single pixel color.</summary>
        public static ColorFamily FamilyOf(int r, int g, int b)
        {
            if (HasColor(r, g, b)) return FamilyOfHue(HueOf(r, g, b));
            return (r + g + b) / 3 <= BlackBrightness ? ColorFamily.Black : ColorFamily.None;
        }
    }
}
