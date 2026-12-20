using NUnit.Framework;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    /// <summary>
    /// Typical marker inks seen through typical lighting. Each light multiplies the red, green and blue the camera
    /// sees (a warm lamp gives more red and less blue) and a brightness; the family must not change.
    /// </summary>
    public sealed class MarkerLightingTests
    {
        private static readonly (string Name, int R, int G, int B, ColorFamily Family)[] Markers =
        {
            ("blue pen", 25, 60, 200, ColorFamily.Blue), ("light blue", 90, 160, 235, ColorFamily.Blue),
            ("navy", 20, 30, 110, ColorFamily.Blue), ("cyan marker", 20, 170, 220, ColorFamily.Blue),
            ("red marker", 220, 30, 40, ColorFamily.Red), ("dark red", 140, 20, 30, ColorFamily.Red),
            ("crimson", 210, 25, 70, ColorFamily.Red), ("salmon red", 240, 90, 90, ColorFamily.Red),
            ("green marker", 40, 160, 60, ColorFamily.Green), ("lime", 140, 210, 40, ColorFamily.Green),
            ("dark green", 20, 90, 40, ColorFamily.Green), ("jade green", 20, 150, 90, ColorFamily.Green)
        };

        private static readonly (string Name, float R, float G, float B, float Brightness)[] Lights =
        {
            ("daylight", 1f, 1f, 1f, 1f), ("warm lamp", 1.1f, 0.95f, 0.65f, 0.9f), ("cool light", 0.85f, 1f, 1.1f, 0.9f),
            ("dim room", 1f, 1f, 1f, 0.45f), ("dim warm", 1.1f, 0.95f, 0.65f, 0.5f), ("overexposed", 1f, 1f, 1f, 1.15f)
        };

        private static int Scale(int value, float channel, float brightness) =>
            System.Math.Min(255, (int)(value * channel * brightness));

        [Test]
        public void BlackPenNeverBecomesAColorUnderAnyLight()
        {
            foreach (var l in Lights)
            {
                int r = Scale(28, l.R, l.Brightness), g = Scale(28, l.G, l.Brightness), b = Scale(34, l.B, l.Brightness);
                Assert.That(ColorRanges.FamilyOf(r, g, b), Is.EqualTo(ColorFamily.Black), $"black pen under {l.Name}: ({r},{g},{b})");
            }
        }

        [Test]
        public void GreyPaperAndShadowStayNoColorUnderNeutralLight()
        {
            foreach (var l in Lights)
            foreach (int grey in new[] { 140, 200, 245 })
            {
                int r = Scale(grey, l.R, l.Brightness), g = Scale(grey, l.G, l.Brightness), b = Scale(grey, l.B, l.Brightness);
                if (l.R != l.B) continue; // a colored light tints the paper itself; the page scan corrects that before colors are read
                Assert.That(ColorRanges.FamilyOf(r, g, b), Is.EqualTo(ColorFamily.None).Or.EqualTo(ColorFamily.Black), $"paper {grey} under {l.Name}: ({r},{g},{b})");
            }
        }

        [Test]
        public void EveryMarkerKeepsItsColorUnderEveryLight()
        {
            var failures = new System.Collections.Generic.List<string>();
            foreach (var m in Markers)
            foreach (var l in Lights)
            {
                int r = Scale(m.R, l.R, l.Brightness), g = Scale(m.G, l.G, l.Brightness), b = Scale(m.B, l.B, l.Brightness);
                var family = ColorRanges.FamilyOf(r, g, b);
                if (family != m.Family) failures.Add($"{m.Name} under {l.Name}: ({r},{g},{b}) is {family}, wanted {m.Family}");
            }
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }
    }
}
