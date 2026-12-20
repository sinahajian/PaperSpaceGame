using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PaperToWorld.Core;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class GameItemsStoreTests
    {
        private static ImageFrame Image(int w, int h, byte seed)
        {
            var pixels = new RgbaPixel[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new RgbaPixel((byte)(seed + i), (byte)(i * 3), (byte)(seed * 2), (byte)(i % 2 == 0 ? 255 : 0));
            return new ImageFrame(w, h, pixels);
        }

        private static GameItems Items() =>
            GameItems.Create(Image(5, 7, 1), Image(2, 3, 9), new List<ImageFrame> { Image(4, 4, 20), Image(6, 2, 30) });

        [Test]
        public void SavedDrawingsComeBackExactly()
        {
            var original = Items();
            var stream = new MemoryStream();
            GameItemsStore.Write(stream, original);
            stream.Position = 0;
            var back = GameItemsStore.Read(stream);
            Assert.That(back, Is.Not.Null);
            Assert.That(back.Enemies.Count, Is.EqualTo(2));
            AssertSame(original.Ship, back.Ship);
            AssertSame(original.Bullet, back.Bullet);
            AssertSame(original.Enemies[1], back.Enemies[1]);
        }

        [Test]
        public void IncompleteDrawingsCannotBeSaved() =>
            Assert.Throws<System.ArgumentException>(() => GameItemsStore.Write(new MemoryStream(), GameItems.Create(null, Image(2, 2, 1), new List<ImageFrame>())));

        [Test]
        public void DamagedOrForeignDataReadsAsNothingSaved()
        {
            Assert.That(GameItemsStore.Read(new MemoryStream(new byte[0])), Is.Null);
            Assert.That(GameItemsStore.Read(new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })), Is.Null);
            var stream = new MemoryStream();
            GameItemsStore.Write(stream, Items());
            var cut = new MemoryStream(stream.ToArray(), 0, (int)stream.Length / 2);
            Assert.That(GameItemsStore.Read(cut), Is.Null);
        }

        private static void AssertSame(ImageFrame expected, ImageFrame actual)
        {
            Assert.That(actual.Width, Is.EqualTo(expected.Width));
            Assert.That(actual.Height, Is.EqualTo(expected.Height));
            var a = expected.CopyPixels();
            var b = actual.CopyPixels();
            for (int i = 0; i < a.Length; i++)
                Assert.That((b[i].R, b[i].G, b[i].B, b[i].A), Is.EqualTo((a[i].R, a[i].G, a[i].B, a[i].A)));
        }
    }
}
