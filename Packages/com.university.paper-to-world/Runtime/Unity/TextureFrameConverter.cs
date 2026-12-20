using System;
using PaperToWorld.Core;
using UnityEngine;

namespace PaperToWorld.Unity
{
    public static class TextureFrameConverter
    {
        // Call on the Unity main thread. Downsample before copying pixels to bound worker memory.
        public static ImageFrame Read(Texture source, int clockwiseRotation = 0, bool flipVertically = false,
            int maximumDimension = ImageFrame.MaximumDimension)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (maximumDimension < 1 || maximumDimension > ImageFrame.MaximumDimension)
                throw new ArgumentOutOfRangeException(nameof(maximumDimension));
            int rotation = ((clockwiseRotation % 360) + 360) % 360;
            if (rotation % 90 != 0) throw new ArgumentOutOfRangeException(nameof(clockwiseRotation));
            float scale = Mathf.Min(1f, (float)maximumDimension / Mathf.Max(source.width, source.height));
            int width = Mathf.Max(1, Mathf.RoundToInt(source.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(source.height * scale));
            var temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source, temporary);
                RenderTexture.active = temporary;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                copy.Apply();
                var colors = copy.GetPixels32();
                bool swap = rotation == 90 || rotation == 270;
                int outputWidth = swap ? height : width, outputHeight = swap ? width : height;
                var pixels = new RgbaPixel[colors.Length];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int correctedY = flipVertically ? height - 1 - y : y;
                    int targetX = x, targetY = correctedY;
                    switch (rotation)
                    {
                        case 90: targetX = correctedY; targetY = width - 1 - x; break;
                        case 180: targetX = width - 1 - x; targetY = height - 1 - correctedY; break;
                        case 270: targetX = height - 1 - correctedY; targetY = x; break;
                    }
                    var color = colors[y * width + x];
                    pixels[targetY * outputWidth + targetX] = new RgbaPixel(color.r, color.g, color.b, color.a);
                }
                return new ImageFrame(outputWidth, outputHeight, pixels);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }

        public static Texture2D Write(ImageFrame image)
        {
            var pixels = image.CopyPixels();
            var colors = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            { var p = pixels[i]; colors[i] = new Color32(p.R, p.G, p.B, p.A); }
            var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false);
            texture.name = "Extracted drawing";
            // Clamp: with the default Repeat mode, bilinear sampling bleeds the opposite edge into cutout borders.
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(colors);
            texture.Apply();
            return texture;
        }
    }
}
