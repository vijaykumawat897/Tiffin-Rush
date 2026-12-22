using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Traffic;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>The garage in the real scene: opening it, upgrades, wear and repairs, paint, the electric scooter, saving.</summary>
    public class GarageTests
    {
        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "garage_test_save.json");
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

        static ScooterController Scooter => Object.FindFirstObjectByType<ScooterController>();

        static void Park(ScooterController scooter, Vector3 position, Quaternion rotation)
        {
            position.y = 0.05f;
            var rb = scooter.GetComponent<Rigidbody>();
            rb.position = position;
            rb.rotation = rotation;
            rb.linearVelocity = Vector3.zero;
            scooter.transform.SetPositionAndRotation(position, rotation);
        }

        [UnityTest]
        public IEnumerator Garage_OpensWhenStoppedInside_AndPausesTime()
        {
            yield return Load();
            var garage = GarageZone.Instance;
            Assert.IsNotNull(garage, "No garage in the scene");
            var scooter = Scooter;
            Park(scooter, garage.transform.position, garage.transform.rotation);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(garage.PlayerInside, "Parking in the garage zone should count as inside");
            StringAssert.Contains("Rush Garage", garage.Prompt);

            GameFlow.Instance.OpenGarage();
            yield return null;
            Assert.AreEqual(GameState.Garage, GameFlow.Instance.State);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(scooter.InputEnabled);

            GameFlow.Instance.CloseGarage();
            yield return null;
            Assert.AreEqual(GameState.Playing, GameFlow.Instance.State);
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator Upgrades_ChangeTheScooter_AndSurviveAReload()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var scooter = Scooter;
            var fuel = scooter.GetComponent<ScooterFuel>();
            float baseSpeed = scooter.maxSpeedKmh, baseBrake = scooter.brakeDeceleration, baseRange = fuel.tankRangeKm;

            profile.TrySpend(profile.Money - 150); // a rider with Rs 150 (the testing wallet is bigger)
            Assert.IsFalse(profile.TryBuyUpgrade(UpgradeId.Engine), "A new rider can't afford the engine");
            profile.DebugGrant(5000, 400); // level 3
            Assert.IsTrue(profile.TryBuyUpgrade(UpgradeId.Engine));
            Assert.IsTrue(profile.TryBuyUpgrade(UpgradeId.Brakes));
            Assert.IsTrue(profile.TryBuyUpgrade(UpgradeId.FuelTank));
            int moneyLeft = profile.Money;
            Assert.AreEqual(150 + 5000 - 600 - 400 - 300, moneyLeft);

            Assert.Greater(scooter.maxSpeedKmh, baseSpeed);
            Assert.Greater(scooter.brakeDeceleration, baseBrake);
            Assert.Greater(fuel.tankRangeKm, baseRange);

            profile.Load(); // read the save back
            Assert.AreEqual(1, profile.UpgradeLevel(UpgradeId.Engine));
            Assert.AreEqual(1, profile.UpgradeLevel(UpgradeId.Brakes));
            Assert.AreEqual(moneyLeft, profile.Money);
        }

        [UnityTest]
        public IEnumerator Crashes_WearTheScooter_RepairFixesIt()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var scooter = Scooter;
            float fullSpeed = scooter.maxSpeedKmh;
            profile.DebugGrant(500, 0); // enough for the repair

            string note = null;
            for (int i = 0; i < 3; i++) note = ScooterSetup.Instance.ApplyCrash(20f); // three hard crashes
            Assert.Less(profile.Condition, UpgradeCatalog.WornCondition);
            Assert.IsNull(note, "The HUD shows the condition; the crash message stays short");
            Assert.Less(scooter.maxSpeedKmh, fullSpeed, "A worn scooter is slower");

            int cost = profile.RepairCost;
            Assert.Greater(cost, 0);
            int before = profile.Money;
            Assert.IsTrue(profile.TryRepair());
            Assert.AreEqual(before - cost, profile.Money);
            Assert.AreEqual(1f, profile.Condition);
            Assert.AreEqual(fullSpeed, scooter.maxSpeedKmh, 0.01f);
        }

        [UnityTest]
        public IEnumerator Paint_ChangesTheBodyColour()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var setup = ScooterSetup.Instance;
            Assert.IsNotEmpty(setup.paintedParts);
            Assert.IsTrue(profile.TryPaint(1));
            Assert.AreEqual(profile.startingMoney - UpgradeCatalog.PaintPrice, profile.Money);
            var color = setup.paintedParts[0].sharedMaterial.color;
            Assert.Less(Vector4.Distance(color, UpgradeCatalog.Paints[1].color), 0.01f);

            Assert.IsTrue(profile.TryPaint(0), "The starting colour is always free");
            Assert.AreEqual(profile.startingMoney - UpgradeCatalog.PaintPrice, profile.Money);
        }

        [UnityTest]
        public IEnumerator Electric_UnlocksAtLevel5_AndKeepsEachScootersEnergy()
        {
            yield return Load();
            var profile = RiderProfile.Instance;
            var scooter = Scooter;
            var fuel = scooter.GetComponent<ScooterFuel>();
            var trim = ScooterSetup.Instance.electricTrim;

            profile.DebugGrant(10000, 600); // level 4
            Assert.IsFalse(profile.TryBuyElectric(), "Locked below level 5");
            profile.DebugGrant(0, 500);     // level 5
            fuel.fuel = 0.4f;               // petrol at 40%
            Assert.IsTrue(profile.TryBuyElectric());
            yield return null;

            Assert.IsTrue(fuel.IsElectric);
            Assert.AreEqual("Battery", fuel.EnergyName);
            Assert.AreEqual(1f, fuel.Fuel01, 0.001f, "A new electric scooter comes charged");
            Assert.AreEqual(UpgradeCatalog.RangeKm(0, true), fuel.tankRangeKm, 0.01f);
            Assert.IsTrue(trim.activeSelf, "Electric trim shows");

            Assert.IsTrue(profile.SelectVehicle(false));
            Assert.IsFalse(fuel.IsElectric);
            Assert.AreEqual(0.4f, fuel.Fuel01, 0.001f, "Petrol level kept while parked");
            Assert.IsFalse(trim.activeSelf);
        }
    }
}
