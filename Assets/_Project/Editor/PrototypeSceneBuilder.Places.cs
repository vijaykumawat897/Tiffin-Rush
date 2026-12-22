using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.World;

namespace TiffinRush.EditorTools
{
    /// <summary>
    /// Where every landmark of a map city stands: home, garage, restaurants, pumps, customers
    /// and parked cars. Chosen once, then saved next to the city file (Cities/Name.places.json)
    /// so the city looks the same in every build and riders can learn their way around.
    /// It remembers which city file it was chosen for: when the roads or names change, the spots
    /// are chosen afresh (spots name road edges, so old ones may no longer be by a road).
    /// </summary>
    [Serializable]
    public class CityPlaces
    {
        /// <summary>Fingerprint of the city file these spots were chosen for.</summary>
        public string city;
        public PlaceSpot home, garage;
        public NamedSpot[] restaurants, pumps, customers;
        public ParkedSpot[] parked;
    }

    /// <summary>A roadside spot (see RoadSpot), stored by value so it never depends on the road list.</summary>
    [Serializable]
    public class PlaceSpot
    {
        public int edge;
        public Vector2 roadPoint, along, outward;
        public float halfWidth;

        public static PlaceSpot From(RoadSpot s) => new PlaceSpot
            { edge = s.edge, roadPoint = s.roadPoint, along = s.along, outward = s.outward, halfWidth = s.halfWidth };

        public RoadSpot ToSpot() => new RoadSpot
            { edge = edge, roadPoint = roadPoint, along = along, outward = outward, halfWidth = halfWidth };
    }

    [Serializable]
    public class NamedSpot
    {
        public string name;
        public PlaceSpot spot;
    }

    [Serializable]
    public class ParkedSpot
    {
        public Vector3 position;
        public Vector2 along;
        public int color;
    }

    public static partial class PrototypeSceneBuilder
    {
        static string PlacesPath(string cityPath) => Path.ChangeExtension(cityPath, null) + ".places.json";

        static CityPlaces LoadPlaces(string cityPath)
        {
            string path = PlacesPath(cityPath);
            if (!File.Exists(path)) return null;
            var places = JsonUtility.FromJson<CityPlaces>(File.ReadAllText(path));
            if (places == null || places.home == null || places.restaurants == null || places.restaurants.Length == 0) return null;
            if (places.city != CityFingerprint(cityPath))
            {
                Debug.Log($"[TiffinRush] {Path.GetFileName(cityPath)} changed since its landmark spots were chosen: choosing fresh ones.");
                return null;
            }
            return places;
        }

        static string CityFingerprint(string cityPath)
        {
            using var sha = System.Security.Cryptography.SHA1.Create();
            var hash = sha.ComputeHash(File.ReadAllBytes(cityPath));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        static void SavePlaces(string cityPath, CityPlaces places)
        {
            places.city = CityFingerprint(cityPath);
            File.WriteAllText(PlacesPath(cityPath), JsonUtility.ToJson(places, true));
            UnityEditor.AssetDatabase.ImportAsset(PlacesPath(cityPath));
            Debug.Log($"[TiffinRush] Saved landmark spots to {PlacesPath(cityPath)}: the city will look the same in every build.");
        }

        /// <summary>
        /// The rider's home: a small house set back from the road, a parking ring at the kerb and
        /// a marker that lights up when it is time to ride home (forward = away from the road).
        /// </summary>
        static void BuildHomeAt(Vector3 pos, Quaternion rotation, bool withHouse)
        {
            var go = new GameObject("Home");
            go.transform.SetPositionAndRotation(pos, rotation);
            var t = go.transform;

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(6f, 3f, 5f);
            trigger.center = new Vector3(0f, 1.5f, 0f);
            var home = go.AddComponent<HomeZone>();

            // Parking ring and tall marker: shown only while the rider should head home.
            var marker = new GameObject("Go Home Marker").transform;
            marker.SetParent(t, false);
            var ringMat = Mat("Home Ring", new Color(1f, 0.85f, 0.2f), unlit: true);
            var ring = Prim(PrimitiveType.Cylinder, "Ring", marker, new Vector3(0f, 0.02f, 0.6f), new Vector3(3f, 0.01f, 3f), ringMat);
            UnityEngine.Object.DestroyImmediate(ring.GetComponent<Collider>());
            var beacon = Prim(PrimitiveType.Cylinder, "Beacon", marker, new Vector3(0f, 12f, 0.6f), new Vector3(1.2f, 12f, 1.2f),
                Mat("Beacon Home", new Color(1f, 0.85f, 0.2f), unlit: true));
            UnityEngine.Object.DestroyImmediate(beacon.GetComponent<Collider>());
            home.beacon = marker.gameObject;

            if (withHouse)
            {
                var wall = Mat("Home Wall", new Color(0.96f, 0.86f, 0.62f));
                var roof = Mat("Home Roof", new Color(0.72f, 0.28f, 0.2f));
                var door = Mat("Home Door", new Color(0.35f, 0.2f, 0.12f));
                Box("House", t, new Vector3(0f, 2.6f, 7.5f), new Vector3(8f, 5.2f, 7f), wall);
                Box("Roof", t, new Vector3(0f, 5.35f, 7.5f), new Vector3(8.6f, 0.3f, 7.6f), roof, collider: false);
                Box("Door", t, new Vector3(0f, 1.1f, 3.97f), new Vector3(1.4f, 2.2f, 0.06f), door, collider: false);
                Box("Gate Post L", t, new Vector3(-2.6f, 0.6f, 2.6f), new Vector3(0.4f, 1.2f, 0.4f), wall);
                Box("Gate Post R", t, new Vector3(2.6f, 0.6f, 2.6f), new Vector3(0.4f, 1.2f, 0.4f), wall);
            }

            var textGo = new GameObject("Sign Text");
            textGo.transform.SetParent(t, false);
            textGo.transform.localPosition = new Vector3(0f, withHouse ? 4.2f : 3f, withHouse ? 3.9f : 2.6f);
            var text = textGo.AddComponent<TextMesh>();
            text.text = "HOME";
            text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 64;
            text.characterSize = 0.1f;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(0.35f, 0.15f, 0.08f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        /// <summary>
        /// Where the scooter waits at the start of a shift: parked on the footpath in front of
        /// home (out of the traffic lane), facing along the road.
        /// </summary>
        static void HomeSpawn(RoadSpot s, out Vector3 position, out Quaternion rotation)
        {
            Vector2 p = s.roadPoint + s.outward * (s.halfWidth + 0.8f);
            position = new Vector3(p.x, 0.05f, p.y);
            rotation = Quaternion.LookRotation(new Vector3(s.along.x, 0f, s.along.y));
        }

        static readonly Color[] ParkedColors =
        {
            new Color(0.9f, 0.9f, 0.9f), new Color(0.15f, 0.15f, 0.18f), new Color(0.7f, 0.1f, 0.1f),
            new Color(0.2f, 0.35f, 0.7f), new Color(0.75f, 0.75f, 0.78f), new Color(0.95f, 0.8f, 0.1f)
        };

        /// <summary>Picks spots for cars parked on the footpath edge, as in most Indian colonies (never in a lane).</summary>
        static List<ParkedSpot> ChooseParkedCars(CityLayout layout, List<Vector3> avoid, Vector3 spawn)
        {
            var result = new List<ParkedSpot>();
            var spots = layout.Spots(9f, 1f, 3f);
            for (int i = spots.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (spots[i], spots[j]) = (spots[j], spots[i]); }
            var taken = new List<Vector3>(avoid);
            foreach (var s in spots)
            {
                if (result.Count >= 70) break;
                var pos = s.At(s.halfWidth + 1.1f);
                var flat = new Vector2(pos.x, pos.z);
                if (layout.RoadClearance(flat) < 0.9f) continue; // no other road under the car
                if (taken.Exists(a => Vector3.Distance(a, pos) < 9f)) continue;
                if (Vector3.Distance(pos, spawn) < 15f) continue;
                taken.Add(pos);
                result.Add(new ParkedSpot { position = pos, along = s.along, color = rng.Next(ParkedColors.Length) });
            }
            return result;
        }

        static void BuildParkedCars(Transform town, IEnumerable<ParkedSpot> cars)
        {
            var glass = Mat("Car Glass", new Color(0.25f, 0.32f, 0.38f), smoothness: 0.8f);
            var parent = new GameObject("Parked Cars").transform;
            parent.SetParent(town, false);
            foreach (var p in cars)
            {
                var car = new GameObject("Parked Car").transform;
                car.SetParent(parent, false);
                car.SetPositionAndRotation(p.position, Quaternion.LookRotation(new Vector3(p.along.x, 0f, p.along.y)));
                int c = Mathf.Clamp(p.color, 0, ParkedColors.Length - 1);
                var paint = Mat($"Car Paint {c}", ParkedColors[c], smoothness: 0.6f);
                Box("Body", car, new Vector3(0f, 0.65f, 0f), new Vector3(1.8f, 0.8f, 4.2f), paint);
                Box("Cabin", car, new Vector3(0f, 1.35f, -0.2f), new Vector3(1.6f, 0.6f, 2.2f), glass, collider: false);
                SetLayerRecursive(car.gameObject, VehiclesLayer);
            }
        }
    }
}
