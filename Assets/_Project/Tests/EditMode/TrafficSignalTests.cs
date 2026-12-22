using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using TiffinRush.Traffic;

namespace TiffinRush.Tests
{
    /// <summary>Traffic light timing and how roads are grouped into phases.</summary>
    public class TrafficSignalTests
    {
        TrafficSignal MakeCross(out GameObject go)
        {
            go = new GameObject("Signal");
            var s = go.AddComponent<TrafficSignal>();
            s.approaches = new[] { 1, 2, 3, 4 };
            s.groups = new[] { 0, 1, 0, 1 };
            s.groupGreen = new[] { 10f, 10f };
            s.yellow = 2f;
            s.allRed = 1f;
            s.offset = 0f;
            return s;
        }

        [Test]
        public void Cycle_GreenYellowRed_ThenTheOtherRoadGoes()
        {
            var s = MakeCross(out var go);
            Assert.AreEqual(26f, s.CycleLength, 0.001f);
            Assert.AreEqual(SignalLight.Green, s.LightFor(0, 1f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(1, 1f), "Cross road waits");
            Assert.AreEqual(SignalLight.Yellow, s.LightFor(0, 11f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(0, 12.5f), "All red between phases");
            Assert.AreEqual(SignalLight.Red, s.LightFor(1, 12.5f), "All red between phases");
            Assert.AreEqual(SignalLight.Green, s.LightFor(1, 14f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(0, 14f));
            Assert.AreEqual(SignalLight.Green, s.LightFor(0, 27f), "Repeats");
            Object.DestroyImmediate(go);
        }

        [Test]
        public void WideRoad_Gets10sGreen_NarrowRoad5s()
        {
            var s = MakeCross(out var go);
            s.groupGreen = new[] { 10f, 5f }; // 15 m road, 11 m cross road
            Assert.AreEqual(21f, s.CycleLength, 0.001f);
            int wideGreen = 0, narrowGreen = 0;
            for (float t = 0.05f; t < 21f; t += 0.1f)
            {
                if (s.LightFor(0, t) == SignalLight.Green) wideGreen++;
                if (s.LightFor(1, t) == SignalLight.Green) narrowGreen++;
            }
            Assert.AreEqual(100, wideGreen, 1, "10 s green on the wide road");
            Assert.AreEqual(50, narrowGreen, 1, "5 s green on the narrow road");
            Object.DestroyImmediate(go);
        }

        [Test]
        public void LeftTurn_IsFree_RightAndStraightAreNot()
        {
            // Riding north (+z) into a junction at the origin. Traffic keeps left.
            Vector3 from = new Vector3(0, 0, -50), at = Vector3.zero;
            Assert.IsTrue(TrafficSignal.IsLeftTurn(from, at, new Vector3(-50, 0, 0)), "West is a left turn");
            Assert.IsFalse(TrafficSignal.IsLeftTurn(from, at, new Vector3(50, 0, 0)), "East is a right turn");
            Assert.IsFalse(TrafficSignal.IsLeftTurn(from, at, new Vector3(0, 0, 50)), "Straight on");
        }

        [Test]
        public void NeverTwoGroupsGreenAtOnce()
        {
            var s = MakeCross(out var go);
            for (float t = 0f; t < 60f; t += 0.1f)
            {
                bool a = s.LightFor(0, t) != SignalLight.Red, b = s.LightFor(1, t) != SignalLight.Red;
                Assert.IsFalse(a && b, $"Both roads moving at t={t}");
            }
            Object.DestroyImmediate(go);
        }

        [Test]
        public void OppositeRoads_ShareAGroup()
        {
            var c = Vector3.zero;
            var cross = new List<Vector3> { new Vector3(50, 0, 0), new Vector3(0, 0, 50), new Vector3(-50, 0, 2), new Vector3(0, 0, -50) };
            CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, TrafficSignal.GroupApproaches(c, cross));
            var tee = new List<Vector3> { new Vector3(50, 0, 0), new Vector3(-50, 0, 0), new Vector3(0, 0, 40) };
            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, TrafficSignal.GroupApproaches(c, tee));
        }
    }
}
