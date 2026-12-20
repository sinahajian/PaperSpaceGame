using System;
using System.Collections.Generic;
using System.Threading;
using PaperToWorld.Application;
using PaperToWorld.Core;

namespace PaperToWorld.Processing
{
    /// <summary>Result of one still-photo scan.</summary>
    public sealed class PhotoScanResult
    {
        /// <summary>Drawings and page corners in <see cref="Frame"/> coordinates.</summary>
        public PaperScan Scan { get; }
        /// <summary>The analyzed image: the rectified page, or the resized photo.</summary>
        public ImageFrame Frame { get; }
        /// <summary>Page corners in the original photo (empty when no page was found).</summary>
        public IReadOnlyList<PixelPoint> SourceCorners { get; }
        public bool Rectified { get; }
        public bool PaperFound => SourceCorners.Count == 4;

        public PhotoScanResult(PaperScan scan, ImageFrame frame, IReadOnlyList<PixelPoint> sourceCorners, bool rectified)
        {
            Scan = scan ?? throw new ArgumentNullException(nameof(scan));
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
            SourceCorners = sourceCorners ?? Array.Empty<PixelPoint>();
            Rectified = rectified;
        }
    }

    /// <summary>
    /// Still-photo flow: resize, locate the page, rectify it from the higher-resolution frame, then
    /// scan the flat page. Without a page (or with perspective correction off) the photo itself is
    /// scanned, so drawings on colored or cropped paper are still found. Runs on any thread.
    /// </summary>
    public static class PhotoScanPipeline
    {
        public const int DefaultResolution = 1024;
        private const int LocateResolution = 768;

        public static PhotoScanResult Run(ImageFrame photo, ScanSettings settings, int resolution, bool correctPerspective,
            IPaperDetector locator, IPaperDetector pageScanner, IPaperDetector photoScanner, CancellationToken token = default)
        {
            if (photo == null) throw new ArgumentNullException(nameof(photo));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (locator == null) throw new ArgumentNullException(nameof(locator));
            if (pageScanner == null) throw new ArgumentNullException(nameof(pageScanner));
            if (photoScanner == null) throw new ArgumentNullException(nameof(photoScanner));
            if (resolution < 64 || resolution > ImageFrame.MaximumDimension) throw new ArgumentOutOfRangeException(nameof(resolution));
            var work = FrameResizer.Fit(photo, resolution, token);
            var preview = FrameResizer.Fit(work, Math.Min(resolution, LocateResolution), token);
            var located = locator.Detect(preview, settings, token);
            token.ThrowIfCancellationRequested();
            var sourceCorners = located.HasPaper ? Scale(located.PaperCorners, preview, photo) : Array.Empty<PixelPoint>();
            if (correctPerspective && located.HasPaper)
            {
                ImageFrame page = null;
                try { page = PageGeometry.Rectify(work, Scale(located.PaperCorners, preview, work), resolution, token); }
                catch (ArgumentException) { } // rounding produced a degenerate outline: scan the photo instead
                if (page != null)
                    return new PhotoScanResult(pageScanner.Detect(page, settings, token), page, sourceCorners, true);
            }
            return new PhotoScanResult(photoScanner.Detect(work, settings, token), work, sourceCorners, false);
        }

        /// <summary>Default detectors: removes shadows from cutout colors unless asked not to.</summary>
        public static PhotoScanResult Run(ImageFrame photo, ScanSettings settings, int resolution = DefaultResolution,
            bool correctPerspective = true, bool removeShadows = true, CancellationToken token = default) =>
            Run(photo, settings, resolution, correctPerspective,
                new PhotoPaperDetector(locatePaperOnly: true),
                new PhotoPaperDetector(wholeFrameIsPage: true, removeShadows: removeShadows),
                new PhotoPaperDetector(removeShadows: removeShadows), token);

        private static PixelPoint[] Scale(IReadOnlyList<PixelPoint> corners, ImageFrame from, ImageFrame to)
        {
            var result = new PixelPoint[corners.Count];
            for (int i = 0; i < corners.Count; i++)
                result[i] = new PixelPoint(
                    (int)Math.Round(corners[i].X * (double)(to.Width - 1) / Math.Max(1, from.Width - 1)),
                    (int)Math.Round(corners[i].Y * (double)(to.Height - 1) / Math.Max(1, from.Height - 1)));
            return result;
        }
    }
}
