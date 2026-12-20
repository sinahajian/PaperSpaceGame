using NUnit.Framework;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    /// <summary>Every shade inside a hue range belongs to that color; the boundaries are the documented ones.</summary>
    public sealed class ColorRangeTests
    {
        private static void AssertFamily(ColorFamily expected, params (string name, int r, int g, int b)[] shades)
        {
            foreach (var shade in shades)
                Assert.That(ColorRanges.FamilyOf(shade.r, shade.g, shade.b), Is.EqualTo(expected),
                    shade.name + " (" + shade.r + "," + shade.g + "," + shade.b + ")");
        }

        [Test]
        public void EveryHueBelongsToOneFamilyAndTheRangesFollowTheDocumentedBoundaries()
        {
            var ranges = new (float start, ColorFamily family)[]
            {
                (0f, ColorFamily.Red), (18f, ColorFamily.Orange), (45f, ColorFamily.Yellow), (70f, ColorFamily.Green),
                (165f, ColorFamily.Blue), (270f, ColorFamily.Purple), (300f, ColorFamily.Pink), (338f, ColorFamily.Red)
            };
            for (int i = 0; i < ranges.Length; i++)
            {
                float end = i + 1 < ranges.Length ? ranges[i + 1].start : 360f;
                Assert.That(ColorRanges.FamilyOfHue(ranges[i].start), Is.EqualTo(ranges[i].family), "first angle of range " + i);
                Assert.That(ColorRanges.FamilyOfHue(end - 0.01f), Is.EqualTo(ranges[i].family), "last angle of range " + i);
            }
        }

        [Test]
        public void AnglesOutsideTheWheelWrapAround()
        {
            Assert.That(ColorRanges.FamilyOfHue(-10f), Is.EqualTo(ColorFamily.Red));    // 350
            Assert.That(ColorRanges.FamilyOfHue(370f), Is.EqualTo(ColorFamily.Red));    // 10
            Assert.That(ColorRanges.FamilyOfHue(600f), Is.EqualTo(ColorFamily.Blue));   // 240
            Assert.That(ColorRanges.FamilyOfHue(-120f), Is.EqualTo(ColorFamily.Blue));  // 240
        }

        [Test]
        public void HueOfPrimaryColorsAndGrey()
        {
            Assert.That(ColorRanges.HueOf(255, 0, 0), Is.EqualTo(0f).Within(0.01f));
            Assert.That(ColorRanges.HueOf(0, 255, 0), Is.EqualTo(120f).Within(0.01f));
            Assert.That(ColorRanges.HueOf(0, 0, 255), Is.EqualTo(240f).Within(0.01f));
            Assert.That(ColorRanges.HueOf(255, 0, 21), Is.EqualTo(355f).Within(0.2f));
            Assert.That(ColorRanges.HueOf(128, 128, 128), Is.EqualTo(-1f));
        }

        [Test]
        public void EveryShadeOfBlueIsBlue() => AssertFamily(ColorFamily.Blue,
            ("pure blue", 0, 0, 255), ("navy", 0, 0, 128), ("midnight", 25, 25, 112), ("dark ink blue", 10, 20, 90),
            ("royal blue", 65, 105, 225), ("cornflower", 100, 149, 237), ("steel blue", 70, 130, 180),
            ("azure", 0, 127, 255), ("sky blue", 135, 206, 235), ("light blue", 173, 216, 230),
            ("pale blue", 170, 200, 255), ("indigo-leaning blue", 75, 0, 200), ("cyan", 0, 255, 255),
            ("turquoise", 64, 224, 208), ("cerulean", 40, 170, 200));

        [Test]
        public void EveryShadeOfRedIsRed() => AssertFamily(ColorFamily.Red,
            ("pure red", 255, 0, 0), ("dark red", 139, 0, 0), ("maroon", 128, 0, 0), ("crimson", 220, 20, 60),
            ("tomato", 255, 99, 71), ("salmon", 250, 128, 114), ("light red", 255, 128, 128),
            ("red-orange", 255, 69, 0), ("pinkish red", 240, 50, 80));

        [Test]
        public void EveryShadeOfGreenIsGreen() => AssertFamily(ColorFamily.Green,
            ("pure green", 0, 255, 0), ("forest", 34, 139, 34), ("dark green", 0, 100, 0), ("lime", 50, 205, 50),
            ("pale green", 144, 238, 144), ("mint", 152, 255, 152), ("yellow-green", 154, 205, 50),
            ("sea green", 46, 139, 87), ("teal-leaning green", 0, 128, 64));

        [Test]
        public void OtherColorsHaveTheirOwnFamilies()
        {
            AssertFamily(ColorFamily.Orange, ("orange", 255, 165, 0), ("dark orange", 255, 140, 0));
            AssertFamily(ColorFamily.Yellow, ("yellow", 255, 255, 0), ("golden yellow", 255, 230, 0));
            AssertFamily(ColorFamily.Purple, ("violet", 148, 0, 211), ("blue violet", 138, 43, 226));
            AssertFamily(ColorFamily.Pink, ("hot pink", 255, 105, 180), ("magenta", 255, 0, 255));
        }

        [Test]
        public void BlackWhiteAndGreyHaveNoColor()
        {
            AssertFamily(ColorFamily.None, ("white", 255, 255, 255), ("paper", 245, 244, 240),
                ("light grey", 200, 200, 200), ("mid grey", 128, 128, 128), ("grey with a hint of blue", 120, 120, 125));
            AssertFamily(ColorFamily.Black, ("black", 0, 0, 0), ("soft black", 30, 30, 35), ("dark grey pencil", 90, 90, 95));
        }

        [Test]
        public void PaleTintsBelowTheChromaLimitAreNotColors()
        {
            AssertFamily(ColorFamily.None, ("bluish shadow on paper", 200, 205, 225), ("pale tint", 225, 235, 250));
            Assert.That(ColorRanges.FamilyOf(100, 100, 100 + ColorRanges.MinimumChroma), Is.EqualTo(ColorFamily.Blue), "limit is inclusive");
            Assert.That(ColorRanges.FamilyOf(100, 100, 100 + ColorRanges.MinimumChroma - 1), Is.Not.EqualTo(ColorFamily.Blue));
        }
    }
}
