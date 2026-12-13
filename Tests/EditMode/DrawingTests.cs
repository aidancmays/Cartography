using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Cartography.Tests
{
    public sealed class DrawingTests
    {
        static MapStroke Line(ulong owner, uint id, int layer, params Vector2[] points)
        {
            var stroke = new MapStroke(new StrokeKey(owner, id), layer, new Color32(200, 100, 50, 255), 0.2f);
            foreach (var p in points)
                stroke.TryExtend(p, 0f, MapDrawing.MaxPointsPerStroke);
            return stroke;
        }

        [Test]
        public void ClosePointsAreDropped()
        {
            var stroke = new MapStroke(new StrokeKey(1, 1), 0, Color.red, 0.2f);
            for (int i = 0; i <= 100; i++)
                stroke.TryExtend(new Vector2(i * 0.01f, 0f), 0.25f, 256);
            Assert.AreEqual(5, stroke.Points.Count); // 0, 0.25, 0.5, 0.75, 1
            Assert.AreEqual(1f, stroke.Points[4].x, 0.001f);
        }

        [Test]
        public void StrokesStopAtTheirPointCap()
        {
            var stroke = new MapStroke(new StrokeKey(1, 1), 0, Color.red, 0.2f);
            for (int i = 0; i < 50; i++)
                stroke.TryExtend(new Vector2(i, 0f), 0.25f, 10);
            Assert.AreEqual(10, stroke.Points.Count);
        }

        [Test]
        public void BrushTouchesLinesWithinReach()
        {
            var stroke = Line(1, 1, 0, new Vector2(0f, 0f), new Vector2(10f, 0f));
            // Radius 0.5 plus half the line's width (0.1).
            Assert.IsTrue(stroke.Touches(new Vector2(5f, 0.55f), new Vector2(5f, 0.55f), 0.5f));
            Assert.IsFalse(stroke.Touches(new Vector2(5f, 0.65f), new Vector2(5f, 0.65f), 0.5f));
            Assert.IsFalse(stroke.Touches(new Vector2(11f, 0f), new Vector2(12f, 0f), 0.5f));
            // A fast drag that jumps right over the line.
            Assert.IsTrue(stroke.Touches(new Vector2(5f, -8f), new Vector2(5f, 8f), 0.1f));
        }

        [Test]
        public void BrushTouchesDots()
        {
            var dot = Line(1, 1, 0, new Vector2(3f, 3f));
            Assert.IsTrue(dot.Touches(new Vector2(0f, 3f), new Vector2(6f, 3f), 0.1f));
            Assert.IsFalse(dot.Touches(new Vector2(0f, 4f), new Vector2(6f, 4f), 0.1f));
        }

        [Test]
        public void ErasingFindsOnlyAllowedStrokesOnTheLayer()
        {
            var drawing = new MapDrawing();
            var mine = Line(1, 1, 0, Vector2.zero, Vector2.right);
            drawing.Add(mine);
            drawing.Add(Line(2, 1, 0, Vector2.zero, Vector2.right));
            drawing.Add(Line(1, 2, 1, Vector2.zero, Vector2.right));
            var found = new List<StrokeKey>();
            drawing.FindTouched(0, Vector2.zero, Vector2.zero, 0.5f, s => s.Key.Owner == 1, found);
            CollectionAssert.AreEqual(new[] { mine.Key }, found);
            found.Clear();
            drawing.FindTouched(0, Vector2.zero, Vector2.zero, 0.5f, null, found);
            Assert.AreEqual(2, found.Count);
        }

        [Test]
        public void OldestStrokesGoOverBudget()
        {
            var drawing = new MapDrawing();
            for (uint i = 0; i < 4; i++)
                drawing.Add(Line(1, i, 0, Vector2.zero, Vector2.right, Vector2.up));
            drawing.Add(Line(2, 0, 0, Vector2.zero));
            var over = new List<StrokeKey>();
            drawing.FindOverBudget(1, 7, over);
            CollectionAssert.AreEqual(new[] { new StrokeKey(1, 0), new StrokeKey(1, 1) }, over);
            over.Clear();
            drawing.FindOverBudget(2, 0, over);
            Assert.AreEqual(0, over.Count, "the newest stroke stays");
        }

        [Test]
        public void SaveRoundTripsAndMerges()
        {
            var source = new MapDrawing();
            var a = Line(ulong.MaxValue, 7, 1, new Vector2(-12.34f, 56.78f), new Vector2(100.5f, -3.21f));
            source.Add(a);
            source.Add(Line(3, uint.MaxValue, 0, new Vector2(1f, 2f)));
            var target = new MapDrawing();
            target.Add(a);
            Assert.IsTrue(target.Load(source.Save()));
            Assert.AreEqual(2, target.Strokes.Count);

            Assert.IsTrue(MapDrawing.TryDecode(MapDrawing.Encode(a), out var read));
            Assert.AreEqual(a.Key, read.Key);
            Assert.AreEqual(1, read.Layer);
            Assert.AreEqual(a.Width, read.Width, 0.0001f);
            Assert.AreEqual(a.Color, read.Color);
            for (int i = 0; i < 2; i++)
                Assert.Less((a.Points[i] - read.Points[i]).magnitude, 0.001f);
        }

        [Test]
        public void BrokenDataIsRefused()
        {
            var data = MapDrawing.Encode(Line(1, 1, 0, Vector2.zero, Vector2.one));
            for (int length = 0; length < data.Length; length++)
            {
                var cut = new byte[length];
                System.Array.Copy(data, cut, length);
                Assert.IsFalse(MapDrawing.TryDecode(cut, out _));
            }
            var drawing = new MapDrawing();
            Assert.IsFalse(drawing.Load(new byte[] { 5, 1, 2 }));
            Assert.AreEqual(0, drawing.Strokes.Count);
        }
    }
}
