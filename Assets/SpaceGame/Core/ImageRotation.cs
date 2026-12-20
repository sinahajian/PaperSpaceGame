using System;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    public static class ImageRotation
    {
        /// <summary>Turns an image clockwise by whole quarter turns (negative = counter-clockwise). Origin is bottom-left.</summary>
        public static ImageFrame Clockwise(ImageFrame image, int quarterTurns)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            int turns = ((quarterTurns % 4) + 4) % 4;
            if (turns == 0) return image;
            int w = image.Width, h = image.Height;
            bool swap = turns != 2;
            int nw = swap ? h : w, nh = swap ? w : h;
            var pixels = new RgbaPixel[nw * nh];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int nx, ny;
                switch (turns)
                {
                    case 1: nx = y; ny = w - 1 - x; break;          // top goes to the right
                    case 2: nx = w - 1 - x; ny = h - 1 - y; break;
                    default: nx = h - 1 - y; ny = x; break;         // top goes to the left
                }
                pixels[ny * nw + nx] = image[x, y];
            }
            return new ImageFrame(nw, nh, pixels);
        }
    }
}
