using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Traffic;
using TiffinRush.CameraSystem;
using TiffinRush.Vehicle;
using TiffinRush.UI;

namespace TiffinRush.Tests
{
    /// <summary>
    /// Walks through the game's screens and saves a 1920x1080 picture of each to the
    /// project's Screenshots folder (main menu, riding with an offer, active order, pause,
    /// settings, shift summary). Lets the UI be reviewed without playing.
    /// </summary>
    public class UIScreenshotTests
    {
        static string folder => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));

        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "screenshot_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = true;
            Directory.CreateDirectory(folder);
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

        [UnityTest]
        public IEnumerator Capture_AllScreens()
        {
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return new WaitForSecondsRealtime(0.5f);

            var flow = GameFlow.Instance;
            var ui = GameUI.Instance;
            var cam = Camera.main;
            var deliveries = DeliveryManager.Instance;

            // Give the rider some history so the menus have something to show.
            RiderProfile.Instance.AddMoney(1090);
            RiderProfile.Instance.AddXp(180);
            ui.MainMenu.Refresh();
            yield return new WaitForSecondsRealtime(1.5f); // menu camera orbits a little
            Capture(ui, cam, "ui_main_menu.png");

            flow.Continue();
            float t = 0f;
            while (deliveries.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.8f); // phone slides up
            Capture(ui, cam, "ui_offer_phone.png");

            deliveries.AcceptCurrentOffer();
            yield return new WaitForSecondsRealtime(0.8f);
            Capture(ui, cam, "ui_riding_order.png");

            // Fuel card: blinking red under 5%, then OUT OF FUEL.
            var tank = Object.FindFirstObjectByType<TiffinRush.Vehicle.ScooterFuel>();
            tank.fuel = 0.04f;
            float until = Time.unscaledTime + 1.2f;
            float strongest = 0f;
            while (Time.unscaledTime < until)
            {
                var blink = ui.transform.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                foreach (var img in blink) if (img.name == "Blink") strongest = Mathf.Max(strongest, img.color.a);
                yield return null;
            }
            Assert.Greater(strongest, 0.5f, "Fuel card blinks hard under 5%");
            tank.fuel = 0f;
            yield return null;
            yield return null;
            Capture(ui, cam, "ui_out_of_fuel.png");
            tank.fuel = 1f;

            // Close-up of traffic: put the scooter 9 m behind a vehicle driving along a lane.
            TrafficCar lead = null;
            for (float w = 0f; w < 8f && !lead; w += 0.25f)
            {
                foreach (var c in TrafficManager.Instance.Cars)
                    if (!c.InJunction && c.DistanceToStopLine > 25f) { lead = c; break; }
                if (!lead) yield return new WaitForSeconds(0.25f);
            }
            if (lead)
            {
                var scooter = Object.FindFirstObjectByType<ScooterController>();
                Vector3 spot = lead.transform.position - lead.transform.forward * (lead.length * 0.5f + 7f);
                spot.y = 0.05f;
                var rb = scooter.GetComponent<Rigidbody>();
                rb.position = spot;
                rb.rotation = lead.transform.rotation;
                rb.linearVelocity = Vector3.zero;
                scooter.transform.SetPositionAndRotation(spot, lead.transform.rotation);
                var follow = cam.GetComponent<FollowCamera>();
                yield return new WaitForFixedUpdate();
                if (follow) follow.SnapToTarget();
                yield return new WaitForSeconds(0.4f);
                Capture(ui, cam, "traffic_follow.png");
            }

            // The garage from the road, then the garage screen with some progress.
            var garage = GarageZone.Instance;
            if (garage)
            {
                var scooter2 = Object.FindFirstObjectByType<ScooterController>();
                // Down the road from the garage, looking at its front.
                Vector3 front = garage.transform.position - garage.transform.forward * 2.5f + garage.transform.right * 15f;
                front.y = 0.05f;
                Vector3 look = garage.transform.position + garage.transform.forward * 5f - front;
                look.y = 0f;
                var faceGarage = Quaternion.LookRotation(look);
                var rb2 = scooter2.GetComponent<Rigidbody>();
                rb2.position = front;
                rb2.rotation = faceGarage;
                rb2.linearVelocity = Vector3.zero;
                scooter2.transform.SetPositionAndRotation(front, faceGarage);
                var follow2 = cam.GetComponent<FollowCamera>();
                yield return new WaitForFixedUpdate();
                if (follow2) follow2.SnapToTarget();
                yield return new WaitForSeconds(0.4f);
                Capture(ui, cam, "garage_front.png");

                var profile = RiderProfile.Instance;
                profile.DebugGrant(2600, 650); // level 4
                profile.TryBuyUpgrade(UpgradeId.Engine);
                profile.TryBuyUpgrade(UpgradeId.InsulatedBox);
                profile.TryPaint(1);
                profile.DamageScooter(0.35f);
                flow.OpenGarage();
                yield return new WaitForSecondsRealtime(0.5f);
                Capture(ui, cam, "ui_garage.png");
                flow.CloseGarage();
                yield return null;
            }

            // City map with a route to the far pump.
            flow.OpenMap();
            yield return new WaitForSecondsRealtime(0.3f);
            var places = ui.CityMap.Places;
            for (int i = 0; i < places.Count; i++)
                if (places[i].name == "City Petrol North") ui.CityMap.NavigateTo(i);
            yield return new WaitForSecondsRealtime(0.4f);
            Capture(ui, cam, "ui_city_map.png");
            flow.CloseMap();
            yield return new WaitForSecondsRealtime(0.4f);
            Capture(ui, cam, "minimap_waypoint.png");
            Routing.GpsNavigator.Instance.ClearWaypoint();

            flow.Pause();
            yield return new WaitForSecondsRealtime(0.5f);
            Capture(ui, cam, "ui_pause.png");

            ui.OpenSettings(ui.Pause.Screen, ui.Pause.FirstButton);
            yield return new WaitForSecondsRealtime(0.5f);
            Capture(ui, cam, "ui_settings.png");
            ui.Settings.Close();

            ShiftManager.Instance.EndShiftNow();
            yield return new WaitForSecondsRealtime(3.4f); // rows roll in
            Capture(ui, cam, "ui_summary.png");

            Assert.IsTrue(File.Exists(Path.Combine(folder, "ui_summary.png")));
        }

        /// <summary>Draws the scene and the UI into a texture (the overlay canvas is switched to the camera just for the shot).</summary>
        internal static void Capture(GameUI ui, Camera cam, string file)
        {
            const int w = 1920, h = 1080;
            var canvas = ui.Canvas;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;

            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(folder, file), ImageConversion.EncodeToPNG(tex));

            RenderTexture.active = previous;
            cam.targetTexture = null;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
        }
    }
}
