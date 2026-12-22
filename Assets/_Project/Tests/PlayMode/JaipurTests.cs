using System.Collections;
using System.Collections.Generic;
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
using TiffinRush.World;

namespace TiffinRush.Tests
{
    /// <summary>The Jaipur city (built from OpenStreetMap roads) and switching between cities.</summary>
    public class JaipurTests
    {
        [SetUp]
        public void SetUp()
        {
            PedestrianManager.CountOverride = 0; // empty footpaths: PedestrianTests covers people
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "jaipur_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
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
            SceneManager.LoadScene("Jaipur");
            yield return null;
            yield return null;
        }

        static bool HitsBuilding(Vector3 centre, Vector3 halfExtents, Quaternion rotation)
        {
            foreach (var c in Physics.OverlapBox(centre, halfExtents, rotation, ~0, QueryTriggerInteraction.Ignore))
                if (c.name == "Building") return true;
            return false;
        }

        [UnityTest]
        public IEnumerator City_HasRoadsBuildingsAndPlaces()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var generator = Object.FindFirstObjectByType<CityGenerator>();
            Assert.IsNotNull(generator);
            Assert.Greater(generator.BuildingCount, 1000, "Plenty of buildings line the roads");
            Assert.Greater(RoadNetwork.Instance.nodes.Count, 250);

            var points = Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None);
            int restaurants = 0, customers = 0;
            foreach (var p in points) { if (p.kind == DeliveryPointKind.Restaurant) restaurants++; else customers++; }
            var city = generator.Layout.File;
            Assert.AreEqual(city.restaurants != null ? city.restaurants.Length : 8, restaurants, "Every planned restaurant is built");
            Assert.GreaterOrEqual(customers, 30);
            Assert.AreEqual(city.pumps != null ? city.pumps.Length : 3, FuelStation.All.Count, "Every planned fuel station is built");
            Assert.IsNotNull(GarageZone.Instance);
            Assert.IsNotNull(HomeZone.Instance, "The rider has a home");
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            Assert.Less(Vector3.Distance(scooter.transform.position, HomeZone.Instance.transform.position), 8f, "Shifts start at home");

            // The landmarks stand where the saved places file says, so every build is the same city.
            var file = System.IO.File.ReadAllText("Assets/_Project/Cities/Jaipur.places.json");
            foreach (var p in points)
                if (p.kind == DeliveryPointKind.Restaurant)
                    StringAssert.Contains($"\"name\": \"{p.displayName}\"", file, $"{p.displayName} comes from the places file");
        }

        [UnityTest]
        public IEnumerator EveryPlace_IsOnARoad_Reachable_AndClearOfBuildings()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var roads = RoadNetwork.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var start = scooter.transform.position;
            Assert.IsFalse(HitsBuilding(start + Vector3.up, new Vector3(0.6f, 0.8f, 1.2f), scooter.transform.rotation), "The start point is clear");

            var places = new List<(string name, Transform t)>();
            foreach (var p in Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None)) places.Add((p.displayName, p.transform));
            foreach (var f in FuelStation.All) places.Add((f.displayName, f.transform));
            places.Add(("Rush Garage", GarageZone.Instance.transform));
            places.Add(("Home", HomeZone.Instance.transform));

            var route = new List<Vector3>();
            foreach (var (name, t) in places)
            {
                RoutePlanner.NearestOnGraph(roads.nodes, roads.edges, t.position, out int edge, out Vector3 onRoad);
                float reach = Mathf.Max(6f, roads.WidthOf(edge) * 0.5f + 3f); // from the centre line to the footpath's edge
                Assert.Less(Vector3.Distance(onRoad, t.position), reach, $"{name} is by a road");
                Assert.GreaterOrEqual(roads.Plan(start, t.position, route), 0f, $"{name} can be reached from the start");
                Assert.IsFalse(HitsBuilding(t.position + Vector3.up, new Vector3(1.5f, 0.8f, 1.5f), t.rotation), $"{name} is not inside a building");
            }
        }

        [UnityTest]
        public IEnumerator Signals_AtMainJunctions_PolesClearOfBuildings()
        {
            yield return Load();
            yield return null;
            Assert.GreaterOrEqual(TiffinRush.Traffic.TrafficSignal.All.Count, 4, "Main-road junctions get traffic lights");
            foreach (var s in TiffinRush.Traffic.TrafficSignal.All)
            {
                Assert.GreaterOrEqual(s.GroupCount, 2, $"Signal {s.node} has at least two phases");
                float widest = 0f;
                foreach (float h in s.halfWidths) widest = Mathf.Max(widest, h * 2f);
                Assert.GreaterOrEqual(widest, 9f, $"Signal {s.node}: colony-lane junctions get no lights");
                var roads = TiffinRush.Routing.RoadNetwork.Instance;
                if (widest >= TiffinRush.Routing.RoadNetwork.DividedWidth && roads.Rules != null)
                    Assert.IsFalse(roads.Rules.DividerThrough(s.node), $"Signal {s.node} is on a divided road with no gap");
                foreach (Transform arm in s.transform)
                {
                    if (!arm.name.StartsWith("Approach")) continue;
                    Assert.IsFalse(HitsBuilding(arm.position + Vector3.up * 1.5f, new Vector3(0.2f, 1.2f, 0.2f), arm.rotation),
                        $"Signal pole {s.node}/{arm.name} stands inside a building");
                }
            }
        }

        [UnityTest]
        public IEnumerator Traffic_NeverGridlocks_OverFiveMinutes()
        {
            yield return Load();
            var scooterRb = Object.FindFirstObjectByType<ScooterController>().GetComponent<Rigidbody>();
            scooterRb.isKinematic = true;
            scooterRb.position = new Vector3(0f, -60f, 0f);
            var traffic = TrafficManager.Instance;
            Assert.Greater(traffic.Cars.Count, 30, "The city has busy roads");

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
                            if (c.StoppedFor > 3f) report.AppendLine("  " + c.DebugState + " at " + c.transform.position);
                    }
            }
            Time.timeScale = 1f;
            if (report.Length > 0) Debug.Log("[Traffic] " + report);
            Assert.Less(worst, 25f, report.ToString());
        }

        [UnityTest]
        public IEnumerator Roads_HaveLanesCentreLinesAndDividers()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var roads = RoadNetwork.Instance;
            Assert.AreEqual(roads.edges.Count, roads.widths.Count, "Every road knows its width");
            int lanes = 0, twoLane = 0, divided = 0;
            foreach (float w in roads.widths) { if (w >= RoadNetwork.DividedWidth) divided++; else if (w >= 9f) twoLane++; else lanes++; }
            Assert.Greater(lanes, 0, "Colony lanes");
            Assert.Greater(twoLane, 0, "Roads with a centre line");
            Assert.Greater(divided, 0, "Divided roads");

            var generator = Object.FindFirstObjectByType<CityGenerator>();
            Mesh MeshOf(string name) => generator.transform.Find("Generated City/" + name).GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(MeshOf("Road Markings").vertexCount, 0, "Centre lines are painted");
            Assert.Greater(MeshOf("Dividers").vertexCount, 0, "Dividers are built");

            // Dividers sit only on divided roads, and open at junctions with main roads and at
            // U-turn gaps; they run on past colony lanes.
            var rules = roads.Rules;
            Assert.IsNotNull(rules);
            Assert.AreEqual(generator.Layout.DividerGaps.Count, roads.dividerGaps.Count, "Every divider gap marked in the road picker is open");
            Assert.Greater(roads.dividerGaps.Count, 0);

            // Every road is properly joined: crossings are junctions, no road ends inside another
            // without joining it, and nothing (with its footpath) reaches past the boundary wall.
            var nodes2 = new List<Vector2>();
            foreach (var n in roads.nodes) nodes2.Add(new Vector2(n.x, n.z));
            float size = generator.Layout.Size;
            var used = new bool[nodes2.Count];
            var ends = new int[nodes2.Count];
            foreach (var e in roads.edges) { used[e.x] = true; used[e.y] = true; ends[e.x]++; ends[e.y]++; }
            float Cross(Vector2 o, Vector2 p, Vector2 q) => (p.x - o.x) * (q.y - o.y) - (p.y - o.y) * (q.x - o.x);
            for (int i = 0; i < roads.edges.Count; i++)
            {
                var e = roads.edges[i];
                float reach = roads.widths[i] * 0.5f + CityLayout.FootpathWidth;
                foreach (int n in new[] { e.x, e.y })
                {
                    var p = nodes2[n];
                    Assert.GreaterOrEqual(Mathf.Min(Mathf.Min(p.x, p.y), Mathf.Min(size - p.x, size - p.y)), reach, $"Road at {p} stays inside the wall");
                }
                for (int j = i + 1; j < roads.edges.Count; j++)
                {
                    var f = roads.edges[j];
                    if (f.x == e.x || f.x == e.y || f.y == e.x || f.y == e.y) continue;
                    Vector2 a = nodes2[e.x], b = nodes2[e.y], c = nodes2[f.x], d = nodes2[f.y];
                    bool crosses = Cross(a, b, c) * Cross(a, b, d) < 0f && Cross(c, d, a) * Cross(c, d, b) < 0f;
                    Assert.IsFalse(crosses, $"Roads crossing near {a} meet at a junction");
                }
                for (int n = 0; n < nodes2.Count; n++)
                {
                    if (n == e.x || n == e.y || !used[n]) continue;
                    Vector2 a = nodes2[e.x], ab = nodes2[e.y] - a;
                    float t = Vector2.Dot(nodes2[n] - a, ab) / ab.sqrMagnitude;
                    if (t <= 0.02f || t >= 0.98f) continue;
                    float off = Vector2.Distance(a + ab * t, nodes2[n]);
                    Assert.GreaterOrEqual(off, roads.widths[i] * 0.5f + 1f, $"The road ending at {nodes2[n]} joins the road beside it");
                    // A lane that dead-ends just short of a road should join it instead.
                    var q = nodes2[n];
                    bool byWall = Mathf.Min(Mathf.Min(q.x, q.y), Mathf.Min(size - q.x, size - q.y)) < 13f; // runs to the wall
                    if (ends[n] == 1 && !byWall)
                        Assert.GreaterOrEqual(off, roads.widths[i] * 0.5f + 6f, $"The lane ending at {nodes2[n]} stops just short of a road");
                }
            }
            var degree = new int[roads.nodes.Count];
            foreach (var e in roads.edges) { degree[e.x]++; degree[e.y]++; }
            bool mainJunction = false;
            for (int n = 0; n < roads.nodes.Count; n++) if (degree[n] >= 3 && !rules.DividerThrough(n)) mainJunction = true;
            Assert.IsTrue(mainJunction, "Some junctions open the divider");
            var dividers = generator.transform.Find("Generated City/Divider Colliders");
            Assert.Greater(dividers.childCount, 0);
            foreach (Transform d in dividers)
            {
                RoutePlanner.NearestOnGraph(roads.nodes, roads.edges, d.position, out int edge, out Vector3 onRoad);
                Assert.Less(Vector3.Distance(onRoad, new Vector3(d.position.x, 0f, d.position.z)), 0.5f, "A divider runs down a road's middle");
                for (int n = 0; n < roads.nodes.Count; n++)
                {
                    if (rules.DividerThrough(n) || (degree[n] < 3 && !rules.IsGap(n))) continue;
                    var box = d.GetComponent<BoxCollider>();
                    Vector3 local = d.InverseTransformPoint(roads.nodes[n] + Vector3.up * 0.6f);
                    Vector3 h = box.size * 0.5f;
                    bool inside = Mathf.Abs(local.x) < h.x + 2f && Mathf.Abs(local.z) < h.z + 2f;
                    Assert.IsFalse(inside, $"The divider at {d.position} leaves junction or gap {n} open");
                }
            }
        }

        [UnityTest]
        public IEnumerator Traffic_KeepsClearOfDividers()
        {
            yield return Load();
            var scooterRb = Object.FindFirstObjectByType<ScooterController>().GetComponent<Rigidbody>();
            scooterRb.isKinematic = true;
            scooterRb.position = new Vector3(0f, -60f, 0f);
            var traffic = TrafficManager.Instance;
            Time.timeScale = 10f;
            float simulated = 0f;
            string touch = null;
            while (simulated < 90f && touch == null)
            {
                yield return new WaitForFixedUpdate();
                simulated += Time.fixedDeltaTime;
                foreach (var car in traffic.Cars)
                {
                    var t = car.transform;
                    foreach (var c in Physics.OverlapBox(t.position + Vector3.up * 0.5f, new Vector3(car.width * 0.5f, 0.3f, car.length * 0.5f), t.rotation, ~0, QueryTriggerInteraction.Ignore))
                        if (c.name == "Divider") { touch = $"{car.DebugState} touched the divider at {c.transform.position}"; break; }
                    if (touch != null) break;
                }
            }
            Time.timeScale = 1f;
            Assert.IsNull(touch, touch);
        }

        [UnityTest]
        public IEnumerator Orders_WorkInJaipur()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var deliveries = DeliveryManager.Instance;
            deliveries.offerTimeout = 999f;
            float wait = 0f;
            while (deliveries.CurrentState != DeliveryManager.State.OrderOffered && wait < 12f)
            {
                wait += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(DeliveryManager.State.OrderOffered, deliveries.CurrentState);
            deliveries.AcceptCurrentOffer();
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(GpsNavigator.Instance.HasRoute, "The GPS finds a road route in Jaipur");
        }

        [UnityTest]
        public IEnumerator PlannedPlaces_StandWhereTheyWerePlanned()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var file = Object.FindFirstObjectByType<CityGenerator>().Layout.File;
            Assume.That(file.restaurants != null && file.restaurants.Length > 0, "The Jaipur file has planned places");
            var points = Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None);
            foreach (var plan in file.restaurants)
            {
                var built = System.Array.Find(points, p => p.kind == DeliveryPointKind.Restaurant && p.displayName == plan.name);
                Assert.IsNotNull(built, plan.name + " is built");
                Assert.Less(Vector3.Distance(built.transform.position, new Vector3(plan.x, 0f, plan.z)), 30f, plan.name + " stands where it was planned");
            }
            foreach (var plan in file.pumps)
            {
                var built = FuelStation.All.Find(f => f.displayName == plan.name);
                Assert.IsNotNull(built, plan.name + " is built");
                Assert.Less(Vector3.Distance(built.transform.position, new Vector3(plan.x, 0f, plan.z)), 30f, plan.name + " stands where it was planned");
            }
        }

        [UnityTest]
        public IEnumerator Names_InCustomerAddresses_AndOnTheMap()
        {
            TrafficManager.CountOverride = 0;
            yield return Load();
            var layout = Object.FindFirstObjectByType<CityGenerator>().Layout;
            Assume.That(layout.HasNames, "The Jaipur file carries names from the road picker");

            // Every customer standing in a named area has that area in its address.
            int inArea = 0;
            foreach (var p in Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None))
            {
                if (p.kind != DeliveryPointKind.Customer) continue;
                string area = layout.AreaAt(new Vector2(p.transform.position.x, p.transform.position.z));
                if (area == null) continue;
                inArea++;
                StringAssert.EndsWith(", " + area, p.displayName, "Address names its area");
            }
            Assert.Greater(inArea, 20, "Most customers live in a named area");

            // The map labels areas in the whole-city view and roads once zoomed in.
            GameFlow.Instance.OpenMap();
            yield return new WaitForSecondsRealtime(0.3f);
            int Shown(string name)
            {
                int n = 0;
                foreach (var t in Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None))
                    if (t.name == name && t.gameObject.activeInHierarchy) n++;
                return n;
            }
            Assert.Greater(Shown("Area Name"), layout.AreaLabels().Count / 2, "Most area names fit on the whole-city map");
            int roadsFar = Shown("Road Name");
            Assert.Greater(roadsFar, 0, "Some road names show on the whole-city map");
            GameFlow.Instance.CloseMap();
        }

        [UnityTest]
        public IEnumerator CitySwitch_LoadsTheOtherCity_AndKeepsProgress()
        {
            TrafficManager.CountOverride = 0;
            GameFlow.StartOnMainMenuOverride = true;
            SceneManager.LoadScene("Prototype");
            yield return null;
            yield return null;
            RiderProfile.Instance.AddMoney(777);
            int money = RiderProfile.Instance.Money;

            GameFlow.Instance.SwitchCity(CityCatalog.IndexOf("jaipur"));
            yield return null;
            yield return null;
            Assert.AreEqual("Jaipur", SceneManager.GetActiveScene().name);
            Assert.AreEqual("Jaipur", CityCatalog.Current.name);
            Assert.AreEqual(GameState.MainMenu, GameFlow.Instance.State, "Switching keeps you on the menu");
            Assert.AreEqual(money, RiderProfile.Instance.Money, "Money comes along");
            Assert.AreEqual("jaipur", GameSettings.City, "The choice is remembered");

            GameFlow.Instance.SwitchCity(CityCatalog.IndexOf("rushtown"));
            yield return null;
            yield return null;
            Assert.AreEqual("Prototype", SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator Capture_JaipurScreens()
        {
            GameFlow.StartOnMainMenuOverride = true;
            yield return Load();
            yield return new WaitForSecondsRealtime(1.5f);
            var ui = GameUI.Instance;
            var cam = Camera.main;
            ui.MainMenu.Refresh();
            UIScreenshotTests.Capture(ui, cam, "jaipur_menu.png");

            GameFlow.Instance.Continue();
            yield return new WaitForSeconds(2.5f);
            UIScreenshotTests.Capture(ui, cam, "jaipur_street.png");

            GameFlow.Instance.OpenMap();
            yield return new WaitForSecondsRealtime(0.4f);
            var map = ui.CityMap;
            UIScreenshotTests.Capture(ui, cam, "jaipur_city_map.png"); // default: the whole city
            map.ToggleHelpForTests();
            map.Tick();
            Assert.IsTrue(map.HelpVisible, "? shows the help card");
            UIScreenshotTests.Capture(ui, cam, "jaipur_city_map_help.png");
            map.ToggleHelpForTests();
            map.Tick();
            Assert.IsFalse(map.HelpVisible);
            map.DropPin(map.ToMap(map.Places[0].position)); // long press on the first restaurant
            yield return new WaitForSecondsRealtime(0.2f);
            UIScreenshotTests.Capture(ui, cam, "jaipur_city_map_pin.png");
            map.StartNavigation();
            for (int i = 0; i < 12; i++) map.ZoomBy(-1f, Vector2.zero);
            yield return new WaitForSecondsRealtime(0.3f);
            UIScreenshotTests.Capture(ui, cam, "jaipur_city_map_full.png");
            map.ClearRoute();
            GameFlow.Instance.CloseMap();
            yield return null;

            // Front of the house at the start of the shift.
            var home = HomeZone.Instance.transform;
            var shotCam = new GameObject("Home Shot").AddComponent<Camera>();
            shotCam.transform.position = home.position - home.forward * 9f + Vector3.up * 3.5f;
            shotCam.transform.LookAt(home.position + home.forward * 5f + Vector3.up * 2f);
            UIScreenshotTests.Capture(ui, shotCam, "jaipur_home.png");

            // A signalled junction as a rider sees it, waiting at the stop line.
            var signal = TiffinRush.Traffic.TrafficSignal.All[0];
            var roads = TiffinRush.Routing.RoadNetwork.Instance;
            Vector3 c = signal.transform.position, outward = (roads.nodes[signal.approaches[0]] - c);
            outward.y = 0f;
            outward.Normalize();
            Vector3 left = new Vector3(outward.z, 0f, -outward.x); // left of the incoming direction
            shotCam.transform.position = c + outward * (signal.StopAt(0) + 1.5f) + left * 2.5f + Vector3.up * 1.6f;
            shotCam.transform.LookAt(c - outward * 6f + Vector3.up * 1.5f);
            yield return null;
            UIScreenshotTests.Capture(ui, shotCam, "jaipur_signal.png");
            Object.Destroy(shotCam.gameObject);
            GameSettings.City = "rushtown";
        }
    }
}
