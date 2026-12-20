using System;

namespace PaperToWorld.Core
{
    /// <summary>Sensitivity and cutout options for the photo detector.</summary>
    public sealed class ExtractionSettings
    {
        /// <summary>Brightness (0-255) that counts as paper white. Higher values also find paler ink.</summary>
        public byte WhiteThreshold { get; }
        /// <summary>How colorful (0-255) the paper may be and still count as white paper.</summary>
        public byte MaximumColorDifference { get; }
        /// <summary>Transparent pixels added around every cutout.</summary>
        public int Padding { get; }
        public ExtractionSettings(byte whiteThreshold = 220, byte maximumColorDifference = 30, int padding = 8)
        {
            if (padding < 0 || padding > 128) throw new ArgumentOutOfRangeException(nameof(padding));
            WhiteThreshold = whiteThreshold;
            MaximumColorDifference = maximumColorDifference;
            Padding = padding;
        }
    }

    public enum DrawingError { InvalidImage, UnsupportedPlatform }

    public sealed class DrawingException : Exception
    {
        public DrawingError Error { get; }
        public DrawingException(DrawingError error, string message) : base(message) { Error = error; }
    }
}
