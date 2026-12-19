using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using TiffinRush.Routing;

namespace TiffinRush.Tests
{
    /// <summary>
    /// Divider rules on a cross: a divided road runs west (0) - middle (1) - east (2), and a side
    /// road crosses it from north (3) to south (4). Traffic keeps left.
    /// </summary>
    public class RoadRulesTests
    {
        static readonly List<Vector2> Flat = new List<Vector2>
        {
            new Vector2(-100f, 0f), new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(0f, 60f), new Vector2(0f, -60f)
        };
        static readonly List<Vector2Int> Edges = new List<Vector2Int>
        {
            new Vector2Int(0, 1), new Vector2Int(1, 2), new Vector2Int(1, 3), new Vector2Int(1, 4)
        };

        static RoadRules Rules(float sideWidth, params int[] gaps) =>
            new RoadRules(Flat, Edges, new List<float> { 15f, 15f, sideWidth, sideWidth }, gaps);

        [Test]
        public void ColonyLane_IsLeftInLeftOut()
        {
            var r = Rules(7f);
            Assert.IsTrue(r.DividerThrough(1));
            Assert.IsTrue(r.CanTurn(0, 1, 2), "Straight on along the divided road");
            Assert.IsTrue(r.CanTurn(2, 1, 0), "Straight on, the other way");
            Assert.IsTrue(r.CanTurn(0, 1, 3), "Eastbound, left into the north lane");
            Assert.IsFalse(r.CanTurn(0, 1, 4), "Eastbound, no right turn across the divider");
            Assert.IsTrue(r.CanTurn(3, 1, 2), "Out of the north lane, left onto the road");
            Assert.IsFalse(r.CanTurn(3, 1, 0), "Out of the north lane, no right turn");
            Assert.IsFalse(r.CanTurn(3, 1, 4), "No going straight across");
            Assert.IsFalse(r.CanTurn(0, 1, 0), "No U-turn where the divider runs on");
            Assert.IsTrue(r.CanTurn(4, 1, 0), "Out of the south lane, left (west)");
        }

        [Test]
        public void MainRoadJunction_AndUTurnGap_AreOpen()
        {
            var main = Rules(11f);
            Assert.IsFalse(main.DividerThrough(1), "The divider opens where an 11 m road meets it");
            Assert.IsTrue(main.CanTurn(0, 1, 4));
            Assert.IsTrue(main.CanTurn(3, 1, 4));

            var gap = Rules(7f, 1);
            Assert.IsFalse(gap.DividerThrough(1));
            Assert.IsTrue(gap.CanTurn(0, 1, 0), "U-turn at a gap");
        }

        [Test]
        public void Gps_StartsTheWayYourSideRuns_AndTurnsOnlyLeft()
        {
            var nodes = new List<Vector3>();
            foreach (var p in Flat) nodes.Add(new Vector3(p.x, 0f, p.y));
            var rules = Rules(7f);
            var route = new List<Vector3>();
            var lane = new Vector3(2f, 0f, 40f);

            // On the north side of the west road you are heading east: left into the north lane.
            float near = RoutePlanner.Plan(nodes, Edges, new Vector3(-50f, 0f, 3f), lane, route, rules);
            Assert.AreEqual(90f, near, 1f);

            // On the south side you are heading west: ride to the end, turn round, come back.
            float far = RoutePlanner.Plan(nodes, Edges, new Vector3(-50f, 0f, -3f), lane, route, rules);
            Assert.AreEqual(190f, far, 1f);
            Assert.Contains(new Vector3(-100f, 0f, 0f), route, "Turns round at the west end");

            // Into the south lane from the west: no right turn, so round via the far end.
            float south = RoutePlanner.Plan(nodes, Edges, new Vector3(-50f, 0f, 3f), new Vector3(-2f, 0f, -40f), route, rules);
            Assert.AreEqual(50f + 100f + 100f + 40f, south, 1f);

            // Without dividers it is the plain shortest route.
            Assert.AreEqual(90f, RoutePlanner.Plan(nodes, Edges, new Vector3(-50f, 0f, -3f), lane, route), 1f);
        }
    }
}
