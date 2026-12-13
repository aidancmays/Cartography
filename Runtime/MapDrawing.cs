using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cartography
{
    /// <summary>
    /// Everything drawn on one map: strokes by their owner and number, in the order they were added. Nothing here is
    /// networked: send <see cref="Encode"/> for a new stroke and its key when it is erased, and <see cref="Save"/> to
    /// anyone who joins late. Adding the same stroke twice does nothing, so those may overlap.
    /// </summary>
    public sealed class MapDrawing
    {
        /// <summary>The most points a stroke may have, when drawn or read.</summary>
        public const int MaxPointsPerStroke = 256;

        const float MaxCoordinate = 100000f;

        readonly List<MapStroke> strokes = new();
        readonly Dictionary<StrokeKey, MapStroke> byKey = new();

        public IReadOnlyList<MapStroke> Strokes => strokes;

        /// <summary>Bumped by every change.</summary>
        public int Version { get; private set; }

        public MapStroke Find(StrokeKey key) => byKey.TryGetValue(key, out var stroke) ? stroke : null;

        /// <summary>False if the stroke is empty or already here.</summary>
        public bool Add(MapStroke stroke)
        {
            if (stroke == null || stroke.Points.Count == 0 || !byKey.TryAdd(stroke.Key, stroke))
                return false;
            strokes.Add(stroke);
            Version++;
            return true;
        }

        public bool Remove(StrokeKey key)
        {
            if (!byKey.Remove(key, out var stroke))
                return false;
            strokes.Remove(stroke);
            Version++;
            return true;
        }

        public void Clear()
        {
            strokes.Clear();
            byKey.Clear();
            Version++;
        }

        /// <summary>
        /// Collects the strokes on a layer touched by a round brush dragged from a to b, of those
        /// <paramref name="allowed"/> (null = all). Removes nothing.
        /// </summary>
        public void FindTouched(int layer, Vector2 a, Vector2 b, float radius, Predicate<MapStroke> allowed, List<StrokeKey> into)
        {
            foreach (var stroke in strokes)
                if (stroke.Layer == layer && (allowed == null || allowed(stroke)) && stroke.Touches(a, b, radius))
                    into.Add(stroke.Key);
        }

        /// <summary>
        /// Collects an owner's oldest strokes, enough that the rest hold at most <paramref name="maxPoints"/> points.
        /// Their newest stroke always stays. Removes nothing.
        /// </summary>
        public void FindOverBudget(ulong owner, int maxPoints, List<StrokeKey> into)
        {
            int total = 0;
            MapStroke newest = null;
            foreach (var stroke in strokes)
                if (stroke.Key.Owner == owner)
                {
                    total += stroke.Points.Count;
                    newest = stroke;
                }
            foreach (var stroke in strokes)
            {
                if (total <= maxPoints)
                    return;
                if (stroke.Key.Owner != owner || stroke == newest)
                    continue;
                total -= stroke.Points.Count;
                into.Add(stroke.Key);
            }
        }

        // ---- Bytes ----

        /// <summary>One stroke packed for sending: about 3 bytes a point.</summary>
        public static byte[] Encode(MapStroke stroke)
        {
            var bytes = new List<byte>(32 + stroke.Points.Count * 4);
            Write(bytes, stroke);
            return bytes.ToArray();
        }

        /// <summary>Reads <see cref="Encode"/>'s bytes. False if they are not one whole, valid stroke.</summary>
        public static bool TryDecode(byte[] data, out MapStroke stroke)
        {
            int p = 0;
            stroke = null;
            if (data == null || !Read(data, ref p, out var read) || p != data.Length)
                return false;
            stroke = read;
            return true;
        }

        /// <summary>Every stroke, for someone who joins late.</summary>
        public byte[] Save()
        {
            var bytes = new List<byte>(256);
            Map.WriteVarint(bytes, (uint)strokes.Count);
            foreach (var stroke in strokes)
                Write(bytes, stroke);
            return bytes.ToArray();
        }

        /// <summary>Adds the strokes from <see cref="Save"/> that are not here yet. False (and nothing added) if the data is broken.</summary>
        public bool Load(byte[] data)
        {
            int p = 0;
            if (data == null || !Map.ReadVarint(data, ref p, out uint count))
                return false;
            var read = new List<MapStroke>();
            for (uint i = 0; i < count; i++)
            {
                if (!Read(data, ref p, out var stroke))
                    return false;
                read.Add(stroke);
            }
            if (p != data.Length)
                return false;
            foreach (var stroke in read)
                Add(stroke);
            return true;
        }

        static void Write(List<byte> into, MapStroke stroke)
        {
            ulong owner = stroke.Key.Owner;
            Map.WriteVarint(into, (uint)owner);
            Map.WriteVarint(into, (uint)(owner >> 32));
            Map.WriteVarint(into, stroke.Key.Id);
            Map.WriteVarint(into, ZigZag(stroke.Layer));
            into.Add(stroke.Color.r);
            into.Add(stroke.Color.g);
            into.Add(stroke.Color.b);
            into.Add((byte)Mathf.RoundToInt(stroke.Width * 100f));
            Map.WriteVarint(into, (uint)stroke.Points.Count);
            int x = 0, y = 0;
            foreach (var point in stroke.Points)
            {
                int nx = Mathf.RoundToInt(point.x * 100f), ny = Mathf.RoundToInt(point.y * 100f);
                Map.WriteVarint(into, ZigZag(nx - x));
                Map.WriteVarint(into, ZigZag(ny - y));
                x = nx;
                y = ny;
            }
        }

        static bool Read(byte[] data, ref int p, out MapStroke stroke)
        {
            stroke = null;
            if (!Map.ReadVarint(data, ref p, out uint ownerLow) || !Map.ReadVarint(data, ref p, out uint ownerHigh)
                || !Map.ReadVarint(data, ref p, out uint id) || !Map.ReadVarint(data, ref p, out uint layer)
                || p + 4 > data.Length)
                return false;
            var color = new Color32(data[p], data[p + 1], data[p + 2], 255);
            float width = data[p + 3] / 100f;
            p += 4;
            if (!Map.ReadVarint(data, ref p, out uint count) || count == 0 || count > MaxPointsPerStroke)
                return false;
            var read = new MapStroke(new StrokeKey(((ulong)ownerHigh << 32) | ownerLow, id), UnZigZag(layer), color, width);
            long x = 0, y = 0;
            for (uint i = 0; i < count; i++)
            {
                if (!Map.ReadVarint(data, ref p, out uint dx) || !Map.ReadVarint(data, ref p, out uint dy))
                    return false;
                x += UnZigZag(dx);
                y += UnZigZag(dy);
                var point = new Vector2(x / 100f, y / 100f);
                if (Mathf.Abs(point.x) > MaxCoordinate || Mathf.Abs(point.y) > MaxCoordinate)
                    return false;
                read.Add(point);
            }
            stroke = read;
            return true;
        }

        static uint ZigZag(int v) => (uint)((v << 1) ^ (v >> 31));
        static int UnZigZag(uint v) => (int)(v >> 1) ^ -(int)(v & 1);
    }
}
