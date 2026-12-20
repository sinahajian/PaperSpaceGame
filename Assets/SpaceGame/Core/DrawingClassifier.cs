using System;
using System.Collections.Generic;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>A detected drawing together with its measured color and the role that color gives it.</summary>
    public sealed class ClassifiedDrawing
    {
        public DetectedDrawing Drawing { get; }
        public ColorProfile Profile { get; }
        public ItemRole Role { get; }

        public ClassifiedDrawing(DetectedDrawing drawing, ColorProfile profile, ItemRole role)
        {
            Drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
            Profile = profile;
            Role = role;
        }
    }

    /// <summary>Gives each detected drawing a role from its color range.</summary>
    public sealed class DrawingClassifier
    {
        /// <summary>At least this share of a drawing's colored ink must be one family; a two-color drawing gets no role.</summary>
        public const float DefaultMinimumPurity = 0.6f;
        private readonly RoleMap map;
        private readonly float minimumPurity;

        public DrawingClassifier(RoleMap map = null, float minimumPurity = DefaultMinimumPurity)
        {
            if (minimumPurity <= 0f || minimumPurity > 1f) throw new ArgumentOutOfRangeException(nameof(minimumPurity));
            this.map = map ?? RoleMap.Default;
            this.minimumPurity = minimumPurity;
        }

        public ClassifiedDrawing Classify(DetectedDrawing drawing)
        {
            if (drawing == null) throw new ArgumentNullException(nameof(drawing));
            var profile = DrawingColorAnalyzer.Analyze(drawing.Image);
            var role = profile.IsClear(minimumPurity) ? map.RoleOf(profile.Family) : ItemRole.None;
            return new ClassifiedDrawing(drawing, profile, role);
        }

        public IReadOnlyList<ClassifiedDrawing> ClassifyAll(PaperScan scan)
        {
            if (scan == null) throw new ArgumentNullException(nameof(scan));
            var result = new List<ClassifiedDrawing>(scan.Drawings.Count);
            foreach (var drawing in scan.Drawings) result.Add(Classify(drawing));
            return result;
        }
    }
}
