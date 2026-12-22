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
        public void Corners_AreRoundedLikeKerbs_AndStillNoBulge()
        {
            var arms = new List<JunctionShape.Arm> { Arm(1, 0, 7.5f), Arm(-1, 0, 7.5f), Arm(0, 1, 3.5f) };
            var ring = new List<Vector2>();
            var trim = new float[3];
            JunctionShape.Build(Vector2.zero, arms, ring, trim, 4f);

            Assert.AreEqual(7.5f, trim[0], 0.01f, "The main road's strip starts where the kerb curve ends");
            Assert.AreEqual(11.5f, trim[2], 0.01f, "So does the lane's");
            Assert.IsFalse(ring.Exists(p => Vector2.Distance(p, new Vector2(3.5f, 7.5f)) < 0.3f), "No sharp corner");
            var centre = new Vector2(7.5f, 11.5f); // kerb curve centre for the east corner
            int onCurve = ring.FindAll(p => p.x > 3.4f && p.y > 7.4f && Mathf.Abs(Vector2.Distance(p, centre) - 4f) < 0.01f).Count;
            Assert.GreaterOrEqual(onCurve, 3, "The corner follows a 4 m curve");
            foreach (var p in ring)
            {
                Assert.LessOrEqual(Mathf.Abs(p.y), 11.5f + 0.01f);
                if (p.y > 7.5f + 0.01f) Assert.LessOrEqual(Mathf.Abs(p.x), 7.5f + 0.01f, "Only the kerb curve, no bulge");
            }

            // An angled lane (30 degrees): the acute corner gets a wider curve, and the footpath
            // follows the kerb curve exactly a footpath's width further out.
            var angled = new List<JunctionShape.Arm> { Arm(1, 0, 7.5f), Arm(-1, 0, 7.5f), Arm(Mathf.Cos(0.5236f), Mathf.Sin(0.5236f), 3.5f) };
            var roadRing = new List<Vector2>();
            var footRing = new List<Vector2>();
            var footTrim = new float[3];
            JunctionShape.Build(Vector2.zero, angled, 1.5f, 4f, roadRing, footRing, trim, footTrim);
            foreach (var p in roadRing) Assert.Less(p.magnitude, 50f, "No long spike at the acute corner");
            // The sharp corner point of the acute side, which rounding must remove.
            float sAcute = (3.5f + 7.5f * Mathf.Cos(0.5236f)) / Mathf.Sin(0.5236f);
            var sharp = new Vector2(sAcute, 7.5f);
            Assert.IsFalse(roadRing.Exists(p => Vector2.Distance(p, sharp) < 1f), "The acute corner is rounded");
            var footSharp = new Vector2((5f + 9f * Mathf.Cos(0.5236f)) / Mathf.Sin(0.5236f), 9f);
            Assert.IsFalse(footRing.Exists(p => Vector2.Distance(p, footSharp) < 1f), "So is the footpath's");
            // Every footpath curve point is 1.5 m outside some asphalt curve point (same centre).
            int matched = 0;
            foreach (var f in footRing)
                if (f.y > 7.6f && f.x > 3.6f && roadRing.Exists(r => Mathf.Abs(Vector2.Distance(r, f) - 1.5f) < 0.2f)) matched++;
            Assert.Greater(matched, 3, "Footpath and asphalt curves line up");
        }

        [Test]
        public void WalkPath_FollowsTheMiddleOfTheFootpathRoundTheKerb()
        {
            // Crossroads of two 10 m roads, 4 m kerb curves, 1.5 m footpaths.
            var arms = new List<JunctionShape.Arm> { Arm(1, 0, 5f), Arm(0, 1, 5f), Arm(-1, 0, 5f), Arm(0, -1, 5f) };
            var walk = new List<Vector2>[4];
            var footTrim = new float[4];
            JunctionShape.Build(Vector2.zero, arms, 1.5f, 4f, new List<Vector2>(), new List<Vector2>(), new float[4], footTrim, walk);
            var corner = walk[0]; // east road's north side round to the north road's east side
            Assert.GreaterOrEqual(corner.Count, 3, "A curve, not a shortcut");
            var kerbCentre = new Vector2(9f, 9f);
            foreach (var p in corner)
                Assert.AreEqual(3.25f, Vector2.Distance(p, kerbCentre), 0.01f, "Half a footpath inside the 4 m kerb curve");
            Assert.AreEqual(new Vector2(9f, 5.75f).x, corner[0].x, 0.01f);
            Assert.AreEqual(5.75f, corner[0].y, 0.01f, "Starts in the middle of the east road's footpath...");
            Assert.AreEqual(footTrim[0], corner[0].x, 0.01f, "...where its straight stretch starts");
            Assert.AreEqual(5.75f, corner[corner.Count - 1].x, 0.01f, "Ends in the middle of the north road's footpath");
            Assert.AreEqual(footTrim[1], corner[corner.Count - 1].y, 0.01f);
        }

        [Test]
        public void ShortSideRoad_ThatOnlyBends_StillGetsRoundedCorners()
        {
            // A 15 m road with an 11 m side road only 12 m long before it bends (like a lane
            // that kinks right after leaving a main road).
            List<JunctionShape.Arm> Arms(bool bend) => new List<JunctionShape.Arm>
            {
                Arm(1, 0, 7.5f), Arm(-1, 0, 7.5f),
                new JunctionShape.Arm { dir = new Vector2(0, 1), half = 5.5f, length = 12f, farIsBend = bend }
            };
            int CurvePoints(bool bend)
            {
                var roadRing = new List<Vector2>();
                var footRing = new List<Vector2>();
                JunctionShape.Build(Vector2.zero, Arms(bend), 1.5f, 4f, roadRing, footRing, new float[3], new float[3]);
                var o = new Vector2(9.5f, 11.5f); // 4 m kerb curve centre of the east corner
                return footRing.FindAll(p => p.y > 7.6f && Mathf.Abs(Vector2.Distance(p, o) - 2.5f) < 0.05f).Count;
            }
            Assert.GreaterOrEqual(CurvePoints(true), 3, "The footpath corner is rounded");
            Assert.Less(CurvePoints(false), 3, "(a short road to another junction has to share its length)");
        }

        [Test]
        public void StraightRun_FollowsGentleBends_StopsAtTurnsAndJunctions()
        {
            // 0 = junction; 0-1-2 straight (a 1 degree kink at 1), sharp turn at 2; 4 is another junction.
            var pts = new[] { new Vector2(0, 0), new Vector2(0, 12), new Vector2(0.2f, 24), new Vector2(15, 24), new Vector2(0, -20), new Vector2(5, -20), new Vector2(-5, -20), new Vector2(0, -30) };
            var nb = new List<int>[]
            {
                new List<int> { 1, 4 }, new List<int> { 0, 2 }, new List<int> { 1, 3 }, new List<int> { 2 },
                new List<int> { 0, 5, 6, 7 }, new List<int> { 4 }, new List<int> { 4 }, new List<int> { 4 }
            };
            float run = JunctionShape.StraightRun(0, 1, k => nb[k], k => pts[k], out bool toJunction);
            Assert.AreEqual(12f + Vector2.Distance(pts[1], pts[2]), run, 0.01f, "On through the gentle bend, not round the turn");
            Assert.IsFalse(toJunction);
            run = JunctionShape.StraightRun(0, 4, k => nb[k], k => pts[k], out toJunction);
            Assert.AreEqual(20f, run, 0.01f);
            Assert.IsTrue(toJunction, "Shares the road with the next junction");

            pts[2] = new Vector2(1.5f, 24); // a 7 degree kink is a bend, not a straight run
            Assert.AreEqual(12f, JunctionShape.StraightRun(0, 1, k => nb[k], k => pts[k], out _), 0.01f);
        }

        [Test]
        public void ShortKinkedRoadOffAJunction_IsStraightened()
        {
            // Junction 0 (a crossroads); its north road kinks 7 degrees 12 m out at node 1, then on to 2.
            var file = new CityFile
            {
                nodes = new[]
                {
                    new CityNode { x = 0, z = 0 }, new CityNode { x = 0, z = 12 }, new CityNode { x = 3, z = 36 },
                    new CityNode { x = 40, z = 0 }, new CityNode { x = -40, z = 0 }, new CityNode { x = 0, z = -40 },
                    new CityNode { x = 30, z = 36 }, new CityNode { x = 40, z = 45 }, new CityNode { x = 50, z = 40 }
                },
                edges = new[]
                {
                    new CityEdge { a = 0, b = 1, width = 7 }, new CityEdge { a = 1, b = 2, width = 7 },
                    new CityEdge { a = 0, b = 3, width = 7 }, new CityEdge { a = 0, b = 4, width = 7 }, new CityEdge { a = 0, b = 5, width = 7 },
                    // 3-7-8: a bend off a plain road end, not next to a junction: left as it is
                    new CityEdge { a = 3, b = 7, width = 7 }, new CityEdge { a = 7, b = 8, width = 7 }, new CityEdge { a = 2, b = 6, width = 7 }
                }
            };
            var before7 = new Vector2(file.nodes[7].x, file.nodes[7].z);
            CityLayout.StraightenNearJunctions(file);
            var n1 = new Vector2(file.nodes[1].x, file.nodes[1].z);
            Vector2 dir = new Vector2(3, 36).normalized;
            Assert.Less(Mathf.Abs(n1.x * dir.y - n1.y * dir.x), 0.01f, "The kink now lies on the line from the junction");
            Assert.Less(Vector2.Distance(n1, new Vector2(0, 12)), 1.5f, "Moved only a little");
            Assert.AreEqual(before7, new Vector2(file.nodes[7].x, file.nodes[7].z), "Bends away from junctions are left alone");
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
