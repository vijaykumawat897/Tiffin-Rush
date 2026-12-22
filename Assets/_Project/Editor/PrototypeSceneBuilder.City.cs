using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Traffic;
using TiffinRush.World;

namespace TiffinRush.EditorTools
{
    /// <summary>
    /// Cities built from map data (city files made by Tools/osm2city.js). The scene keeps the
    /// road graph, restaurants, customers, pumps, the garage and parked cars; the roads and
    /// buildings themselves are generated at load time by CityGenerator.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        public const string JaipurScenePath = Root + "/Scenes/Jaipur.unity";
        const string JaipurCityFile = Root + "/Cities/Jaipur.json";

        static readonly string[] JaipurRestaurants =
        {
            "Rajputana Rasoi",
            "Pink City Chaat Bhandar",
            "Dal Baati Darbar",
            "Mirchi Bada Corner",
            "Marwar Thali House",
            "Shree Kachori Wala",
            "Hawa Momo Point",
            "Royal Biryani Mahal"
        };

        static readonly string[] JaipurColonies =
        {
            "Shanti Nagar", "Gulab Vihar", "Shiv Colony", "Saraswati Nagar", "Krishna Enclave",
            "Govind Puri", "Mahaveer Nagar", "Vishnu Vihar", "Laxmi Colony", "Ganesh Nagar"
        };

        static readonly string[] JaipurApartments =
        {
            "Aravali Heights", "Sun Residency", "Pink Pearl Apartments", "Royal Greens", "Kesar Towers"
        };

        static readonly Color[] JaipurWalls =
        {
            new Color(0.88f, 0.58f, 0.50f), // pink sandstone
            new Color(0.80f, 0.45f, 0.34f), // terracotta
            new Color(0.87f, 0.72f, 0.52f), // sandstone
            new Color(0.95f, 0.89f, 0.76f), // cream
            new Color(0.93f, 0.66f, 0.60f), // salmon pink
            new Color(0.90f, 0.70f, 0.36f), // ochre
            new Color(0.95f, 0.95f, 0.92f), // white
            new Color(0.70f, 0.82f, 0.88f)  // pale blue
        };

        [MenuItem("Tiffin Rush/Build All Cities", priority = 2)]
        public static void BuildAllFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAllCities();
        }

        [MenuItem("Tiffin Rush/Open Jaipur Scene", priority = 3)]
        public static void OpenJaipurFromMenu()
        {
            if (!System.IO.File.Exists(JaipurScenePath)) BuildJaipur();
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(JaipurScenePath);
        }

        public static void BuildAllCities()
        {
            Build();
            BuildJaipur();
        }

        public static void BuildJaipur() =>
            BuildMapCity(JaipurCityFile, JaipurScenePath, 4321, JaipurRestaurants);

        /// <summary>Every city scene that exists goes into the build, the grid town first (it boots the game).</summary>
        static void SetBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            foreach (var path in new[] { ScenePath, JaipurScenePath })
                if (System.IO.File.Exists(path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void BuildMapCity(string cityPath, string scenePath, int seed, string[] restaurantNames)
        {
            rng = new System.Random(seed);
            materials.Clear();
            EnsureFolders();
            CurbHeight = 0f;

            var cityText = AssetDatabase.LoadAssetAtPath<TextAsset>(cityPath);
            if (!cityText) { Debug.LogError($"[TiffinRush] City file missing: {cityPath}"); return; }
            var layout = CityLayout.FromJson(cityText.text);
            float size = layout.Size;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupLighting();
            RenderSettings.fogStartDistance = 180f;
            RenderSettings.fogEndDistance = 700f;

            var town = new GameObject("Town").transform;
            Box("Ground", town, new Vector3(size / 2f, -0.5f, size / 2f), new Vector3(size + 40f, 1f, size + 40f), Mat("Plot Ground", new Color(0.74f, 0.66f, 0.52f)));
            Box("Outer Grass", town, new Vector3(size / 2f, -0.52f, size / 2f), new Vector3(size + 2400f, 1f, size + 2400f), Mat("Grass", new Color(0.35f, 0.55f, 0.28f)), collider: false);
            var roads = town.gameObject.AddComponent<RoadNetwork>();
            foreach (var n in layout.Nodes) roads.nodes.Add(new Vector3(n.x, 0f, n.y));
            foreach (var e in layout.File.edges) { roads.edges.Add(new Vector2Int(e.a, e.b)); roads.widths.Add(e.width); }
            roads.dividerGaps.AddRange(layout.DividerGaps);
            var signalNodes = layout.HasMarkers ? layout.MarkedSignals : MapSignalNodes(roads);
            BuildSignals(roads, signalNodes, 7f);
            WriteMarkers(layout, signalNodes);
            var concrete = Mat("Concrete Wall", new Color(0.55f, 0.55f, 0.55f));
            const float wallH = 1.5f;
            Box("Wall W", town, new Vector3(-0.5f, wallH / 2f, size / 2f), new Vector3(1f, wallH, size + 2f), concrete);
            Box("Wall E", town, new Vector3(size + 0.5f, wallH / 2f, size / 2f), new Vector3(1f, wallH, size + 2f), concrete);
            Box("Wall S", town, new Vector3(size / 2f, wallH / 2f, -0.5f), new Vector3(size + 2f, wallH, 1f), concrete);
            Box("Wall N", town, new Vector3(size / 2f, wallH / 2f, size + 0.5f), new Vector3(size + 2f, wallH, 1f), concrete);
            SetStaticRecursive(town.gameObject);

            // ---- landmarks: chosen once, then read back from Cities/<name>.places.json in every build
            var places = LoadPlaces(cityPath);
            if (places == null) { places = ChoosePlaces(layout, size, restaurantNames); SavePlaces(cityPath, places); }

            var keepClear = new List<Vector3>();
            void Reserve(RoadSpot s, float forward, float radius)
            {
                Vector3 c = s.At(s.halfWidth + forward);
                keepClear.Add(new Vector3(c.x, c.z, radius));
            }
            Vector3 SpotPos(RoadSpot s) => s.At(s.halfWidth - 1f); // the point (and its trigger) sits at the road's edge

            // Home: every shift starts here.
            var homeSpot = places.home.ToSpot();
            BuildHomeAt(SpotPos(homeSpot), homeSpot.Facing, withHouse: true);
            Reserve(homeSpot, 6f, 7f);
            HomeSpawn(homeSpot, out var spawn, out var spawnRot);

            if (places.garage != null)
            {
                var g = places.garage.ToSpot();
                BuildGarageAt(SpotPos(g), g.Facing);
                Reserve(g, 5f, 10f);
            }

            var pointsParent = new GameObject("Delivery Points").transform;
            var orange = Mat("Beacon Restaurant", new Color(1f, 0.55f, 0.1f), unlit: true);
            var green = Mat("Beacon Customer", new Color(0.25f, 0.95f, 0.45f), unlit: true);
            int placed = 0;
            foreach (var r in places.restaurants)
            {
                var s = r.spot.ToSpot();
                var point = MakePoint(pointsParent, DeliveryPointKind.Restaurant, r.name, SpotPos(s), s.Facing, orange);
                BuildRestaurantSign(point.transform, r.name, 0);
                Reserve(s, 2.5f, 4.5f);
                placed++;
            }

            var fuelParent = new GameObject("Fuel Stations").transform;
            int pumps = 0;
            foreach (var p in places.pumps)
            {
                var s = p.spot.ToSpot();
                BuildFuelStationAt(fuelParent, SpotPos(s), s.Facing, p.name);
                Reserve(s, 3f, 8.5f);
                pumps++;
            }

            int customers = 0;
            foreach (var c in places.customers)
            {
                var s = c.spot.ToSpot();
                MakePoint(pointsParent, DeliveryPointKind.Customer, c.name, SpotPos(s), s.Facing, green);
                customers++;
            }

            BuildParkedCars(town, places.parked);

            // ---- the generator that fills in roads and buildings at load time
            var generator = town.gameObject.AddComponent<CityGenerator>();
            generator.cityFile = cityText;
            generator.seed = seed;
            generator.keepClear = keepClear;
            generator.asphalt = Mat("Asphalt", new Color(0.22f, 0.22f, 0.24f));
            generator.footpath = Mat("Sidewalk", new Color(0.68f, 0.66f, 0.62f));
            generator.roadPaint = Mat("Road Paint", new Color(0.95f, 0.95f, 0.90f));
            generator.waterTank = Mat("Water Tank", new Color(0.12f, 0.12f, 0.12f));
            generator.dividerKerb = Mat("Divider Kerb", new Color(0.86f, 0.80f, 0.22f));
            generator.dividerTop = Mat("Divider Planting", new Color(0.30f, 0.50f, 0.22f));
            var walls = new Material[JaipurWalls.Length];
            for (int i = 0; i < walls.Length; i++) walls[i] = Mat($"Jaipur Wall {i}", JaipurWalls[i]);
            generator.walls = walls;
            generator.awnings = new[]
            {
                Mat("Awning 0", new Color(0.90f, 0.20f, 0.20f)), Mat("Awning 1", new Color(0.15f, 0.55f, 0.85f)),
                Mat("Awning 2", new Color(0.98f, 0.70f, 0.10f)), Mat("Awning 3", new Color(0.20f, 0.65f, 0.35f))
            };

            // Menu camera: steep enough that the edge of the map never shows on the horizon.
            BuildPlayerAndSystems(spawn, spawnRot, new Vector3(size / 2f, 0f, size / 2f), size * 0.18f, 240f);
            var traffic = Object.FindFirstObjectByType<TrafficManager>();
            if (traffic) traffic.vehicleCount = 45;
            var people = Object.FindFirstObjectByType<PedestrianManager>();
            if (people)
            {
                people.count = 80;
                people.footpathWidth = CityLayout.FootpathWidth;
                people.kerbRadius = CityGenerator.KerbRadius;
                people.footpathColliderName = ""; // every road has footpaths both sides
            }

            EditorSceneManager.SaveScene(scene, scenePath);
            SetBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[TiffinRush] {layout.File.name} scene built: {scenePath} ({placed} restaurants, {pumps} pumps, {customers} customers, {signalNodes.Count} signals).");
        }

        /// <summary>
        /// First build of a city: picks the roadside spots for every landmark (same rules and
        /// random order as before, so the city keeps the layout riders already know).
        /// </summary>
        static CityPlaces ChoosePlaces(CityLayout layout, float size, string[] restaurantNames)
        {
            var places = new CityPlaces();
            // The old start point: at the kerb of the main road nearest the middle of town.
            Vector2 middle = new Vector2(size / 2f, size / 2f);
            int spawnEdge = -1;
            float best = float.MaxValue;
            for (int e = 0; e < layout.File.edges.Length; e++)
            {
                if (!layout.IsWide(e) || layout.EdgeLength(e) < 40f) continue;
                var ed = layout.File.edges[e];
                float d = Vector2.Distance((layout.Nodes[ed.a] + layout.Nodes[ed.b]) / 2f, middle);
                if (d < best) { best = d; spawnEdge = e; }
            }
            if (spawnEdge < 0) spawnEdge = 0;
            var se = layout.File.edges[spawnEdge];
            Vector2 sa = layout.Nodes[se.a], sb = layout.Nodes[se.b], sdir = (sb - sa).normalized;
            Vector2 spawn2 = (sa + sb) / 2f + new Vector2(-sdir.y, sdir.x) * (se.width * 0.5f - 1f);
            var spawn = new Vector3(spawn2.x, 0.05f, spawn2.y);

            var used = new List<Vector3>();
            bool FarFrom(Vector3 p, float distance) => !used.Exists(u => Vector3.Distance(u, p) < distance);
            List<RoadSpot> Shuffled(List<RoadSpot> list)
            {
                for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
                return list;
            }
            Vector3 SpotPos(RoadSpot s) => s.At(s.halfWidth - 1f);

            // Garage: the nearest roomy spot to the start, so new riders find it.
            var garageSpots = layout.Spots(4f, 13f, 7f);
            garageSpots.Sort((x, y) => Vector3.Distance(x.At(0f), spawn).CompareTo(Vector3.Distance(y.At(0f), spawn)));
            foreach (var s in garageSpots)
            {
                if (Vector3.Distance(s.At(0f), spawn) < 15f) continue;
                places.garage = PlaceSpot.From(s);
                used.Add(SpotPos(s));
                break;
            }

            // Planned places (from the layout planner): each on the roadside spot whose plot is
            // nearest the point marked, keeping clear of places already placed.
            NamedSpot Planned(CityPlace p, List<RoadSpot> spots)
            {
                var target = new Vector3(p.x, 0f, p.z);
                RoadSpot best = default; float bestD = float.MaxValue;
                foreach (var s in spots)
                {
                    if (!FarFrom(SpotPos(s), 12f)) continue;
                    float d = Vector3.Distance(s.At(s.halfWidth + 6f), target);
                    if (d < bestD) { bestD = d; best = s; }
                }
                if (bestD == float.MaxValue) { Debug.LogWarning($"[TiffinRush] No roadside plot left for {p.name}: left out."); return null; }
                if (bestD > 30f) Debug.LogWarning($"[TiffinRush] {p.name} stands {bestD:0} m from where it was planned: no plot with room nearer.");
                used.Add(SpotPos(best));
                return new NamedSpot { name = p.name, spot = PlaceSpot.From(best) };
            }
            if (layout.File.restaurants != null && layout.File.restaurants.Length > 0)
            {
                var plannedSpots = layout.Spots(6f, 6f, 3.5f);
                var list = new List<NamedSpot>();
                foreach (var p in layout.File.restaurants) { var n = Planned(p, plannedSpots); if (n != null) list.Add(n); }
                places.restaurants = list.ToArray();
            }
            if (layout.File.pumps != null && layout.File.pumps.Length > 0)
            {
                var plannedSpots = layout.Spots(5f, 10f, 6f);
                var list = new List<NamedSpot>();
                foreach (var p in layout.File.pumps) { var n = Planned(p, plannedSpots); if (n != null) list.Add(n); }
                places.pumps = list.ToArray();
            }

            // Restaurants: main roads first, spread out.
            var restaurants = new List<NamedSpot>();
            var restaurantSpots = Shuffled(layout.Spots(6f, 6f, 3.5f, layout.IsWide));
            restaurantSpots.AddRange(Shuffled(layout.Spots(6f, 6f, 3.5f, e => !layout.IsWide(e))));
            foreach (float spacing in new[] { 220f, 150f, 90f })
            foreach (var s in restaurantSpots)
            {
                if (places.restaurants != null || restaurants.Count >= restaurantNames.Length) break;
                var pos = SpotPos(s);
                if (!FarFrom(pos, spacing)) continue;
                restaurants.Add(new NamedSpot { name = restaurantNames[restaurants.Count], spot = PlaceSpot.From(s) });
                used.Add(pos);
            }
            if (places.restaurants == null) places.restaurants = restaurants.ToArray();

            // Fuel stations: three, far apart, named for the part of town they are in.
            var pumps = new List<NamedSpot>();
            var pumpPositions = new List<Vector3>();
            var fuelSpots = Shuffled(layout.Spots(5f, 10f, 6f, layout.IsWide));
            fuelSpots.AddRange(Shuffled(layout.Spots(5f, 10f, 6f, e => !layout.IsWide(e))));
            string[] brands = { "Sunrise Fuels", "City Petrol", "Sunrise Fuels" };
            var fuelNames = new HashSet<string>();
            foreach (float spacing in new[] { 380f, 260f, 150f })
            foreach (var s in fuelSpots)
            {
                if (places.pumps != null || pumps.Count >= brands.Length) break;
                var pos = SpotPos(s);
                if (!FarFrom(pos, 40f)) continue;
                if (pumpPositions.Exists(o => Vector3.Distance(o, pos) < spacing)) continue;
                string name = $"{brands[pumps.Count]} {Quarter(pos, size)}";
                if (!fuelNames.Add(name)) continue;
                pumps.Add(new NamedSpot { name = name, spot = PlaceSpot.From(s) });
                pumpPositions.Add(pos);
                used.Add(pos);
            }
            if (places.pumps == null) places.pumps = pumps.ToArray();

            // Customers: homes and offices down the colony lanes.
            var customers = new List<NamedSpot>();
            var customerSpots = Shuffled(layout.Spots(7f, 4f, 2f, e => !layout.IsWide(e)));
            const int customerCount = 40;
            foreach (var s in customerSpots)
            {
                if (customers.Count >= customerCount) break;
                var pos = SpotPos(s);
                if (!FarFrom(pos, 30f)) continue;
                customers.Add(new NamedSpot { name = JaipurAddress(layout.AreaAt(new Vector2(pos.x, pos.z))), spot = PlaceSpot.From(s) });
                used.Add(pos);
            }
            places.customers = customers.ToArray();

            // Home: a house down a colony lane near the old start point, with room for the house.
            var homeSpots = layout.Spots(8f, 12f, 4.5f, e => !layout.IsWide(e));
            homeSpots.Sort((x, y) => Vector3.Distance(x.At(0f), spawn).CompareTo(Vector3.Distance(y.At(0f), spawn)));
            foreach (var s in homeSpots)
            {
                if (!FarFrom(SpotPos(s), 25f)) continue;
                places.home = PlaceSpot.From(s);
                used.Add(SpotPos(s));
                break;
            }
            if (places.home == null) places.home = PlaceSpot.From(layout.Spots(4f, 1f, 1f)[0]);

            HomeSpawn(places.home.ToSpot(), out var homeSpawn, out _);
            places.parked = ChooseParkedCars(layout, used, homeSpawn).ToArray();
            return places;
        }

        static string Quarter(Vector3 p, float size)
        {
            float dx = p.x - size / 2f, dz = p.z - size / 2f;
            return Mathf.Abs(dx) > Mathf.Abs(dz) ? (dx > 0f ? "East" : "West") : (dz > 0f ? "North" : "South");
        }

        /// <summary>A customer's address in the named area it stands in (from the road picker), else a made-up colony.</summary>
        static string JaipurAddress(string area)
        {
            int kind = rng.Next(3);
            string colony = JaipurColonies[rng.Next(JaipurColonies.Length)];
            if (!string.IsNullOrEmpty(area)) colony = area;
            return kind switch
            {
                0 => $"House {rng.Next(2, 240)}, {colony}",
                1 => $"Plot {rng.Next(1, 120)}-{(char)('A' + rng.Next(4))}, {colony}",
                _ => $"Flat {rng.Next(1, 9)}0{rng.Next(1, 6)}, {JaipurApartments[rng.Next(JaipurApartments.Length)]}" + (string.IsNullOrEmpty(area) ? "" : $", {area}")
            };
        }
    }
}
