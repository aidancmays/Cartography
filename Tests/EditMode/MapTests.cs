using NUnit.Framework;
using UnityEngine;

namespace Cartography.Tests
{
    public sealed class MapTests
    {
        static Map TwoRooms(out int a, out int b, out int below)
        {
            var builder = new MapBuilder();
            a = builder.AddRegion(0, new Vector3(0f, 0f, 0f), new Vector2(12f, 12f), 0f, 0f, 4f);
            b = builder.AddRegion(0, new Vector3(12f, 0f, 0f), new Vector2(12f, 12f), 0f, 0f, 4f);
            below = builder.AddRegion(1, new Vector3(0f, -6f, 0f), new Vector2(12f, 12f), 90f, -6f, -2f);
            builder.Connect(a, below);
            builder.AddWall(0, new Vector3(6f, 0f, -6f), new Vector3(6f, 0f, 6f));
            return builder.Build();
        }

        [Test]
        public void FindsRegionAndLayerByHeight()
        {
            using var map = TwoRooms(out int a, out int b, out int below);
            Assert.AreEqual(2, map.Layers.Count);
            Assert.AreEqual(a, map.RegionAt(new Vector3(1f, 1f, 1f)));
            Assert.AreEqual(b, map.RegionAt(new Vector3(13f, 1f, 1f)));
            Assert.AreEqual(below, map.RegionAt(new Vector3(1f, -5f, 1f)));
            Assert.AreEqual(1, map.LayerAt(new Vector3(1f, -5f, 1f), 0));
            Assert.AreEqual(7, map.LayerAt(new Vector3(100f, 0f, 0f), 7));
        }

        [Test]
        public void RevealStaysInRegionAndNeighbours()
        {
            using var map = TwoRooms(out _, out _, out _);
            map.RevealAround(new Vector3(5f, 1f, 0f), 10f, limit: RevealLimit.JoinedRegions);
            Assert.Greater(map.SeenAt(new Vector3(2f, 0f, 0f), 0), 0.9f);
            // b is next to a but not joined to it.
            Assert.AreEqual(0f, map.SeenAt(new Vector3(8f, 0f, 0f), 0));
        }

        // Four rooms around a corner at (6, 6), joined in a ring: the one diagonally across is not joined to the first.
        static MapBuilder FourCorners()
        {
            var builder = new MapBuilder();
            for (int i = 0; i < 4; i++)
                builder.AddRegion(0, new Vector3(i % 2 * 12f, 0f, i / 2 * 12f), new Vector2(12f, 12f), 0f, 0f, 4f);
            builder.Connect(0, 1);
            builder.Connect(0, 2);
            builder.Connect(1, 3);
            return builder;
        }

        static void AssertFullCircle(Map map, Vector3 stand, float radius, float soft)
        {
            var layer = map.Layer(0);
            for (int y = 0; y < layer.Height; y++)
            for (int x = 0; x < layer.Width; x++)
            {
                float wx = layer.Origin.x + (x + 0.5f) * layer.CellSize, wz = layer.Origin.y + (y + 0.5f) * layer.CellSize;
                float distance = Vector2.Distance(new Vector2(wx, wz), new Vector2(stand.x, stand.z));
                Assert.AreEqual(Mathf.Clamp01((radius - distance) / soft), layer.SeenAt(new Vector3(wx, 0f, wz)), 0.01f, $"at {wx}, {wz}");
            }
        }

        [Test]
        public void OpenCornersFillTheRadius()
        {
            var stand = new Vector3(5f, 1f, 5f);
            foreach (var limit in new[] { RevealLimit.Walls, RevealLimit.None })
            {
                using var map = FourCorners().Build();
                map.RevealAround(stand, 10f, 3f, limit);
                AssertFullCircle(map, stand, 10f, 3f);
            }
        }

        [Test]
        public void FencesHideNothing()
        {
            var builder = FourCorners();
            builder.AddWall(0, new Vector3(6f, 0f, -6f), new Vector3(6f, 0f, 18f), blocksSight: false);
            using var map = builder.Build();
            var stand = new Vector3(4f, 1f, 4f);
            map.RevealAround(stand, 10f, 3f);
            AssertFullCircle(map, stand, 10f, 3f);
        }

        [Test]
        public void ClosedWallsHideTheRoomBehind([Values(0f, 30f, 45f)] float turn)
        {
            // One big floor cut across by a wall at any angle: nothing leaks through it.
            Map Build()
            {
                var builder = new MapBuilder();
                builder.AddRegion(0, Vector3.zero, new Vector2(60f, 60f), 0f, 0f, 4f);
                var along = Quaternion.Euler(0f, turn, 0f) * Vector3.forward * 28f;
                builder.AddWall(0, -along, along);
                return builder.Build();
            }

            var across = Quaternion.Euler(0f, turn, 0f) * Vector3.right;
            using var map = Build();
            map.RevealAround(across * -2f + Vector3.up, 10f, 3f);
            Assert.AreEqual(1f, map.SeenAt(across * -4f, 0), 0.01f);
            for (float d = 1.5f; d < 8f; d += 0.5f)
                Assert.AreEqual(0f, map.SeenAt(across * d, 0), $"{d} m behind the wall");

            using var all = Build();
            all.RevealAround(across * -2f + Vector3.up, 10f, 3f, RevealLimit.None);
            Assert.Greater(all.SeenAt(across * 2f, 0), 0.9f);
        }

        [Test]
        public void CornersOfWallsAreRevealedWhole()
        {
            var builder = new MapBuilder();
            builder.AddRegion(0, Vector3.zero, new Vector2(30f, 30f), 0f, 0f, 4f);
            builder.AddWall(0, new Vector3(-6f, 0f, 6f), new Vector3(6f, 0f, 6f));
            builder.AddWall(0, new Vector3(6f, 0f, -6f), new Vector3(6f, 0f, 6f));
            using var map = builder.Build();
            map.RevealAround(new Vector3(3f, 1f, 3f), 10f, 3f);
            for (float x = 5.25f; x <= 6.3f; x += 0.25f)
            for (float z = 5.25f; z <= 6.3f; z += 0.25f)
                Assert.Greater(map.SeenAt(new Vector3(x, 0f, z), 0), 0.9f, $"at {x}, {z}");
        }

        [Test]
        public void GapsShowTheNextRoomAndDoorsOnlyOnceStoodIn()
        {
            static Map Build(bool door)
            {
                var builder = new MapBuilder();
                builder.AddRegion(0, Vector3.zero, new Vector2(24f, 24f), 0f, 0f, 4f);
                builder.AddWall(0, new Vector3(0f, 0f, -12f), new Vector3(0f, 0f, -1.5f));
                builder.AddWall(0, new Vector3(0f, 0f, 1.5f), new Vector3(0f, 0f, 12f));
                if (door)
                    builder.AddWall(0, new Vector3(0f, 0f, -1.5f), new Vector3(0f, 0f, 1.5f), drawn: false);
                return builder.Build();
            }

            using var gap = Build(false);
            gap.RevealAround(new Vector3(-2f, 1f, 0f), 10f, 3f);
            Assert.Greater(gap.SeenAt(new Vector3(3f, 0f, 0f), 0), 0.9f);

            using var shut = Build(true);
            shut.RevealAround(new Vector3(-2f, 1f, 0f), 10f, 3f);
            Assert.AreEqual(0f, shut.SeenAt(new Vector3(3f, 0f, 0f), 0));
            shut.RevealAround(new Vector3(0f, 1f, 0f), 10f, 3f);
            Assert.Greater(shut.SeenAt(new Vector3(3f, 0f, 0f), 0), 0.9f);
            Assert.Greater(shut.SeenAt(new Vector3(-3f, 0f, 0f), 0), 0.9f);
        }

        [Test]
        public void WallsAndFloorAreLaidOut()
        {
            using var map = TwoRooms(out _, out _, out _);
            var layer = map.Layer(0);
            Assert.IsTrue(layer.IsFloor(new Vector3(0f, 0f, 0f)));
            Assert.IsFalse(layer.IsFloor(new Vector3(0f, 0f, 20f)));
            Assert.IsTrue(layer.TryCell(new Vector3(6f, 0f, 0f), out int x, out int y));
            Assert.Greater(layer.walls[y * layer.Width + x], 128);
        }

        [Test]
        public void RevealRoundTrips()
        {
            using var source = TwoRooms(out _, out int b, out _);
            source.RevealRegion(b);
            source.RevealAround(new Vector3(0f, -5f, 0f), 4f);
            var data = source.SaveReveal();

            using var target = TwoRooms(out _, out _, out _);
            Assert.IsTrue(target.LoadReveal(data));
            Assert.AreEqual(1f, target.SeenAt(new Vector3(12f, 0f, 0f), 0));
            Assert.Greater(target.SeenAt(new Vector3(0f, -6f, 0f), 1), 0.9f);
            Assert.AreEqual(0f, target.SeenAt(new Vector3(0f, 0f, 0f), 0));

            Assert.IsFalse(target.LoadReveal(new byte[] { 9 }));
        }
    }
}
