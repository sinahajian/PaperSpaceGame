using System;

namespace SpaceGame.Core
{
    /// <summary>A 2D point or direction. Own type so the game rules need no Unity types. Y points up.</summary>
    public readonly struct Vec2
    {
        public float X { get; }
        public float Y { get; }
        public Vec2(float x, float y) { X = x; Y = y; }
        public float Length => (float)Math.Sqrt(X * X + Y * Y);
        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);
        public override string ToString() => "(" + X + ", " + Y + ")";
    }
}
