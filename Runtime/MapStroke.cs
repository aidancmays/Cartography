using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cartography
{
    /// <summary>Which stroke: who drew it, and their own number for it.</summary>
    public readonly struct StrokeKey : IEquatable<StrokeKey>
    {
        public readonly ulong Owner;
        public readonly uint Id;

        public StrokeKey(ulong owner, uint id)
        {
            Owner = owner;
            Id = id;
        }

        public bool Equals(StrokeKey other) => Owner == other.Owner && Id == other.Id;
        public override bool Equals(object obj) => obj is StrokeKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Owner, Id);
        public override string ToString() => $"{Owner}:{Id}";
    }

    /// <summary>
    /// One pen line on a map layer, as world X/Z points (metres, kept to the centimetre so every machine holds the same
    /// line). A single point is a dot.
    /// </summary>
    public sealed class MapStroke
    {
        readonly List<Vector2> points = new();

        public StrokeKey Key { get; }
        public int Layer { get; }
        public Color32 Color { get; }
        /// <summary>Line width in metres.</summary>
        public float Width { get; }
        public IReadOnlyList<Vector2> Points => points;
        /// <summary>World X/Z box around the points (without the line's width).</summary>
        public Rect Bounds { get; private set; }

        public MapStroke(StrokeKey key, int layer, Color32 color, float width)
        {
            Key = key;
            Layer = layer;
            Color = new Color32(color.r, color.g, color.b, 255);
            Width = Mathf.Clamp(Mathf.Round(width * 100f), 1f, 255f) / 100f;
        }

        /// <summary>
        /// Adds the next point, unless it is closer than <paramref name="spacing"/> to the last one or the stroke
        /// already has <paramref name="maxPoints"/>.
        /// </summary>
        public bool TryExtend(Vector2 point, float spacing, int maxPoints)
        {
            if (points.Count >= maxPoints)
                return false;
            point = StrokeMath.Quantise(point);
            if (points.Count > 0 && (point - points[points.Count - 1]).sqrMagnitude < spacing * spacing)
                return false;
            Add(point);
            return true;
        }

        internal void Add(Vector2 point)
        {
            Bounds = points.Count == 0
                ? new Rect(point, Vector2.zero)
                : Rect.MinMaxRect(Mathf.Min(Bounds.xMin, point.x), Mathf.Min(Bounds.yMin, point.y),
                    Mathf.Max(Bounds.xMax, point.x), Mathf.Max(Bounds.yMax, point.y));
            points.Add(point);
        }

        /// <summary>True if a brush of this radius, dragged from a to b, touches the line.</summary>
        public bool Touches(Vector2 a, Vector2 b, float radius)
        {
            if (points.Count == 0)
                return false;
            float reach = radius + Width * 0.5f;
            if (Mathf.Max(a.x, b.x) < Bounds.xMin - reach || Mathf.Min(a.x, b.x) > Bounds.xMax + reach
                || Mathf.Max(a.y, b.y) < Bounds.yMin - reach || Mathf.Min(a.y, b.y) > Bounds.yMax + reach)
                return false;
            if (points.Count == 1)
                return StrokeMath.PointToSegment(points[0], a, b) <= reach;
            for (int i = 1; i < points.Count; i++)
                if (StrokeMath.SegmentToSegment(points[i - 1], points[i], a, b) <= reach)
                    return true;
            return false;
        }
    }

    /// <summary>The geometry behind drawing and erasing.</summary>
    public static class StrokeMath
    {
        /// <summary>To the centimetre, as strokes are stored and sent.</summary>
        public static Vector2 Quantise(Vector2 p) => new(Mathf.Round(p.x * 100f) / 100f, Mathf.Round(p.y * 100f) / 100f);

        public static float PointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float length = ab.sqrMagnitude;
            float t = length > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length) : 0f;
            return (p - (a + ab * t)).magnitude;
        }

        public static float SegmentToSegment(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float abC = Cross(b - a, c - a), abD = Cross(b - a, d - a);
            float cdA = Cross(d - c, a - c), cdB = Cross(d - c, b - c);
            if (abC * abD < 0f && cdA * cdB < 0f)
                return 0f;
            return Mathf.Min(
                Mathf.Min(PointToSegment(a, c, d), PointToSegment(b, c, d)),
                Mathf.Min(PointToSegment(c, a, b), PointToSegment(d, a, b)));
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
