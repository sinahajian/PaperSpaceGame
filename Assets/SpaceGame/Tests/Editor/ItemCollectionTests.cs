using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PaperToWorld.Core;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class ItemCollectionTests
    {
        private static ClassifiedDrawing Item(ItemRole role, int width = 10, int height = 10)
        {
            var image = new ImageFrame(width, height, new RgbaPixel[width * height]);
            return new ClassifiedDrawing(new DetectedDrawing(new PixelBounds(0, 0, width, height), image, new List<OutlineSegment>()), default, role);
        }

        [Test]
        public void ItemsFromSeveralPhotosAddUpUntilEverythingIsThere()
        {
            var items = new ItemCollection();
            items.AddPhoto(new[] { Item(ItemRole.Spaceship), Item(ItemRole.None) });
            Assert.That(items.IsComplete, Is.False);
            items.AddPhoto(new[] { Item(ItemRole.Bullet) });
            Assert.That(items.IsComplete, Is.False);
            items.AddPhoto(new[] { Item(ItemRole.Enemy), Item(ItemRole.Enemy) });
            Assert.That(items.IsComplete, Is.True);
            Assert.That(items.PhotoCount, Is.EqualTo(3));
            Assert.That(items.Count(ItemRole.Enemy), Is.EqualTo(2));
            Assert.That(items.Entries.Select(e => e.Photo), Is.EqualTo(new[] { 1, 1, 2, 3, 3 }));
            Assert.That(items.Entries.Select(e => e.Id).Distinct().Count(), Is.EqualTo(5));
        }

        [Test]
        public void OnePhotoCanHoldEverything()
        {
            var items = new ItemCollection();
            Assert.That(items.AddPhoto(new[] { Item(ItemRole.Spaceship), Item(ItemRole.Bullet), Item(ItemRole.Enemy) }).Count, Is.EqualTo(3));
            Assert.That(items.IsComplete, Is.True);
        }

        [Test]
        public void APhotoWithoutDrawingsStillCountsAsAPhoto()
        {
            var items = new ItemCollection();
            Assert.That(items.AddPhoto(new ClassifiedDrawing[0]), Is.Empty);
            Assert.That(items.PhotoCount, Is.EqualTo(1));
        }

        [Test]
        public void ChangingRemovingAndRotatingUpdatesWhatIsMissing()
        {
            var items = new ItemCollection();
            var added = items.AddPhoto(new[] { Item(ItemRole.Spaceship), Item(ItemRole.Bullet), Item(ItemRole.None, 8, 20) });
            items.SetRole(added[2], ItemRole.Enemy);
            Assert.That(items.IsComplete, Is.True);
            items.Rotate(added[2]);
            Assert.That(added[2].Image.Width, Is.EqualTo(20));
            Assert.That(added[2].Image.Height, Is.EqualTo(8));
            items.Remove(added[2]);
            Assert.That(items.IsComplete, Is.False);
            Assert.That(items.Build().Missing, Is.EqualTo(new[] { ItemRole.Enemy }));
            items.Clear();
            Assert.That(items.Entries, Is.Empty);
            Assert.That(items.PhotoCount, Is.EqualTo(0));
        }

        [Test]
        public void BuildUsesTheLargestShipAndBulletAndAllEnemies()
        {
            var items = new ItemCollection();
            items.AddPhoto(new[] { Item(ItemRole.Spaceship, 10, 10), Item(ItemRole.Spaceship, 30, 30), Item(ItemRole.Bullet, 4, 8),
                Item(ItemRole.Enemy, 5, 5), Item(ItemRole.Enemy, 12, 12) });
            var built = items.Build();
            Assert.That(built.IsComplete, Is.True);
            Assert.That(built.Ship.Width, Is.EqualTo(30));
            Assert.That(built.Bullet.Height, Is.EqualTo(8));
            Assert.That(built.Enemies.Select(e => e.Width), Is.EqualTo(new[] { 12, 5 }));
        }

        [Test]
        public void EntriesFromOtherCollectionsAndNullsAreRejected()
        {
            var items = new ItemCollection();
            var other = new ItemCollection().AddPhoto(new[] { Item(ItemRole.Enemy) })[0];
            Assert.Throws<ArgumentException>(() => items.SetRole(other, ItemRole.Bullet));
            Assert.Throws<ArgumentNullException>(() => items.Remove(null));
            Assert.Throws<ArgumentNullException>(() => items.AddPhoto(null));
        }

        [Test]
        public void RotatingClockwiseMovesTheTopToTheRight()
        {
            // 3 wide, 2 high; marked pixel at the top-left (0,1).
            var pixels = new RgbaPixel[6];
            pixels[1 * 3 + 0] = new RgbaPixel(255, 0, 0);
            var image = new ImageFrame(3, 2, pixels);
            var turned = ImageRotation.Clockwise(image, 1);
            Assert.That(turned.Width, Is.EqualTo(2));
            Assert.That(turned.Height, Is.EqualTo(3));
            Assert.That(turned[1, 2].R, Is.EqualTo(255), "top-left goes to top-right");
            Assert.That(ImageRotation.Clockwise(image, 2)[2, 0].R, Is.EqualTo(255), "top-left goes to bottom-right");
            Assert.That(ImageRotation.Clockwise(image, 3)[0, 0].R, Is.EqualTo(255), "top-left goes to bottom-left");
        }

        [Test]
        public void FourQuarterTurnsGiveTheSameImageAndTurnsWrap()
        {
            var pixels = Enumerable.Range(0, 12).Select(i => new RgbaPixel((byte)(i * 20), (byte)i, 3)).ToArray();
            var image = new ImageFrame(4, 3, pixels);
            var again = image;
            for (int i = 0; i < 4; i++) again = ImageRotation.Clockwise(again, 1);
            CollectionAssert.AreEqual(pixels, again.CopyPixels());
            CollectionAssert.AreEqual(ImageRotation.Clockwise(image, -1).CopyPixels(), ImageRotation.Clockwise(image, 3).CopyPixels());
            Assert.That(ImageRotation.Clockwise(image, 4), Is.SameAs(image));
            Assert.Throws<ArgumentNullException>(() => ImageRotation.Clockwise(null, 1));
        }
    }
}
