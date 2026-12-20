using System;
using System.Linq;
using NUnit.Framework;
using PaperToWorld.Core;
using PaperToWorld.Processing;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    /// <summary>
    /// The whole chain on synthetic photos: an off-white sheet on a dark table, drawings in different
    /// colors, bad lighting on top. The photo scanner cuts the drawings out; the color ranges give them roles.
    /// </summary>
    public sealed class SheetScanTests
    {
        private const int Width = 320, Height = 240;
        private static readonly RgbaPixel Paper = new RgbaPixel(245, 244, 240);
        private static readonly RgbaPixel Table = new RgbaPixel(70, 50, 35);
        private static readonly RgbaPixel Blue = new RgbaPixel(40, 70, 190);
        private static readonly RgbaPixel Red = new RgbaPixel(205, 40, 45);
        private static readonly RgbaPixel Green = new RgbaPixel(40, 160, 70);

        private delegate (double r, double g, double b) Light(int x, int y);
        private delegate RgbaPixel? Ink(int x, int y);

        private static bool OnPage(int x, int y) => x >= 20 && x < 300 && y >= 20 && y < 220;

        // Shapes, in photo coordinates.
        private static Func<int, int, bool> Triangle(int cx, int bottom, int top, int half) => (x, y) =>
            y >= bottom && y <= top && Math.Abs(x - cx) <= half * (top - y) / (double)(top - bottom);
        private static Func<int, int, bool> Ellipse(int cx, int cy, int rx, int ry) => (x, y) =>
            (x - cx) * (x - cx) / (double)(rx * rx) + (y - cy) * (y - cy) / (double)(ry * ry) <= 1.0;

        private static Ink Pieces(params (Func<int, int, bool> shape, RgbaPixel color)[] pieces) => (x, y) =>
        {
            foreach (var piece in pieces) if (piece.shape(x, y)) return piece.color;
            return null;
        };

        private static byte Clamp(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value)));

        private static ImageFrame Photo(Ink ink, Light light = null)
        {
            var pixels = new RgbaPixel[Width * Height];
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var albedo = OnPage(x, y) ? ink(x, y) ?? Paper : Table;
                var (r, g, b) = light?.Invoke(x, y) ?? (1, 1, 1);
                pixels[y * Width + x] = new RgbaPixel(Clamp(albedo.R * r), Clamp(albedo.G * g), Clamp(albedo.B * b));
            }
            return new ImageFrame(Width, Height, pixels);
        }

        /// <summary>The sheet the game asks for: a blue ship, a red bullet and a green enemy.</summary>
        private static Ink Sheet() => Pieces(
            (Triangle(70, 60, 140, 32), Blue),
            (Ellipse(160, 100, 7, 20), Red),
            (Ellipse(240, 150, 24, 24), Green));

        private static Light Blob(int cx, int cy, double radius, double penumbra, (double r, double g, double b) level) => (x, y) =>
        {
            double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            double t = Math.Max(0, Math.Min(1, (radius + penumbra / 2 - d) / penumbra));
            return (1 - t * (1 - level.r), 1 - t * (1 - level.g), 1 - t * (1 - level.b));
        };

        private static ClassifiedDrawing[] Scan(ImageFrame photo) =>
            new DrawingClassifier().ClassifyAll(
                PhotoScanPipeline.Run(photo, new ScanSettings(new ExtractionSettings()), resolution: 320).Scan).ToArray();

        private static string Describe(ClassifiedDrawing[] drawings) =>
            string.Join("; ", drawings.Select(d => $"{d.Profile.Family} {d.Profile.Purity:0.00} -> {d.Role}"));

        private static void AssertShipBulletEnemy(ImageFrame photo, string lighting)
        {
            var drawings = Scan(photo);
            var roles = drawings.Select(d => d.Role).OrderBy(r => (int)r).ToArray();
            Assert.That(roles, Is.EqualTo(new[] { ItemRole.Spaceship, ItemRole.Bullet, ItemRole.Enemy }),
                lighting + ": " + Describe(drawings));
            Assert.That(drawings.All(d => d.Profile.Purity > 0.9f), Is.True, lighting + ": " + Describe(drawings));
        }

        [Test]
        public void CleanSheetGivesShipBulletAndEnemy() => AssertShipBulletEnemy(Photo(Sheet()), "clean light");

        [Test]
        public void HardShadowOverTheShipStillGivesTheRightRoles() =>
            AssertShipBulletEnemy(Photo(Sheet(), (x, y) => x < 120 ? (0.45, 0.47, 0.55) : (1, 1, 1)), "hard shadow over the ship");

        [Test]
        public void SoftRoundShadowOverTheEnemyStillGivesTheRightRoles() =>
            AssertShipBulletEnemy(Photo(Sheet(), Blob(240, 150, 45, 40, (0.4, 0.44, 0.55))), "soft shadow over the enemy");

        [Test]
        public void WarmLampLightStillGivesTheRightRoles() =>
            AssertShipBulletEnemy(Photo(Sheet(), (x, y) => (1.0, 0.88, 0.66)), "warm lamp");

        [Test]
        public void DimCoolLightStillGivesTheRightRoles() =>
            AssertShipBulletEnemy(Photo(Sheet(), (x, y) => (0.55, 0.62, 0.85)), "dim cool light");

        [Test]
        public void EveryShadeOfAColorGetsTheSameRole()
        {
            // Light and dark version of each color on one sheet: two ships, two bullets, two enemies.
            var ink = Pieces(
                (Triangle(70, 40, 100, 24), new RgbaPixel(110, 170, 235)),
                (Triangle(70, 130, 190, 24), new RgbaPixel(20, 30, 100)),
                (Ellipse(160, 70, 18, 26), new RgbaPixel(240, 120, 120)),
                (Ellipse(160, 160, 18, 26), new RgbaPixel(120, 10, 15)),
                (Ellipse(250, 70, 24, 24), new RgbaPixel(130, 215, 130)),
                (Ellipse(250, 160, 24, 24), new RgbaPixel(10, 90, 30)));
            var drawings = Scan(Photo(ink));
            var roles = drawings.Select(d => d.Role).OrderBy(r => (int)r).ToArray();
            Assert.That(roles, Is.EqualTo(new[]
            {
                ItemRole.Spaceship, ItemRole.Spaceship, ItemRole.Bullet, ItemRole.Bullet, ItemRole.Enemy, ItemRole.Enemy
            }), Describe(drawings));
        }

        [Test]
        public void ColorsWithoutARoleAreFoundButGetNoRole()
        {
            var ink = Pieces(
                (Ellipse(70, 80, 24, 24), new RgbaPixel(240, 140, 30)),    // orange
                (Ellipse(160, 80, 24, 24), new RgbaPixel(130, 50, 170)),   // purple
                (Ellipse(250, 80, 24, 24), new RgbaPixel(240, 100, 170)),  // pink
                (Ellipse(160, 160, 24, 24), new RgbaPixel(25, 25, 30)));   // black
            var drawings = Scan(Photo(ink));
            Assert.That(drawings.Length, Is.EqualTo(4), Describe(drawings));
            Assert.That(drawings.All(d => d.Role == ItemRole.None), Is.True, Describe(drawings));
        }
    }
}
