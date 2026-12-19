using NUnit.Framework;
using UnityEngine;
using TiffinRush.Traffic;

namespace TiffinRush.Tests
{
    /// <summary>Lane geometry: left-hand traffic, stop lines and turn curves.</summary>
    public class TrafficLanesTests
    {
        static void Near(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 0.001f, $"expected {expected}, got {actual}");
        }

        [Test]
        public void Traffic_KeepsLeft()
        {
            Near(Vector3.left, TrafficLanes.Left(Vector3.forward));
            Near(Vector3.forward, TrafficLanes.Left(Vector3.right));
        }

        [Test]
        public void Lane_RunsFromJunctionExitToStopLine()
        {
            Vector3 a = Vector3.zero, b = new Vector3(0f, 0f, 50f);
            Near(new Vector3(-1.6f, 0f, 6f), TrafficLanes.LaneStart(a, b, 1.6f, 6f));
            Near(new Vector3(-1.6f, 0f, 44f), TrafficLanes.StopLine(a, b, 1.6f, 6f));
        }

        [Test]
        public void LeftTurn_CurvesAroundTheNearCorner()
        {
            Vector3 a = Vector3.zero, b = new Vector3(0f, 0f, 50f), n = new Vector3(-50f, 0f, 50f);
            Vector3 entry = TrafficLanes.StopLine(a, b, 1.6f, 6f);
            Vector3 exit = TrafficLanes.LaneStart(b, n, 1.6f, 6f);
            Near(new Vector3(-6f, 0f, 48.4f), exit);
            Vector3 control = TrafficLanes.TurnControl(entry, TrafficLanes.Dir(a, b), exit, TrafficLanes.Dir(b, n));
            Near(new Vector3(-1.6f, 0f, 48.4f), control);
            Near(entry, TrafficLanes.Bezier(entry, control, exit, 0f));
            Near(exit, TrafficLanes.Bezier(entry, control, exit, 1f));
        }

        [Test]
        public void StraightOn_ControlIsMidpoint_AndLengthIsDistance()
        {
            Vector3 entry = new Vector3(-1.6f, 0f, 44f), exit = new Vector3(-1.6f, 0f, 56f);
            Vector3 control = TrafficLanes.TurnControl(entry, Vector3.forward, exit, Vector3.forward);
            Near(new Vector3(-1.6f, 0f, 50f), control);
            Assert.AreEqual(12f, TrafficLanes.BezierLength(entry, control, exit), 0.01f);
        }

        [Test]
        public void StoppingSpeed_MatchesBrakingDistance()
        {
            Assert.AreEqual(0f, TrafficLanes.StoppingSpeed(0f, 7f));
            Assert.AreEqual(0f, TrafficLanes.StoppingSpeed(-2f, 7f));
            Assert.AreEqual(10f, TrafficLanes.StoppingSpeed(10f, 5f), 0.001f); // v^2 = 2 a d
        }
    }
}
