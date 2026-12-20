using System;
using System.Diagnostics;
using System.IO;
using PaperToWorld.Core;

/// <summary>Minimal BMP reader/writer (sips converts PNG/JPEG to and from BMP). Frames are bottom-left origin.</summary>
static class ImageIO
{
    public static ImageFrame Load(string path)
    {
        var (width, height, pixels) = LoadRaw(path);
        return new ImageFrame(width, height, pixels);
    }

    public static (int width, int height, RgbaPixel[] pixels) LoadRaw(string path)
    {
        if (!path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
        {
            string bmp = Path.Combine(Path.GetTempPath(), "ptw-" + Guid.NewGuid().ToString("N") + ".bmp");
            Sips("-s format bmp \"" + path + "\" --out \"" + bmp + "\"");
            try { return LoadRaw(bmp); } finally { File.Delete(bmp); }
        }
        var data = File.ReadAllBytes(path);
        if (data[0] != 'B' || data[1] != 'M') throw new InvalidDataException("Not a BMP");
        int offset = BitConverter.ToInt32(data, 10);
        int headerSize = BitConverter.ToInt32(data, 14);
        int width = BitConverter.ToInt32(data, 18);
        int height = BitConverter.ToInt32(data, 22);
        int bits = BitConverter.ToInt16(data, 28);
        int compression = BitConverter.ToInt32(data, 30);
        bool topDown = height < 0; height = Math.Abs(height);
        uint rm = 0x00ff0000, gm = 0x0000ff00, bm = 0x000000ff, am = bits == 32 ? 0xff000000 : 0;
        if (compression == 3)
        {
            int m = headerSize >= 52 ? 14 + 40 : 14 + headerSize;
            rm = BitConverter.ToUInt32(data, m); gm = BitConverter.ToUInt32(data, m + 4); bm = BitConverter.ToUInt32(data, m + 8);
            am = headerSize >= 56 ? BitConverter.ToUInt32(data, m + 12) : 0;
        }
        else if (compression != 0) throw new InvalidDataException("Unsupported BMP compression " + compression);
        int stride = ((bits * width + 31) / 32) * 4;
        var pixels = new RgbaPixel[width * height];
        for (int row = 0; row < height; row++)
        {
            int y = topDown ? height - 1 - row : row; // y = 0 is the bottom row
            int start = offset + row * stride;
            for (int x = 0; x < width; x++)
            {
                if (bits == 24)
                {
                    int p = start + x * 3;
                    pixels[y * width + x] = new RgbaPixel(data[p + 2], data[p + 1], data[p], 255);
                }
                else if (bits == 32)
                {
                    uint v = BitConverter.ToUInt32(data, start + x * 4);
                    pixels[y * width + x] = new RgbaPixel(Channel(v, rm), Channel(v, gm), Channel(v, bm), am == 0 ? (byte)255 : Channel(v, am));
                }
                else throw new InvalidDataException("Unsupported BMP depth " + bits);
            }
        }
        return (width, height, pixels);
    }

    private static byte Channel(uint value, uint mask)
    {
        if (mask == 0) return 0;
        int shift = 0; while (((mask >> shift) & 1) == 0) shift++;
        uint max = mask >> shift;
        return (byte)(((value & mask) >> shift) * 255 / max);
    }

    /// <summary>Writes RGB (alpha composited over the given background) as PNG via sips.</summary>
    public static void SavePng(string path, int width, int height, RgbaPixel[] pixels, RgbaPixel? background = null)
    {
        var bg = background ?? new RgbaPixel(255, 0, 255);
        int stride = ((24 * width + 31) / 32) * 4;
        var data = new byte[54 + stride * height];
        data[0] = (byte)'B'; data[1] = (byte)'M';
        BitConverter.GetBytes(data.Length).CopyTo(data, 2);
        BitConverter.GetBytes(54).CopyTo(data, 10);
        BitConverter.GetBytes(40).CopyTo(data, 14);
        BitConverter.GetBytes(width).CopyTo(data, 18);
        BitConverter.GetBytes(height).CopyTo(data, 22);
        BitConverter.GetBytes((short)1).CopyTo(data, 26);
        BitConverter.GetBytes((short)24).CopyTo(data, 28);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var p = pixels[y * width + x];
            double a = p.A / 255.0;
            int o = 54 + y * stride + x * 3;
            data[o] = (byte)Math.Round(p.B * a + bg.B * (1 - a));
            data[o + 1] = (byte)Math.Round(p.G * a + bg.G * (1 - a));
            data[o + 2] = (byte)Math.Round(p.R * a + bg.R * (1 - a));
        }
        string bmp = path + ".tmp.bmp";
        File.WriteAllBytes(bmp, data);
        try { Sips("-s format png \"" + bmp + "\" --out \"" + path + "\""); } finally { File.Delete(bmp); }
    }

    public static void SavePng(string path, ImageFrame frame, RgbaPixel? background = null) =>
        SavePng(path, frame.Width, frame.Height, frame.CopyPixels(), background);

    /// <summary>JPEG round trip through sips to add realistic compression artifacts.</summary>
    public static ImageFrame JpegRoundTrip(ImageFrame frame, int quality)
    {
        string png = Path.Combine(Path.GetTempPath(), "ptw-" + Guid.NewGuid().ToString("N") + ".png");
        string jpg = Path.ChangeExtension(png, ".jpg");
        try
        {
            SavePng(png, frame, new RgbaPixel(0, 0, 0));
            Sips("-s format jpeg -s formatOptions " + quality + " \"" + png + "\" --out \"" + jpg + "\"");
            return Load(jpg);
        }
        finally { File.Delete(png); File.Delete(jpg); }
    }

    private static void Sips(string arguments)
    {
        var info = new ProcessStartInfo("/usr/bin/sips", arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd(); string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException("sips failed: " + error);
    }
}
