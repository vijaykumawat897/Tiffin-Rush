using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TiffinRush.CameraSystem;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.UI;
using TiffinRush.Vehicle;

namespace TiffinRush.EditorTools
{
    /// <summary>
    /// Builds the grey-box prototype scene: a small grid town, restaurants, customer
    /// addresses, parked cars, the scooter with rider, camera and game systems.
    /// Menu: Tiffin Rush > Build Prototype Scene. Re-running it rebuilds the scene from scratch.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        public const string Root = "Assets/_Project";
        public const string ScenePath = Root + "/Scenes/Prototype.unity";
        const string MaterialDir = Root + "/Art/Materials";
        const string PrefabDir = Root + "/Prefabs";
        const string PhysicsDir = Root + "/Physics";

        // Town layout: Blocks x Blocks city blocks, separated by roads.
        const int Blocks = 6;
        const float BlockSize = 40f;
        const float Pitch = 50f;                        // block size + road width
        const float RoadWidth = Pitch - BlockSize;      // 10 m
        static float CurbHeight = 0.2f;                 // footpath height (0 in cities built from maps)

        static System.Random rng;
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        static readonly string[] RestaurantNames =
        {
            "Sharma Biryani House",
            "Annapurna Dosa Corner",
            "Punjab Tandoor Dhaba",
            "Lucky Momo Stall"
        };

        static readonly string[] CustomerAddresses =
        {
            "Flat 302, Tower B, Green Park Society",
            "House 14, Gali No. 3, Old Market",
            "Shop 7, Laxmi Cloth Emporium",
            "Flat 11, Sai Kripa Apartments",
            "House 52, Nehru Colony",
            "2nd Floor, Above Gupta Medical",
            "Flat 604, Sunrise Heights",
            "House 9, Temple Road",
            "Room 21, Boys Hostel Block A",
            "Flat 203, Shanti Niwas",
            "House 77, Rose Garden Lane",
            "Office 4, Mehta Chambers",
            "House 3, Behind Post Office",
            "Flat 1102, Skyline Towers",
            "House 18, Station Road"
        };

        // --------------------------------------------------------------------
        // Entry points
        // --------------------------------------------------------------------

        [MenuItem("Tiffin Rush/Build Prototype Scene", priority = 0)]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        [MenuItem("Tiffin Rush/Open Prototype Scene", priority = 1)]
        public static void OpenFromMenu()
        {
            if (!File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        /// <summary>Batch mode: build the scene, then save screenshots. Used for automated checks.</summary>
        public static void BuildAndCapture()
        {
            BuildAllCities();
            PrototypeScreenshot.Capture();
        }

        public static void Build()
        {
            rng = new System.Random(1234); // fixed seed: same town every rebuild
            CurbHeight = 0.2f;
            materials.Clear();
            EnsureFolders();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting();
            var town = new GameObject("Town").transform;
            BuildGround(town);
            var blockTypes = BuildBlocks(town);
            BuildRoadMarkings(town);
            var roads = town.gameObject.AddComponent<RoadNetwork>();
            roads.BuildGrid(new Vector3(-Pitch / 2f, 0f, -Pitch / 2f), Pitch, Blocks + 1, Blocks + 1); // road centre lines and junctions
            BuildSignals(roads, GridSignalNodes(Blocks + 1, Blocks + 1), RoadWidth);
            BuildBoundary(town);
            SetStaticRecursive(town.gameObject);

            var points = BuildDeliveryPoints(blockTypes);
            BuildParkedCars(town, points);

            float center = (TownMin + TownMax) / 2f;
            // Home: a marker at the kerb by the start point (the town's ring road has no plots outside it).
            BuildHomeAt(new Vector3(-Pitch / 2f - RoadWidth / 2f + 1f, 0f, 0f), Quaternion.LookRotation(Vector3.left), withHouse: false);
            BuildPlayerAndSystems(new Vector3(-Pitch / 2f, 0.05f, 0f), Quaternion.identity,
                new Vector3(center, 0f, center), (TownMax - TownMin) * 0.62f, 80f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            SetBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[TiffinRush] Prototype scene built: {ScenePath}. Press Play to ride.");
        }

        /// <summary>Scooter, camera and every game system: the same in every city.</summary>
        static void BuildPlayerAndSystems(Vector3 spawn, Quaternion spawnRotation, Vector3 orbitCenter, float orbitRadius, float orbitHeight)
        {
            var scooter = BuildScooter();
            scooter.transform.SetPositionAndRotation(spawn, spawnRotation);

            BuildCamera(scooter.transform, orbitCenter, orbitRadius, orbitHeight);

            var systems = new GameObject("Game Systems");
            systems.AddComponent<GameFlow>();
            systems.AddComponent<RiderProfile>();
            systems.AddComponent<ShiftManager>();
            systems.AddComponent<DeliveryManager>();
            systems.AddComponent<GpsNavigator>();
            BuildTraffic(systems);
            systems.AddComponent<Minimap>();
            systems.AddComponent<GameUI>();
        }

        // --------------------------------------------------------------------
        // World
        // --------------------------------------------------------------------

        static void SetupLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.55f, 0.50f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.28f, 0.25f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Street haze: clear close by, softening the far streets (people only live within ~100 m).
            RenderSettings.fogStartDistance = 30f;
            RenderSettings.fogEndDistance = 300f;
            RenderSettings.fogColor = new Color(0.76f, 0.80f, 0.86f);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile)
            {
                var volume = new GameObject("Global Volume").AddComponent<Volume>();
                volume.isGlobal = true;
                volume.sharedProfile = profile;
            }
        }

        static float TownMin => -Pitch / 2f - RoadWidth / 2f;  // outer edge of the ring road
        static float TownMax => (Blocks - 1) * Pitch + Pitch / 2f + RoadWidth / 2f;

        static void BuildGround(Transform parent)
        {
            float size = TownMax - TownMin + 2f;
            float center = (TownMin + TownMax) / 2f;
            Box("Asphalt", parent, new Vector3(center, -0.5f, center), new Vector3(size, 1f, size), Mat("Asphalt", new Color(0.22f, 0.22f, 0.24f)));
            Box("Outer Grass", parent, new Vector3(center, -0.52f, center), new Vector3(1200f, 1f, 1200f), Mat("Grass", new Color(0.35f, 0.55f, 0.28f)), collider: false);
        }

        enum BlockType { Buildings, Market, Park }

        static BlockType[,] BuildBlocks(Transform parent)
        {
            var types = new BlockType[Blocks, Blocks];
            var sidewalk = Mat("Sidewalk", new Color(0.68f, 0.66f, 0.62f));
            for (int i = 0; i < Blocks; i++)
            for (int j = 0; j < Blocks; j++)
            {
                double roll = rng.NextDouble();
                var type = roll < 0.12 ? BlockType.Park : roll < 0.30 ? BlockType.Market : BlockType.Buildings;
                types[i, j] = type;

                var block = new GameObject($"Block {i},{j} ({type})").transform;
                block.SetParent(parent, false);
                block.localPosition = new Vector3(i * Pitch, 0f, j * Pitch);
                Box("Footpath", block, new Vector3(0f, CurbHeight / 2f, 0f), new Vector3(BlockSize, CurbHeight, BlockSize), sidewalk);

                switch (type)
                {
                    case BlockType.Park: BuildPark(block); break;
                    case BlockType.Market: BuildMarket(block); break;
                    default: BuildBuildings(block); break;
                }
            }
            return types;
        }

        static readonly Color[] WallColors =
        {
            new Color(0.95f, 0.90f, 0.78f), // cream
            new Color(0.98f, 0.85f, 0.50f), // turmeric yellow
            new Color(0.93f, 0.62f, 0.52f), // salmon
            new Color(0.62f, 0.80f, 0.90f), // sky blue
            new Color(0.66f, 0.86f, 0.72f), // mint
            new Color(0.80f, 0.48f, 0.36f), // terracotta
            new Color(0.96f, 0.96f, 0.94f), // white
            new Color(0.95f, 0.70f, 0.78f)  // pink
        };

        static void BuildBuildings(Transform block)
        {
            int lots = rng.NextDouble() < 0.5 ? 2 : 3;
            const float inner = BlockSize - 4f; // 2 m footpath ring
            float lot = inner / lots;
            var tank = Mat("Water Tank", new Color(0.12f, 0.12f, 0.12f));
            for (int a = 0; a < lots; a++)
            for (int b = 0; b < lots; b++)
            {
                float height = lots == 2 ? Range(9f, 28f) : Range(5f, 16f);
                float size = lot - 1.5f;
                float x = -inner / 2f + lot * (a + 0.5f);
                float z = -inner / 2f + lot * (b + 0.5f);
                int colorIndex = rng.Next(WallColors.Length);
                var wall = Mat($"Wall {colorIndex}", WallColors[colorIndex]);
                Box("Building", block, new Vector3(x, CurbHeight + height / 2f, z), new Vector3(size, height, size), wall);

                float roofY = CurbHeight + height;
                Box("Parapet", block, new Vector3(x, roofY + 0.25f, z), new Vector3(size + 0.3f, 0.5f, size + 0.3f), Mat($"Wall {colorIndex}", WallColors[colorIndex]), collider: false);
                if (rng.NextDouble() < 0.6) // black water tanks on the roof, a common sight
                {
                    var t = Prim(PrimitiveType.Cylinder, "Water Tank", block, new Vector3(x + Range(-2f, 2f), roofY + 1.3f, z + Range(-2f, 2f)), new Vector3(1.6f, 0.8f, 1.6f), tank);
                    Object.DestroyImmediate(t.GetComponent<Collider>());
                }
            }
        }

        static void BuildMarket(Transform block)
        {
            const float inner = BlockSize - 4f;
            const int stalls = 4;
            float lot = inner / stalls;
            Color[] awnings =
            {
                new Color(0.90f, 0.20f, 0.20f), new Color(0.15f, 0.55f, 0.85f),
                new Color(0.98f, 0.70f, 0.10f), new Color(0.20f, 0.65f, 0.35f)
            };
            for (int a = 0; a < stalls; a++)
            for (int b = 0; b < stalls; b++)
            {
                // Only the outer ring of stalls, the middle is an open courtyard.
                if (a > 0 && a < stalls - 1 && b > 0 && b < stalls - 1) continue;
                float x = -inner / 2f + lot * (a + 0.5f);
                float z = -inner / 2f + lot * (b + 0.5f);
                float h = Range(3f, 4.5f);
                int c = rng.Next(WallColors.Length);
                Box("Stall", block, new Vector3(x, CurbHeight + h / 2f, z), new Vector3(lot - 2f, h, lot - 2f), Mat($"Wall {c}", WallColors[c]));
                int aw = rng.Next(awnings.Length);
                Box("Awning", block, new Vector3(x, CurbHeight + h + 0.1f, z), new Vector3(lot - 0.8f, 0.2f, lot - 0.8f), Mat($"Awning {aw}", awnings[aw]), collider: false);
            }
        }

        static void BuildPark(Transform block)
        {
            Box("Lawn", block, new Vector3(0f, CurbHeight + 0.025f, 0f), new Vector3(BlockSize - 4f, 0.05f, BlockSize - 4f), Mat("Park Grass", new Color(0.38f, 0.62f, 0.30f)), collider: false);
            var trunk = Mat("Tree Trunk", new Color(0.40f, 0.28f, 0.18f));
            var leaves = Mat("Tree Leaves", new Color(0.22f, 0.48f, 0.22f));
            int trees = rng.Next(7, 12);
            for (int k = 0; k < trees; k++)
            {
                var p = new Vector3(Range(-15f, 15f), 0f, Range(-15f, 15f));
                float s = Range(0.8f, 1.3f);
                Prim(PrimitiveType.Cylinder, "Trunk", block, p + Vector3.up * (CurbHeight + 1.5f * s), new Vector3(0.35f, 1.5f * s, 0.35f), trunk);
                var crown = Prim(PrimitiveType.Sphere, "Crown", block, p + Vector3.up * (CurbHeight + 3.6f * s), Vector3.one * 3.4f * s, leaves);
                Object.DestroyImmediate(crown.GetComponent<Collider>());
            }
        }

        static void BuildRoadMarkings(Transform parent)
        {
            var paint = Mat("Road Paint", new Color(0.95f, 0.95f, 0.90f));
            var markings = new GameObject("Road Markings").transform;
            markings.SetParent(parent, false);
            const float dash = 3f, gap = 3f;
            for (int r = 0; r <= Blocks; r++)
            {
                float roadCenter = -Pitch / 2f + r * Pitch;
                for (int seg = 0; seg < Blocks; seg++)
                {
                    float segCenter = seg * Pitch;
                    for (float d = -BlockSize / 2f + 2f; d + dash <= BlockSize / 2f - 2f; d += dash + gap)
                    {
                        float c = segCenter + d + dash / 2f;
                        Box("Dash", markings, new Vector3(roadCenter, 0.005f, c), new Vector3(0.15f, 0.01f, dash), paint, collider: false);
                        Box("Dash", markings, new Vector3(c, 0.005f, roadCenter), new Vector3(dash, 0.01f, 0.15f), paint, collider: false);
                    }
                }
            }
        }

        static void BuildBoundary(Transform parent)
        {
            var concrete = Mat("Concrete Wall", new Color(0.55f, 0.55f, 0.55f));
            float min = TownMin, max = TownMax, len = max - min + 2f, mid = (min + max) / 2f;
            const float h = 1.5f;
            Box("Wall W", parent, new Vector3(min - 0.5f, h / 2f, mid), new Vector3(1f, h, len), concrete);
            Box("Wall E", parent, new Vector3(max + 0.5f, h / 2f, mid), new Vector3(1f, h, len), concrete);
            Box("Wall S", parent, new Vector3(mid, h / 2f, min - 0.5f), new Vector3(len, h, 1f), concrete);
            Box("Wall N", parent, new Vector3(mid, h / 2f, max + 0.5f), new Vector3(len, h, 1f), concrete);
        }

        // --------------------------------------------------------------------
        // Restaurants, customers, parked cars
        // --------------------------------------------------------------------

        // side: 0 = south (-z), 1 = north (+z), 2 = west (-x), 3 = east (+x)
        static Vector3 SideNormal(int side) => side switch
        {
            0 => Vector3.back, 1 => Vector3.forward, 2 => Vector3.left, _ => Vector3.right
        };

        static Vector3 EdgePoint(int i, int j, int side, float along, float outFromCurb)
        {
            Vector3 n = SideNormal(side);
            Vector3 t = new Vector3(n.z, 0f, -n.x); // along the curb
            Vector3 center = new Vector3(i * Pitch, 0f, j * Pitch);
            return center + n * (BlockSize / 2f + outFromCurb) + t * along;
        }

        static List<Vector3> BuildDeliveryPoints(BlockType[,] types)
        {
            var used = new List<Vector3>();
            var parent = new GameObject("Delivery Points").transform;
            var orange = Mat("Beacon Restaurant", new Color(1f, 0.55f, 0.1f), unlit: true);
            var green = Mat("Beacon Customer", new Color(0.25f, 0.95f, 0.45f), unlit: true);

            (int, int)[] restaurantBlocks = { (1, 1), (4, 1), (1, 4), (4, 4) };
            for (int r = 0; r < RestaurantNames.Length; r++)
            {
                var (i, j) = restaurantBlocks[r];
                int side = rng.Next(4);
                var pos = EdgePoint(i, j, side, Range(-10f, 10f), 2.5f);
                var point = MakePoint(parent, DeliveryPointKind.Restaurant, RestaurantNames[r], pos, side, orange);
                BuildRestaurantSign(point.transform, RestaurantNames[r], side);
                used.Add(pos);
            }

            BuildFuelStations(used);
            BuildGarage(used);

            int placed = 0, guard = 0;
            while (placed < CustomerAddresses.Length && guard++ < 500)
            {
                int i = rng.Next(Blocks), j = rng.Next(Blocks), side = rng.Next(4);
                var pos = EdgePoint(i, j, side, Range(-14f, 14f), 2.5f);
                if (used.Exists(u => Vector3.Distance(u, pos) < 15f)) continue;
                MakePoint(parent, DeliveryPointKind.Customer, CustomerAddresses[placed], pos, side, green);
                used.Add(pos);
                placed++;
            }
            return used;
        }

        static void BuildFuelStations(List<Vector3> used)
        {
            var parent = new GameObject("Fuel Stations").transform;

            // Spread around the outer ring road and the middle of town.
            (int i, int j, int side, string name)[] sites =
            {
                (0, 3, 2, "Sunrise Fuels West"),
                (5, 2, 3, "Sunrise Fuels East"),
                (2, 5, 1, "City Petrol North")
            };
            foreach (var site in sites)
            {
                float along = 0f;
                Vector3 pos = EdgePoint(site.i, site.j, site.side, along, 2.5f);
                while (used.Exists(u => Vector3.Distance(u, pos) < 15f) && along < 15f)
                {
                    along += 5f;
                    pos = EdgePoint(site.i, site.j, site.side, along, 2.5f);
                }
                used.Add(pos);
                BuildFuelStationAt(parent, pos, Quaternion.LookRotation(-SideNormal(site.side)), site.name);
            }
        }

        /// <summary>A fuel station by the road (forward = away from the road, towards the plot).</summary>
        static void BuildFuelStationAt(Transform parent, Vector3 pos, Quaternion rotation, string name)
        {
            var canopyMat = Mat("Fuel Canopy", new Color(0.95f, 0.95f, 0.95f));
            var bandMat = Mat("Fuel Blue", new Color(0.15f, 0.4f, 0.85f));
            var pumpMat = Mat("Fuel Pump", new Color(0.85f, 0.15f, 0.15f));
            var pole = Mat("Sign Pole", new Color(0.2f, 0.2f, 0.2f));
            var ringMat = Mat("Fuel Ring", new Color(0.3f, 0.6f, 1f), unlit: true);
            {
                var go = new GameObject($"Fuel Station - {name}");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(pos, rotation);
                var t = go.transform;

                var trigger = go.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(8f, 3f, 5f);
                trigger.center = new Vector3(0f, 1.5f, 0f);
                var station = go.AddComponent<FuelStation>();
                station.displayName = name;

                // Canopy over the lane, held up by pillars on the footpath (forward = towards the block).
                Box("Canopy", t, new Vector3(0f, 4.6f, 0.8f), new Vector3(9f, 0.4f, 7f), canopyMat, collider: false);
                Box("Canopy Band", t, new Vector3(0f, 4.6f, -2.72f), new Vector3(9.05f, 0.42f, 0.1f), bandMat, collider: false);
                Box("Pillar L", t, new Vector3(-4f, 2.3f, 3.8f), new Vector3(0.35f, 4.6f, 0.35f), canopyMat);
                Box("Pillar R", t, new Vector3(4f, 2.3f, 3.8f), new Vector3(0.35f, 4.6f, 0.35f), canopyMat);
                Box("Pump L", t, new Vector3(-1.6f, CurbHeight + 0.8f, 3.3f), new Vector3(0.8f, 1.6f, 0.6f), pumpMat);
                Box("Pump R", t, new Vector3(1.6f, CurbHeight + 0.8f, 3.3f), new Vector3(0.8f, 1.6f, 0.6f), pumpMat);
                var ring = Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0f, 0.02f, 0f), new Vector3(4.5f, 0.01f, 4.5f), ringMat);
                Object.DestroyImmediate(ring.GetComponent<Collider>());

                Box("Sign Pole", t, new Vector3(5.6f, 3f, 3.6f), new Vector3(0.2f, 6f, 0.2f), pole);
                Box("Sign Board", t, new Vector3(5.6f, 6.4f, 3.6f), new Vector3(2.4f, 1.2f, 0.2f), bandMat, collider: false);
                var textGo = new GameObject("Sign Text");
                textGo.transform.SetParent(t, false);
                textGo.transform.localPosition = new Vector3(5.6f, 6.4f, 3.48f);
                var text = textGo.AddComponent<TextMesh>();
                text.text = "FUEL";
                text.anchor = TextAnchor.MiddleCenter;
                text.fontSize = 64;
                text.characterSize = 0.09f;
                text.fontStyle = FontStyle.Bold;
                text.color = Color.white;
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.font = font;
                textGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        }

        static DeliveryPoint MakePoint(Transform parent, DeliveryPointKind kind, string name, Vector3 pos, int side, Material beaconMat) =>
            MakePoint(parent, kind, name, pos, Quaternion.LookRotation(-SideNormal(side)), beaconMat);

        static DeliveryPoint MakePoint(Transform parent, DeliveryPointKind kind, string name, Vector3 pos, Quaternion rotation, Material beaconMat)
        {
            var go = new GameObject($"{kind} - {name}");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rotation);

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(6f, 3f, 5f);
            trigger.center = new Vector3(0f, 1.5f, 0f);

            var beacon = new GameObject("Beacon");
            beacon.transform.SetParent(go.transform, false);
            var pillar = Prim(PrimitiveType.Cylinder, "Pillar", beacon.transform, new Vector3(0f, 20f, 0f), new Vector3(0.8f, 20f, 0.8f), beaconMat);
            Object.DestroyImmediate(pillar.GetComponent<Collider>());
            var ring = Prim(PrimitiveType.Cylinder, "Ring", beacon.transform, new Vector3(0f, 0.02f, 0f), new Vector3(5f, 0.01f, 5f), beaconMat);
            Object.DestroyImmediate(ring.GetComponent<Collider>());

            var point = go.AddComponent<DeliveryPoint>();
            point.kind = kind;
            point.displayName = name;
            point.beacon = beacon;
            beacon.SetActive(false);
            return point;
        }

        static void BuildRestaurantSign(Transform point, string name, int side)
        {
            // Sign board stands on the footpath, facing the road.
            var sign = new GameObject("Sign").transform;
            sign.SetParent(point, false);
            sign.localPosition = new Vector3(0f, 0f, 3.3f); // forward = towards the block
            var pole = Mat("Sign Pole", new Color(0.2f, 0.2f, 0.2f));
            var board = Mat("Sign Board", new Color(0.85f, 0.25f, 0.15f));
            Box("Pole L", sign, new Vector3(-2.2f, 1.6f, 0f), new Vector3(0.15f, 3.2f, 0.15f), pole);
            Box("Pole R", sign, new Vector3(2.2f, 1.6f, 0f), new Vector3(0.15f, 3.2f, 0.15f), pole);
            Box("Board", sign, new Vector3(0f, 3.6f, 0f), new Vector3(5.2f, 1.1f, 0.15f), board, collider: false);

            var textGo = new GameObject("Name");
            textGo.transform.SetParent(sign, false);
            textGo.transform.localPosition = new Vector3(0f, 3.6f, -0.1f);
            var text = textGo.AddComponent<TextMesh>();
            text.text = name;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 64;
            text.characterSize = 0.06f;
            text.color = Color.white;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        static void BuildParkedCars(Transform town, List<Vector3> avoid)
        {
            Color[] colors =
            {
                new Color(0.9f, 0.9f, 0.9f), new Color(0.15f, 0.15f, 0.18f), new Color(0.7f, 0.1f, 0.1f),
                new Color(0.2f, 0.35f, 0.7f), new Color(0.75f, 0.75f, 0.78f), new Color(0.95f, 0.8f, 0.1f)
            };
            var glass = Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f);
            var parent = new GameObject("Parked Cars").transform;
            parent.SetParent(town, false);
            int placed = 0, guard = 0;
            while (placed < 18 && guard++ < 400)
            {
                int i = rng.Next(Blocks), j = rng.Next(Blocks), side = rng.Next(4);
                var pos = EdgePoint(i, j, side, Range(-15f, 15f), 1.2f);
                if (avoid.Exists(a => Vector3.Distance(a, pos) < 9f)) continue;
                if (Vector3.Distance(pos, new Vector3(-Pitch / 2f, 0f, 0f)) < 12f) continue; // keep spawn clear
                avoid.Add(pos);

                var n = SideNormal(side);
                var car = new GameObject("Parked Car").transform;
                car.SetParent(parent, false);
                car.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(n.z, 0f, -n.x)));
                int c = rng.Next(colors.Length);
                var paint = Mat($"Car Paint {c}", colors[c], smoothness: 0.6f);
                Box("Body", car, new Vector3(0f, 0.65f, 0f), new Vector3(1.8f, 0.8f, 4.2f), paint);
                Box("Cabin", car, new Vector3(0f, 1.35f, -0.2f), new Vector3(1.6f, 0.6f, 2.2f), glass, collider: false);
                SetLayerRecursive(car.gameObject, VehiclesLayer);
                placed++;
            }
        }

        // --------------------------------------------------------------------
        // Scooter and camera
        // --------------------------------------------------------------------

        static GameObject BuildScooter()
        {
            var root = new GameObject("Scooter") { tag = "Player" };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 180f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            var collider = root.AddComponent<CapsuleCollider>();
            collider.direction = 2; // along Z
            collider.radius = 0.35f;
            collider.height = 1.7f;
            collider.center = new Vector3(0f, 0.35f, 0f);
            collider.sharedMaterial = NoFrictionMaterial();

            var visual = new GameObject("Visual (leans)").transform;
            visual.SetParent(root.transform, false);

            var bodyRed = Mat("Scooter Body", new Color(0.85f, 0.12f, 0.12f), smoothness: 0.6f);
            var black = Mat("Scooter Black", new Color(0.08f, 0.08f, 0.08f));
            var chrome = Mat("Scooter Chrome", new Color(0.7f, 0.7f, 0.72f), smoothness: 0.8f);
            var boxMat = Mat("Delivery Box", new Color(0.95f, 0.35f, 0.10f));
            var shirt = Mat("Rider Shirt", new Color(0.95f, 0.55f, 0.10f));
            var pants = Mat("Rider Pants", new Color(0.18f, 0.20f, 0.28f));
            var skin = Mat("Rider Skin", new Color(0.62f, 0.45f, 0.33f));
            var helmet = Mat("Rider Helmet", new Color(0.95f, 0.95f, 0.95f), smoothness: 0.7f);

            // Scooter body
            Part(PrimitiveType.Cube, "Body", visual, new Vector3(0f, 0.55f, -0.25f), new Vector3(0.42f, 0.4f, 0.9f), bodyRed);
            Part(PrimitiveType.Cube, "Floorboard", visual, new Vector3(0f, 0.32f, 0.25f), new Vector3(0.38f, 0.08f, 0.6f), black);
            Part(PrimitiveType.Cube, "Front Shield", visual, new Vector3(0f, 0.75f, 0.55f), new Vector3(0.4f, 0.8f, 0.12f), bodyRed, Quaternion.Euler(-15f, 0f, 0f));
            Part(PrimitiveType.Cube, "Stem", visual, new Vector3(0f, 1.0f, 0.62f), new Vector3(0.08f, 0.5f, 0.08f), chrome, Quaternion.Euler(-15f, 0f, 0f));
            Part(PrimitiveType.Cube, "Handlebar", visual, new Vector3(0f, 1.22f, 0.66f), new Vector3(0.65f, 0.06f, 0.06f), black);
            Part(PrimitiveType.Sphere, "Headlight", visual, new Vector3(0f, 1.1f, 0.74f), new Vector3(0.14f, 0.14f, 0.06f), chrome);
            Part(PrimitiveType.Cube, "Seat", visual, new Vector3(0f, 0.8f, -0.3f), new Vector3(0.36f, 0.1f, 0.7f), black);
            Part(PrimitiveType.Cube, "Delivery Box", visual, new Vector3(0f, 1.12f, -0.72f), new Vector3(0.52f, 0.46f, 0.5f), boxMat);

            // Wheels: pivot spins around X, cylinder inside is turned on its side.
            var front = WheelPivot("Front Wheel", visual, new Vector3(0f, 0.25f, 0.65f), black);
            var rear = WheelPivot("Rear Wheel", visual, new Vector3(0f, 0.25f, -0.6f), black);

            // Rider
            Part(PrimitiveType.Capsule, "Torso", visual, new Vector3(0f, 1.32f, -0.2f), new Vector3(0.42f, 0.36f, 0.3f), shirt, Quaternion.Euler(12f, 0f, 0f));
            Part(PrimitiveType.Sphere, "Head", visual, new Vector3(0f, 1.82f, -0.12f), Vector3.one * 0.26f, skin);
            Part(PrimitiveType.Sphere, "Helmet", visual, new Vector3(0f, 1.86f, -0.14f), new Vector3(0.32f, 0.28f, 0.34f), helmet);
            Limb("Arm L", visual, new Vector3(-0.22f, 1.5f, -0.1f), new Vector3(-0.28f, 1.22f, 0.62f), 0.09f, shirt);
            Limb("Arm R", visual, new Vector3(0.22f, 1.5f, -0.1f), new Vector3(0.28f, 1.22f, 0.62f), 0.09f, shirt);
            Limb("Thigh L", visual, new Vector3(-0.14f, 0.95f, -0.25f), new Vector3(-0.16f, 0.9f, 0.15f), 0.13f, pants);
            Limb("Thigh R", visual, new Vector3(0.14f, 0.95f, -0.25f), new Vector3(0.16f, 0.9f, 0.15f), 0.13f, pants);
            Limb("Shin L", visual, new Vector3(-0.16f, 0.9f, 0.15f), new Vector3(-0.15f, 0.38f, 0.22f), 0.11f, pants);
            Limb("Shin R", visual, new Vector3(0.16f, 0.9f, 0.15f), new Vector3(0.15f, 0.38f, 0.22f), 0.11f, pants);

            var controller = root.AddComponent<ScooterController>();
            controller.leanPivot = visual;
            controller.frontWheel = front;
            controller.rearWheel = rear;
            root.AddComponent<ScooterAudio>();
            root.AddComponent<ScooterFuel>();
            root.AddComponent<ScooterCondition>();
            AddScooterGarageParts(root, visual);

            SetLayerRecursive(root, VehiclesLayer);
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, $"{PrefabDir}/Scooter.prefab", InteractionMode.AutomatedAction);
            return root;
        }

        static Transform WheelPivot(string name, Transform parent, Vector3 pos, Material mat)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pos;
            Part(PrimitiveType.Cylinder, "Tyre", pivot, Vector3.zero, new Vector3(0.5f, 0.06f, 0.5f), mat, Quaternion.Euler(0f, 0f, 90f));
            return pivot;
        }

        static void Limb(string name, Transform parent, Vector3 from, Vector3 to, float thickness, Material mat)
        {
            Vector3 d = to - from;
            Part(PrimitiveType.Cube, name, parent, (from + to) / 2f, new Vector3(thickness, thickness, d.magnitude), mat, Quaternion.LookRotation(d));
        }

        static void BuildCamera(Transform target, Vector3 orbitCenter, float orbitRadius, float orbitHeight)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 800f;
            go.AddComponent<AudioListener>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            var follow = go.AddComponent<FollowCamera>();
            follow.target = target;
            follow.SnapToTarget();

            // Slow aerial orbit behind the main menu (GameFlow switches between the two).
            var orbit = go.AddComponent<MenuCameraOrbit>();
            orbit.center = orbitCenter;
            orbit.radius = orbitRadius;
            orbit.height = orbitHeight;
            orbit.enabled = false;
        }

        // --------------------------------------------------------------------
        // Helpers
        // --------------------------------------------------------------------

        static float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static void EnsureFolders()
        {
            foreach (var dir in new[] { Root + "/Scenes", MaterialDir, PrefabDir, PhysicsDir })
            {
                if (AssetDatabase.IsValidFolder(dir)) continue;
                string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
                string leaf = Path.GetFileName(dir);
                if (!AssetDatabase.IsValidFolder(parent))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(parent).Replace('\\', '/'), Path.GetFileName(parent));
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }

        static Material Mat(string name, Color color, bool unlit = false, float smoothness = 0.15f)
        {
            if (materials.TryGetValue(name, out var cached)) return cached;
            string path = $"{MaterialDir}/{name}.mat";
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")
                         ?? Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;

            m.SetColor("_BaseColor", color);
            m.color = color;
            if (!unlit && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(m);
            materials[name] = m;
            return m;
        }

        static PhysicsMaterial NoFrictionMaterial()
        {
            string path = $"{PhysicsDir}/Scooter No Friction.physicMaterial";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (pm != null) return pm;
            pm = new PhysicsMaterial("Scooter No Friction")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(pm, path);
            return pm;
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider = true)
        {
            var g = Prim(PrimitiveType.Cube, name, parent, pos, scale, mat);
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g;
        }

        /// <summary>A visual-only primitive (collider removed).</summary>
        static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rotation = null)
        {
            var g = Prim(type, name, parent, pos, scale, mat);
            if (rotation.HasValue) g.transform.localRotation = rotation.Value;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        /// <summary>Layer for anything that moves or parks on the road; the minimap leaves it out.</summary>
        static int VehiclesLayer => LayerMask.NameToLayer("Vehicles");

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform child in go.transform) SetLayerRecursive(child.gameObject, layer);
        }

        static void SetStaticRecursive(GameObject go)
        {
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            foreach (Transform child in go.transform) SetStaticRecursive(child.gameObject);
        }
    }

    /// <summary>Builds the prototype scene automatically the first time the project is opened.</summary>
    [InitializeOnLoad]
    static class PrototypeAutoBuild
    {
        const string SessionKey = "TiffinRush.AutoBuildChecked";

        static PrototypeAutoBuild()
        {
            if (Application.isBatchMode || SessionState.GetBool(SessionKey, false)) return;
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool(SessionKey, true);
                if (!File.Exists(PrototypeSceneBuilder.ScenePath))
                {
                    PrototypeSceneBuilder.Build();
                }
                else if (string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path))
                {
                    EditorSceneManager.OpenScene(PrototypeSceneBuilder.ScenePath);
                }
            };
        }
    }
}
