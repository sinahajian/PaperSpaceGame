using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using PaperToWorld.Core;
using PaperToWorld.Processing;

/// <summary>
/// Photo scanner benchmark (macOS: uses sips for image files). Renders synthetic photos of drawing pages
/// with known ground truth (shadows, colored light, perspective, noise, JPEG) and measures
/// PhotoScanPipeline on them; or scans your own photos and prints the color and role of every drawing.
///   dotnet run -c Release -- eval [scene...]        metrics + pictures in ./out
///   dotnet run -c Release -- photo a.jpg b.png ...  drawings, colors, roles and pictures in ./out
///   dotnet run -c Release -- check                  filter self-test
/// </summary>
static class Program
{
    static readonly string ToolFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../.."));
    static string Out => Path.GetFullPath("out");

    static int Main(string[] args)
    {
        Directory.CreateDirectory(Out);
        string command = args.Length > 0 ? args[0] : "eval";
        switch (command)
        {
            case "check": return CheckFilters();
            case "photo": return Photos(args.Skip(1).ToArray());
            case "eval": return Evaluate(args.Skip(1).ToArray());
            default: Console.WriteLine("check | photo <file>... | eval [scene...]"); return 1;
        }
    }

    // ------------------------------------------------------------ filter self-checks

    static int CheckFilters()
    {
        var type = typeof(PhotoPaperDetector).Assembly.GetType("PaperToWorld.Processing.ImageFilters")!;
        var dilate = type.GetMethod("Dilate", BindingFlags.Static | BindingFlags.Public)!;
        var erode = type.GetMethod("Erode", BindingFlags.Static | BindingFlags.Public)!;
        var median = type.GetMethod("Median3", BindingFlags.Static | BindingFlags.Public)!;
        var blur = type.GetMethod("BoxBlur", BindingFlags.Static | BindingFlags.Public)!;
        var rng = new Random(3);
        int failures = 0;
        foreach (var (w, h) in new[] { (1, 1), (7, 3), (13, 17), (64, 40) })
        foreach (int r in new[] { 1, 2, 5, 9 })
        {
            var data = new byte[w * h];
            rng.NextBytes(data);
            var d = (byte[])dilate.Invoke(null, new object[] { data, w, h, r, CancellationToken.None })!;
            var e = (byte[])erode.Invoke(null, new object[] { data, w, h, r, CancellationToken.None })!;
            var f = new float[w * h]; for (int i = 0; i < f.Length; i++) f[i] = data[i];
            var b = (float[])blur.Invoke(null, new object[] { f, w, h, r, CancellationToken.None })!;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int max = 0, min = 255; double sum = 0; int n = 0;
                for (int yy = Math.Max(0, y - r); yy <= Math.Min(h - 1, y + r); yy++)
                for (int xx = Math.Max(0, x - r); xx <= Math.Min(w - 1, x + r); xx++)
                { int v = data[yy * w + xx]; max = Math.Max(max, v); min = Math.Min(min, v); sum += v; n++; }
                if (d[y * w + x] != max || e[y * w + x] != min || Math.Abs(b[y * w + x] - sum / n) > 1e-3) failures++;
            }
        }
        foreach (var (w, h) in new[] { (1, 1), (5, 4), (31, 22) })
        {
            var data = new byte[w * h];
            rng.NextBytes(data);
            var m = (byte[])median.Invoke(null, new object[] { data, w, h, CancellationToken.None })!;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var list = new List<int>();
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    list.Add(data[Math.Clamp(y + dy, 0, h - 1) * w + Math.Clamp(x + dx, 0, w - 1)]);
                list.Sort();
                if (m[y * w + x] != list[4]) failures++;
            }
        }
        Console.WriteLine(failures == 0 ? "Filters match brute force." : "FILTER MISMATCHES: " + failures);
        return failures == 0 ? 0 : 1;
    }

    static int Photos(string[] files)
    {
        if (files.Length == 0) { Console.WriteLine("photo <file> [file...]"); return 1; }
        var classifier = new SpaceGame.Core.DrawingClassifier();
        foreach (var file in files)
        {
            var image = ImageIO.Load(file);
            string name = Path.GetFileNameWithoutExtension(file);
            var run = Scan(image);
            Console.WriteLine($"{name,-24} paper={(run.Corners.Length == 4 ? "yes" : "no ")} drawings={run.Scan.Drawings.Count,2} {run.Milliseconds:F0} ms");
            foreach (var item in classifier.ClassifyAll(run.Scan))
                Console.WriteLine($"    {item.Drawing.Bounds.Width,4}x{item.Drawing.Bounds.Height,-4} color={item.Profile.Family,-7} purity={item.Profile.Purity:0.00} hue={item.Profile.Hue,4:0}  role={item.Role}");
            Visualize(Path.Combine(Out, name), run, null);
        }
        Console.WriteLine("Pictures: " + Out);
        return 0;
    }

    // ------------------------------------------------------------ evaluation

    sealed class Run
    {
        public PaperScan Scan = null!;
        public ImageFrame Frame = null!;
        public PixelPoint[] Corners = Array.Empty<PixelPoint>(); // in input (scene) pixels
        public bool Rectified;
        public double Milliseconds;
    }

    static Run Scan(ImageFrame original)
    {
        var watch = Stopwatch.StartNew();
        var result = PhotoScanPipeline.Run(original, new ScanSettings(new ExtractionSettings(220)));
        return new Run { Scan = result.Scan, Frame = result.Frame, Corners = result.SourceCorners.ToArray(),
            Rectified = result.Rectified, Milliseconds = watch.Elapsed.TotalMilliseconds };
    }

    static int Evaluate(string[] only)
    {

        var sample = ImageIO.Load(Path.Combine(ToolFolder, "SampleDrawing.png"));
        var (samplePage, sampleInk) = Scenes.SamplePage(sample);
        var (strokePage, strokeInk, strokeCount) = Scenes.StrokesPage();
        var specs = BuildScenes(samplePage, sampleInk, strokePage, strokeInk, strokeCount);
        Directory.CreateDirectory(Path.Combine(Out, "scenes"));
        Console.WriteLine($"{"scene",-16} {"paper",-5} {"cornerErr",9} {"objs",4}/{"exp",-3} {"false",5} {"prec",6} {"recall",6} {"colorErr",8} {"ms",6}");
        foreach (var spec in specs)
        {
            if (only.Length > 0 && !only.Contains(spec.Name)) continue;
            string cache = Path.Combine(Out, "scenes", spec.Name + ".png");
            ImageFrame image;
            if (File.Exists(cache)) image = ImageIO.Load(cache);
            else { image = Scenes.Render(spec); ImageIO.SavePng(cache, image); }
            {
                var run = Scan(image);
                var m = Measure(spec, image, run);
                if (Environment.GetEnvironmentVariable("CORNERS") == "1")
                    Console.WriteLine("   corners: " + string.Join(" ", run.Corners.Select(c => c.X + "," + c.Y)) + "   truth: " +
                        string.Join(" ", Enumerable.Range(0, 4).Select(k => spec.CornersX[k] + "," + spec.CornersY[k])));
                Console.WriteLine($"{spec.Name,-16} {(run.Corners.Length == 4 ? "yes" : "NO"),-5} {m.cornerError,9:F1} {run.Scan.Drawings.Count,4}/{spec.ExpectedDrawings,-3} {m.falseObjects,5} {m.precision,6:F3} {m.recall,6:F3} {m.colorError,8:F1} {run.Milliseconds,6:F0}");
                Visualize(Path.Combine(Out, spec.Name), run, m.groundTruth);
            }
        }
        return 0;
    }

    static List<SceneSpec> BuildScenes(ImageFrame samplePage, bool[] sampleInk, ImageFrame strokePage, bool[] strokeInk, int strokeCount)
    {
        // Mild perspective: BL, BR, TR, TL in a 1200x900 y-up frame.
        double[] px = { 150, 1060, 1010, 190 }, py = { 90, 120, 800, 780 };
        var warm = new[] { 1.0, 0.86, 0.62 };
        var blueAmbient = new[] { 0.10, 0.13, 0.20 };
        var list = new List<SceneSpec>
        {
            new() { Name = "clean", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "dark",
                Key = new[] { 0.86, 0.86, 0.86 }, Ambient = new[] { 0.1, 0.1, 0.1 } },
            // Phone held over the page under a ceiling light: soft, moderately dark, slightly blue.
            new() { Name = "soft-center", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.62, 0.60, 0.55 }, Ambient = new[] { 0.30, 0.31, 0.35 }, Noise = 2, Jpeg = 80,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.Box(x, y, 560, 420, 170, 230, 60), Penumbra = 90 } } },
            // Sun-like hard shadow edge, blue shade, covering two page corners.
            new() { Name = "hard-diagonal", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.70, 0.67, 0.60 }, Ambient = new[] { 0.20, 0.23, 0.30 }, Noise = 2, Jpeg = 85,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.HalfPlane(x, y, 0, 900, 700, 0), Penumbra = 4 } } },
            new() { Name = "deep-side", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "dark",
                Key = new[] { 0.70, 0.70, 0.68 }, Ambient = new[] { 0.22, 0.22, 0.24 }, Noise = 2.5, Jpeg = 80,
                Shadows = { new Shadow { Shape = (x, y) => -Scenes.HalfPlane(x, y, 760, 0, 700, 900), Penumbra = 20 } } },
            new() { Name = "warm-vignette", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = warm, Ambient = new[] { 0.05, 0.04, 0.03 }, Vignette = 0.45, Noise = 2, Jpeg = 80 },
            new() { Name = "hand", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.62, 0.60, 0.55 }, Ambient = new[] { 0.28, 0.30, 0.35 }, Noise = 3, Jpeg = 75,
                Shadows = { new Shadow { Shape = (x, y) => Math.Min(Scenes.Ellipse(x, y, 420, 470, 120, 95),
                    Scenes.Capsule(x, y, 420, 470, 0, 120, 70)), Penumbra = 35 } } },
            // Warm lamp + blue window light: shadows are strongly blue after white balance.
            new() { Name = "mixed-light", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.72, 0.58, 0.38 }, Ambient = new[] { 0.20, 0.25, 0.36 }, Noise = 2.5, Jpeg = 80,
                Shadows = { new Shadow { Shape = (x, y) => Math.Min(Scenes.Ellipse(x, y, 430, 420, 150, 120),
                    Scenes.Capsule(x, y, 430, 420, 300, 0, 85)), Penumbra = 45 } } },
            // Dim room, single desk lamp: deep shadow.
            new() { Name = "dim-lamp", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.78, 0.68, 0.52 }, Ambient = new[] { 0.11, 0.12, 0.15 }, Noise = 3.5, Jpeg = 75,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.Box(x, y, 800, 330, 140, 330, 40), Penumbra = 15 } } },
            new() { Name = "strokes-soft", Page = strokePage, Ink = strokeInk, ExpectedDrawings = strokeCount, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.60, 0.58, 0.53 }, Ambient = new[] { 0.30, 0.31, 0.35 }, Noise = 3, Jpeg = 75,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.Ellipse(x, y, 700, 520, 330, 250), Penumbra = 120 } } },
            new() { Name = "strokes-hard", Page = strokePage, Ink = strokeInk, ExpectedDrawings = strokeCount, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.68, 0.66, 0.60 }, Ambient = new[] { 0.22, 0.24, 0.30 }, Noise = 2.5, Jpeg = 80,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.HalfPlane(x, y, 380, 0, 820, 900), Penumbra = 5 } } },
            new() { Name = "strokes-clean", Page = strokePage, Ink = strokeInk, ExpectedDrawings = strokeCount, CornersX = px, CornersY = py, Table = "wood",
                Key = new[] { 0.86, 0.86, 0.84 }, Ambient = new[] { 0.1, 0.1, 0.1 }, Noise = 2, Jpeg = 85 },
            new() { Name = "gray-table", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "gray",
                Key = new[] { 0.62, 0.60, 0.56 }, Ambient = new[] { 0.30, 0.31, 0.34 }, Noise = 2, Jpeg = 80,
                Shadows = { new Shadow { Shape = (x, y) => Scenes.Ellipse(x, y, 1100, 300, 260, 300), Penumbra = 60 } } },
            new() { Name = "white-desk", Page = samplePage, Ink = sampleInk, ExpectedDrawings = 3, CornersX = px, CornersY = py, Table = "light",
                Key = new[] { 0.80, 0.80, 0.79 }, Ambient = new[] { 0.12, 0.12, 0.13 }, Noise = 2, Jpeg = 80 },
        };
        return list;
    }

    static (double cornerError, int falseObjects, double precision, double recall, double colorError, bool[] groundTruth)
        Measure(SceneSpec spec, ImageFrame image, Run run)
    {
        var truth = new Homography(spec.CornersX, spec.CornersY);
        double cornerError = double.NaN;
        if (run.Corners.Length == 4)
        {
            cornerError = double.MaxValue;
            for (int shift = 0; shift < 4; shift++)
            {
                double worst = 0;
                for (int k = 0; k < 4; k++)
                {
                    var c = run.Corners[(k + shift) % 4];
                    worst = Math.Max(worst, Math.Sqrt(Math.Pow(c.X - spec.CornersX[k], 2) + Math.Pow(c.Y - spec.CornersY[k], 2)));
                }
                cornerError = Math.Min(cornerError, worst);
            }
        }
        // Texture coordinates of every analyzed pixel.
        int fw = run.Frame.Width, fh = run.Frame.Height;
        Homography detected = run.Rectified
            ? new Homography(run.Corners.Select(c => (double)c.X).ToArray(), run.Corners.Select(c => (double)c.Y).ToArray())
            : null!;
        var gt = new bool[fw * fh];
        var near = new bool[fw * fh];
        var albedo = new RgbaPixel[fw * fh];
        var core = new bool[fw * fh];
        int tw = spec.Page.Width, th = spec.Page.Height;
        bool Ink(int x, int y) => x >= 0 && y >= 0 && x < tw && y < th && spec.Ink[y * tw + x];
        for (int y = 0; y < fh; y++)
        for (int x = 0; x < fw; x++)
        {
            double sx, sy;
            if (run.Rectified) (sx, sy) = detected.Forward(x / (double)(fw - 1), y / (double)(fh - 1));
            else { sx = x * (image.Width - 1.0) / (fw - 1); sy = y * (image.Height - 1.0) / (fh - 1); }
            var (u, v) = truth.Inverse(sx, sy);
            if (u < 0 || u > 1 || v < 0 || v > 1) continue;
            int tx = (int)Math.Round(u * (tw - 1)), ty = (int)Math.Round(v * (th - 1));
            int i = y * fw + x;
            gt[i] = Ink(tx, ty);
            bool all = true, any = false;
            for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                bool ink = Ink(tx + dx, ty + dy);
                any |= ink;
                if (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2) all &= ink;
            }
            near[i] = any; core[i] = all;
            albedo[i] = spec.Page[Math.Clamp(tx, 0, tw - 1), Math.Clamp(ty, 0, th - 1)];
        }
        // Shadow strength at every analyzed pixel (0 = lit, 1 = umbra), for the color error split.
        double[]? shadeAt = new double[fw * fh];
        var bucketSum = new double[3]; var bucketCount = new int[3];
        for (int y = 0; y < fh; y++)
        for (int x = 0; x < fw; x++)
        {
            double sx, sy;
            if (run.Rectified) (sx, sy) = detected.Forward(x / (double)(fw - 1), y / (double)(fh - 1));
            else { sx = x * (image.Width - 1.0) / (fw - 1); sy = y * (image.Height - 1.0) / (fh - 1); }
            double shade = 0;
            foreach (var shadow in spec.Shadows)
            {
                double d = shadow.Shape(sx, sy), t = Math.Clamp((d + shadow.Penumbra / 2) / shadow.Penumbra, 0, 1);
                shade = Math.Max(shade, shadow.Occlusion * (1 - t * t * (3 - 2 * t)));
            }
            shadeAt[y * fw + x] = shade;
        }
        var detectedMask = new bool[fw * fh];
        var color = new RgbaPixel[fw * fh];
        int falseObjects = 0;
        foreach (var d in run.Scan.Drawings)
        {
            int left = Math.Max(0, d.Bounds.X - 8), bottom = Math.Max(0, d.Bounds.Y - 8);
            int hit = 0, total = 0;
            for (int y = 0; y < d.Image.Height; y++)
            for (int x = 0; x < d.Image.Width; x++)
            {
                var p = d.Image[x, y];
                if (p.A == 0) continue;
                int fx = left + x, fy = bottom + y;
                if (fx >= fw || fy >= fh) continue;
                int i = fy * fw + fx;
                detectedMask[i] = true; color[i] = p; total++;
                if (near[i]) hit++;
            }
            if (total == 0 || hit < 0.3 * total)
            {
                falseObjects++;
                if (Environment.GetEnvironmentVariable("FALSE") == "1")
                {
                    var px = d.Image.CopyPixels().Where(p => p.A > 0).ToArray();
                    Console.WriteLine($"   false object at {d.Bounds.X},{d.Bounds.Y} size {d.Bounds.Width}x{d.Bounds.Height} pixels={total} mean color={(px.Length == 0 ? "-" : (int)px.Average(p => p.R) + "," + (int)px.Average(p => p.G) + "," + (int)px.Average(p => p.B))} frame {fw}x{fh}");
                }
            }
        }
        int detectedCount = 0, detectedNear = 0, gtCount = 0, gtFound = 0, colorCount = 0;
        double colorSum = 0;
        for (int i = 0; i < gt.Length; i++)
        {
            if (detectedMask[i]) { detectedCount++; if (near[i]) detectedNear++; }
            if (gt[i]) { gtCount++; if (detectedMask[i]) gtFound++; }
            if (detectedMask[i] && core[i])
            {
                double e = (Math.Abs(color[i].R - albedo[i].R) + Math.Abs(color[i].G - albedo[i].G) + Math.Abs(color[i].B - albedo[i].B)) / 3.0;
                colorSum += e;
                colorCount++;
                if (shadeAt != null)
                {
                    int bucket = shadeAt[i] > 0.5 ? 2 : shadeAt[i] > 0.05 ? 1 : 0;
                    bucketSum[bucket] += e; bucketCount[bucket]++;
                }
            }
        }
        if (Environment.GetEnvironmentVariable("SPLIT") == "1")
            Console.WriteLine($"   color error lit={Avg(0):F1} (n={bucketCount[0]}) penumbra={Avg(1):F1} (n={bucketCount[1]}) umbra={Avg(2):F1} (n={bucketCount[2]})");
        double Avg(int k) => bucketCount[k] == 0 ? double.NaN : bucketSum[k] / bucketCount[k];
        return (cornerError, falseObjects, detectedCount == 0 ? 0 : detectedNear / (double)detectedCount,
            gtCount == 0 ? 0 : gtFound / (double)gtCount, colorCount == 0 ? double.NaN : colorSum / colorCount, gt);
    }

    static readonly RgbaPixel[] Palette =
    {
        new(255, 60, 60), new(60, 200, 255), new(80, 230, 90), new(255, 200, 40), new(220, 90, 255),
        new(255, 140, 60), new(40, 255, 200), new(255, 90, 170), new(160, 160, 255), new(200, 255, 90),
    };

    static void Visualize(string prefix, Run run, bool[]? groundTruth)
    {
        int w = run.Frame.Width, h = run.Frame.Height;
        var src = run.Frame.CopyPixels();
        var view = new RgbaPixel[w * h];
        for (int i = 0; i < view.Length; i++)
        {
            var p = src[i];
            view[i] = new RgbaPixel((byte)(p.R * 0.55 + 60), (byte)(p.G * 0.55 + 60), (byte)(p.B * 0.55 + 60));
            if (groundTruth != null && groundTruth[i]) view[i] = new RgbaPixel((byte)(view[i].R * 0.7), (byte)(view[i].G * 0.7), (byte)(view[i].B * 0.7));
        }
        for (int k = 0; k < run.Scan.Drawings.Count; k++)
        {
            var d = run.Scan.Drawings[k];
            var tint = Palette[k % Palette.Length];
            int left = Math.Max(0, d.Bounds.X - 8), bottom = Math.Max(0, d.Bounds.Y - 8);
            for (int y = 0; y < d.Image.Height; y++)
            for (int x = 0; x < d.Image.Width; x++)
            {
                if (d.Image[x, y].A == 0) continue;
                int fx = left + x, fy = bottom + y;
                if (fx < w && fy < h) view[fy * w + fx] = tint;
            }
            // Bounding box.
            for (int x = d.Bounds.X; x < d.Bounds.X + d.Bounds.Width; x++)
            {
                Set(x, d.Bounds.Y - 2, tint); Set(x, d.Bounds.Y + d.Bounds.Height + 1, tint);
            }
            for (int y = d.Bounds.Y; y < d.Bounds.Y + d.Bounds.Height; y++)
            {
                Set(d.Bounds.X - 2, y, tint); Set(d.Bounds.X + d.Bounds.Width + 1, y, tint);
            }
        }
        if (!run.Rectified && run.Scan.HasPaper)
        {
            var c = run.Scan.PaperCorners;
            for (int k = 0; k < 4; k++)
            {
                var a = c[k]; var b = c[(k + 1) % 4];
                int steps = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
                for (int s = 0; s <= steps; s++)
                {
                    int x = a.X + (b.X - a.X) * s / Math.Max(1, steps), y = a.Y + (b.Y - a.Y) * s / Math.Max(1, steps);
                    Set(x, y, new RgbaPixel(255, 207, 70)); Set(x + 1, y, new RgbaPixel(255, 207, 70));
                }
            }
        }
        ImageIO.SavePng(prefix + "-scan.png", w, h, view);
        // Cutouts side by side on a checkerboard.
        int total = 10, height = 10;
        foreach (var d in run.Scan.Drawings) { total += d.Image.Width + 10; height = Math.Max(height, d.Image.Height + 20); }
        var sheet = new RgbaPixel[total * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < total; x++)
            sheet[y * total + x] = ((x / 10 + y / 10) & 1) == 0 ? new RgbaPixel(205, 205, 205) : new RgbaPixel(160, 160, 160);
        int offset = 10;
        foreach (var d in run.Scan.Drawings)
        {
            for (int y = 0; y < d.Image.Height; y++)
            for (int x = 0; x < d.Image.Width; x++)
            {
                var p = d.Image[x, y];
                if (p.A == 0) continue;
                sheet[(y + 10) * total + offset + x] = p;
            }
            offset += d.Image.Width + 10;
        }
        ImageIO.SavePng(prefix + "-cutouts.png", total, height, sheet);

        void Set(int x, int y, RgbaPixel color) { if (x >= 0 && y >= 0 && x < w && y < h) view[y * w + x] = color; }
    }
}
