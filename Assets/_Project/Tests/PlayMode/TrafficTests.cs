using System.Collections;
using System.Collections.Generic;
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
    /// <summary>AI traffic in the real scene: it spawns, keeps moving, never piles up, and brakes for the rider.</summary>
    public class TrafficTests
    {
        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "traffic_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = null;
        }

        [TearDown]
        public void TearDown()
        {
            PedestrianManager.CountOverride = null;
            Time.timeScale = 1f;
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
        public IEnumerator Traffic_Spawns_AndMoves()
        {
            yield return Load();
            var traffic = TrafficManager.Instance;
            Assert.IsNotNull(traffic, "No TrafficManager in the scene");
            Assert.GreaterOrEqual(traffic.Cars.Count, traffic.vehicleCount - 2, "Most vehicles should spawn");

            var start = new Dictionary<TrafficCar, Vector3>();
            foreach (var car in traffic.Cars) start[car] = car.transform.position;
            yield return new WaitForSeconds(5f);

            int moved = 0;
            foreach (var car in traffic.Cars)
                if (Vector3.Distance(start[car], car.transform.position) > 5f) moved++;
            Assert.Greater(moved, traffic.Cars.Count / 2, "Most vehicles should be driving");
        }

        [UnityTest]
        public IEnumerator Traffic_KeepsFlowing_WithoutCollisions()
        {
            yield return Load();
            var traffic = TrafficManager.Instance;
            var travelled = new Dictionary<TrafficCar, float>();
            var last = new Dictionary<TrafficCar, Vector3>();
            foreach (var car in traffic.Cars) { travelled[car] = 0f; last[car] = car.transform.position; }

            Time.timeScale = 4f; // 60 seconds of traffic in about 15
            int overlaps = 0;
            float simulated = 0f;
            while (simulated < 60f)
            {
                yield return new WaitForFixedUpdate();
                simulated += Time.fixedDeltaTime;
                foreach (var car in traffic.Cars)
                {
                    travelled[car] += Vector3.Distance(last[car], car.transform.position);
                    last[car] = car.transform.position;
                }
                overlaps += CountOverlaps(traffic.Cars);
            }
            Time.timeScale = 1f;

            Assert.AreEqual(0, overlaps, "Vehicles should never drive into each other");
            int flowing = 0;
            foreach (var car in traffic.Cars)
                if (travelled[car] > 80f) flowing++;
            Assert.Greater(flowing, traffic.Cars.Count * 0.7f, "Traffic should not jam");
        }

        /// <summary>Five minutes of traffic with no rider around: nobody may stay stuck for long.</summary>
        [UnityTest]
        public IEnumerator Traffic_NeverGridlocks_OverFiveMinutes()
        {
            yield return Load();
            var scooterRb = Object.FindFirstObjectByType<ScooterController>().GetComponent<Rigidbody>();
            scooterRb.isKinematic = true;
            scooterRb.position = new Vector3(0f, -60f, 0f); // out of the way
            var traffic = TrafficManager.Instance;

            Time.timeScale = 10f;
            float simulated = 0f, worst = 0f;
            var report = new System.Text.StringBuilder();
            while (simulated < 300f)
            {
                yield return new WaitForFixedUpdate();
                simulated += Time.fixedDeltaTime;
                foreach (var car in traffic.Cars)
                    if (car.StoppedFor > 60f && car.StoppedFor > worst)
                    {
                        worst = car.StoppedFor;
                        report.Clear();
                        report.AppendLine($"Stuck at t={simulated:0}s:");
                        foreach (var c in traffic.Cars)
                            if (c.StoppedFor > 3f) report.AppendLine("  " + c.DebugState);
                    }
            }
            Time.timeScale = 1f;
            if (report.Length > 0) Debug.Log("[Traffic] " + report);
            Assert.Less(worst, 25f, report.ToString());
        }

        static int CountOverlaps(IReadOnlyList<TrafficCar> cars)
        {
            int count = 0;
            for (int i = 0; i < cars.Count; i++)
            for (int j = i + 1; j < cars.Count; j++)
            {
                var a = cars[i].GetComponent<Collider>();
                var b = cars[j].GetComponent<Collider>();
                if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                        b, b.transform.position, b.transform.rotation, out _, out float depth) && depth > 0.15f)
                    count++;
            }
            return count;
        }

        [UnityTest]
        public IEnumerator Minimap_DoesNotShowVehicles()
        {
            yield return Load();
            int layer = LayerMask.NameToLayer("Vehicles");
            Assert.GreaterOrEqual(layer, 0, "Vehicles layer missing");
            Camera map = null;
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (cam.targetTexture) map = cam;
            Assert.IsNotNull(map, "No minimap camera");
            Assert.AreEqual(0, map.cullingMask & (1 << layer), "Minimap should skip the Vehicles layer");
            foreach (var car in TrafficManager.Instance.Cars)
                foreach (var r in car.GetComponentsInChildren<Renderer>())
                    Assert.AreEqual(layer, r.gameObject.layer, $"{car.name}/{r.name} would show on the minimap");
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            foreach (var r in scooter.GetComponentsInChildren<Renderer>())
                Assert.AreEqual(layer, r.gameObject.layer, $"Scooter part {r.name} would show on the minimap");
        }

        [UnityTest]
        public IEnumerator Traffic_BrakesForTheRider()
        {
            yield return Load();
            var traffic = TrafficManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();

            TrafficCar car = null;
            for (float t = 0f; t < 10f && !car; t += 0.25f)
            {
                foreach (var c in traffic.Cars)
                    if (!c.InJunction && c.DistanceToStopLine > 22f && c.Speed > 3f) { car = c; break; }
                if (!car) yield return new WaitForSeconds(0.25f);
            }
            Assert.IsNotNull(car, "Needed a vehicle driving along a lane");

            // Park the scooter in the vehicle's lane, 15 m ahead.
            Vector3 spot = car.transform.position + car.transform.forward * 15f;
            spot.y = 0.05f;
            var rb = scooter.GetComponent<Rigidbody>();
            rb.position = spot;
            rb.rotation = car.transform.rotation;
            rb.linearVelocity = Vector3.zero;
            scooter.transform.SetPositionAndRotation(spot, car.transform.rotation);

            yield return new WaitForSeconds(4f);
            Vector3 gap = scooter.transform.position - car.transform.position;
            gap.y = 0f;
            Assert.Greater(gap.magnitude, car.length * 0.5f + 0.8f, "The vehicle should stop behind the rider");
            Assert.Less(car.Speed, 0.5f, "...and wait there");
        }
    }
}
