using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperToWorld.Core;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class DrawingClassifierTests
    {
        private static DetectedDrawing Drawing(RgbaPixel left, RgbaPixel right, int leftWidth = 10)
        {
            var pixels = new RgbaPixel[20 * 10];
            for (int y = 0; y < 10; y++)
            for (int x = 0; x < 20; x++)
                pixels[y * 20 + x] = x < leftWidth ? left : right;
            return new DetectedDrawing(new PixelBounds(0, 0, 20, 10), new ImageFrame(20, 10, pixels), new List<OutlineSegment>());
        }

        private static DetectedDrawing Solid(int r, int g, int b) => Drawing(new RgbaPixel((byte)r, (byte)g, (byte)b), new RgbaPixel((byte)r, (byte)g, (byte)b));

        [Test]
        public void DefaultMapGivesBlueShipRedBulletAndGreenEnemy()
        {
            var map = RoleMap.Default;
            Assert.That(map.RoleOf(ColorFamily.Blue), Is.EqualTo(ItemRole.Spaceship));
            Assert.That(map.RoleOf(ColorFamily.Red), Is.EqualTo(ItemRole.Bullet));
            Assert.That(map.RoleOf(ColorFamily.Green), Is.EqualTo(ItemRole.Enemy));
            foreach (var other in new[] { ColorFamily.None, ColorFamily.Orange, ColorFamily.Yellow,
                ColorFamily.Purple, ColorFamily.Pink, ColorFamily.Black })
                Assert.That(map.RoleOf(other), Is.EqualTo(ItemRole.None), other.ToString());
        }

        [Test]
        public void RoleMapNeedsThreeDifferentRealFamilies()
        {
            Assert.Throws<ArgumentException>(() => new RoleMap(ColorFamily.Blue, ColorFamily.Blue, ColorFamily.Red));
            Assert.Throws<ArgumentException>(() => new RoleMap(ColorFamily.Blue, ColorFamily.Red, ColorFamily.Blue));
            Assert.Throws<ArgumentException>(() => new RoleMap(ColorFamily.Blue, ColorFamily.Red, ColorFamily.Red));
            Assert.Throws<ArgumentException>(() => new RoleMap(ColorFamily.None, ColorFamily.Red, ColorFamily.Green));
        }

        [Test]
        public void EveryShadeInARangeGetsTheRoleOfThatRange()
        {
            var classifier = new DrawingClassifier();
            foreach (var (r, g, b) in new[] { (135, 206, 235), (65, 105, 225), (10, 20, 90), (170, 200, 255), (0, 255, 255), (40, 170, 200) })
                Assert.That(classifier.Classify(Solid(r, g, b)).Role, Is.EqualTo(ItemRole.Spaceship), $"blue {r},{g},{b}");
            foreach (var (r, g, b) in new[] { (255, 128, 128), (220, 20, 60), (128, 0, 0), (255, 69, 0) })
                Assert.That(classifier.Classify(Solid(r, g, b)).Role, Is.EqualTo(ItemRole.Bullet), $"red {r},{g},{b}");
            foreach (var (r, g, b) in new[] { (144, 238, 144), (34, 139, 34), (0, 100, 0), (154, 205, 50) })
                Assert.That(classifier.Classify(Solid(r, g, b)).Role, Is.EqualTo(ItemRole.Enemy), $"green {r},{g},{b}");
        }

        [Test]
        public void ColorsWithoutARoleAndMixedDrawingsGetNoRole()
        {
            var classifier = new DrawingClassifier();
            Assert.That(classifier.Classify(Solid(255, 165, 0)).Role, Is.EqualTo(ItemRole.None), "orange");
            Assert.That(classifier.Classify(Solid(20, 20, 25)).Role, Is.EqualTo(ItemRole.None), "black");
            Assert.That(classifier.Classify(Solid(240, 240, 240)).Role, Is.EqualTo(ItemRole.None), "white");
            var halfBlueHalfRed = Drawing(new RgbaPixel(40, 70, 190), new RgbaPixel(210, 40, 45));
            Assert.That(classifier.Classify(halfBlueHalfRed).Role, Is.EqualTo(ItemRole.None), "two colors");
        }

        [Test]
        public void ACustomMapChangesTheRoles()
        {
            var classifier = new DrawingClassifier(new RoleMap(ColorFamily.Red, ColorFamily.Blue, ColorFamily.Black));
            Assert.That(classifier.Classify(Solid(210, 40, 45)).Role, Is.EqualTo(ItemRole.Spaceship));
            Assert.That(classifier.Classify(Solid(40, 70, 190)).Role, Is.EqualTo(ItemRole.Bullet));
            Assert.That(classifier.Classify(Solid(20, 20, 25)).Role, Is.EqualTo(ItemRole.Enemy));
            Assert.That(classifier.Classify(Solid(40, 160, 70)).Role, Is.EqualTo(ItemRole.None));
        }

        [Test]
        public void StricterPurityRejectsMoreMixedDrawings()
        {
            var mostlyBlue = Drawing(new RgbaPixel(40, 70, 190), new RgbaPixel(210, 40, 45), leftWidth: 15); // 75% blue
            Assert.That(new DrawingClassifier(minimumPurity: 0.6f).Classify(mostlyBlue).Role, Is.EqualTo(ItemRole.Spaceship));
            Assert.That(new DrawingClassifier(minimumPurity: 0.9f).Classify(mostlyBlue).Role, Is.EqualTo(ItemRole.None));
        }

        [Test]
        public void ClassifyAllKeepsTheOrderOfTheScan()
        {
            var scan = new PaperScan(100, 100, new PixelPoint[0],
                new[] { Solid(210, 40, 45), Solid(40, 70, 190), Solid(40, 160, 70), Solid(255, 165, 0) });
            var roles = new DrawingClassifier().ClassifyAll(scan).Select(c => c.Role).ToArray();
            Assert.That(roles, Is.EqualTo(new[] { ItemRole.Bullet, ItemRole.Spaceship, ItemRole.Enemy, ItemRole.None }));
        }

        [Test]
        public void BadArgumentsAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DrawingClassifier(minimumPurity: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DrawingClassifier(minimumPurity: 1.5f));
            Assert.Throws<ArgumentNullException>(() => new DrawingClassifier().Classify(null));
            Assert.Throws<ArgumentNullException>(() => new DrawingClassifier().ClassifyAll(null));
        }
    }
}
