using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using PaperToWorld.Core;
using PaperToWorld.Processing;

namespace PaperToWorld.Tests
{
    /// <summary>Still-photo detection under real lighting problems: hard, soft, deep and tinted shadows,
    /// and colored light. Scenes are off-white paper on a dark table, multiplied by a light function.</summary>
    public sealed class PhotoDetectionTests
    {
        private const int Width = 320, Height = 240;
        private static readonly RgbaPixel Paper = new RgbaPixel(245, 244, 240);
        private static readonly RgbaPixel Table = new RgbaPixel(70, 50, 35);
        private static readonly RgbaPixel Blue = new RgbaPixel(40, 70, 190);
        private static ScanSettings Settings => new ScanSettings(new ExtractionSettings());

        private delegate (double r, double g, double b) Light(int x, int y);
        private delegate RgbaPixel? Ink(int x, int y);

        private static bool OnPage(int x, int y) => x >= 20 && x < 300 && y >= 20 && y < 220;

        private static ImageFrame Scene(Light light = null, Ink ink = null, Func<int, int, bool> onPaper = null)
        {
            var pixels = new RgbaPixel[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var albedo = (onPaper ?? new Func<int, int, bool>(OnPage))(x, y) ? ink?.Invoke(x, y) ?? Paper : Table;
                var (r, g, b) = light?.Invoke(x, y) ?? (1, 1, 1);
                pixels[y * Width + x] = new RgbaPixel(Clamp(albedo.R * r), Clamp(albedo.G * g), Clamp(albedo.B * b));
            }
            return new ImageFrame(Width, Height, pixels);
        }

        private static byte Clamp(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value)));

        /// <summary>Full light outside, <paramref name="level"/> inside, soft edge <paramref name="penumbra"/> px wide.</summary>
        private static Light Blob(int cx, int cy, double radius, double penumbra, (double r, double g, double b) level) => (x, y) =>
        {
            double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            double t = Math.Max(0, Math.Min(1, (radius + penumbra / 2 - d) / penumbra));
            return (1 - t * (1 - level.r), 1 - t * (1 - level.g), 1 - t * (1 - level.b));
        };

        private static Ink Ring(int cx, int cy, double radius, double thickness, RgbaPixel color) => (x, y) =>
            Math.Abs(Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius) <= thickness / 2 ? color : (RgbaPixel?)null;

        private static PaperScan Detect(ImageFrame frame, bool removeShadows = true) =>
            new PhotoPaperDetector(removeShadows: removeShadows).Detect(frame, Settings, default);

        /// <summary>Mean color of opaque cutout pixels left of / right of the cutout's middle.</summary>
        private static (double r, double g, double b) MeanColor(ImageFrame image, bool left)
        {
            double r = 0, g = 0, b = 0;
            int count = 0;
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                if (left ? x > image.Width / 2 - 6 : x < image.Width / 2 + 6) continue;
                var p = image[x, y];
                if (p.A == 0) continue;
                r += p.R; g += p.G; b += p.B; count++;
            }
            Assert.That(count, Is.GreaterThan(20));
            return (r / count, g / count, b / count);
        }

        [Test]
        public void HardShadowAcrossBlankPageIsNotADrawing()
        {
            var scan = Detect(Scene((x, y) => x < 160 ? (0.45, 0.47, 0.55) : (1, 1, 1)));
            Assert.That(scan.HasPaper, Is.True);
            Assert.That(scan.Drawings, Is.Empty);
            Assert.That(scan.PaperCorners.Min(c => c.X), Is.EqualTo(20).Within(3));
            Assert.That(scan.PaperCorners.Max(c => c.X), Is.EqualTo(299).Within(3));
            Assert.That(scan.PaperCorners.Min(c => c.Y), Is.EqualTo(20).Within(3));
            Assert.That(scan.PaperCorners.Max(c => c.Y), Is.EqualTo(219).Within(3));
        }

        [Test]
        public void StronglyTintedSoftShadowIsNotADrawing()
        {
            // Warm lamp + blue window light: the shadow is far bluer than the lit paper.
            var scan = Detect(Scene(Blob(160, 120, 50, 30, (0.30, 0.36, 0.52))));
            Assert.That(scan.HasPaper, Is.True);
            Assert.That(scan.Drawings, Is.Empty);
        }

        [Test]
        public void DeepShadowIsNotADrawing()
        {
            // Paper in the shadow is darker than most pen ink is in good light.
            var scan = Detect(Scene((x, y) => x > 200 ? (0.18, 0.18, 0.2) : (1, 1, 1)));
            Assert.That(scan.HasPaper, Is.True);
            Assert.That(scan.Drawings, Is.Empty);
        }

        [Test]
        public void RingAcrossHardShadowIsOneDrawingWithEvenColor()
        {
            var frame = Scene((x, y) => x < 160 ? (0.42, 0.45, 0.55) : (1, 1, 1), Ring(160, 120, 45, 6, Blue));
            var scan = Detect(frame);
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            Assert.That(scan.Drawings[0].Bounds.Width, Is.EqualTo(96).Within(3));
            var shaded = MeanColor(scan.Drawings[0].Image, left: true);
            var lit = MeanColor(scan.Drawings[0].Image, left: false);
            Assert.That(Math.Abs(shaded.r - lit.r), Is.LessThan(25));
            Assert.That(Math.Abs(shaded.g - lit.g), Is.LessThan(25));
            Assert.That(Math.Abs(shaded.b - lit.b), Is.LessThan(25));
            Assert.That(lit.b, Is.EqualTo(Blue.B * 255.0 / Paper.B).Within(25));
        }

        [Test]
        public void ShadowRemovalCanBeTurnedOff()
        {
            var frame = Scene((x, y) => x < 160 ? (0.42, 0.45, 0.55) : (1, 1, 1), Ring(160, 120, 45, 6, Blue));
            var scan = Detect(frame, removeShadows: false);
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            var shaded = MeanColor(scan.Drawings[0].Image, left: true);
            var lit = MeanColor(scan.Drawings[0].Image, left: false);
            Assert.That(shaded.b, Is.LessThan(lit.b - 40), "Original colors keep the shadow.");
        }

        [Test]
        public void FilledSquareInsideSoftShadowIsFoundWithoutTheShadow()
        {
            Ink square = (x, y) => x >= 140 && x < 180 && y >= 100 && y < 140 ? new RgbaPixel(200, 40, 40) : (RgbaPixel?)null;
            var scan = Detect(Scene(Blob(160, 120, 55, 30, (0.38, 0.42, 0.55)), square));
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            var drawing = scan.Drawings[0];
            Assert.That(drawing.Bounds.Width, Is.EqualTo(40).Within(3));
            Assert.That(drawing.Bounds.Height, Is.EqualTo(40).Within(3));
            Assert.That(drawing.Image.CopyPixels().Count(p => p.A > 0), Is.EqualTo(1600).Within(250));
        }

        [Test]
        public void DarkFillIsFoundButSoftNeutralBlobIsNot()
        {
            Ink ellipse = (x, y) => (x - 100) * (x - 100) / 625.0 + (y - 120) * (y - 120) / 225.0 <= 1
                ? new RgbaPixel(25, 25, 28) : (RgbaPixel?)null;
            var scan = Detect(Scene(Blob(230, 120, 35, 40, (0.5, 0.5, 0.52)), ellipse));
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            Assert.That(scan.Drawings[0].Bounds.X, Is.EqualTo(75).Within(3));
            Assert.That(scan.Drawings[0].Bounds.Width, Is.EqualTo(51).Within(4));
        }

        [Test]
        public void WarmLightPaperIsFoundAndInkColorIsCorrected()
        {
            var scan = Detect(Scene((x, y) => (1.0, 0.85, 0.62), Ring(160, 120, 40, 6, Blue)));
            Assert.That(scan.HasPaper, Is.True);
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            var color = MeanColor(scan.Drawings[0].Image, left: false);
            Assert.That(color.r, Is.EqualTo(Blue.R * 255.0 / Paper.R).Within(25));
            Assert.That(color.g, Is.EqualTo(Blue.G * 255.0 / Paper.G).Within(25));
            Assert.That(color.b, Is.EqualTo(Blue.B * 255.0 / Paper.B).Within(25));
        }

        [Test]
        public void ShadowedPaperInsideDrawnCircleStaysTransparent()
        {
            var scan = Detect(Scene(Blob(160, 120, 70, 20, (0.4, 0.44, 0.56)), Ring(160, 120, 40, 4, new RgbaPixel(30, 30, 35))));
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            var image = scan.Drawings[0].Image;
            Assert.That(image[image.Width / 2, image.Height / 2].A, Is.Zero);
            Assert.That(scan.Drawings[0].Bounds.Width, Is.EqualTo(84).Within(3));
        }

        [Test]
        public void PipelineRectifiesTiltedPageInShadow()
        {
            // Counterclockwise from bottom-left, y up.
            var corners = new[] { new PixelPoint(30, 25), new PixelPoint(290, 40), new PixelPoint(280, 215), new PixelPoint(40, 205) };
            bool Inside(int x, int y)
            {
                for (int i = 0; i < 4; i++)
                {
                    var a = corners[i]; var b = corners[(i + 1) % 4];
                    if ((long)(b.X - a.X) * (y - a.Y) - (long)(b.Y - a.Y) * (x - a.X) < 0) return false;
                }
                return true;
            }
            var frame = Scene(Blob(110, 110, 45, 35, (0.4, 0.43, 0.52)), Ring(165, 120, 35, 5, Blue), Inside);
            var result = PhotoScanPipeline.Run(frame, Settings, resolution: 320);
            Assert.That(result.PaperFound, Is.True);
            Assert.That(result.Rectified, Is.True);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(result.SourceCorners[i].X, Is.EqualTo(corners[i].X).Within(4));
                Assert.That(result.SourceCorners[i].Y, Is.EqualTo(corners[i].Y).Within(4));
            }
            Assert.That(result.Scan.Drawings.Count, Is.EqualTo(1));
        }

        [Test]
        public void PhotoWithoutPaperEdgeStillFindsDrawings()
        {
            // Close-up: the page fills the whole photo.
            var scan = Detect(Scene(Blob(100, 100, 60, 40, (0.5, 0.52, 0.6)), Ring(170, 120, 40, 6, Blue), (x, y) => true));
            Assert.That(scan.Drawings.Count, Is.EqualTo(1));
            Assert.That(scan.Drawings[0].Bounds.Width, Is.EqualTo(86).Within(3));
        }

        [Test]
        public void NativeAndManagedBackendsProduceIdenticalPhotoCutouts()
        {
            Ink ink = (x, y) => Ring(110, 120, 40, 5, Blue)(x, y) ??
                (x >= 190 && x < 240 && y >= 95 && y < 145 ? new RgbaPixel(200, 40, 40) : (RgbaPixel?)null);
            var frame = Scene(Blob(150, 120, 60, 30, (0.4, 0.44, 0.55)), ink);
            bool previous = NativePaperProcessor.Enabled;
            try
            {
                NativePaperProcessor.Enabled = false;
                var managed = Detect(frame);
                NativePaperProcessor.Enabled = true;
                var native = Detect(frame);
                Assert.That(managed.Drawings.Count, Is.EqualTo(2));
                Assert.That(native.Drawings.Count, Is.EqualTo(managed.Drawings.Count));
                for (int i = 0; i < managed.Drawings.Count; i++)
                {
                    Assert.That(native.Drawings[i].Bounds.X, Is.EqualTo(managed.Drawings[i].Bounds.X));
                    Assert.That(native.Drawings[i].Bounds.Width, Is.EqualTo(managed.Drawings[i].Bounds.Width));
                    CollectionAssert.AreEqual(managed.Drawings[i].Image.CopyPixels(), native.Drawings[i].Image.CopyPixels());
                    Assert.That(native.Drawings[i].Outline.Count, Is.EqualTo(managed.Drawings[i].Outline.Count));
                }
            }
            finally { NativePaperProcessor.Enabled = previous; }
        }

        [Test]
        public void ObjectCountLimitKeepsOnlyTheRequestedNumber()
        {
            Ink twoRings = (x, y) => Ring(90, 120, 30, 6, Blue)(x, y) ?? Ring(220, 120, 30, 6, Blue)(x, y);
            var frame = Scene(ink: twoRings);
            Assert.That(Detect(frame).Drawings.Count, Is.EqualTo(2));
            var limited = new PhotoPaperDetector().Detect(frame, new ScanSettings(new ExtractionSettings(), maximumObjects: 1), default);
            Assert.That(limited.Drawings.Count, Is.EqualTo(1));
        }

        [Test]
        public void SmallIsolatedSpeckIsIgnored()
        {
            Ink speck = (x, y) => x >= 150 && x < 152 && y >= 110 && y < 112 ? new RgbaPixel(30, 30, 30) : (RgbaPixel?)null;
            Assert.That(Detect(Scene(ink: speck)).Drawings, Is.Empty);
        }

        [Test]
        public void UnusualImagesDoNotThrow()
        {
            var transparent = new RgbaPixel(0, 0, 0, 0);
            foreach (var (width, height, color) in new[] { (1, 1, Paper), (3, 2, Paper), (40, 30, new RgbaPixel(0, 0, 0)),
                (40, 30, Paper), (40, 30, transparent), (2048, 3, Paper) })
            {
                var frame = new ImageFrame(width, height, Enumerable.Repeat(color, width * height).ToArray());
                Assert.DoesNotThrow(() => Detect(frame), width + "x" + height);
                Assert.DoesNotThrow(() => PhotoScanPipeline.Run(frame, Settings, resolution: 320), width + "x" + height);
            }
        }

        [Test]
        public void CancelledScanStops()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var frame = Scene();
            Assert.Throws<OperationCanceledException>(() => new PhotoPaperDetector().Detect(frame, Settings, cancellation.Token));
            Assert.That(() => PhotoScanPipeline.Run(frame, Settings, token: cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
        }
    }
}
