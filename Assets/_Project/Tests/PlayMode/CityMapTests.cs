using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Traffic;
using TiffinRush.UI;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>City map: opening it, picking places, clicking roads, arriving, and living alongside orders.</summary>
    public class CityMapTests
    {
        [SetUp]
        public void SetUp()
        {
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "map_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = 0;
        }

        [TearDown]
        public void TearDown()
        {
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

        static int IndexOf(CityMapView map, string name)
        {
            for (int i = 0; i < map.Places.Count; i++)
                if (map.Places[i].name == name) return i;
            return -1;
        }

        [UnityTest]
        public IEnumerator ClickingTheMinimap_OpensTheMap_WithAllPlaces()
        {
            yield return Load();
            var ui = GameUI.Instance;
            var minimapButton = ui.Hud != null ? Object.FindFirstObjectByType<Minimap>().View.GetComponentInChildren<Button>() : null;
            Assert.IsNotNull(minimapButton, "The minimap should be clickable");
            minimapButton.onClick.Invoke();
            yield return null;

            Assert.AreEqual(GameState.Map, GameFlow.Instance.State);
            Assert.AreEqual(0f, Time.timeScale, "Time stops while the map is open");
            var places = ui.CityMap.Places;
            Assert.AreEqual(8, places.Count, "4 restaurants, 3 pumps and the garage");
            Assert.GreaterOrEqual(IndexOf(ui.CityMap, "Rush Garage"), 0);

            GameFlow.Instance.CloseMap();
            yield return null;
            Assert.AreEqual(GameState.Playing, GameFlow.Instance.State);
        }

        [UnityTest]
        public IEnumerator PickingAPlace_RoutesThere_AndArrivingClearsIt()
        {
            yield return Load();
            var ui = GameUI.Instance;
            var gps = GpsNavigator.Instance;
            GameFlow.Instance.OpenMap();
            yield return null;

            int pump = IndexOf(ui.CityMap, "City Petrol North");
            Assert.GreaterOrEqual(pump, 0);
            ui.CityMap.NavigateTo(pump);
            Assert.IsTrue(gps.HasWaypoint);
            Assert.AreEqual("City Petrol North", gps.WaypointName);
            Assert.IsTrue(gps.HasRoute, "A road route to the pump");
            Assert.Greater(gps.RouteDistance, 50f);

            GameFlow.Instance.CloseMap();
            yield return null;

            // Ride there (teleport next to it).
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            Vector3 spot = ui.CityMap.Places[pump].position + Vector3.right * 3f;
            spot.y = 0.05f;
            var rb = scooter.GetComponent<Rigidbody>();
            rb.position = spot;
            rb.linearVelocity = Vector3.zero;
            scooter.transform.position = spot;
            yield return new WaitForSeconds(0.6f);

            Assert.IsFalse(gps.HasWaypoint, "Reaching the place clears the waypoint");
            StringAssert.Contains("Arrived at City Petrol North", DeliveryManager.Instance.Message);
        }

        [UnityTest]
        public IEnumerator ClickingARoad_DropsAPin_RightClickClears()
        {
            yield return Load();
            var ui = GameUI.Instance;
            var gps = GpsNavigator.Instance;
            GameFlow.Instance.OpenMap();
            yield return null;

            // A road crossing in the middle of town (roads run every 50 m from -25).
            Vector2 local = ui.CityMap.ToMap(new Vector3(125f, 0f, 125f));
            ui.CityMap.ClickMap(local + new Vector2(3f, -2f), PointerEventData.InputButton.Left);
            Assert.IsTrue(gps.HasWaypoint);
            Assert.AreEqual("Pinned spot", gps.WaypointName);
            Assert.Less(Vector3.Distance(gps.WaypointPosition, new Vector3(125f, 0f, 125f)), 6f, "Snapped onto the road");

            ui.CityMap.ClickMap(local, PointerEventData.InputButton.Right);
            Assert.IsFalse(gps.HasWaypoint);
        }

        [UnityTest]
        public IEnumerator Waypoint_TakesOverFromTheOrder_ThenHandsBack()
        {
            yield return Load();
            var deliveries = DeliveryManager.Instance;
            var gps = GpsNavigator.Instance;

            deliveries.offerTimeout = 999f;
            float wait = 0f;
            while (deliveries.CurrentState != DeliveryManager.State.OrderOffered && wait < 12f)
            {
                wait += Time.deltaTime;
                yield return null;
            }
            deliveries.AcceptCurrentOffer();
            yield return null;
            Assert.IsTrue(deliveries.HasOrder);
            Vector3 orderTarget = deliveries.CurrentTarget.position;

            var garage = GarageZone.Instance.transform.position;
            gps.SetWaypoint(garage, "Rush Garage");
            Assert.IsTrue(gps.TryGetTarget(out Vector3 heading));
            Assert.AreEqual(garage, heading, "The GPS heads for the waypoint");

            gps.ClearWaypoint();
            Assert.IsTrue(gps.TryGetTarget(out heading));
            Assert.AreEqual(orderTarget, heading, "...and back to the order once cleared");
            Assert.IsTrue(gps.HasRoute);
        }
    }
}
