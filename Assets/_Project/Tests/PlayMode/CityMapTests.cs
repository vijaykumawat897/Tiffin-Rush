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
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "map_test_save.json");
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
            Assert.AreEqual(9, places.Count, "4 restaurants, 3 pumps, the garage and home");
            Assert.GreaterOrEqual(IndexOf(ui.CityMap, "Rush Garage"), 0);
            Assert.GreaterOrEqual(IndexOf(ui.CityMap, "Home"), 0);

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
        public IEnumerator LongPressOnARoad_DropsAPin_StartNavigationRoutes_ClearRemoves()
        {
            yield return Load();
            var ui = GameUI.Instance;
            var gps = GpsNavigator.Instance;
            GameFlow.Instance.OpenMap();
            yield return null;

            // A road crossing in the middle of town (roads run every 50 m from -25).
            Vector2 local = ui.CityMap.ToMap(new Vector3(125f, 0f, 125f));
            ui.CityMap.DropPin(local + new Vector2(3f, -2f));
            Assert.IsTrue(ui.CityMap.HasPendingPin, "A long press drops a pin");
            Assert.IsFalse(gps.HasWaypoint, "...but does not navigate until asked");
            Assert.Less(Vector3.Distance(ui.CityMap.PendingPinPosition, new Vector3(125f, 0f, 125f)), 6f, "Snapped onto the road");

            ui.CityMap.StartNavigation();
            Assert.IsTrue(gps.HasWaypoint);
            Assert.AreEqual("Pinned spot", gps.WaypointName);
            Assert.IsTrue(gps.HasRoute, "The path to the pin is shown");

            ui.CityMap.ClearRoute();
            Assert.IsFalse(gps.HasWaypoint);
            Assert.IsFalse(ui.CityMap.HasPendingPin);
        }

        [UnityTest]
        public IEnumerator Map_OpensOnWholeCity_ZoomsWithinLimits_PansAndResets()
        {
            yield return Load();
            var map = GameUI.Instance.CityMap;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            GameFlow.Instance.OpenMap();
            yield return null;

            Assert.IsTrue(map.IsDefaultView, "Opens on the default view");
            Assert.AreEqual(map.MaxHalf, map.ViewHalf, 0.01f, "Opens on the whole city");
            Vector2 rider = map.ToMap(scooter.transform.position);
            Assert.Less(Mathf.Abs(rider.x), CityMapView.MapWidth * 0.5f, "Rider is on screen");
            Assert.Less(Mathf.Abs(rider.y), CityMapView.MapHeight * 0.5f, "Rider is on screen");

            for (int i = 0; i < 30; i++) map.ZoomBy(1f, Vector2.zero);
            Assert.AreEqual(CityMapView.MinHalf, map.ViewHalf, 0.01f, "Zoom in stops at the limit");
            Assert.IsFalse(map.IsDefaultView);
            for (int i = 0; i < 30; i++) map.ZoomBy(-1f, Vector2.zero);
            Assert.AreEqual(map.MaxHalf, map.ViewHalf, 0.01f, "Zoom out stops at the whole city");

            map.ResetView();
            for (int i = 0; i < 4; i++) map.ZoomBy(1f, Vector2.zero);
            Vector3 before = map.ViewCenter;
            map.PanBy(new Vector2(-100f, 0f));
            Assert.Greater(map.ViewCenter.x, before.x, "Dragging left moves the view east");

            // Zooming keeps the point under the cursor in place.
            Vector2 cursor = new Vector2(120f, -80f);
            Vector3 under = map.FromMap(cursor);
            map.ZoomBy(1f, cursor);
            Assert.Less(Vector3.Distance(map.FromMap(cursor), under), 0.5f);

            map.ResetView();
            Assert.IsTrue(map.IsDefaultView, "Reset view goes back to the whole city");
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
