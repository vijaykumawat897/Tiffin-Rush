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
            s.green = 10f;
            s.yellow = 2.5f;
            s.allRed = 1.5f;
            s.offset = 0f;
            return s;
        }

        [Test]
        public void Cycle_GreenYellowRed_ThenTheOtherRoadGoes()
        {
            var s = MakeCross(out var go);
            Assert.AreEqual(28f, s.CycleLength, 0.001f);
            Assert.AreEqual(SignalLight.Green, s.LightFor(0, 1f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(1, 1f), "Cross road waits");
            Assert.AreEqual(SignalLight.Yellow, s.LightFor(0, 11f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(0, 13f), "All red between phases");
            Assert.AreEqual(SignalLight.Red, s.LightFor(1, 13f), "All red between phases");
            Assert.AreEqual(SignalLight.Green, s.LightFor(1, 15f));
            Assert.AreEqual(SignalLight.Red, s.LightFor(0, 15f));
            Assert.AreEqual(SignalLight.Green, s.LightFor(0, 29f), "Repeats");
            Object.DestroyImmediate(go);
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
