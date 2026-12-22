using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using TiffinRush.Traffic;

namespace TiffinRush.EditorTools
{
    /// <summary>Grey-box traffic vehicles (cars, auto-rickshaws, a bus) saved as prefabs, and the traffic manager.</summary>
    public static partial class PrototypeSceneBuilder
    {
        const string TrafficPrefabDir = Root + "/Prefabs/Traffic";

        static void BuildTraffic(GameObject systems)
        {
            if (!AssetDatabase.IsValidFolder(TrafficPrefabDir)) AssetDatabase.CreateFolder(PrefabDir, "Traffic");

            var prefabs = new List<TrafficCar>
            {
                SaveVehicle(BuildCar("Car White", new Color(0.92f, 0.92f, 0.92f)), "Car White"),
                SaveVehicle(BuildCar("Car Red", new Color(0.72f, 0.12f, 0.12f)), "Car Red"),
                SaveVehicle(BuildCar("Car Blue", new Color(0.2f, 0.36f, 0.72f)), "Car Blue"),
                SaveVehicle(BuildAutoRickshaw(), "Auto Rickshaw"),
                SaveVehicle(BuildBus(), "Bus")
            };

            var manager = systems.AddComponent<TrafficManager>();
            manager.vehiclePrefabs = prefabs.ToArray();

            // People on the footpaths. Grid town: the 2 m footpath ring round each block.
            var people = systems.AddComponent<PedestrianManager>();
            people.baseMaterial = Mat("Pedestrian", Color.white);
            people.count = 30;
            people.defaultRoadWidth = RoadWidth;
            people.footpathWidth = 2f;
            people.kerbRadius = 0f;
            people.footpathColliderName = "Footpath";
        }

        static TrafficCar SaveVehicle(GameObject root, string name)
        {
            string path = $"{TrafficPrefabDir}/{name}.prefab";
            SetLayerRecursive(root, VehiclesLayer);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<TrafficCar>();
        }

        /// <summary>Root with a kinematic rigidbody, one box collider for the whole body and the driver AI.</summary>
        static (GameObject root, TrafficCar car) VehicleRoot(string name, float width, float height, float length)
        {
            var root = new GameObject(name);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(width, height, length);
            col.center = new Vector3(0f, height / 2f + 0.1f, 0f);
            var car = root.AddComponent<TrafficCar>();
            car.width = width;
            car.length = length;
            return (root, car);
        }

        static void Wheels(Transform root, float halfWidth, params float[] zPositions)
        {
            var tyre = Mat("Tyre", new Color(0.08f, 0.08f, 0.08f));
            var roll = Quaternion.Euler(0f, 0f, 90f);
            foreach (float z in zPositions)
            {
                Part(PrimitiveType.Cylinder, "Wheel", root, new Vector3(-halfWidth, 0.33f, z), new Vector3(0.66f, 0.12f, 0.66f), tyre, roll);
                Part(PrimitiveType.Cylinder, "Wheel", root, new Vector3(halfWidth, 0.33f, z), new Vector3(0.66f, 0.12f, 0.66f), tyre, roll);
            }
        }

        static void Lights(TrafficCar car, Transform root, float halfWidth, float frontZ, float backZ, float y)
        {
            var head = Mat("Head Light", new Color(1f, 0.96f, 0.8f), unlit: true);
            var off = Mat("Brake Light Off", new Color(0.35f, 0.05f, 0.05f));
            var on = Mat("Brake Light On", new Color(1f, 0.1f, 0.08f), unlit: true);
            Part(PrimitiveType.Cube, "Head Light", root, new Vector3(-halfWidth + 0.25f, y, frontZ), new Vector3(0.35f, 0.15f, 0.05f), head);
            Part(PrimitiveType.Cube, "Head Light", root, new Vector3(halfWidth - 0.25f, y, frontZ), new Vector3(0.35f, 0.15f, 0.05f), head);
            var l = Part(PrimitiveType.Cube, "Brake Light", root, new Vector3(-halfWidth + 0.25f, y, backZ), new Vector3(0.35f, 0.15f, 0.05f), off);
            var r = Part(PrimitiveType.Cube, "Brake Light", root, new Vector3(halfWidth - 0.25f, y, backZ), new Vector3(0.35f, 0.15f, 0.05f), off);
            car.brakeLights = new[] { l.GetComponent<Renderer>(), r.GetComponent<Renderer>() };
            car.brakeOn = on;
            car.brakeOff = off;
        }

        static GameObject BuildCar(string name, Color paintColor)
        {
            var (root, car) = VehicleRoot(name, 1.8f, 1.5f, 4.2f);
            car.cruiseKmh = 36f;
            car.spawnWeight = 1f;
            car.hornPitchHz = 410f;
            var paint = Mat($"Traffic {name}", paintColor, smoothness: 0.6f);
            var glass = Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f);
            var t = root.transform;
            Part(PrimitiveType.Cube, "Body", t, new Vector3(0f, 0.65f, 0f), new Vector3(1.8f, 0.7f, 4.2f), paint);
            Part(PrimitiveType.Cube, "Cabin", t, new Vector3(0f, 1.27f, -0.25f), new Vector3(1.62f, 0.56f, 2.2f), glass);
            Part(PrimitiveType.Cube, "Roof", t, new Vector3(0f, 1.57f, -0.25f), new Vector3(1.64f, 0.06f, 2.0f), paint);
            Wheels(t, 0.86f, 1.35f, -1.35f);
            Lights(car, t, 0.9f, 2.11f, -2.11f, 0.75f);
            return root;
        }

        static GameObject BuildAutoRickshaw()
        {
            var (root, car) = VehicleRoot("Auto Rickshaw", 1.4f, 1.7f, 2.7f);
            car.cruiseKmh = 28f;
            car.spawnWeight = 1.6f;
            car.hornPitchHz = 640f;
            car.gap = 2f;
            var green = Mat("Auto Green", new Color(0.12f, 0.5f, 0.22f), smoothness: 0.5f);
            var yellow = Mat("Auto Yellow", new Color(0.98f, 0.8f, 0.1f), smoothness: 0.4f);
            var black = Mat("Auto Black", new Color(0.08f, 0.08f, 0.08f));
            var t = root.transform;
            Part(PrimitiveType.Cube, "Body", t, new Vector3(0f, 0.6f, -0.2f), new Vector3(1.4f, 0.6f, 2.0f), green);
            Part(PrimitiveType.Cube, "Nose", t, new Vector3(0f, 0.75f, 1.05f), new Vector3(0.7f, 0.9f, 0.6f), green);
            Part(PrimitiveType.Cube, "Canopy", t, new Vector3(0f, 1.72f, -0.15f), new Vector3(1.45f, 0.12f, 2.3f), yellow);
            Part(PrimitiveType.Cube, "Canopy Back", t, new Vector3(0f, 1.25f, -1.25f), new Vector3(1.4f, 0.9f, 0.08f), yellow);
            Part(PrimitiveType.Cube, "Windscreen", t, new Vector3(0f, 1.35f, 0.85f), new Vector3(1.2f, 0.6f, 0.05f), Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f));
            Part(PrimitiveType.Cube, "Seat", t, new Vector3(0f, 0.95f, -0.7f), new Vector3(1.2f, 0.2f, 0.6f), black);
            var tyre = Mat("Tyre", new Color(0.08f, 0.08f, 0.08f));
            var roll = Quaternion.Euler(0f, 0f, 90f);
            Part(PrimitiveType.Cylinder, "Wheel", t, new Vector3(0f, 0.28f, 1.1f), new Vector3(0.56f, 0.1f, 0.56f), tyre, roll);
            Part(PrimitiveType.Cylinder, "Wheel", t, new Vector3(-0.65f, 0.28f, -0.8f), new Vector3(0.56f, 0.1f, 0.56f), tyre, roll);
            Part(PrimitiveType.Cylinder, "Wheel", t, new Vector3(0.65f, 0.28f, -0.8f), new Vector3(0.56f, 0.1f, 0.56f), tyre, roll);
            Lights(car, t, 0.7f, 1.36f, -1.25f, 0.6f);
            return root;
        }

        static GameObject BuildBus()
        {
            var (root, car) = VehicleRoot("Bus", 2.3f, 2.9f, 9f);
            car.cruiseKmh = 26f;
            car.spawnWeight = 0.5f;
            car.hornPitchHz = 230f;
            car.gap = 3f;
            car.acceleration = 1.6f;
            car.turnSpeed = 3.5f;
            var red = Mat("Bus Red", new Color(0.75f, 0.16f, 0.12f), smoothness: 0.5f);
            var cream = Mat("Bus Cream", new Color(0.95f, 0.9f, 0.75f), smoothness: 0.4f);
            var glass = Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f);
            var t = root.transform;
            Part(PrimitiveType.Cube, "Lower Body", t, new Vector3(0f, 0.95f, 0f), new Vector3(2.3f, 1.3f, 9f), red);
            Part(PrimitiveType.Cube, "Windows", t, new Vector3(0f, 2.05f, 0f), new Vector3(2.26f, 0.9f, 8.8f), glass);
            Part(PrimitiveType.Cube, "Roof", t, new Vector3(0f, 2.65f, 0f), new Vector3(2.3f, 0.3f, 9f), cream);
            Part(PrimitiveType.Cube, "Stripe", t, new Vector3(0f, 1.45f, 0f), new Vector3(2.32f, 0.18f, 9.02f), cream);
            Wheels(t, 1.1f, 3f, -3f);
            Lights(car, t, 1.15f, 4.51f, -4.51f, 0.8f);
            return root;
        }
    }
}
