using System;
using System.Collections.Generic;
using System.Threading;
using PaperToWorld.Application;
using PaperToWorld.Core;

namespace PaperToWorld.Processing
{
    /// <summary>
    /// Still-photo scanner built for real lighting: soft or hard shadows, tinted shadows, uneven light
    /// and warm/cool color casts. It estimates the paper's own color at every pixel (a stroke-free
    /// "paper light" map), finds ink relative to that local paper color, tells filled drawings apart
    /// from shadows, and returns cutouts with the lighting removed.
    /// </summary>
    public sealed class PhotoPaperDetector : IPaperDetector
    {
        // All sizes are fractions of the shorter image side, so results do not depend on resolution.
        private const double StrokeRadiusFraction = 0.02;  // ink narrower than ~4% of the side is a stroke
        private const double FillRadiusFraction = 0.12;    // fills up to ~24% of the side are compared to nearby paper
        private const double MarginFraction = 0.008;       // ignored band along the page edge
        private const double OpeningFraction = 0.006;      // cuts thin bridges between paper and look-alike surfaces
        private const int EdgeWindow = 6;                  // pixels on each side used to measure an edge's step
        private const double SharpEdge = 0.22;             // transition narrower than ~4.5 px: drawn, not a shadow

        private readonly bool locatePaperOnly;
        private readonly bool wholeFrameIsPage;
        private readonly bool removeShadows;

        /// <param name="locatePaperOnly">Only find the page corners.</param>
        /// <param name="wholeFrameIsPage">The frame is an already rectified page; skip page detection.</param>
        /// <param name="removeShadows">Return cutout colors with shadows and color casts removed.</param>
        public PhotoPaperDetector(bool locatePaperOnly = false, bool wholeFrameIsPage = false, bool removeShadows = true)
        {
            this.locatePaperOnly = locatePaperOnly;
            this.wholeFrameIsPage = wholeFrameIsPage;
            this.removeShadows = removeShadows;
        }

        public PaperScan Detect(ImageFrame frame, ScanSettings settings, CancellationToken token)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            token.ThrowIfCancellationRequested();
            int width = frame.Width, height = frame.Height, length = width * height;
            int shortSide = Math.Min(width, height);
            var pixels = frame.CopyPixels();
            int radius = Math.Clamp((int)Math.Round(shortSide * StrokeRadiusFraction), 2, 48);
            // The page outline uses a smaller closing: enough to bridge pen lines, too small to whiten a
            // colored background between bright shapes (white letters on a poster next to the paper).
            var outlineLight = PaperLight.Estimate(pixels, width, height, Math.Max(2, radius / 2), token);
            var white = PaperWhite.Estimate(outlineLight, pixels, null);
            var paper = FindPaper(pixels, outlineLight, white, width, height, settings, token, out var corners);
            if (wholeFrameIsPage)
                corners = new[] { new PixelPoint(0, 0), new PixelPoint(width - 1, 0),
                    new PixelPoint(width - 1, height - 1), new PixelPoint(0, height - 1) };
            var drawings = new List<DetectedDrawing>();
            if (locatePaperOnly) return new PaperScan(width, height, corners, drawings);
            var light = PaperLight.Estimate(pixels, width, height, radius, token);
            white = PaperWhite.Estimate(light, pixels, paper);

            // Page interior: inside the page outline, away from its edge. Not limited to the paper-colored
            // region: strongly tinted shadows (and drawings inside them) can touch the page edge.
            int margin = Math.Max(3, (int)Math.Round(shortSide * MarginFraction));
            var page = new bool[length];
            var pageBytes = new byte[length];
            int pageArea = 0;
            for (int y = 0; y < height; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (pixels[i].A == 0) continue;
                    bool inside = corners.Length == 4
                        ? Inside(corners, x, y, margin)
                        : x >= margin && y >= margin && x < width - margin && y < height - margin;
                    if (!inside) continue;
                    page[i] = true; pageBytes[i] = 1; pageArea++;
                }
            }
            if (pageArea == 0) return new PaperScan(width, height, corners, drawings);
            var deep = ImageFilters.Erode(pageBytes, width, height, 2 * margin, token);

            var strokes = FindStrokes(pixels, light, page, width, height, settings, token, out var strength);
            int minimumPixels = Math.Max(settings.MinimumObjectPixels, (int)Math.Round(shortSide * (double)shortSide * 0.00005));
            int wideRadius = Math.Clamp((int)Math.Round(shortSide * FillRadiusFraction), radius * 3, 200);
            var fills = FindFills(light, white, page, deep, strokes, paper, width, height, radius, wideRadius, minimumPixels,
                pageArea, token, out var wide);

            var ink = new bool[length];
            for (int i = 0; i < length; i++) ink[i] = page[i] && (strokes[i] || fills[i]);
            var colors = removeShadows ? Flatten(pixels, light, wide, fills, ink, white, width, height, radius, token) : pixels;

            double shortEdge = corners.Length == 4 ? ShortEdge(corners) : shortSide;
            int reach = Math.Max(2, Math.Min(16, (int)(shortEdge / 50)));
            var labels = GroupLabels(ink, width, height, reach, token);
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (labels[i] == 0) continue;
                if (!groups.TryGetValue(labels[i], out var group)) groups[labels[i]] = group = new List<int>();
                group.Add(i);
            }
            var components = new List<int[]>();
            foreach (var group in groups.Values)
            {
                if (group.Count < minimumPixels) continue;
                // Something reaching the page edge that is mostly not on the paper is the table or a
                // poster caught inside a loose page outline, not a drawing.
                int atEdge = 0, offPaper = 0, filled = 0;
                double visibility = 0;
                foreach (int i in group)
                {
                    if (deep[i] == 0) atEdge++;
                    if (paper != null && !paper[i]) offPaper++;
                    if (fills[i]) filled++;
                    visibility += strength[i];
                }
                if (atEdge > 0 && offPaper > group.Count / 2) continue;
                // A small speck of faint ink is a lighting artifact (typically where a shadow edge meets
                // the page edge), not a drawing; small real marks are clearly visible, more so at the edge.
                if (filled == 0 && group.Count < 8 * minimumPixels && visibility / group.Count < (atEdge > 0 ? 0.5 : 0.3)) continue;
                components.Add(group.ToArray());
            }
            // Enclosing outlines first, so details inside them are claimed by the same cutout.
            var areas = new Dictionary<int[], int>();
            foreach (var component in components) areas[component] = BoundingArea(component, width);
            components.Sort((a, b) => areas[b].CompareTo(areas[a]));
            var claimed = new bool[length];
            var members = new bool[length];
            foreach (var component in components)
            {
                token.ThrowIfCancellationRequested();
                if (claimed[component[0]]) continue;
                if (drawings.Count == settings.MaximumObjects) break;
                drawings.Add(CreateDrawing(component, colors, ink, claimed, members, width, height, settings.Extraction, token));
            }
            return new PaperScan(width, height, corners, drawings);
        }

        // ---------------------------------------------------------------- paper light and white point

        /// <summary>The paper's color at every pixel with ink removed: closing of a 3x3 median.
        /// Closing keeps straight shadow edges and gradients exactly, so ink is measured against the
        /// paper right next to it, in the same light.</summary>
        private sealed class PaperLight
        {
            public float[] R, G, B;
            public double Noise;

            public static PaperLight Estimate(RgbaPixel[] pixels, int width, int height, int radius, CancellationToken token)
            {
                int length = pixels.Length;
                var planes = new[] { new byte[length], new byte[length], new byte[length] };
                for (int i = 0; i < length; i++)
                {
                    var p = pixels[i];
                    // Transparent input is treated as paper so it never looks like ink.
                    planes[0][i] = p.A == 0 ? (byte)255 : p.R;
                    planes[1][i] = p.A == 0 ? (byte)255 : p.G;
                    planes[2][i] = p.A == 0 ? (byte)255 : p.B;
                }
                var result = new PaperLight();
                var output = new float[3][];
                byte[] greenMedian = null;
                for (int c = 0; c < 3; c++)
                {
                    var median = ImageFilters.Median3(planes[c], width, height, token);
                    if (c == 1) greenMedian = median;
                    var closed = ImageFilters.Close(median, width, height, radius, token);
                    var plane = new float[length];
                    for (int i = 0; i < length; i++) plane[i] = closed[i];
                    output[c] = plane;
                }
                result.R = output[0]; result.G = output[1]; result.B = output[2];
                // Sensor noise: median absolute deviation from the 3x3 median (green channel).
                var deviation = new int[256];
                int count = 0;
                for (int i = 0; i < length; i++)
                {
                    if (pixels[i].A == 0) continue;
                    deviation[Math.Abs(planes[1][i] - greenMedian[i])]++;
                    count++;
                }
                result.Noise = Math.Clamp(1.4826 * Percentile(deviation, count, 0, 50), 0.75, 25);
                return result;
            }

            public double Luminance(int i) => 0.2126 * R[i] + 0.7152 * G[i] + 0.0722 * B[i];
        }

        /// <summary>Color of the lit paper (the brightest quarter of the paper light) and the gains that
        /// make it neutral. Shadows and color casts are judged relative to it.</summary>
        private sealed class PaperWhite
        {
            public double R = 255, G = 255, B = 255, Luminance = 255, GainR = 1, GainG = 1, GainB = 1;

            public static PaperWhite Estimate(PaperLight light, RgbaPixel[] pixels, bool[] region)
            {
                var result = new PaperWhite();
                var histogram = new int[256];
                int count = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].A == 0 || region != null && !region[i]) continue;
                    histogram[Byte(light.Luminance(i))]++;
                    count++;
                }
                if (count == 0) return result;
                // Prefer bright, roughly neutral surfaces (phones white-balance paper close to gray), so a
                // lit wooden table is not taken for white when most of the paper is in shadow. Under a
                // strong color cast nothing is neutral and the brightest surfaces are used instead.
                int median = Percentile(histogram, count, 255, 50);
                var neutral = new bool[pixels.Length];
                var neutralHistogram = new int[256];
                int neutralCount = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].A == 0 || region != null && !region[i]) continue;
                    double luminance = light.Luminance(i);
                    if (luminance < median) continue;
                    double max = Math.Max(light.R[i], Math.Max(light.G[i], light.B[i]));
                    double min = Math.Min(light.R[i], Math.Min(light.G[i], light.B[i]));
                    if ((max - min) / Math.Max(1, max) > 0.25) continue;
                    neutral[i] = true;
                    neutralHistogram[Byte(luminance)]++;
                    neutralCount++;
                }
                bool useNeutral = neutralCount >= Math.Max(64, count / 50);
                int threshold = useNeutral ? Percentile(neutralHistogram, neutralCount, 255, 75) : Percentile(histogram, count, 255, 75);
                var red = new int[256]; var green = new int[256]; var blue = new int[256];
                int selected = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].A == 0 || region != null && !region[i] || useNeutral && !neutral[i] ||
                        Byte(light.Luminance(i)) < threshold) continue;
                    red[Byte(light.R[i])]++; green[Byte(light.G[i])]++; blue[Byte(light.B[i])]++;
                    selected++;
                }
                result.R = Math.Max(1, Percentile(red, selected, 255, 50));
                result.G = Math.Max(1, Percentile(green, selected, 255, 50));
                result.B = Math.Max(1, Percentile(blue, selected, 255, 50));
                result.Luminance = Math.Max(1, 0.2126 * result.R + 0.7152 * result.G + 0.0722 * result.B);
                result.GainR = Math.Clamp(result.Luminance / result.R, 0.5, 2);
                result.GainG = Math.Clamp(result.Luminance / result.G, 0.5, 2);
                result.GainB = Math.Clamp(result.Luminance / result.B, 0.5, 2);
                return result;
            }
        }

        // ---------------------------------------------------------------- page

        /// <summary>Paper = neutral (after white balance) and not too dark, judged on the stroke-free
        /// paper light, so shadows down to 15% of the lit paper and tinted shadows stay paper.
        /// Returns the filled paper region, or null.</summary>
        private static bool[] FindPaper(RgbaPixel[] pixels, PaperLight light, PaperWhite white, int width, int height,
            ScanSettings settings, CancellationToken token, out PixelPoint[] corners)
        {
            corners = Array.Empty<PixelPoint>();
            int length = width * height;
            double baseChroma = Math.Clamp(settings.Extraction.MaximumColorDifference / 255.0, 0.05, 0.4);
            double floor = Math.Max(12, white.Luminance * 0.15);
            var tolerant = new byte[length];
            var strict = new byte[length];
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (pixels[i].A == 0) continue;
                double r = light.R[i] * white.GainR, g = light.G[i] * white.GainG, b = light.B[i] * white.GainB;
                double luminance = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                if (luminance < floor) continue;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                double chroma = (max - min) / Math.Max(1, max);
                double shade = 1 - Math.Min(1, luminance / white.Luminance);
                // Shadows are lit by sky or window light, which is bluer than the main light; tables are
                // usually warm. So shadowed paper may lean blue much more than it may lean warm.
                bool bluish = (r - b) / Math.Max(1, max) <= 0.02;
                if (chroma <= baseChroma * (1 + (bluish ? 2.5 : 1.0) * shade)) tolerant[i] = 1;
                if (luminance >= 0.8 * white.Luminance && chroma <= baseChroma) strict[i] = 1;
            }
            int minimumArea = (int)(length * settings.MinimumPaperFraction);
            int opening = Math.Max(1, (int)Math.Round(Math.Min(width, height) * OpeningFraction));
            var region = Component(tolerant, width, height, opening, minimumArea, token);
            if (region == null) return null;
            // Shadow tolerance also accepts gray or white desks. When the region runs out to most of the
            // image edges but the bright paper alone is a page, grow from that page only across soft
            // transitions (shadows), never across the crisp paper edge.
            if (TouchedSides(region, width, height) >= 3)
            {
                var page = Component(strict, width, height, opening, minimumArea, token);
                if (page != null && TouchedSides(page, width, height) <= 1)
                {
                    var barrier = Barrier(EdgeSharpness(new[] { light.R, light.G, light.B }, width, height, token), width, height, token);
                    region = GrowWithin(page, tolerant, barrier, width, height, token);
                }
            }
            var fitted = FitPage(region, width, height);
            if (fitted.Length != 4 || Math.Abs(PolygonArea(fitted)) < minimumArea) return null;
            corners = RefineQuad(fitted, region, width, height, token);
            FillHoles(region, width, height, token);
            return region;
        }

        /// <summary>Largest 4-connected part of the mask after an opening, with the outline restored.</summary>
        private static bool[] Component(byte[] mask, int width, int height, int opening, int minimumArea, CancellationToken token)
        {
            var opened = ImageFilters.Open(mask, width, height, opening, token);
            var component = LargestComponent(opened, width, height, token, out int area);
            if (area < Math.Max(1, minimumArea)) return null;
            var grown = ImageFilters.Dilate(component, width, height, opening + 1, token);
            var region = new bool[mask.Length];
            for (int i = 0; i < mask.Length; i++) region[i] = grown[i] != 0 && mask[i] != 0;
            return region;
        }

        private static int TouchedSides(bool[] region, int width, int height)
        {
            bool left = false, right = false, bottom = false, top = false;
            for (int y = 0; y < height; y++)
            {
                left |= region[y * width] || width > 1 && region[y * width + 1];
                right |= region[y * width + width - 1] || width > 1 && region[y * width + width - 2];
            }
            for (int x = 0; x < width; x++)
            {
                bottom |= region[x] || height > 1 && region[width + x];
                top |= region[(height - 1) * width + x] || height > 1 && region[(height - 2) * width + x];
            }
            return (left ? 1 : 0) + (right ? 1 : 0) + (bottom ? 1 : 0) + (top ? 1 : 0);
        }

        private static bool[] GrowWithin(bool[] seed, byte[] mask, bool[] barrier, int width, int height, CancellationToken token)
        {
            int length = seed.Length;
            var region = (bool[])seed.Clone();
            var queue = new int[length];
            int head = 0, tail = 0;
            for (int i = 0; i < length; i++) if (seed[i]) queue[tail++] = i;
            while (head < tail)
            {
                if ((head & 4095) == 0) token.ThrowIfCancellationRequested();
                int i = queue[head++], x = i % width, y = i / width;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0), ny = y + (k == 2 ? -1 : k == 3 ? 1 : 0);
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    int n = ny * width + nx;
                    if (region[n] || mask[n] == 0 || barrier[n]) continue;
                    region[n] = true;
                    queue[tail++] = n;
                }
            }
            return region;
        }

        /// <summary>Crisp-edge pixels thickened by one pixel: an edge filter answers weakly right at a
        /// corner, and a one-pixel gap there would let a region run around the edge.</summary>
        private static bool[] Barrier(float[] sharpness, int width, int height, CancellationToken token)
        {
            var bytes = new byte[sharpness.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(sharpness[i] >= SharpEdge ? 1 : 0);
            var grown = ImageFilters.Dilate(bytes, width, height, 1, token);
            var barrier = new bool[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) barrier[i] = grown[i] != 0;
            return barrier;
        }

        /// <summary>Four page corners: the largest quadrilateral with corners on the convex hull of the
        /// paper. Unlike removing the smallest hull triangle first, a true corner next to a one-pixel
        /// bump of noise cannot be dropped, because that would lose area.</summary>
        private static PixelPoint[] FitPage(bool[] region, int width, int height)
        {
            var points = new List<PixelPoint>();
            for (int y = 0; y < height; y++)
            {
                int first = -1, last = -1;
                for (int x = 0; x < width; x++)
                {
                    if (!region[y * width + x]) continue;
                    if (first < 0) first = x;
                    last = x;
                }
                if (first < 0) continue;
                points.Add(new PixelPoint(first, y));
                if (last != first) points.Add(new PixelPoint(last, y));
            }
            if (points.Count < 4) return Array.Empty<PixelPoint>();
            points.Sort((a, b) => a.X == b.X ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            var hull = new List<PixelPoint>();
            foreach (var point in points)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lower = hull.Count;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], points[i]) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(points[i]);
            }
            hull.RemoveAt(hull.Count - 1);
            if (hull.Count < 4) return Array.Empty<PixelPoint>();
            // Drop vertices that hardly bend the outline (staircase steps), then cap the count.
            while (hull.Count > 4)
            {
                int remove = -1;
                double smallest = double.MaxValue;
                for (int i = 0; i < hull.Count; i++)
                {
                    var a = hull[(i + hull.Count - 1) % hull.Count]; var b = hull[i]; var c = hull[(i + 1) % hull.Count];
                    double length = Math.Sqrt((double)(c.X - a.X) * (c.X - a.X) + (double)(c.Y - a.Y) * (c.Y - a.Y));
                    double distance = Math.Abs(Cross(a, b, c)) / Math.Max(1e-9, length);
                    double value = hull.Count > 40 ? Math.Abs(Cross(a, b, c)) : distance;
                    if (value < smallest) { smallest = value; remove = i; }
                }
                if (hull.Count <= 40 && smallest >= 1.5) break;
                hull.RemoveAt(remove);
            }
            int n = hull.Count, bestA = 0, bestB = 1, bestC = 2, bestD = 3;
            long bestArea = -1;
            for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            for (int c = b + 1; c < n; c++)
            for (int d = c + 1; d < n; d++)
            {
                long area = Math.Abs(Cross(hull[a], hull[b], hull[c])) + Math.Abs(Cross(hull[a], hull[c], hull[d]));
                if (area <= bestArea) continue;
                bestArea = area; bestA = a; bestB = b; bestC = c; bestD = d;
            }
            var quad = new[] { hull[bestA], hull[bestB], hull[bestC], hull[bestD] };
            int start = 0;
            for (int i = 1; i < 4; i++) if (quad[i].X + quad[i].Y < quad[start].X + quad[start].Y) start = i;
            return new[] { quad[start], quad[(start + 1) % 4], quad[(start + 2) % 4], quad[(start + 3) % 4] };
        }

        private static long Cross(PixelPoint a, PixelPoint b, PixelPoint c) =>
            (long)(b.X - a.X) * (c.Y - a.Y) - (long)(b.Y - a.Y) * (c.X - a.X);

        /// <summary>Refits each side of the page to the paper outline next to it (least squares with
        /// outlier rejection) and intersects the sides. Fixes corners that the hull simplification moves
        /// along an edge when a corner is slightly rounded, shadowed or noisy.</summary>
        private static PixelPoint[] RefineQuad(PixelPoint[] quad, bool[] region, int width, int height, CancellationToken token)
        {
            double shortSide = Math.Min(width, height);
            double band = Math.Max(3, shortSide * 0.015);
            var points = new List<(double x, double y)>[4];
            for (int k = 0; k < 4; k++) points[k] = new List<(double, double)>();
            for (int y = 1; y < height - 1; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                for (int x = 1; x < width - 1; x++)
                {
                    int i = y * width + x;
                    if (!region[i] || region[i - 1] && region[i + 1] && region[i - width] && region[i + width]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        var a = quad[k]; var b = quad[(k + 1) % 4];
                        double dx = b.X - a.X, dy = b.Y - a.Y, lengthSquared = dx * dx + dy * dy;
                        if (lengthSquared < 1) continue;
                        double t = ((x - a.X) * dx + (y - a.Y) * dy) / lengthSquared;
                        if (t < 0.1 || t > 0.9) continue;
                        if (Math.Abs((x - a.X) * dy - (y - a.Y) * dx) / Math.Sqrt(lengthSquared) > band) continue;
                        points[k].Add((x, y));
                        break;
                    }
                }
            }
            var lines = new (double nx, double ny, double c)[4];
            for (int k = 0; k < 4; k++)
            {
                var a = quad[k]; var b = quad[(k + 1) % 4];
                double dx = b.X - a.X, dy = b.Y - a.Y, norm = Math.Sqrt(dx * dx + dy * dy);
                lines[k] = (-dy / norm, dx / norm, (-dy * a.X + dx * a.Y) / norm);
                if (points[k].Count >= 20 && FitLine(points[k], out var fitted)) lines[k] = fitted;
            }
            var result = new PixelPoint[4];
            double tolerance = Math.Max(6, shortSide * 0.05);
            for (int k = 0; k < 4; k++)
            {
                var p = lines[(k + 3) % 4]; var q = lines[k];
                double determinant = p.nx * q.ny - p.ny * q.nx;
                result[k] = quad[k];
                if (Math.Abs(determinant) < 1e-6) continue;
                double x = (p.c * q.ny - p.ny * q.c) / determinant, y = (p.nx * q.c - p.c * q.nx) / determinant;
                if (double.IsNaN(x) || double.IsNaN(y)) continue;
                x = Math.Clamp(x, 0, width - 1); y = Math.Clamp(y, 0, height - 1);
                if (Math.Sqrt((x - quad[k].X) * (x - quad[k].X) + (y - quad[k].Y) * (y - quad[k].Y)) > tolerance) continue;
                result[k] = new PixelPoint((int)Math.Round(x), (int)Math.Round(y));
            }
            for (int k = 0; k < 4; k++)
            {
                var a = result[k]; var b = result[(k + 1) % 4]; var c = result[(k + 2) % 4];
                if ((long)(b.X - a.X) * (c.Y - b.Y) - (long)(b.Y - a.Y) * (c.X - b.X) <= 0) return quad;
            }
            return result;
        }

        private static bool FitLine(List<(double x, double y)> points, out (double nx, double ny, double c) line)
        {
            line = default;
            var active = points;
            for (int iteration = 0; iteration < 3; iteration++)
            {
                double mx = 0, my = 0;
                foreach (var p in active) { mx += p.x; my += p.y; }
                mx /= active.Count; my /= active.Count;
                double sxx = 0, sxy = 0, syy = 0;
                foreach (var p in active)
                {
                    double dx = p.x - mx, dy = p.y - my;
                    sxx += dx * dx; sxy += dx * dy; syy += dy * dy;
                }
                double angle = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
                double nx = -Math.Sin(angle), ny = Math.Cos(angle);
                line = (nx, ny, nx * mx + ny * my);
                var residuals = new List<double>(active.Count);
                foreach (var p in active) residuals.Add(Math.Abs(nx * p.x + ny * p.y - line.c));
                residuals.Sort();
                double limit = Math.Max(1.5, 3 * residuals[residuals.Count / 2]);
                var kept = new List<(double x, double y)>(active.Count);
                foreach (var p in active) if (Math.Abs(nx * p.x + ny * p.y - line.c) <= limit) kept.Add(p);
                if (kept.Count < 10) return false;
                if (kept.Count == active.Count) return true;
                active = kept;
            }
            return true;
        }

        /// <summary>Per-pixel edge sharpness (0..1) of the paper light, the strongest over color
        /// channels: gradient divided by the step height within a small window. A crisp edge
        /// (drawn, or the paper's own edge) scores about 0.5; a soft shadow edge about 0.08.</summary>
        private static float[] EdgeSharpness(float[][] planes, int width, int height, CancellationToken token)
        {
            int length = width * height;
            var sharpness = new float[length];
            for (int c = 0; c < planes.Length; c++)
            {
                var bytes = new byte[length];
                for (int i = 0; i < length; i++) bytes[i] = Byte(planes[c][i]);
                var gradient = SobelMagnitude(planes[c], width, height, token);
                var localMax = ImageFilters.Dilate(bytes, width, height, EdgeWindow, token);
                var localMin = ImageFilters.Erode(bytes, width, height, EdgeWindow, token);
                for (int i = 0; i < length; i++)
                {
                    if (gradient[i] < 2) continue;
                    float value = Math.Min(1f, gradient[i] / Math.Max(6, localMax[i] - localMin[i]));
                    if (value > sharpness[i]) sharpness[i] = value;
                }
            }
            return sharpness;
        }

        // ---------------------------------------------------------------- strokes

        /// <summary>Ink relative to the local paper color (per channel, so shadows and tints cancel),
        /// with hysteresis: faint parts are kept only when connected to clearly visible ink.</summary>
        private static bool[] FindStrokes(RgbaPixel[] pixels, PaperLight light, bool[] page, int width, int height,
            ScanSettings settings, CancellationToken token, out float[] strength)
        {
            int length = width * height;
            strength = new float[length];
            double low = Math.Clamp(0.85 * (255 - settings.Extraction.WhiteThreshold) / 255.0, 0.03, 0.35);
            double high = Math.Min(0.6, Math.Max(0.12, low * 1.8));
            var level = new byte[length];
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (!page[i]) continue;
                double value = InkStrength(pixels[i], light.R[i], light.G[i], light.B[i]);
                strength[i] = (float)value;
                double noise = light.Noise / Math.Max(1.0, light.Luminance(i));
                if (value >= Math.Max(high, 7 * noise)) level[i] = 2;
                else if (value >= Math.Max(low, 4 * noise)) level[i] = 1;
            }
            return Hysteresis(level, width, height, token);
        }

        private static double InkStrength(RgbaPixel p, double paperR, double paperG, double paperB)
        {
            double r = Math.Min(1.5, p.R / Math.Max(1.0, paperR));
            double g = Math.Min(1.5, p.G / Math.Max(1.0, paperG));
            double b = Math.Min(1.5, p.B / Math.Max(1.0, paperB));
            double darkness = 1 - (0.2126 * r + 0.7152 * g + 0.0722 * b);
            double chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            return Math.Max(darkness, 0.8 * chroma);
        }

        private static bool[] Hysteresis(byte[] level, int width, int height, CancellationToken token)
        {
            int length = level.Length;
            var keep = new bool[length];
            var visited = new bool[length];
            var queue = new int[length];
            for (int seed = 0; seed < length; seed++)
            {
                if ((seed & 4095) == 0) token.ThrowIfCancellationRequested();
                if (level[seed] == 0 || visited[seed]) continue;
                int head = 0, tail = 0, strong = 0;
                queue[tail++] = seed;
                visited[seed] = true;
                while (head < tail)
                {
                    int i = queue[head++], x = i % width, y = i / width;
                    if (level[i] == 2) strong++;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                        int n = ny * width + nx;
                        if (level[n] == 0 || visited[n]) continue;
                        visited[n] = true;
                        queue[tail++] = n;
                    }
                }
                if (strong >= 2) for (int k = 0; k < tail; k++) keep[queue[k]] = true;
            }
            return keep;
        }

        // ---------------------------------------------------------------- fills versus shadows

        /// <summary>Areas wider than a stroke disappear into the paper light. Candidates come from comparing
        /// the paper light with a much wider closing and with the lit paper; each region (split at crisp
        /// edges and at strokes) is then judged against the plain paper around it. Lighter colored areas
        /// are drawings; darker areas are drawings only with crisp or ink-outlined edges, since shadows
        /// are soft; dark areas reaching the page edge must also be strongly colored and on the paper.</summary>
        private static bool[] FindFills(PaperLight light, PaperWhite white, bool[] page, byte[] deep, bool[] strokes,
            bool[] paper, int width, int height, int radius, int wideRadius, int minimumPixels, int pageArea,
            CancellationToken token, out byte[][] wide)
        {
            int length = width * height;
            wide = new byte[3][];
            var planes = new[] { light.R, light.G, light.B };
            for (int c = 0; c < 3; c++)
            {
                var bytes = new byte[length];
                for (int i = 0; i < length; i++) bytes[i] = Byte(planes[c][i]);
                wide[c] = ImageFilters.Close(bytes, width, height, wideRadius, token);
            }
            var luminance = new float[length];
            for (int i = 0; i < length; i++) luminance[i] = (float)light.Luminance(i);
            // Channels matter: a colored fill inside a shadow can have the same brightness as the shadow.
            var sharpness = EdgeSharpness(planes, width, height, token);

            var darkness = new float[length];   // darker than the paper around it
            var tint = new float[length];       // colored relative to the paper around it
            var color = new float[length];      // colored after white balance
            var shade = new float[length];      // darker than the lit paper
            var candidate = new bool[length];
            var distinct = new bool[length];  // differs from the paper around it (not just tinted or shadowed)
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (!page[i]) continue;
                double wr = Math.Max(1, (int)wide[0][i]), wg = Math.Max(1, (int)wide[1][i]), wb = Math.Max(1, (int)wide[2][i]);
                double wideLuminance = 0.2126 * wr + 0.7152 * wg + 0.0722 * wb;
                double qr = light.R[i] / wr, qg = light.G[i] / wg, qb = light.B[i] / wb;
                double qmax = Math.Max(qr, Math.Max(qg, qb)), qmin = Math.Min(qr, Math.Min(qg, qb));
                double r = light.R[i] * white.GainR, g = light.G[i] * white.GainG, b = light.B[i] * white.GainB;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                darkness[i] = (float)(1 - luminance[i] / wideLuminance);
                tint[i] = (float)((qmax - qmin) / Math.Max(1e-3, qmax));
                color[i] = (float)((max - min) / Math.Max(1, max));
                shade[i] = (float)(1 - (0.2126 * r + 0.7152 * g + 0.0722 * b) / white.Luminance);
                distinct[i] = darkness[i] >= 0.12f || tint[i] >= 0.12f;
                candidate[i] = distinct[i] || color[i] >= 0.18f || shade[i] >= 0.8f;
            }

            // Crisp edges (the whole step within a few pixels) separate regions, so a drawn fill inside a
            // soft shadow is judged on its own instead of being averaged with the shadow around it.
            var crisp = new bool[length];
            for (int i = 0; i < length; i++) crisp[i] = page[i] && sharpness[i] >= SharpEdge;
            var fill = new bool[length];
            var visited = new bool[length];
            var queue = new int[length];
            // Far enough to step over an ink outline (up to a stroke wide) and sample the paper beyond it.
            int ringReach = 2 * radius + 2 + Math.Max(3, radius / 2);
            for (int seed = 0; seed < length; seed++)
            {
                if ((seed & 4095) == 0) token.ThrowIfCancellationRequested();
                if (!candidate[seed] || crisp[seed] || strokes[seed] || visited[seed]) continue;
                int head = 0, tail = 0, border = 0, onPaper = 0;
                int minX = width, minY = height, maxX = 0, maxY = 0;
                double sumDarkness = 0, sumTint = 0;
                queue[tail++] = seed;
                visited[seed] = true;
                while (head < tail)
                {
                    int i = queue[head++], x = i % width, y = i / width;
                    sumDarkness += darkness[i]; sumTint += tint[i];
                    if (deep[i] == 0) border++;
                    if (paper == null || paper[i]) onPaper++;
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0), ny = y + (k == 2 ? -1 : k == 3 ? 1 : 0);
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                        int n = ny * width + nx;
                        // Crisp edges and detected strokes separate regions. Strokes matter where a fill
                        // tapers below stroke width: there the paper light fades softly into the paper
                        // color, which would otherwise join the fill to a shadow around it.
                        if (visited[n] || !candidate[n] || crisp[n] || strokes[n]) continue;
                        visited[n] = true;
                        queue[tail++] = n;
                    }
                }
                int count = tail;
                if (count < minimumPixels || count > pageArea / 2) continue;
                var around = Surround(queue, count, minX, minY, maxX, maxY, ringReach, sharpness, strokes, crisp, distinct, page, light, width, height);
                double edge = around.Edge, relativeDarkness = sumDarkness / count, relativeTint = sumTint / count;
                double sr = 0, sg = 0, sb = 0;
                for (int k = 0; k < count; k++) { int i = queue[k]; sr += light.R[i]; sg += light.G[i]; sb += light.B[i]; }
                sr /= count; sg /= count; sb /= count;
                (double darkness, double tint) Versus(double pr, double pg, double pb)
                {
                    double qr = sr / Math.Max(1, pr), qg = sg / Math.Max(1, pg), qb = sb / Math.Max(1, pb);
                    double qmax = Math.Max(qr, Math.Max(qg, qb)), qmin = Math.Min(qr, Math.Min(qg, qb));
                    return (1 - (0.2126 * qr + 0.7152 * qg + 0.0722 * qb), (qmax - qmin) / Math.Max(1e-3, qmax));
                }
                bool Same((double darkness, double tint) v) => Math.Abs(v.darkness) < 0.12 && v.tint < 0.12;
                int ringCount = around.InkCount + around.OpenCount;
                if (ringCount >= 8)
                {
                    (relativeDarkness, relativeTint) = Versus(
                        (around.InkR * around.InkCount + around.OpenR * around.OpenCount) / ringCount,
                        (around.InkG * around.InkCount + around.OpenG * around.OpenCount) / ringCount,
                        (around.InkB * around.InkCount + around.OpenB * around.OpenCount) / ringCount);
                }
                // A fill differs from the paper on every side. Shadowed paper looks like the paper on at
                // least one side, e.g. beyond a drawn outline that a hard shadow edge cuts through.
                if (around.InkCount >= 8 && Same(Versus(around.InkR, around.InkG, around.InkB)) ||
                    around.OpenCount >= 8 && Same(Versus(around.OpenR, around.OpenG, around.OpenB))) continue;
                // A fill must differ from the paper right around it: shadowed paper enclosed by a drawn
                // circle is paper. A shadow is darker than its surroundings and has soft edges; its tint
                // can be strong (warm lamp + blue window light), so color alone never proves a drawing.
                bool darker = relativeDarkness >= 0.12;
                bool colored = relativeTint >= 0.12;
                bool sharp = edge >= SharpEdge;
                bool accept;
                // Areas reaching the page edge must lie on the paper: a loose page outline can take in a
                // corner of the table or of a poster next to the paper.
                bool onPage = border == 0 || onPaper >= count / 2;
                if (!darker) accept = colored && border < count / 2 && onPage;
                else if (border > 0) accept = sharp && relativeTint >= 0.3 && onPage;
                else accept = sharp || relativeDarkness >= 0.65 && edge >= 0.1;
                if (!accept) continue;
                for (int k = 0; k < tail; k++) fill[queue[k]] = true;
            }
            // Recover the anti-aliased rim of each accepted fill.
            for (int pass = 0; pass < 2; pass++)
            {
                var grown = (bool[])fill.Clone();
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (fill[i] || !page[i] || !candidate[i] && !strokes[i] && !crisp[i]) continue;
                    for (int dy = -1; dy <= 1 && !grown[i]; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height || !fill[ny * width + nx]) continue;
                        grown[i] = true;
                        break;
                    }
                }
                fill = grown;
            }
            return fill;
        }

        private struct Surroundings
        {
            public double Edge;                     // edge sharpness along the outer boundary
            public double InkR, InkG, InkB;         // plain paper reached across the region's ink outline
            public double OpenR, OpenG, OpenB;      // plain paper reached across its other boundaries
            public int InkCount, OpenCount;
        }

        /// <summary>Looks at a region from outside. Edge: mean sharpness along its outer boundary (holes
        /// ignored, so a shadow does not borrow the crisp edges of drawings inside it); an area almost
        /// fully enclosed by detected ink counts as crisp, since an outlined area is drawn. Colors: mean
        /// paper light of plain paper in a ring just outside the region, kept apart by whether it was
        /// reached across the region's ink outline or across another kind of boundary (for example a
        /// hard shadow edge cutting through a drawn circle).</summary>
        private static Surroundings Surround(int[] members, int count, int minX, int minY, int maxX, int maxY, int reach,
            float[] sharpness, bool[] strokes, bool[] crisp, bool[] distinct, bool[] page, PaperLight light, int width, int height)
        {
            int left = Math.Max(0, minX - reach), bottom = Math.Max(0, minY - reach);
            int right = Math.Min(width - 1, maxX + reach), top = Math.Min(height - 1, maxY + reach);
            int boxWidth = right - left + 3, boxHeight = top - bottom + 3; // one frame pixel on each side
            int Local(int x, int y) => (y - bottom + 1) * boxWidth + x - left + 1;
            var inside = new bool[boxWidth * boxHeight];
            for (int k = 0; k < count; k++) inside[Local(members[k] % width, members[k] / width)] = true;
            // Everything reachable from the box frame without crossing the region is outside it.
            var outside = new bool[inside.Length];
            var distance = new int[inside.Length];
            var origin = new byte[inside.Length]; // 1: across ink, 2: across another boundary
            var queue = new int[inside.Length];
            int head = 0, tail = 0;
            for (int x = 0; x < boxWidth; x++) { Seed(x); Seed((boxHeight - 1) * boxWidth + x); }
            for (int y = 0; y < boxHeight; y++) { Seed(y * boxWidth); Seed(y * boxWidth + boxWidth - 1); }
            while (head < tail)
            {
                int i = queue[head++], x = i % boxWidth, y = i / boxWidth;
                if (x > 0) Seed(i - 1);
                if (x < boxWidth - 1) Seed(i + 1);
                if (y > 0) Seed(i - boxWidth);
                if (y < boxHeight - 1) Seed(i + boxWidth);
            }
            var result = new Surroundings();
            double sum = 0;
            int edges = 0, inkEdges = 0;
            head = tail = 0;
            for (int k = 0; k < count; k++)
            {
                int i = members[k], x = i % width, y = i / width, local = Local(x, y);
                bool counted = false;
                for (int d = 0; d < 4; d++)
                {
                    int neighbor = local + (d == 0 ? -1 : d == 1 ? 1 : d == 2 ? -boxWidth : boxWidth);
                    if (!outside[neighbor]) continue;
                    int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0), ny = y + (d == 2 ? -1 : d == 3 ? 1 : 0);
                    bool inImage = nx >= 0 && ny >= 0 && nx < width && ny < height;
                    bool acrossInk = inImage && strokes[ny * width + nx];
                    if (distance[neighbor] == 0)
                    {
                        distance[neighbor] = 1;
                        origin[neighbor] = (byte)(acrossInk ? 1 : 2);
                        queue[tail++] = neighbor;
                    }
                    // The page margin is not an edge of the region; it says nothing about sharpness.
                    if (counted || !inImage || !page[ny * width + nx]) continue;
                    if (strokes[ny * width + nx]) inkEdges++;
                    else { sum += MaximumAround(sharpness, width, height, x, y); edges++; }
                    counted = true;
                }
            }
            // Enclosed by a drawn outline: drawn. Otherwise judge the edge where there is no ink, so a
            // shadow lobe cut off by a drawing does not borrow the drawing's outline.
            result.Edge = inkEdges >= 0.85 * (inkEdges + edges) ? 0.5 : edges > 0 ? sum / edges : 0;
            // Ring of surrounding paper: walk outward (through any ink outline) and average plain paper.
            while (head < tail)
            {
                int i = queue[head++], x = i % boxWidth - 1 + left, y = i / boxWidth - 1 + bottom;
                if (x >= 0 && y >= 0 && x < width && y < height)
                {
                    int global = y * width + x;
                    // Plain paper only (shadowed or tinted paper counts): around a hole in a fill the fill
                    // itself is not "surroundings".
                    if (page[global] && !strokes[global] && !crisp[global] && !distinct[global])
                    {
                        if (origin[i] == 1)
                        {
                            result.InkR += light.R[global]; result.InkG += light.G[global]; result.InkB += light.B[global];
                            result.InkCount++;
                        }
                        else
                        {
                            result.OpenR += light.R[global]; result.OpenG += light.G[global]; result.OpenB += light.B[global];
                            result.OpenCount++;
                        }
                    }
                }
                if (distance[i] >= reach) continue;
                int lx = i % boxWidth, ly = i / boxWidth;
                for (int d = 0; d < 4; d++)
                {
                    int nx = lx + (d == 0 ? -1 : d == 1 ? 1 : 0), ny = ly + (d == 2 ? -1 : d == 3 ? 1 : 0);
                    if (nx < 0 || ny < 0 || nx >= boxWidth || ny >= boxHeight) continue;
                    int n = ny * boxWidth + nx;
                    if (!outside[n] || distance[n] != 0) continue;
                    distance[n] = distance[i] + 1;
                    origin[n] = origin[i];
                    queue[tail++] = n;
                }
            }
            if (result.InkCount > 0) { result.InkR /= result.InkCount; result.InkG /= result.InkCount; result.InkB /= result.InkCount; }
            if (result.OpenCount > 0) { result.OpenR /= result.OpenCount; result.OpenG /= result.OpenCount; result.OpenB /= result.OpenCount; }
            return result;

            void Seed(int i)
            {
                if (inside[i] || outside[i]) return;
                outside[i] = true;
                queue[tail++] = i;
            }
        }

        private static float[] SobelMagnitude(float[] values, int width, int height, CancellationToken token)
        {
            var result = new float[values.Length];
            for (int y = 0; y < height; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                int up = Math.Max(0, y - 1) * width, row = y * width, down = Math.Min(height - 1, y + 1) * width;
                for (int x = 0; x < width; x++)
                {
                    int left = Math.Max(0, x - 1), right = Math.Min(width - 1, x + 1);
                    double gx = values[up + right] + 2 * values[row + right] + values[down + right]
                        - values[up + left] - 2 * values[row + left] - values[down + left];
                    double gy = values[down + left] + 2 * values[down + x] + values[down + right]
                        - values[up + left] - 2 * values[up + x] - values[up + right];
                    result[row + x] = (float)(Math.Sqrt(gx * gx + gy * gy) / 8);
                }
            }
            return result;
        }

        private static double MaximumAround(float[] values, int width, int height, int x, int y)
        {
            double best = 0;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < width && ny < height) best = Math.Max(best, values[ny * width + nx]);
            }
            return best;
        }

        // ---------------------------------------------------------------- colors

        /// <summary>Divides ink by the paper light so shadowed and tinted parts get their real color.
        /// In and around fills the paper light shows the fill itself, so the wide closing (which
        /// passes over fills but follows wide shadows) provides the paper color there.</summary>
        private static RgbaPixel[] Flatten(RgbaPixel[] pixels, PaperLight light, byte[][] wide, bool[] fills, bool[] ink,
            PaperWhite white, int width, int height, int radius, CancellationToken token)
        {
            int length = pixels.Length;
            var fillBytes = new byte[length];
            for (int i = 0; i < length; i++) fillBytes[i] = (byte)(fills[i] ? 1 : 0);
            var zone = ImageFilters.Dilate(fillBytes, width, height, radius + 2, token);
            double floorR = Math.Max(6, white.R * 0.12), floorG = Math.Max(6, white.G * 0.12), floorB = Math.Max(6, white.B * 0.12);
            var output = (RgbaPixel[])pixels.Clone();
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                if (!ink[i]) continue;
                bool nearFill = zone[i] != 0;
                double r = nearFill ? wide[0][i] : light.R[i];
                double g = nearFill ? wide[1][i] : light.G[i];
                double b = nearFill ? wide[2][i] : light.B[i];
                var p = pixels[i];
                output[i] = new RgbaPixel(Scale(p.R, Math.Max(r, floorR)), Scale(p.G, Math.Max(g, floorG)),
                    Scale(p.B, Math.Max(b, floorB)), p.A);
            }
            return output;
        }

        private static byte Scale(byte value, double paper) => (byte)Math.Min(255, Math.Round(value * 255.0 / paper));

        // ---------------------------------------------------------------- grouping and cutouts

        /// <summary>Joins ink within <paramref name="reach"/> pixels into one object (native when available).
        /// Managed port of ptw_groups: runs split at gaps wider than reach, nearby runs are united.</summary>
        private static int[] GroupLabels(bool[] ink, int width, int height, int reach, CancellationToken token)
        {
            if (NativePaperProcessor.TryGroups(ink, width, height, reach, token, out var native)) return native;
            var runRow = new List<int>(); var runLeft = new List<int>(); var runRight = new List<int>(); var parent = new List<int>();
            var rowStart = new int[height + 1];
            int Root(int k)
            {
                while (parent[k] != k) { parent[k] = parent[parent[k]]; k = parent[k]; }
                return k;
            }
            void Add(int y, int left, int right)
            {
                parent.Add(runRow.Count); runRow.Add(y); runLeft.Add(left); runRight.Add(right);
            }
            for (int y = 0; y < height; y++)
            {
                if ((y & 63) == 0) token.ThrowIfCancellationRequested();
                rowStart[y] = runRow.Count;
                int left = -1, last = -1;
                for (int x = 0; x < width; x++)
                {
                    if (!ink[y * width + x]) continue;
                    if (left >= 0 && x - last > reach) { Add(y, left, last); left = -1; }
                    if (left < 0) left = x;
                    last = x;
                }
                if (left >= 0) Add(y, left, last);
                rowStart[y + 1] = runRow.Count;
                for (int py = Math.Max(0, y - reach); py < y; py++)
                {
                    int start = rowStart[py];
                    for (int k = rowStart[y]; k < rowStart[y + 1]; k++)
                    {
                        while (start < rowStart[py + 1] && runRight[start] < runLeft[k] - reach) start++;
                        for (int q = start; q < rowStart[py + 1] && runLeft[q] <= runRight[k] + reach; q++)
                        {
                            int a = Root(k), b = Root(q);
                            if (a != b) parent[b] = a;
                        }
                    }
                }
            }
            var labels = new int[ink.Length];
            for (int k = 0; k < runRow.Count; k++)
            {
                int label = Root(k) + 1, row = runRow[k] * width;
                for (int x = runLeft[k]; x <= runRight[k]; x++)
                    if (ink[row + x]) labels[row + x] = label;
            }
            return labels;
        }

        /// <summary>Transparent cutout: the component plus ink it encloses (same rules as ptw_cutout).</summary>
        private static DetectedDrawing CreateDrawing(int[] component, RgbaPixel[] colors, bool[] foreground, bool[] claimed,
            bool[] members, int width, int height, ExtractionSettings settings, CancellationToken token)
        {
            if (NativePaperProcessor.TryCreateDrawing(component, colors, foreground, claimed, width, height, settings, token,
                out var native)) return native;
            int minX = width, minY = height, maxX = 0, maxY = 0;
            foreach (int i in component)
            {
                int x = i % width, y = i / width;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                members[i] = true;
            }
            var outline = new List<OutlineSegment>();
            foreach (int i in component)
            {
                int x = i % width, y = i / width;
                if (x == 0 || !members[i - 1]) outline.Add(new OutlineSegment(x, y, x, y + 1));
                if (x == width - 1 || !members[i + 1]) outline.Add(new OutlineSegment(x + 1, y, x + 1, y + 1));
                if (y == 0 || !members[i - width]) outline.Add(new OutlineSegment(x, y, x + 1, y));
                if (y == height - 1 || !members[i + width]) outline.Add(new OutlineSegment(x, y + 1, x + 1, y + 1));
            }
            int padding = settings.Padding;
            int left = Math.Max(0, minX - padding), bottom = Math.Max(0, minY - padding);
            int right = Math.Min(width - 1, maxX + padding), top = Math.Min(height - 1, maxY + padding);
            int cropWidth = right - left + 1, cropHeight = top - bottom + 1;
            int maskWidth = cropWidth + 2, maskHeight = cropHeight + 2;
            // Paper reachable from outside this outline is not part of it; enclosed ink is.
            var outside = new bool[maskWidth * maskHeight];
            var queue = new int[outside.Length];
            int head = 0, tail = 0;
            queue[tail++] = 0;
            outside[0] = true;
            while (head < tail)
            {
                int i = queue[head++], x = i % maskWidth, y = i / maskWidth;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0), ny = y + (k == 2 ? -1 : k == 3 ? 1 : 0);
                    if (nx < 0 || ny < 0 || nx >= maskWidth || ny >= maskHeight) continue;
                    int n = ny * maskWidth + nx;
                    if (outside[n]) continue;
                    bool open = nx == 0 || ny == 0 || nx == maskWidth - 1 || ny == maskHeight - 1 ||
                        !members[(bottom + ny - 1) * width + left + nx - 1];
                    if (!open) continue;
                    outside[n] = true;
                    queue[tail++] = n;
                }
            }
            var crop = new RgbaPixel[cropWidth * cropHeight];
            for (int y = 0; y < cropHeight; y++)
            {
                token.ThrowIfCancellationRequested();
                for (int x = 0; x < cropWidth; x++)
                {
                    int original = (bottom + y) * width + left + x;
                    bool keep = foreground[original] && (members[original] || !outside[(y + 1) * maskWidth + x + 1]);
                    crop[y * cropWidth + x] = keep ? colors[original] : colors[original].WithAlpha(0);
                    if (keep) claimed[original] = true;
                }
            }
            foreach (int i in component) members[i] = false;
            return new DetectedDrawing(new PixelBounds(minX, minY, maxX - minX + 1, maxY - minY + 1),
                new ImageFrame(cropWidth, cropHeight, crop), outline);
        }

        // ---------------------------------------------------------------- helpers

        private static byte[] LargestComponent(byte[] mask, int width, int height, CancellationToken token, out int area)
        {
            int length = mask.Length;
            var visited = new bool[length];
            var queue = new int[length];
            var best = new byte[length];
            area = 0;
            for (int seed = 0; seed < length; seed++)
            {
                if ((seed & 4095) == 0) token.ThrowIfCancellationRequested();
                if (mask[seed] == 0 || visited[seed]) continue;
                int head = 0, tail = 0;
                queue[tail++] = seed;
                visited[seed] = true;
                while (head < tail)
                {
                    int i = queue[head++], x = i % width, y = i / width;
                    if (x > 0) Visit(i - 1);
                    if (x < width - 1) Visit(i + 1);
                    if (y > 0) Visit(i - width);
                    if (y < height - 1) Visit(i + width);
                }
                if (tail <= area) continue;
                area = tail;
                Array.Clear(best, 0, length);
                for (int k = 0; k < tail; k++) best[queue[k]] = 1;

                void Visit(int n)
                {
                    if (mask[n] == 0 || visited[n]) return;
                    visited[n] = true;
                    queue[tail++] = n;
                }
            }
            return best;
        }

        private static void FillHoles(bool[] region, int width, int height, CancellationToken token)
        {
            int length = region.Length;
            var outside = new bool[length];
            var queue = new int[length];
            int head = 0, tail = 0;
            void Seed(int i)
            {
                if (region[i] || outside[i]) return;
                outside[i] = true;
                queue[tail++] = i;
            }
            for (int x = 0; x < width; x++) { Seed(x); Seed((height - 1) * width + x); }
            for (int y = 0; y < height; y++) { Seed(y * width); Seed(y * width + width - 1); }
            while (head < tail)
            {
                if ((head & 4095) == 0) token.ThrowIfCancellationRequested();
                int i = queue[head++], x = i % width, y = i / width;
                if (x > 0) Seed(i - 1);
                if (x < width - 1) Seed(i + 1);
                if (y > 0) Seed(i - width);
                if (y < height - 1) Seed(i + width);
            }
            for (int i = 0; i < length; i++) region[i] |= !outside[i];
        }

        private static bool Inside(PixelPoint[] corners, int x, int y, double margin)
        {
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i]; var b = corners[(i + 1) % 4];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                if (dx * (y - a.Y) - dy * (x - a.X) < margin * Math.Sqrt(dx * dx + dy * dy)) return false;
            }
            return true;
        }

        private static double ShortEdge(PixelPoint[] corners)
        {
            double Edge(int a, int b)
            {
                double dx = corners[a].X - corners[b].X, dy = corners[a].Y - corners[b].Y;
                return Math.Sqrt(dx * dx + dy * dy);
            }
            return Math.Min(Math.Min(Edge(0, 1), Edge(2, 3)), Math.Min(Edge(0, 3), Edge(1, 2)));
        }

        private static double PolygonArea(PixelPoint[] corners)
        {
            double area = 0;
            for (int i = 0; i < corners.Length; i++)
            {
                var a = corners[i]; var b = corners[(i + 1) % corners.Length];
                area += (double)a.X * b.Y - (double)b.X * a.Y;
            }
            return area / 2;
        }

        private static int BoundingArea(int[] component, int width)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = 0, maxY = 0;
            foreach (int i in component)
            {
                int x = i % width, y = i / width;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            return (maxX - minX + 1) * (maxY - minY + 1);
        }

        private static byte Byte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

        private static int Percentile(int[] histogram, int count, int fallback, int percentile)
        {
            if (count == 0) return fallback;
            int target = (count * percentile + 99) / 100, sum = 0;
            for (int i = 0; i < histogram.Length; i++)
            {
                sum += histogram[i];
                if (sum >= target) return i;
            }
            return fallback;
        }
    }
}
