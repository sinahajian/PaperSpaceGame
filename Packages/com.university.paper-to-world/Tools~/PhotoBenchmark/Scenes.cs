using System;
using System.Collections.Generic;
using PaperToWorld.Core;

/// <summary>Projective map from page (u,v) in [0,1]^2 to image (x,y), y up. Corners: BL, BR, TR, TL.</summary>
sealed class Homography
{
    readonly double a, b, c, d, e, f, g, j;
    readonly double[] inv;
    public readonly double[] X = new double[4], Y = new double[4];
    public Homography(double[] xs, double[] ys)
    {
        Array.Copy(xs, X, 4); Array.Copy(ys, Y, 4);
        double dx1 = xs[1] - xs[2], dx2 = xs[3] - xs[2], dx3 = xs[0] - xs[1] + xs[2] - xs[3];
        double dy1 = ys[1] - ys[2], dy2 = ys[3] - ys[2], dy3 = ys[0] - ys[1] + ys[2] - ys[3];
        double den = dx1 * dy2 - dx2 * dy1;
        g = (dx3 * dy2 - dx2 * dy3) / den; j = (dx1 * dy3 - dx3 * dy1) / den;
        a = xs[1] - xs[0] + g * xs[1]; b = xs[3] - xs[0] + j * xs[3]; c = xs[0];
        d = ys[1] - ys[0] + g * ys[1]; e = ys[3] - ys[0] + j * ys[3]; f = ys[0];
        inv = new[] { e - f * j, c * j - b, b * f - c * e, f * g - d, a - c * g, c * d - a * f, d * j - e * g, b * g - a * j, a * e - b * d };
    }
    public (double x, double y) Forward(double u, double v)
    {
        double z = g * u + j * v + 1;
        return ((a * u + b * v + c) / z, (d * u + e * v + f) / z);
    }
    public (double u, double v) Inverse(double x, double y)
    {
        double z = inv[6] * x + inv[7] * y + inv[8];
        return ((inv[0] * x + inv[1] * y + inv[2]) / z, (inv[3] * x + inv[4] * y + inv[5]) / z);
    }
}

/// <summary>Signed distance (negative inside) used for shadow shapes.</summary>
delegate double Sdf(double x, double y);

sealed class Shadow
{
    public Sdf Shape = (x, y) => 1;
    public double Penumbra = 10;   // transition width in output pixels
    public double Occlusion = 1;   // fraction of the key light blocked in the umbra
}

sealed class SceneSpec
{
    public string Name = "";
    public ImageFrame Page = null!;      // paper texture (bottom-left origin)
    public bool[] Ink = null!;           // ground truth ink in texture pixels
    public int ExpectedDrawings;
    public int Width = 1200, Height = 900;
    public double[] CornersX = null!, CornersY = null!; // image pixels, y up, BL BR TR TL
    public string Table = "dark";
    public double[] Key = { 1, 1, 1 };       // key light color/intensity (paper = 255 * (key + ambient))
    public double[] Ambient = { 0.12, 0.12, 0.14 };
    public double Vignette = 0;              // 0..1 darkening toward the corners
    public List<Shadow> Shadows = new();
    public double Noise = 0;                 // gaussian sigma in 0..255 units
    public int Jpeg = 0;                     // 0 = no JPEG round trip
    public bool FullFrame;                   // camera-like: whole frame is the scene
}

static class Scenes
{
    public static double Ellipse(double x, double y, double cx, double cy, double rx, double ry) =>
        (Math.Sqrt((x - cx) * (x - cx) / (rx * rx) + (y - cy) * (y - cy) / (ry * ry)) - 1) * Math.Min(rx, ry);

    public static double Box(double x, double y, double cx, double cy, double hx, double hy, double round = 0)
    {
        double qx = Math.Abs(x - cx) - hx + round, qy = Math.Abs(y - cy) - hy + round;
        double outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0));
        return outside + Math.Min(Math.Max(qx, qy), 0) - round;
    }

    /// <summary>Distance to a thick segment (capsule), negative inside.</summary>
    public static double Capsule(double x, double y, double ax, double ay, double bx, double by, double radius)
    {
        double px = x - ax, py = y - ay, vx = bx - ax, vy = by - ay;
        double t = Math.Clamp((px * vx + py * vy) / (vx * vx + vy * vy), 0, 1);
        double dx = px - vx * t, dy = py - vy * t;
        return Math.Sqrt(dx * dx + dy * dy) - radius;
    }

    /// <summary>Half plane: negative on the left of the directed line a->b.</summary>
    public static double HalfPlane(double x, double y, double ax, double ay, double bx, double by)
    {
        double nx = -(by - ay), ny = bx - ax, len = Math.Sqrt(nx * nx + ny * ny);
        return -((x - ax) * nx + (y - ay) * ny) / len;
    }

    static double Smooth(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The sample's white page region (drawings included), cropped from the demo image.</summary>
    public static (ImageFrame page, bool[] ink) SamplePage(ImageFrame sample)
    {
        int minX = sample.Width, minY = sample.Height, maxX = 0, maxY = 0;
        for (int y = 0; y < sample.Height; y++)
        for (int x = 0; x < sample.Width; x++)
        {
            var p = sample[x, y];
            if (p.R > 245 && p.G > 245 && p.B > 245)
            { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        }
        int w = maxX - minX + 1, h = maxY - minY + 1;
        // Upscale 2.5x so the page is photo-like in size relative to the 1200 px frame.
        int scale = 5, W = w * scale / 2, H = h * scale / 2;
        var pixels = new RgbaPixel[W * H];
        var ink = new bool[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            double sx = minX + x * 2.0 / scale, sy = minY + y * 2.0 / scale;
            var p = Bilinear(sample, sx, sy);
            pixels[y * W + x] = p;
            ink[y * W + x] = Math.Min(p.R, Math.Min(p.G, p.B)) < 200;
        }
        return (new ImageFrame(W, H, pixels), ink);
    }

    /// <summary>Thin pen, pencil, ballpoint, marker, dark fill, pastel fill and crayon on off-white paper.</summary>
    public static (ImageFrame page, bool[] ink, int count) StrokesPage()
    {
        const int W = 1400, H = 990;
        var rng = new Random(7);
        var cover = new double[W * H];
        var colors = new (double r, double g, double b)[W * H];
        var pixels = new RgbaPixel[W * H];
        void Paint(Func<double, double, double> sdf, (double, double, double) color, int x0, int y0, int x1, int y1, double crayon = 0)
        {
            for (int y = Math.Max(0, y0); y <= Math.Min(H - 1, y1); y++)
            for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++)
            {
                double c = Math.Clamp(0.5 - sdf(x + 0.5, y + 0.5), 0, 1);
                if (crayon > 0 && c > 0 && rng.NextDouble() < crayon) c *= 0.35;
                if (c <= cover[y * W + x]) continue;
                cover[y * W + x] = c; colors[y * W + x] = color;
            }
        }
        // 1. Thin black pen circle.
        Paint((x, y) => Math.Abs(Math.Sqrt((x - 300) * (x - 300) + (y - 650) * (y - 650)) - 150) - 1.6, (25, 25, 30), 140, 490, 460, 810);
        // 2. Faint graphite wave (pencil).
        Paint((x, y) =>
        {
            double best = 1e9;
            for (double t = 650; t <= 1250; t += 2)
            {
                double py = 820 + 40 * Math.Sin((t - 650) / 60.0);
                double dx = x - t, dy = y - py; best = Math.Min(best, dx * dx + dy * dy);
            }
            return Math.Sqrt(best) - 1.5;
        }, (150, 150, 156), 640, 760, 1260, 880);
        // 3. Blue ballpoint stick figure.
        Func<double, double, double> figure = (x, y) => Math.Min(Math.Min(
            Math.Abs(Math.Sqrt((x - 1000) * (x - 1000) + (y - 560) * (y - 560)) - 40) - 1.5,
            Capsule(x, y, 1000, 520, 1000, 400, 1.5)), Math.Min(Math.Min(
            Capsule(x, y, 1000, 480, 940, 440, 1.5), Capsule(x, y, 1000, 480, 1060, 440, 1.5)), Math.Min(
            Capsule(x, y, 1000, 400, 950, 320, 1.5), Capsule(x, y, 1000, 400, 1050, 320, 1.5))));
        Paint(figure, (40, 60, 170), 930, 300, 1070, 610);
        // 4. Red marker zigzag.
        Paint((x, y) => Math.Min(Math.Min(Capsule(x, y, 150, 250, 300, 350, 7), Capsule(x, y, 300, 350, 450, 250, 7)),
            Capsule(x, y, 450, 250, 600, 350, 7)), (210, 40, 45), 130, 230, 620, 370);
        // 5. Black filled ellipse (wider than a stroke).
        Paint((x, y) => Ellipse(x, y, 900, 200, 90, 60), (20, 20, 22), 800, 130, 1000, 270);
        // 6. Yellow highlighter rectangle (pastel fill).
        Paint((x, y) => Box(x, y, 1200, 225, 100, 75), (250, 235, 90), 1090, 140, 1310, 310);
        // 7. Pink crayon disk with paper showing through.
        Paint((x, y) => Ellipse(x, y, 650, 450, 70, 70), (240, 150, 175), 570, 370, 730, 530, 0.3);
        var ink = new bool[W * H];
        for (int i = 0; i < pixels.Length; i++)
        {
            double paper = 251 + rng.NextDouble() * 3 - 1.5;
            double c = cover[i];
            var col = colors[i];
            pixels[i] = new RgbaPixel(
                (byte)Math.Round(Math.Clamp(paper * (1 - c) + col.r * c, 0, 255)),
                (byte)Math.Round(Math.Clamp(paper * (1 - c) + col.g * c, 0, 255)),
                (byte)Math.Round(Math.Clamp((paper - 2) * (1 - c) + col.b * c, 0, 255)));
            ink[i] = c > 0.5;
        }
        return (new ImageFrame(W, H, pixels), ink, 7);
    }

    static RgbaPixel Bilinear(ImageFrame t, double x, double y)
    {
        x = Math.Clamp(x, 0, t.Width - 1); y = Math.Clamp(y, 0, t.Height - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(t.Width - 1, x0 + 1), y1 = Math.Min(t.Height - 1, y0 + 1);
        double fx = x - x0, fy = y - y0;
        double C(Func<RgbaPixel, byte> ch) =>
            ch(t[x0, y0]) * (1 - fx) * (1 - fy) + ch(t[x1, y0]) * fx * (1 - fy) + ch(t[x0, y1]) * (1 - fx) * fy + ch(t[x1, y1]) * fx * fy;
        return new RgbaPixel((byte)Math.Round(C(p => p.R)), (byte)Math.Round(C(p => p.G)), (byte)Math.Round(C(p => p.B)));
    }

    static (double r, double g, double b) TableColor(string table, double x, double y, Random rng)
    {
        switch (table)
        {
            case "wood":
            {
                double grain = 0.5 + 0.5 * Math.Sin(x * 0.045 + 4 * Math.Sin(y * 0.012) + Math.Sin(y * 0.05));
                double v = 0.75 + 0.25 * grain;
                return (150 * v, 98 * v, 58 * v);
            }
            case "gray": return (128, 127, 125);
            case "light": return (196, 194, 188);
            case "poster": return Math.Sin(x * 0.01) > 0.6 ? (235, 232, 225) : (205, 100, 80);
            default: return (35, 48, 66);
        }
    }

    public static ImageFrame Render(SceneSpec s)
    {
        var h = new Homography(s.CornersX, s.CornersY);
        var rng = new Random(s.Name.GetHashCode() & 0x7fffffff);
        int W = s.Width, H = s.Height, ss = 2;
        var output = new RgbaPixel[W * H];
        var noise = new Random(11);
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            double r = 0, g = 0, b = 0;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                double px = x + (sx + 0.5) / ss, py = y + (sy + 0.5) / ss;
                var (u, v) = h.Inverse(px, py);
                (double r, double g, double b) albedo;
                if (u >= 0 && u <= 1 && v >= 0 && v <= 1)
                {
                    var p = Bilinear(s.Page, u * (s.Page.Width - 1), v * (s.Page.Height - 1));
                    albedo = (p.R, p.G, p.B);
                }
                else albedo = TableColor(s.Table, px, py, rng);
                double shade = 0;
                foreach (var shadow in s.Shadows)
                {
                    double d = shadow.Shape(px, py);
                    shade = Math.Max(shade, shadow.Occlusion * (1 - Smooth(-shadow.Penumbra / 2, shadow.Penumbra / 2, d)));
                }
                double dxn = (px - W / 2.0) / (W / 2.0), dyn = (py - H / 2.0) / (H / 2.0);
                double vig = 1 - s.Vignette * Math.Min(1, (dxn * dxn + dyn * dyn) / 2);
                double lr = s.Key[0] * (1 - shade) * vig + s.Ambient[0];
                double lg = s.Key[1] * (1 - shade) * vig + s.Ambient[1];
                double lb = s.Key[2] * (1 - shade) * vig + s.Ambient[2];
                r += albedo.r * lr; g += albedo.g * lg; b += albedo.b * lb;
            }
            int n = ss * ss;
            double Gauss() => Math.Sqrt(-2 * Math.Log(1 - noise.NextDouble())) * Math.Cos(2 * Math.PI * noise.NextDouble());
            byte Q(double value) => (byte)Math.Clamp(Math.Round(value / n + (s.Noise > 0 ? s.Noise * Gauss() : 0)), 0, 255);
            output[y * W + x] = new RgbaPixel(Q(r), Q(g), Q(b));
        }
        var frame = new ImageFrame(W, H, output);
        return s.Jpeg > 0 ? ImageIO.JpegRoundTrip(frame, s.Jpeg) : frame;
    }
}
