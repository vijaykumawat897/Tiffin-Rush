using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using TiffinRush.World;

namespace TiffinRush.Tests
{
    /// <summary>Junction outlines: roads meet with sharp corners, never a round blob past a narrow lane.</summary>
    public class JunctionShapeTests
    {
        static JunctionShape.Arm Arm(float x, float y, float half) =>
            new JunctionShape.Arm { dir = new Vector2(x, y).normalized, half = half, length = 100f };

        [Test]
        public void LaneMeetingDividedRoad_HasSharpCorners_AndNoBulge()
        {
            // 15 m road running east-west, 7 m lane going north.
            var arms = new List<JunctionShape.Arm> { Arm(1, 0, 7.5f), Arm(-1, 0, 7.5f), Arm(0, 1, 3.5f) };
            var ring = new List<Vector2>();
            var trim = new float[3];
            JunctionShape.Build(Vector2.zero, arms, ring, trim);

            Assert.AreEqual(3.5f, trim[0], 0.01f, "The main road's strip starts at the lane's edge");
            Assert.AreEqual(3.5f, trim[1], 0.01f);
            Assert.AreEqual(7.5f, trim[2], 0.01f, "The lane's strip starts at the main road's edge");
            Assert.IsTrue(ring.Exists(p => Vector2.Distance(p, new Vector2(3.5f, 7.5f)) < 0.01f), "Sharp corner on the east side");
            Assert.IsTrue(ring.Exists(p => Vector2.Distance(p, new Vector2(-3.5f, 7.5f)) < 0.01f), "Sharp corner on the west side");
            foreach (var p in ring)
            {
                Assert.LessOrEqual(Mathf.Abs(p.y), 7.5f + 0.01f, "Nothing past the main road's edges");
                if (p.y > 0.01f) Assert.LessOrEqual(Mathf.Abs(p.x), 3.5f + 0.01f, "Nothing wider than the lane on its side");
            }
        }

        [Test]
        public void Bend_MeetsOnTheInside_AndBevelsTheOutside()
        {
            // An L bend: road going east and road going north, both 7 m.
            var arms = new List<JunctionShape.Arm> { Arm(1, 0, 3.5f), Arm(0, 1, 3.5f) };
            var ring = new List<Vector2>();
            var trim = new float[2];
            JunctionShape.Build(Vector2.zero, arms, ring, trim);
            Assert.AreEqual(3.5f, trim[0], 0.01f);
            Assert.AreEqual(3.5f, trim[1], 0.01f);
            Assert.IsTrue(ring.Exists(p => Vector2.Distance(p, new Vector2(3.5f, 3.5f)) < 0.01f), "Inner corner");
            foreach (var p in ring) Assert.LessOrEqual(p.magnitude, 3.5f * Mathf.Sqrt(2f) + 0.01f);
        }

        [Test]
        public void DeadEnd_EndsSquare()
        {
            var ring = new List<Vector2>();
            var trim = new float[1];
            JunctionShape.Build(Vector2.zero, new List<JunctionShape.Arm> { Arm(1, 0, 3.5f) }, ring, trim);
            Assert.AreEqual(0, ring.Count, "No blob at a dead end");
            Assert.AreEqual(0f, trim[0]);
        }
    }
}
