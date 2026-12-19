using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using TiffinRush.Routing;

namespace TiffinRush.Tests
{
    /// <summary>GPS routing on a small 3 x 3 grid of junctions, 50 m apart.</summary>
    public class RoutePlannerTests
    {
        List<Vector3> nodes;
        List<Vector2Int> edges;
        readonly List<Vector3> route = new List<Vector3>();

        [SetUp]
        public void SetUp()
        {
            nodes = new List<Vector3>();
            edges = new List<Vector2Int>();
            for (int z = 0; z < 3; z++)
            for (int x = 0; x < 3; x++)
                nodes.Add(new Vector3(x * 50f, 0f, z * 50f));
            for (int z = 0; z < 3; z++)
            for (int x = 0; x < 3; x++)
            {
                int i = z * 3 + x;
                if (x < 2) edges.Add(new Vector2Int(i, i + 1));
                if (z < 2) edges.Add(new Vector2Int(i, i + 3));
            }
        }

        [Test]
        public void CornerToCorner_FollowsRoads()
        {
            float length = RoutePlanner.Plan(nodes, edges, Vector3.zero, new Vector3(100f, 0f, 100f), route);
            Assert.AreEqual(200f, length, 0.01f);
            Assert.AreEqual(Vector3.zero, route[0]);
            Assert.AreEqual(new Vector3(100f, 0f, 100f), route[route.Count - 1]);
            Assert.AreEqual(200f, RoutePlanner.Length(route), 0.01f);
        }

        [Test]
        public void OffRoadPoints_SnapToNearestRoad()
        {
            float length = RoutePlanner.Plan(nodes, edges, new Vector3(10f, 0f, -3f), new Vector3(40f, 0f, 4f), route);
            Assert.AreEqual(2, route.Count, "Same road: straight there");
            Assert.AreEqual(new Vector3(10f, 0f, 0f), route[0]);
            Assert.AreEqual(new Vector3(40f, 0f, 0f), route[1]);
            Assert.AreEqual(30f, length, 0.01f);
        }

        [Test]
        public void MidRoadStart_GoesTheShortWay()
        {
            // 10 m along the bottom road to the centre junction: via (50,0) is 40 + 50 = 90 m, via (0,0) would be 110 m.
            float length = RoutePlanner.Plan(nodes, edges, new Vector3(10f, 0f, 0f), new Vector3(50f, 0f, 50f), route);
            Assert.AreEqual(90f, length, 0.01f);
            Assert.AreEqual(new Vector3(50f, 0f, 0f), route[1]);
        }

        [Test]
        public void NextTurn_LeftAndRight()
        {
            var left = new List<Vector3> { Vector3.zero, new Vector3(50f, 0f, 0f), new Vector3(50f, 0f, 50f) };
            var hint = RoutePlanner.NextTurn(left, Vector3.right);
            Assert.AreEqual(TurnKind.Left, hint.kind);
            Assert.AreEqual(50f, hint.distance, 0.01f);

            var right = new List<Vector3> { Vector3.zero, new Vector3(50f, 0f, 0f), new Vector3(50f, 0f, -50f) };
            Assert.AreEqual(TurnKind.Right, RoutePlanner.NextTurn(right, Vector3.right).kind);
        }

        [Test]
        public void NextTurn_ArriveWhenStraight()
        {
            var straight = new List<Vector3> { Vector3.zero, new Vector3(50f, 0f, 0f), new Vector3(100f, 0f, 0f) };
            var hint = RoutePlanner.NextTurn(straight, Vector3.right);
            Assert.AreEqual(TurnKind.Arrive, hint.kind);
            Assert.AreEqual(100f, hint.distance, 0.01f);
        }

        [Test]
        public void NextTurn_TurnAroundWhenRouteIsBehind()
        {
            var ahead = new List<Vector3> { Vector3.zero, new Vector3(50f, 0f, 0f) };
            Assert.AreEqual(TurnKind.TurnAround, RoutePlanner.NextTurn(ahead, Vector3.left).kind);
        }

        [Test]
        public void NoEdges_NoRoute()
        {
            Assert.AreEqual(-1f, RoutePlanner.Plan(nodes, new List<Vector2Int>(), Vector3.zero, Vector3.one, route));
        }
    }
}
