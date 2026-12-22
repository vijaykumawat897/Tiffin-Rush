using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Traffic;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>Scooter condition tiers in the real scene: wobble, smoke, sputter, the dead engine and the tow.</summary>
    public class ScooterConditionTests
    {
        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "condition_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = 0;
        }

        [TearDown]
        public void TearDown()
        {
            PedestrianManager.CountOverride = null;
            Time.timeScale = 1f;
            SaveSystem.Delete();
            SaveSystem.PathOverride = null;
            GameFlow.StartOnMainMenuOverride = null;
            TrafficManager.CountOverride = null;
        }

        static IEnumerator Load()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Tiers_ChangeHowTheScooterRides()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var condition = ScooterCondition.Instance;
            Assert.IsNotNull(condition, "The scooter has a condition component");
            float fullAccel = scooter.acceleration, fullSpeed = scooter.maxSpeedKmh;
            Assert.AreEqual(ConditionTier.Good, condition.Tier);
            Assert.AreEqual(0f, scooter.Wobble);

            profile.DamageScooter(0.3f); // 70%: battered
            yield return null;
            Assert.AreEqual(ConditionTier.Battered, condition.Tier);
            Assert.Greater(scooter.Wobble, 0f, "A battered scooter wobbles");
            Assert.Less(scooter.acceleration, fullAccel, "and picks up speed slower");
            Assert.AreEqual(fullSpeed, scooter.maxSpeedKmh, 0.01f, "but keeps its top speed");
            Assert.AreEqual(0f, condition.SmokeRate);
            StringAssert.Contains("battered", DeliveryManager.Instance.Message, "The rider is told");

            profile.DamageScooter(0.25f); // 45%: heavily damaged
            yield return null;
            Assert.AreEqual(ConditionTier.HeavilyDamaged, condition.Tier);
            Assert.Greater(condition.SmokeRate, 0f, "White smoke");
            Assert.Less(scooter.maxSpeedKmh, fullSpeed, "Top speed is down");

            profile.DamageScooter(0.3f); // 15%: critical
            float waited = 0f;
            bool sputtered = false;
            while (waited < 6f && !sputtered) { waited += Time.deltaTime; sputtered = condition.Sputtering; yield return null; }
            Assert.AreEqual(ConditionTier.Critical, condition.Tier);
            Assert.IsTrue(sputtered, "A failing engine sputters");

            // How it looks: dark smoke behind the scooter, the flashing condition label on the HUD.
            yield return new WaitForSeconds(1.5f);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, Camera.main, "scooter_critical.png");
            // From the side, against the sky, to see the smoke.
            var side = new GameObject("Side Shot").AddComponent<Camera>();
            side.transform.position = scooter.transform.position + scooter.transform.right * 5f - scooter.transform.forward * 1.5f + Vector3.up * 0.9f;
            side.transform.LookAt(scooter.transform.position - scooter.transform.forward * 1.2f + Vector3.up * 1.1f);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, side, "scooter_smoke_side.png");
            Object.Destroy(side.gameObject);
            Assert.IsTrue(scooter.EngineWorks);
        }

        [UnityTest]
        public IEnumerator Wrecked_EngineDies_TowTakesItToTheGarage()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var condition = ScooterCondition.Instance;
            var garage = GarageZone.Instance;
            Assert.IsNotNull(garage);

            profile.DamageScooter(1f);
            yield return null;
            Assert.AreEqual(ConditionTier.Wrecked, condition.Tier);
            Assert.IsTrue(condition.Dying, "At 0% the engine dies noisily first");
            Assert.IsTrue(scooter.EngineWorks, "still running, just");
            Assert.IsNull(condition.Prompt, "No tow offer until it has died");
            float waited = 0f;
            while (condition.Dying && waited < 3f) { waited += Time.deltaTime; yield return null; }
            Assert.That(waited, Is.InRange(1f, 2.2f), "It dies after a second or two");
            Assert.AreEqual(1, condition.Blowups, "with a bang");
            yield return new WaitForSeconds(0.35f);
            var side = new GameObject("Boom Shot").AddComponent<Camera>();
            side.transform.position = scooter.transform.position + scooter.transform.right * 6f - scooter.transform.forward * 1.5f + Vector3.up * 1.4f;
            side.transform.LookAt(scooter.transform.position - scooter.transform.forward * 1f + Vector3.up * 1.3f);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, side, "scooter_wreck_boom.png");
            Object.Destroy(side.gameObject);
            yield return null;
            Assert.IsFalse(scooter.EngineWorks, "The engine is dead");
            Assert.IsFalse(scooter.Powered, "The rider can only push");
            Assert.IsNotNull(condition.Prompt, "The HUD offers a tow");
            StringAssert.Contains("wrecked", DeliveryManager.Instance.Message.ToLowerInvariant());

            int money = profile.Money;
            condition.Tow();
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(money - UpgradeCatalog.TowFee, profile.Money, "The tow costs its fee");
            Assert.AreEqual(1, condition.Tows);
            Vector3 g = garage.transform.position, s = scooter.transform.position;
            Assert.Less(Vector2.Distance(new Vector2(g.x, g.z), new Vector2(s.x, s.z)), 3f, "The scooter is at the garage");
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsNull(condition.Prompt, "At the garage the garage's own prompt shows (repair)");

            Assert.IsTrue(profile.TryRepair(), "Repairing is affordable");
            yield return null;
            Assert.IsTrue(scooter.EngineWorks, "A repaired scooter runs again");
            Assert.AreEqual(ConditionTier.Good, condition.Tier);
        }
    }
}
