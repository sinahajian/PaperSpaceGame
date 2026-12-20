using System;
using System.Linq;
using NUnit.Framework;
using PaperToWorld.Core;
using PaperToWorld.Processing;

namespace PaperToWorld.Tests
{
    /// <summary>Resizing and perspective correction, with the native and managed paths compared.</summary>
    public sealed class GeometryTests
    {
        [Test]
        public void AreaReductionRetainsInkBetweenNearestNeighborSamples()
        {
            var pixels = Enumerable.Repeat(new RgbaPixel(255,255,255),36).ToArray();
            for(int y=0;y<6;y++)pixels[y*6+1]=new RgbaPixel(0,0,0);
            var result=FrameResizer.Fit(new ImageFrame(6,6,pixels),2);
            Assert.That(result[0,0].R,Is.EqualTo(170));
            Assert.That(result[1,0].R,Is.EqualTo(255));
        }
        [Test]
        public void AreaReductionDoesNotLeakHiddenTransparentColor()
        {
            var source=new ImageFrame(2,1,new[]{new RgbaPixel(255,0,0,255),new RgbaPixel(0,255,0,0)});
            var result=FrameResizer.Fit(source,1);
            Assert.That(result[0,0].R,Is.EqualTo(255));Assert.That(result[0,0].G,Is.EqualTo(0));
            Assert.That(result[0,0].A,Is.EqualTo(128));
        }
        [Test]
        public void IdentityRectificationPreservesEveryRgbaValue()
        {
            var pixels = Enumerable.Range(0,20).Select(i => new RgbaPixel((byte)(i*11),25,50,255)).ToArray();
            var frame = new ImageFrame(5,4,pixels);
            var rectified = PageGeometry.Rectify(frame,new[] {new PixelPoint(0,0),new PixelPoint(4,0),new PixelPoint(4,3),new PixelPoint(0,3)});
            Assert.That(rectified.Width,Is.EqualTo(5));Assert.That(rectified.Height,Is.EqualTo(4));
            CollectionAssert.AreEqual(pixels,rectified.CopyPixels());
        }
        [Test]
        public void TrapezoidMapsAllFourCornersAndBoundsOutputSize()
        {
            var pixels=Enumerable.Repeat(new RgbaPixel(255,255,255),20*20).ToArray();
            var corners=new[]{new PixelPoint(2,1),new PixelPoint(17,3),new PixelPoint(15,18),new PixelPoint(4,15)};
            for(int i=0;i<4;i++)pixels[corners[i].Y*20+corners[i].X]=new RgbaPixel((byte)(i*50),0,0);
            var result=PageGeometry.Rectify(new ImageFrame(20,20,pixels),corners,12);
            Assert.That(Math.Max(result.Width,result.Height),Is.LessThanOrEqualTo(12));
            Assert.That(result[0,0].R,Is.EqualTo(0));Assert.That(result[result.Width-1,0].R,Is.EqualTo(50));
            Assert.That(result[result.Width-1,result.Height-1].R,Is.EqualTo(100));Assert.That(result[0,result.Height-1].R,Is.EqualTo(150));
        }
        [Test]
        public void RejectsSelfIntersectingAndOutOfFramePages()
        {
            var f=new ImageFrame(3,3,new RgbaPixel[9]);
            Assert.Throws<ArgumentException>(()=>PageGeometry.Rectify(f,new[]{new PixelPoint(0,0),new PixelPoint(2,2),new PixelPoint(2,0),new PixelPoint(0,2)}));
            Assert.Throws<ArgumentException>(()=>PageGeometry.Rectify(f,new[]{new PixelPoint(0,0),new PixelPoint(4,0),new PixelPoint(4,2),new PixelPoint(0,2)}));
        }

        [Test]
        public void NativeAndManagedSamplingAgreeOnTransparentColoredPixels()
        {
            var pixels = new RgbaPixel[205 * 135];
            for (int y = 0; y < 135; y++)
            for (int x = 0; x < 205; x++)
                pixels[y * 205 + x] = new RgbaPixel((byte)(x * 3), (byte)(y * 7), (byte)(x + y),
                    (byte)((x + y) % 5 == 0 ? 0 : (x % 2 == 0 ? 128 : 255)));
            var source = new ImageFrame(205, 135, pixels);
            var corners = new[] { new PixelPoint(10, 10), new PixelPoint(190, 15),
                new PixelPoint(180, 120), new PixelPoint(20, 125) };
            bool previous = NativePaperProcessor.Enabled;
            try
            {
                NativePaperProcessor.Enabled = false;
                var resized = FrameResizer.Fit(source, 64);
                var rectified = PageGeometry.Rectify(source, corners, 70);
                NativePaperProcessor.Enabled = true;
                CollectionAssert.AreEqual(resized.CopyPixels(), FrameResizer.Fit(source, 64).CopyPixels());
                CollectionAssert.AreEqual(rectified.CopyPixels(), PageGeometry.Rectify(source, corners, 70).CopyPixels());
            }
            finally { NativePaperProcessor.Enabled = previous; }
        }
    }
}
