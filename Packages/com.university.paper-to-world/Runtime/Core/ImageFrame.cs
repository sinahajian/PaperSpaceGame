using System;
using System.Runtime.InteropServices;

namespace PaperToWorld.Core
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct RgbaPixel
    {
        public readonly byte R, G, B, A;
        public RgbaPixel(byte r, byte g, byte b, byte a = 255)
        { R = r; G = g; B = b; A = a; }
        public RgbaPixel WithAlpha(byte alpha) => new RgbaPixel(R, G, B, alpha);
    }

    /// <summary>Immutable RGBA image. Origin is bottom-left, rows run left to right.</summary>
    public sealed class ImageFrame
    {
        public const int MaximumDimension = 2048;
        private readonly RgbaPixel[] pixels;
        public int Width { get; }
        public int Height { get; }
        public RgbaPixel this[int x, int y] => pixels[checked(y * Width + x)];

        public ImageFrame(int width, int height, RgbaPixel[] pixels)
        {
            if (width < 1 || height < 1 || width > MaximumDimension || height > MaximumDimension)
                throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be between 1 and 2048.");
            if (pixels == null || pixels.Length != checked(width * height))
                throw new ArgumentException("Pixel count must match image dimensions.", nameof(pixels));
            Width = width;
            Height = height;
            this.pixels = (RgbaPixel[])pixels.Clone();
        }

        public RgbaPixel[] CopyPixels() => (RgbaPixel[])pixels.Clone();
    }
}
