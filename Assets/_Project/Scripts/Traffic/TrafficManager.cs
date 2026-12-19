using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Routing;
using TiffinRush.Vehicle;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// Spawns AI vehicles on the road network and referees junctions: only one vehicle at a
    /// time may be inside a junction, the rest wait at their stop lines.
    /// </summary>
    public class TrafficManager : MonoBehaviour
    {
        public static TrafficManager Instance { get; private set; }

        [Tooltip("Vehicle prefabs (each needs a TrafficCar). Picked at random, weighted by TrafficCar.spawnWeight.")]
        public TrafficCar[] vehiclePrefabs;
        public int vehicleCount = 18;

        [Header("Lanes")]
        [Tooltip("Distance of each lane centre from the road centre line.")]
        public float laneOffset = 1.6f;
        [Tooltip("Distance from a junction's centre to where vehicle noses stop (road half-width plus a little).")]
        public float junctionHalf = 5.5f;
        public float minSpawnDistanceFromPlayer = 45f;

        /// <summary>Tests set this to change how many vehicles spawn.</summary>
        public static int? CountOverride;

        readonly List<TrafficCar> cars = new List<TrafficCar>();
        readonly Dictionary<int, TrafficCar> junctionOwner = new Dictionary<int, TrafficCar>();
        List<int>[] neighbours;
        RoadNetwork roads;

        public IReadOnlyList<TrafficCar> Cars => cars;
        public RoadNetwork Roads => roads;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            roads = RoadNetwork.Instance ? RoadNetwork.Instance : FindFirstObjectByType<RoadNetwork>();
            if (!roads || roads.edges.Count == 0 || vehiclePrefabs == null || vehiclePrefabs.Length == 0) return;

            neighbours = new List<int>[roads.nodes.Count];
            for (int i = 0; i < neighbours.Length; i++) neighbours[i] = new List<int>(4);
            foreach (var e in roads.edges)
            {
                neighbours[e.x].Add(e.y);
                neighbours[e.y].Add(e.x);
            }
            SpawnAll(CountOverride ?? vehicleCount);
        }

        void SpawnAll(int count)
        {
            var scooter = FindFirstObjectByType<ScooterController>();
            Vector3 player = scooter ? scooter.transform.position : new Vector3(9999f, 0f, 9999f);
            var parent = new GameObject("Traffic").transform;
            int guard = 0;
            while (cars.Count < count && guard++ < count * 40)
            {
                var edge = roads.edges[Random.Range(0, roads.edges.Count)];
                bool flip = Random.value < 0.5f;
                int from = flip ? edge.y : edge.x, to = flip ? edge.x : edge.y;
                Vector3 a = roads.nodes[from], b = roads.nodes[to];
                Vector3 start = TrafficLanes.LaneStart(a, b, laneOffset, junctionHalf);
                Vector3 stop = TrafficLanes.StopLine(a, b, laneOffset, junctionHalf);
                float along = Random.Range(0.15f, 0.7f);
                Vector3 pos = Vector3.Lerp(start, stop, along);

                if (Vector3.Distance(pos, player) < minSpawnDistanceFromPlayer) continue;
                if (cars.Exists(c => Vector3.Distance(c.transform.position, pos) < 14f)) continue;

                var prefab = PickPrefab();
                var car = Instantiate(prefab, pos, Quaternion.LookRotation(b - a), parent);
                car.name = prefab.name;
                car.Init(this, from, to, along);
                cars.Add(car);
            }
        }

        TrafficCar PickPrefab()
        {
            float total = 0f;
            foreach (var p in vehiclePrefabs) total += Mathf.Max(0.01f, p.spawnWeight);
            float r = Random.value * total;
            foreach (var p in vehiclePrefabs)
            {
                r -= Mathf.Max(0.01f, p.spawnWeight);
                if (r <= 0f) return p;
            }
            return vehiclePrefabs[0];
        }

        public Vector3 Node(int i) => roads.nodes[i];

        /// <summary>Next junction after arriving at 'at' from 'from': any road but the one we came on.</summary>
        public int ChooseNext(int from, int at)
        {
            var options = neighbours[at];
            if (options.Count == 1) return options[0];
            int pick;
            do pick = options[Random.Range(0, options.Count)];
            while (pick == from);
            return pick;
        }

        public bool TryClaim(int junction, TrafficCar car)
        {
            if (junctionOwner.TryGetValue(junction, out var owner) && owner && owner != car) return false;
            junctionOwner[junction] = car;
            return true;
        }

        public void Release(int junction, TrafficCar car)
        {
            if (junctionOwner.TryGetValue(junction, out var owner) && owner == car) junctionOwner.Remove(junction);
        }

        public string OwnerOf(int junction) =>
            junctionOwner.TryGetValue(junction, out var owner) && owner ? owner.name + "#" + owner.GetInstanceID() : "none";

        public bool IsClaimedBy(int junction, TrafficCar car) =>
            junctionOwner.TryGetValue(junction, out var owner) && owner == car;
    }
}
