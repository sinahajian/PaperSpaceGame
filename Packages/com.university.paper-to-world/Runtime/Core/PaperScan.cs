using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PaperToWorld.Core
{
    public readonly struct PixelPoint
    {
        public int X { get; }
        public int Y { get; }
        public PixelPoint(int x, int y) { X = x; Y = y; }
    }

    public readonly struct PixelBounds
    {
        public int X { get; }
        public int Y { get; }
        public int Width { get; }
        public int Height { get; }
        public PixelBounds(int x, int y, int width, int height)
        { X = x; Y = y; Width = width; Height = height; }
    }

    public readonly struct OutlineSegment
    {
        public PixelPoint Start { get; }
        public PixelPoint End { get; }
        public OutlineSegment(int x1, int y1, int x2, int y2)
        { Start = new PixelPoint(x1, y1); End = new PixelPoint(x2, y2); }
    }

    public sealed class DetectedDrawing
    {
        public PixelBounds Bounds { get; }
        public ImageFrame Image { get; }
        public IReadOnlyList<OutlineSegment> Outline { get; }
        public DetectedDrawing(PixelBounds bounds, ImageFrame image, IList<OutlineSegment> outline)
        {
            Bounds = bounds;
            Image = image ?? throw new ArgumentNullException(nameof(image));
            Outline = new ReadOnlyCollection<OutlineSegment>(new List<OutlineSegment>(outline));
        }
    }

    public sealed class PaperScan
    {
        public int Width { get; }
        public int Height { get; }
        public bool HasPaper => PaperCorners.Count == 4;
        public IReadOnlyList<PixelPoint> PaperCorners { get; }
        public IReadOnlyList<DetectedDrawing> Drawings { get; }
        public PaperScan(int width, int height, IList<PixelPoint> paperCorners, IList<DetectedDrawing> drawings)
        {
            Width = width; Height = height;
            PaperCorners = new ReadOnlyCollection<PixelPoint>(new List<PixelPoint>(paperCorners));
            Drawings = new ReadOnlyCollection<DetectedDrawing>(new List<DetectedDrawing>(drawings));
        }
    }

    public sealed class ScanSettings
    {
        public ExtractionSettings Extraction { get; }
        public int MinimumObjectPixels { get; }
        public double MinimumPaperFraction { get; }
        public int MaximumObjects { get; }
        public ScanSettings(ExtractionSettings extraction, int minimumObjectPixels = 12,
            double minimumPaperFraction = 0.12, int maximumObjects = 20)
        {
            Extraction = extraction ?? throw new ArgumentNullException(nameof(extraction));
            if (minimumObjectPixels < 1) throw new ArgumentOutOfRangeException(nameof(minimumObjectPixels));
            if (minimumPaperFraction <= 0 || minimumPaperFraction > 1) throw new ArgumentOutOfRangeException(nameof(minimumPaperFraction));
            if (maximumObjects < 1 || maximumObjects > 100) throw new ArgumentOutOfRangeException(nameof(maximumObjects));
            MinimumObjectPixels = minimumObjectPixels;
            MinimumPaperFraction = minimumPaperFraction;
            MaximumObjects = maximumObjects;
        }
    }
}
