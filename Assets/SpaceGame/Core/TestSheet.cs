using System;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>
    /// A made-up photo of a drawing sheet: a blue ship, a red bullet and two green enemies on an off-white
    /// page on a dark table, with a soft shadow over one enemy. It lets the game run in the Editor without a
    /// camera, and goes through the real scanner like any photo. Remove it when the photo wizard exists.
    /// </summary>
    public static class TestSheet
    {
        public const int Width = 640, Height = 480;

        public static ImageFrame Create()
        {
            var paper = new RgbaPixel(245, 244, 240);
            var table = new RgbaPixel(70, 50, 35);
            var pixels = new RgbaPixel[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var albedo = x >= 40 && x < 600 && y >= 40 && y < 440 ? Ink(x, y) ?? paper : table;
                double light = Shadow(x, y);
                pixels[y * Width + x] = new RgbaPixel(Clamp(albedo.R * light * 0.96), Clamp(albedo.G * light), Clamp(albedo.B * light * 1.04));
            }
            return new ImageFrame(Width, Height, pixels);
        }

        private static RgbaPixel? Ink(int x, int y)
        {
            // Ship: a triangle with its nose up.
            if (y >= 120 && y <= 290 && Math.Abs(x - 140) <= 70.0 * (290 - y) / 170.0) return new RgbaPixel(40, 70, 190);
            // Bullet: a narrow red ellipse.
            if (Inside(x, y, 300, 200, 14, 40)) return new RgbaPixel(205, 40, 45);
            // Two enemy types: a disc and a rounded square.
            if (Inside(x, y, 460, 330, 48, 48)) return new RgbaPixel(40, 160, 70);
            if (Math.Abs(x - 190) <= 45 && Math.Abs(y - 360) <= 45) return new RgbaPixel(30, 140, 60);
            return null;
        }

        private static bool Inside(int x, int y, int cx, int cy, int rx, int ry) =>
            (x - cx) * (x - cx) / (double)(rx * rx) + (y - cy) * (y - cy) / (double)(ry * ry) <= 1.0;

        private static double Shadow(int x, int y)
        {
            double d = Math.Sqrt((x - 460.0) * (x - 460.0) + (y - 330.0) * (y - 330.0));
            double t = Math.Max(0, Math.Min(1, (110 + 40 - d) / 80));   // soft round shadow over the disc enemy
            return 1 - t * 0.55;
        }

        private static byte Clamp(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
    }
}
