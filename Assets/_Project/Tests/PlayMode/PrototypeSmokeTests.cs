using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Traffic;
using TiffinRush.UI;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>
    /// Loads the prototype scene in Play mode and checks the main systems work.
    /// Run from Window > General > Test Runner > PlayMode. Uses a temporary save file.
    /// </summary>
    public class PrototypeSmokeTests
    {
        const string SceneName = "Prototype";

        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "playmode_test_save.json");
            GameFlow.StartOnMainMenuOverride = false; // most tests start riding straight away
            TrafficManager.CountOverride = 0; // riding tests need empty roads; TrafficTests covers traffic
            SaveSystem.Delete();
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

        IEnumerator LoadScene()
        {
            SceneManager.LoadScene(SceneName);
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Scene_Loads_WithAllSystems()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            Assert.IsNotNull(scooter, "No scooter in scene");
            Assert.IsNotNull(scooter.GetComponent<ScooterFuel>(), "Scooter has no fuel tank");
            Assert.IsNotNull(DeliveryManager.Instance, "No DeliveryManager");
            Assert.IsNotNull(RiderProfile.Instance, "No RiderProfile");
            Assert.IsNotNull(ShiftManager.Instance, "No ShiftManager");
            Assert.GreaterOrEqual(FuelStation.All.Count, 2, "Expected fuel stations");

            var points = Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None);
            int restaurants = System.Array.FindAll(points, p => p.kind == DeliveryPointKind.Restaurant).Length;
            Assert.AreEqual(4, restaurants, "Expected 4 restaurants");
            Assert.GreaterOrEqual(points.Length - restaurants, 10, "Expected at least 10 customer addresses");
        }

        [UnityTest]
        public IEnumerator NewRider_StartsWithStartingMoney_AndFullTank()
        {
            yield return LoadScene();
            var profile = RiderProfile.Instance;
            Assert.AreEqual(profile.startingMoney, profile.Money);
            Assert.AreEqual(1, profile.Level);
            Assert.AreEqual(1f, Object.FindFirstObjectByType<ScooterFuel>().Fuel01, 1e-4f);
        }

        [UnityTest]
        public IEnumerator Order_IsOffered_WithinTenSeconds()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(DeliveryManager.State.OrderOffered, manager.CurrentState);
            var order = manager.CurrentOrder;
            Assert.IsNotNull(order.restaurant);
            Assert.IsNotNull(order.customer);
            Assert.Greater(order.pay, 0);
            Assert.Greater(order.timeLimit, 0f);
        }

        [UnityTest]
        public IEnumerator Scooter_RestsOnGround()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(scooter.IsGrounded, "Scooter should be on the ground");
            Assert.That(scooter.transform.position.y, Is.InRange(-0.1f, 0.3f));
            Assert.Less(scooter.SpeedKmh, 1f, "Scooter should not creep without input");
        }

        [UnityTest]
        public IEnumerator Scooter_Coasts_StraightAndSlowsGently()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var rb = scooter.GetComponent<Rigidbody>();
            yield return new WaitForFixedUpdate();

            Vector3 startPos = scooter.transform.position;
            rb.linearVelocity = scooter.transform.forward * 10f + scooter.transform.right * 2f;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate(); // ~1 s

            float forward = Vector3.Dot(rb.linearVelocity, scooter.transform.forward);
            float sideways = Mathf.Abs(Vector3.Dot(rb.linearVelocity, scooter.transform.right));
            Assert.That(forward, Is.InRange(7.5f, 10f), "Coasting should lose speed slowly");
            Assert.Less(sideways, 0.2f, "Grip should remove sideways sliding");
            Assert.Greater(Vector3.Distance(startPos, scooter.transform.position), 7f, "Scooter should have moved");
        }

        [UnityTest]
        public IEnumerator Riding_BurnsFuel_AndEmptyTankCutsPower()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var fuel = scooter.GetComponent<ScooterFuel>();
            var rb = scooter.GetComponent<Rigidbody>();
            fuel.fuel = 0.0005f; // about 5 metres left
            yield return new WaitForFixedUpdate();
            rb.linearVelocity = scooter.transform.forward * 10f;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();

            Assert.AreEqual(0f, fuel.Fuel01, 1e-6f, "Tank should be empty");
            Assert.IsFalse(scooter.HasPower, "Engine should cut out when empty");

            fuel.AddFuel(0.5f);
            Assert.IsTrue(scooter.HasPower, "Refuelling restores power");
            Assert.AreEqual(53, fuel.CostFor(0.5f), "Half a litre at Rs 105/L, rounded up");
        }

        [UnityTest]
        public IEnumerator Shift_Ends_RideHome_ShowsSummary_ThenNextShiftStartsAtHome()
        {
            yield return LoadScene();
            var shift = ShiftManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var home = HomeZone.Instance;
            Assert.IsNotNull(home, "The town has a home");
            Vector3 start = scooter.transform.position;
            shift.gameMinutesPerRealSecond = 100000f; // finish the day almost instantly
            yield return null;
            yield return null;

            Assert.IsTrue(shift.ClockFinished);
            Assert.IsFalse(shift.SummaryVisible, "The day ends at home, not on the spot");
            Assert.IsTrue(shift.GoingHome);
            Assert.IsFalse(shift.AcceptingOrders, "Restaurants are closed");
            Assert.AreEqual(shift.endHour, shift.Hour, 0.001f, "The clock stops");
            Assert.IsTrue(GpsNavigator.Instance.HasWaypoint, "The GPS points home");
            Assert.AreEqual("Home", GpsNavigator.Instance.WaypointName);
            Assert.IsTrue(home.beacon.activeSelf, "The home marker lights up");

            // Ride somewhere else, then home, and park.
            var rb = scooter.GetComponent<Rigidbody>();
            rb.position = start + new Vector3(0f, 0f, 120f);
            scooter.transform.position = rb.position;
            yield return new WaitForSeconds(0.2f);
            Vector3 park = home.transform.position + Vector3.up * 0.05f;
            rb.position = park;
            rb.linearVelocity = Vector3.zero;
            scooter.transform.position = park;
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(home.PlayerInside);
            StringAssert.Contains("end your shift", home.Prompt);
            shift.FinishAtHome(); // what E does here
            yield return null;

            Assert.IsTrue(shift.SummaryVisible, "Parking at home ends the day");
            Assert.IsFalse(scooter.InputEnabled, "Riding is paused on the summary screen");
            Assert.IsTrue(File.Exists(SaveSystem.SavePath), "Progress is saved at the end of a shift");
            Assert.AreEqual(GameState.ShiftSummary, GameFlow.Instance.State);
            Assert.IsTrue(GameUI.Instance.Summary.Screen.Visible, "Summary screen is shown");

            shift.gameMinutesPerRealSecond = 0.5f;
            shift.StartNextShift();
            Assert.IsFalse(shift.SummaryVisible);
            Assert.IsTrue(scooter.InputEnabled);
            Assert.AreEqual(shift.startHour, shift.Hour, 0.01f);
            Assert.AreEqual(2, RiderProfile.Instance.ShiftNumber);
            Assert.Less(Vector3.Distance(scooter.transform.position, start), 0.5f, "The next shift starts at home");
        }

        [UnityTest]
        public IEnumerator Game_OpensOnMainMenu_ThenContinueStartsRiding()
        {
            GameFlow.StartOnMainMenuOverride = true;
            yield return LoadScene();
            var flow = GameFlow.Instance;
            var ui = GameUI.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            Assert.IsNotNull(flow, "No GameFlow");
            Assert.IsNotNull(ui, "No GameUI");
            Assert.AreEqual(GameState.MainMenu, flow.State);
            Assert.AreEqual(0f, Time.timeScale, "The world is paused behind the main menu");
            Assert.IsTrue(ui.MainMenu.Screen.Visible);
            Assert.IsFalse(scooter.InputEnabled);

            flow.Continue();
            yield return null;
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(scooter.InputEnabled);
            Assert.IsFalse(ui.MainMenu.Screen.Visible);
            Assert.IsTrue(ui.Hud.Screen.Visible);
        }

        [UnityTest]
        public IEnumerator Pause_StopsTime_AndResumeStartsIt()
        {
            yield return LoadScene();
            var flow = GameFlow.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            flow.Pause();
            Assert.AreEqual(GameState.Paused, flow.State);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(scooter.InputEnabled);
            Assert.IsTrue(GameUI.Instance.Pause.Screen.Visible);

            flow.Resume();
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(scooter.InputEnabled);
            Assert.IsFalse(GameUI.Instance.Pause.Screen.Visible);
        }

        [UnityTest]
        public IEnumerator Phone_PopsUpForOffer_AndAcceptingStartsTheOrder()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            var phone = GameUI.Instance.Phone;
            Assert.IsFalse(phone.IsOpen);
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            yield return null;
            Assert.AreEqual(DeliveryManager.State.OrderOffered, manager.CurrentState);
            Assert.IsTrue(phone.IsOpen, "The phone pops up when an order comes in");

            manager.AcceptCurrentOffer();
            yield return null;
            Assert.AreEqual(DeliveryManager.State.GoingToRestaurant, manager.CurrentState);
            Assert.IsFalse(phone.IsOpen, "The phone tucks away again after answering");
        }

        [UnityTest]
        public IEnumerator Phone_StaysOpen_AfterTheMapCloses()
        {
            yield return LoadScene();
            var phone = GameUI.Instance.Phone;
            phone.SetOpen(true);
            GameFlow.Instance.OpenMap();
            yield return null;
            GameFlow.Instance.CloseMap();
            yield return null;
            Assert.IsTrue(phone.IsOpen, "Only the player puts the phone away");
        }

        [UnityTest]
        public IEnumerator Offer_NeedsThePhoneOpen_ForEAndQ()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            var phone = GameUI.Instance.Phone;
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            yield return null;
            Assert.IsTrue(manager.OfferTakesInput, "Phone popped up: E accepts");

            phone.SetOpen(false); // rider puts the phone away without answering
            yield return null;
            Assert.AreEqual(DeliveryManager.State.OrderOffered, manager.CurrentState, "Still offered");
            Assert.IsFalse(manager.OfferTakesInput, "Phone away: E goes to the pump instead");
        }

        [UnityTest]
        public IEnumerator AcceptedOrder_CanBeCancelled_ForAFine()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            var profile = RiderProfile.Instance;
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            manager.AcceptCurrentOffer();
            profile.DebugGrant(100, 0);
            int money = profile.Money;
            int spentBefore = ShiftManager.Instance.Stats.fuelSpent;
            manager.CancelOrder();
            Assert.AreEqual(DeliveryManager.State.WaitingForOrder, manager.CurrentState);
            Assert.AreEqual(money - manager.cancelPenalty, profile.Money, "Rs 20 fine");
            Assert.AreEqual(20, manager.cancelPenalty);
            Assert.AreEqual(spentBefore + 20, ShiftManager.Instance.Stats.fuelSpent, "The fine counts as a shift cost");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Gps_RoutesToRestaurant_AlongTheRoads()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            Assert.IsNotNull(RoadNetwork.Instance, "No road graph in the scene");
            Assert.Greater(RoadNetwork.Instance.edges.Count, 40);
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            manager.AcceptCurrentOffer();
            var gps = GpsNavigator.Instance;
            Assert.IsNotNull(gps, "No GPS");
            gps.Refresh();
            Assert.IsTrue(gps.HasRoute, "GPS should find a route to the restaurant");
            float straight = Vector3.Distance(Object.FindFirstObjectByType<ScooterController>().transform.position,
                manager.CurrentTargetPoint.transform.position);
            Assert.GreaterOrEqual(gps.RouteDistance, straight - 1f, "A road route is never shorter than a straight line");
            Assert.Less(gps.RouteDistance, straight * 2.5f + 60f, "Route should not wander");
            Assert.AreNotEqual(TurnKind.None, gps.NextTurn.kind);
        }

        [UnityTest]
        public IEnumerator NewGame_WipesProgress()
        {
            yield return LoadScene();
            var profile = RiderProfile.Instance;
            profile.AddMoney(500);
            profile.AddXp(400);
            GameFlow.Instance.NewGame();
            yield return null;
            Assert.AreEqual(profile.startingMoney, profile.Money);
            Assert.AreEqual(1, profile.Level);
            Assert.AreEqual(GameState.Playing, GameFlow.Instance.State);
        }
    }
}
