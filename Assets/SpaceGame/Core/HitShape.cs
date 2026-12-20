using System;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>Turns a cut-out drawing into a hit radius, so big drawings are easier to hit than small ones.</summary>
    public static class HitShape
    {
        /// <summary>Hit sizes are a little smaller than the drawing, so near misses feel fair.</summary>
        public const float DefaultForgiveness = 0.8f;
        private const int OpaqueAlpha = 128;

        /// <param name="image">The cutout.</param>
        /// <param name="displayHeight">How tall the drawing is shown in the game (world units).</param>
        /// <returns>Radius of the circle with the same area as the drawing's opaque pixels, times the forgiveness.</returns>
        public static float Radius(ImageFrame image, float displayHeight, float forgiveness = DefaultForgiveness)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            if (!(displayHeight > 0f)) throw new ArgumentOutOfRangeException(nameof(displayHeight));
            if (!(forgiveness > 0f && forgiveness <= 1f)) throw new ArgumentOutOfRangeException(nameof(forgiveness));
            int opaque = 0;
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image[x, y].A >= OpaqueAlpha) opaque++;
            if (opaque == 0) return 0f;
            float unitsPerPixel = displayHeight / image.Height;
            return (float)Math.Sqrt(opaque / Math.PI) * unitsPerPixel * forgiveness;
        }
    }
}
