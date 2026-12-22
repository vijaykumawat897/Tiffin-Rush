using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Traffic;

namespace TiffinRush.Tests
{
    /// <summary>Traffic lights in the grid town: they exist, traffic waits at red, riders get fined.</summary>
    public class TrafficSignalPlayTests
    {
        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "signal_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = null;
        }

        [TearDown]
        public void TearDown()
        {
            PedestrianManager.CountOverride = null;
            SaveSystem.Delete();
            SaveSystem.PathOverride = null;
            GameFlow.StartOnMainMenuOverride = null;
        }

        IEnumerator Load()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator GridTown_HasSignals_AndTrafficWaitsAtRed()
        {
            yield return Load();
            Assert.AreEqual(9, TrafficSignal.All.Count, "Every other 4-way junction");
            bool sawRedWait = false;
            for (float t = 0f; t < 60f && !sawRedWait; t += 0.5f)
            {
                foreach (var car in TrafficManager.Instance.Cars)
                    if (car.WaitingAtJunction && car.BlockedBy.StartsWith("red light")) sawRedWait = true;
                yield return new WaitForSeconds(0.5f);
            }
            Assert.IsTrue(sawRedWait, "Some car should stop for a red light within a minute");
        }

        [UnityTest]
        public IEnumerator JumpingARed_CostsAFine_LeftTurnAndGreenDoNot()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var signal = TrafficSignal.All[0];
            // Wait for a moment when road 0 is red.
            for (float t = 0f; t < 40f && signal.LightFrom(signal.approaches[0]) != SignalLight.Red; t += 0.2f)
                yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(SignalLight.Red, signal.LightFrom(signal.approaches[0]));

            int left = -1, other = -1;
            for (int j = 1; j < signal.approaches.Length; j++)
                if (signal.IsLeftTurnBetween(0, j)) left = j; else other = j;
            Assert.GreaterOrEqual(left, 0, "A 4-way junction has a left turn");
            Assert.GreaterOrEqual(other, 0);

            int money = profile.Money, before = TrafficSignal.RedLightsRun;
            int spent = ShiftManager.Instance.Stats.fuelSpent;
            signal.DebugRide(0, left);
            Assert.AreEqual(money, profile.Money, "Left turn is free on red");
            signal.DebugRide(0, other);
            Assert.AreEqual(money - 20, profile.Money, "Rs 20 fine");
            Assert.AreEqual(before + 1, TrafficSignal.RedLightsRun);
            Assert.AreEqual(spent + 20, ShiftManager.Instance.Stats.fuelSpent, "Counts as a shift cost");
        }
    }
}
