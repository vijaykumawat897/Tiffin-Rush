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
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "signal_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = null;
        }

        [TearDown]
        public void TearDown()
        {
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
        public IEnumerator JumpingARed_CostsAFine_GreenDoesNot()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            profile.DebugGrant(200, 0);
            var signal = TrafficSignal.All[0];
            // Find a moment where approach 0 is red, and one where it is green.
            int red = -1, green = -1;
            for (int i = 0; i < signal.approaches.Length; i++)
            {
                var light = signal.LightFrom(signal.approaches[i]);
                if (light == SignalLight.Red && red < 0) red = i;
                if (light == SignalLight.Green && green < 0) green = i;
            }
            int money = profile.Money, before = TrafficSignal.RedLightsRun;
            int spent = ShiftManager.Instance.Stats.fuelSpent;
            if (green >= 0)
            {
                signal.DebugCrossFrom(green);
                Assert.AreEqual(money, profile.Money, "No fine on green");
            }
            Assume.That(red >= 0, "Some approach is red at any moment");
            signal.DebugCrossFrom(red);
            Assert.AreEqual(money - 50, profile.Money, "Rs 50 fine");
            Assert.AreEqual(before + 1, TrafficSignal.RedLightsRun);
            Assert.AreEqual(spent + 50, ShiftManager.Instance.Stats.fuelSpent, "Counts as a shift cost");
        }
    }
}
