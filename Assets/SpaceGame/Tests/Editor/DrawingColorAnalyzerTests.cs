using System;
using NUnit.Framework;
using PaperToWorld.Core;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class DrawingColorAnalyzerTests
    {
        private static readonly RgbaPixel Clear = new RgbaPixel(0, 0, 0, 0);
        private static readonly RgbaPixel Black = new RgbaPixel(20, 20, 25);
        private static readonly RgbaPixel Blue = new RgbaPixel(40, 70, 190);
        private static readonly RgbaPixel Red = new RgbaPixel(210, 40, 45);

        private static ImageFrame Frame(int width, int height, Func<int, int, RgbaPixel> pixel)
        {
            var pixels = new RgbaPixel[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = pixel(x, y);
            return new ImageFrame(width, height, pixels);
        }

        [Test]
        public void ShadesOfOneColorAreOneFamilyWithFullPurity()
        {
            var light = new RgbaPixel(135, 206, 235);
            var mid = new RgbaPixel(65, 105, 225);
            var navy = new RgbaPixel(10, 20, 90);
            var profile = DrawingColorAnalyzer.Analyze(Frame(30, 30, (x, y) => y < 10 ? light : y < 20 ? mid : navy));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Blue));
            Assert.That(profile.Purity, Is.EqualTo(1f));
            Assert.That(profile.ColoredShare, Is.EqualTo(1f));
            Assert.That(profile.PixelCount, Is.EqualTo(900));
        }

        [Test]
        public void BlackOutlineAroundAColoredFillTakesTheFillColor()
        {
            var profile = DrawingColorAnalyzer.Analyze(Frame(60, 60, (x, y) =>
            {
                double d = Math.Sqrt((x - 30) * (x - 30) + (y - 30) * (y - 30));
                return d < 22 ? Blue : d < 27 ? Black : Clear;
            }));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Blue));
            Assert.That(profile.Purity, Is.EqualTo(1f));
            Assert.That(profile.ColoredShare, Is.InRange(0.6f, 0.9f));
        }

        [Test]
        public void BlackDrawingIsBlack()
        {
            var profile = DrawingColorAnalyzer.Analyze(Frame(20, 20, (x, y) => x % 2 == 0 ? Black : new RgbaPixel(70, 70, 70)));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Black));
            Assert.That(profile.Purity, Is.EqualTo(1f));
            Assert.That(profile.ColoredShare, Is.EqualTo(0f));
        }

        [Test]
        public void TwoEqualColorsMakeALowPurityDrawing()
        {
            var profile = DrawingColorAnalyzer.Analyze(Frame(40, 20, (x, y) => x < 20 ? Blue : Red));
            Assert.That(profile.Purity, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(profile.IsClear(DrawingClassifier.DefaultMinimumPurity), Is.False);
        }

        [Test]
        public void ASmallSecondColorDoesNotChangeTheFamily()
        {
            var profile = DrawingColorAnalyzer.Analyze(Frame(100, 20, (x, y) => x < 85 ? Blue : Red));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Blue));
            Assert.That(profile.Purity, Is.EqualTo(0.85f).Within(0.01f));
            Assert.That(profile.IsClear(DrawingClassifier.DefaultMinimumPurity), Is.True);
        }

        [Test]
        public void TransparentPixelsAreNotMeasured()
        {
            // Hidden color under alpha 0 must not vote.
            var profile = DrawingColorAnalyzer.Analyze(Frame(20, 20, (x, y) => x < 10 ? new RgbaPixel(255, 0, 0, 0) : Blue));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Blue));
            Assert.That(profile.Purity, Is.EqualTo(1f));
            Assert.That(profile.PixelCount, Is.EqualTo(200));
        }

        [Test]
        public void ImagesWithoutOpaquePixelsOrWithOnlyWhiteAndGreyHaveNoColor()
        {
            Assert.That(DrawingColorAnalyzer.Analyze(Frame(5, 5, (x, y) => Clear)).Family, Is.EqualTo(ColorFamily.None));
            Assert.That(DrawingColorAnalyzer.Analyze(Frame(5, 5, (x, y) => Clear)).PixelCount, Is.EqualTo(0));
            var grey = DrawingColorAnalyzer.Analyze(Frame(5, 5, (x, y) => new RgbaPixel(240, 240, 240)));
            Assert.That(grey.Family, Is.EqualTo(ColorFamily.None));
            Assert.That(grey.IsClear(0.1f), Is.False);
        }

        [Test]
        public void AverageColorAndHueDescribeTheWinningFamily()
        {
            var profile = DrawingColorAnalyzer.Analyze(Frame(10, 10, (x, y) => Blue));
            Assert.That(profile.AverageColor.R, Is.EqualTo(Blue.R));
            Assert.That(profile.AverageColor.G, Is.EqualTo(Blue.G));
            Assert.That(profile.AverageColor.B, Is.EqualTo(Blue.B));
            Assert.That(profile.Hue, Is.EqualTo(ColorRanges.HueOf(Blue.R, Blue.G, Blue.B)).Within(0.5f));
        }

        [Test]
        public void AverageHueWrapsAroundTheEndOfTheColorWheel()
        {
            var below = new RgbaPixel(255, 0, 21);   // hue 355
            var above = new RgbaPixel(255, 21, 0);   // hue 5
            var profile = DrawingColorAnalyzer.Analyze(Frame(10, 10, (x, y) => x < 5 ? below : above));
            Assert.That(profile.Family, Is.EqualTo(ColorFamily.Red));
            Assert.That(Math.Min(profile.Hue, 360f - profile.Hue), Is.LessThan(1f));
        }

        [Test]
        public void NullImageIsRejected() =>
            Assert.Throws<ArgumentNullException>(() => DrawingColorAnalyzer.Analyze(null));
    }
}
