using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>What color a drawing is, measured from its opaque pixels.</summary>
    public readonly struct ColorProfile
    {
        /// <summary>The family that covers most of the drawing's colored ink.</summary>
        public ColorFamily Family { get; }
        /// <summary>0-1: how much of the drawing's ink is in <see cref="Family"/>. A two-color drawing scores low.</summary>
        public float Purity { get; }
        /// <summary>0-1: the share of the drawing's pixels that have a color (not white, grey or black).</summary>
        public float ColoredShare { get; }
        /// <summary>Average hue angle of <see cref="Family"/> in degrees, or -1 when it has none.</summary>
        public float Hue { get; }
        /// <summary>Average color of the pixels in <see cref="Family"/>, for swatches and debugging.</summary>
        public RgbaPixel AverageColor { get; }
        /// <summary>Number of opaque pixels that were measured.</summary>
        public int PixelCount { get; }

        public ColorProfile(ColorFamily family, float purity, float coloredShare, float hue, RgbaPixel averageColor, int pixelCount)
        {
            Family = family;
            Purity = purity;
            ColoredShare = coloredShare;
            Hue = hue;
            AverageColor = averageColor;
            PixelCount = pixelCount;
        }

        /// <summary>True when the drawing has a family and at least <paramref name="minimumPurity"/> of it is in that family.</summary>
        public bool IsClear(float minimumPurity) => Family != ColorFamily.None && Purity >= minimumPurity;
    }
}
