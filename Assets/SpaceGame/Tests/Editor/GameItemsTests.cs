using System.Collections.Generic;
using NUnit.Framework;
using PaperToWorld.Core;
using PaperToWorld.Processing;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class GameItemsTests
    {
        private static ImageFrame Image() => new ImageFrame(2, 2, new RgbaPixel[4]);

        [Test]
        public void MissingRolesAreReportedInOrder()
        {
            Assert.That(GameItems.Create(null, Image(), new List<ImageFrame>()).Missing, Is.EqualTo(new[] { ItemRole.Spaceship, ItemRole.Enemy }));
            Assert.That(GameItems.Create(Image(), Image(), new List<ImageFrame> { Image() }).IsComplete, Is.True);
            Assert.That(GameItems.Create(null, null, new List<ImageFrame>()).Missing.Count, Is.EqualTo(3));
        }

        [Test]
        public void TestSheetGivesOneShipOneBulletAndTwoEnemiesThroughTheRealScanner()
        {
            var scan = PhotoScanPipeline.Run(TestSheet.Create(), new ScanSettings(new ExtractionSettings()), resolution: 640).Scan;
            var collection = new ItemCollection();
            collection.AddPhoto(new DrawingClassifier().ClassifyAll(scan));
            var items = collection.Build();
            Assert.That(items.IsComplete, Is.True, string.Join(",", items.Missing));
            Assert.That(items.Enemies.Count, Is.EqualTo(2));
            Assert.That(scan.Drawings.Count, Is.EqualTo(4));
            Assert.That(HitShape.Radius(items.Ship, 1.6f), Is.GreaterThan(0.2f));
        }
    }
}
