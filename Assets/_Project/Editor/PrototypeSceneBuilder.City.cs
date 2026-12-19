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
            var concrete = Mat("Concrete Wall", new Color(0.55f, 0.55f, 0.55f));
            const float wallH = 1.5f;
            Box("Wall W", town, new Vector3(-0.5f, wallH / 2f, size / 2f), new Vector3(1f, wallH, size + 2f), concrete);
            Box("Wall E", town, new Vector3(size + 0.5f, wallH / 2f, size / 2f), new Vector3(1f, wallH, size + 2f), concrete);
            Box("Wall S", town, new Vector3(size / 2f, wallH / 2f, -0.5f), new Vector3(size + 2f, wallH, 1f), concrete);
            Box("Wall N", town, new Vector3(size / 2f, wallH / 2f, size + 0.5f), new Vector3(size + 2f, wallH, 1f), concrete);
            SetStaticRecursive(town.gameObject);

            // ---- spawn: at the kerb of the main road nearest the middle of town (out of the traffic lane)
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
            var spawnRot = Quaternion.LookRotation(new Vector3(sdir.x, 0f, sdir.y));

            // ---- places by the road
            var keepClear = new List<Vector3>();
            var used = new List<Vector3>();
            bool FarFrom(Vector3 p, float distance) => !used.Exists(u => Vector3.Distance(u, p) < distance);
            void Reserve(RoadSpot s, float forward, float radius)
            {
                Vector3 c = s.At(s.halfWidth + forward);
                keepClear.Add(new Vector3(c.x, c.z, radius));
            }
            List<RoadSpot> Shuffled(List<RoadSpot> list)
            {
                for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
                return list;
            }
            float SpotIn(RoadSpot s) => s.halfWidth - 1f; // the point (and its trigger) sits at the road's edge

            // Garage: the nearest roomy spot to the start, so new riders find it.
            var garageSpots = layout.Spots(4f, 13f, 7f);
            garageSpots.Sort((x, y) => Vector3.Distance(x.At(0f), spawn).CompareTo(Vector3.Distance(y.At(0f), spawn)));
            foreach (var s in garageSpots)
            {
                if (Vector3.Distance(s.At(0f), spawn) < 15f) continue;
                var pos = s.At(SpotIn(s));
                BuildGarageAt(pos, s.Facing);
                Reserve(s, 5f, 10f);
                used.Add(pos);
                break;
            }

            var pointsParent = new GameObject("Delivery Points").transform;
            var orange = Mat("Beacon Restaurant", new Color(1f, 0.55f, 0.1f), unlit: true);
            var green = Mat("Beacon Customer", new Color(0.25f, 0.95f, 0.45f), unlit: true);

            // Restaurants: main roads first, spread out.
            var restaurantSpots = Shuffled(layout.Spots(6f, 6f, 3.5f, layout.IsWide));
            restaurantSpots.AddRange(Shuffled(layout.Spots(6f, 6f, 3.5f, e => !layout.IsWide(e))));
            int placed = 0;
            foreach (float spacing in new[] { 220f, 150f, 90f })
            foreach (var s in restaurantSpots)
            {
                if (placed >= restaurantNames.Length) break;
                var pos = s.At(SpotIn(s));
                if (!FarFrom(pos, spacing)) continue;
                var point = MakePoint(pointsParent, DeliveryPointKind.Restaurant, restaurantNames[placed], pos, s.Facing, orange);
                BuildRestaurantSign(point.transform, restaurantNames[placed], 0);
                Reserve(s, 2.5f, 4.5f);
                used.Add(pos);
                placed++;
            }

            // Fuel stations: three, far apart, named for the part of town they are in.
            var fuelParent = new GameObject("Fuel Stations").transform;
            var fuelSpots = Shuffled(layout.Spots(5f, 10f, 6f, layout.IsWide));
            fuelSpots.AddRange(Shuffled(layout.Spots(5f, 10f, 6f, e => !layout.IsWide(e))));
            string[] brands = { "Sunrise Fuels", "City Petrol", "Sunrise Fuels" };
            var fuelNames = new HashSet<string>();
            int pumps = 0;
            foreach (float spacing in new[] { 380f, 260f, 150f })
            foreach (var s in fuelSpots)
            {
                if (pumps >= brands.Length) break;
                var pos = s.At(SpotIn(s));
                if (!FarFrom(pos, 40f)) continue;
                bool farFromPumps = true;
                foreach (Transform other in fuelParent)
                    if (Vector3.Distance(other.position, pos) < spacing) farFromPumps = false;
                if (!farFromPumps) continue;
                string name = $"{brands[pumps]} {Quarter(pos, size)}";
                if (!fuelNames.Add(name)) continue;
                BuildFuelStationAt(fuelParent, pos, s.Facing, name);
                Reserve(s, 3f, 8.5f);
                used.Add(pos);
                pumps++;
            }

            // Customers: homes and offices down the colony lanes.
            var customerSpots = Shuffled(layout.Spots(7f, 4f, 2f, e => !layout.IsWide(e)));
            int customers = 0;
            const int customerCount = 40;
            foreach (var s in customerSpots)
            {
                if (customers >= customerCount) break;
                var pos = s.At(SpotIn(s));
                if (!FarFrom(pos, 30f)) continue;
                MakePoint(pointsParent, DeliveryPointKind.Customer, JaipurAddress(), pos, s.Facing, green);
                used.Add(pos);
                customers++;
            }

            BuildParkedCarsAlongRoads(town, layout, used, spawn);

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

            EditorSceneManager.SaveScene(scene, scenePath);
            SetBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[TiffinRush] {layout.File.name} scene built: {scenePath} ({placed} restaurants, {pumps} pumps, {customers} customers).");
        }

        static string Quarter(Vector3 p, float size)
        {
            float dx = p.x - size / 2f, dz = p.z - size / 2f;
            return Mathf.Abs(dx) > Mathf.Abs(dz) ? (dx > 0f ? "East" : "West") : (dz > 0f ? "North" : "South");
        }

        static string JaipurAddress()
        {
            int kind = rng.Next(3);
            string colony = JaipurColonies[rng.Next(JaipurColonies.Length)];
            return kind switch
            {
                0 => $"House {rng.Next(2, 240)}, {colony}",
                1 => $"Plot {rng.Next(1, 120)}-{(char)('A' + rng.Next(4))}, {colony}",
                _ => $"Flat {rng.Next(1, 9)}0{rng.Next(1, 6)}, {JaipurApartments[rng.Next(JaipurApartments.Length)]}"
            };
        }

        /// <summary>Cars parked on the footpath edge, as they are in most Indian colonies (never in a lane).</summary>
        static void BuildParkedCarsAlongRoads(Transform town, CityLayout layout, List<Vector3> avoid, Vector3 spawn)
        {
            Color[] colors =
            {
                new Color(0.9f, 0.9f, 0.9f), new Color(0.15f, 0.15f, 0.18f), new Color(0.7f, 0.1f, 0.1f),
                new Color(0.2f, 0.35f, 0.7f), new Color(0.75f, 0.75f, 0.78f), new Color(0.95f, 0.8f, 0.1f)
            };
            var glass = Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f);
            var parent = new GameObject("Parked Cars").transform;
            parent.SetParent(town, false);
            var spots = layout.Spots(9f, 1f, 3f);
            for (int i = spots.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (spots[i], spots[j]) = (spots[j], spots[i]); }
            var taken = new List<Vector3>(avoid);
            int placed = 0;
            foreach (var s in spots)
            {
                if (placed >= 70) break;
                var pos = s.At(s.halfWidth + 1.1f);
                var flat = new Vector2(pos.x, pos.z);
                if (layout.RoadClearance(flat) < 0.9f) continue; // no other road under the car
                if (taken.Exists(a => Vector3.Distance(a, pos) < 9f)) continue;
                if (Vector3.Distance(pos, spawn) < 15f) continue;
                taken.Add(pos);

                var car = new GameObject("Parked Car").transform;
                car.SetParent(parent, false);
                car.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(s.along.x, 0f, s.along.y)));
                int c = rng.Next(colors.Length);
                var paint = Mat($"Car Paint {c}", colors[c], smoothness: 0.6f);
                Box("Body", car, new Vector3(0f, 0.65f, 0f), new Vector3(1.8f, 0.8f, 4.2f), paint);
                Box("Cabin", car, new Vector3(0f, 1.35f, -0.2f), new Vector3(1.6f, 0.6f, 2.2f), glass, collider: false);
                SetLayerRecursive(car.gameObject, VehiclesLayer);
                placed++;
            }
        }
    }
}
