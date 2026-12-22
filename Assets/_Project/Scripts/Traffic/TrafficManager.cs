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
        readonly List<Vector2Int> laneEdges = new List<Vector2Int>();
        readonly Dictionary<long, float> laneOffsets = new Dictionary<long, float>();
        float[] nodeHalf;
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

            BuildLaneGraph();
            if (laneEdges.Count == 0) return;
            SpawnAll(CountOverride ?? vehicleCount);
        }

        /// <summary>
        /// The roads traffic may drive: every road long enough for the longest vehicle to stop
        /// clear of both junctions, minus one of any pair of roads running side by side (their
        /// lanes would overlap), minus dead ends (vehicles never U-turn). On the grid town that
        /// is every road; on a real map it leaves short lanes and stubs to the rider.
        /// </summary>
        void BuildLaneGraph()
        {
            var nodes = roads.nodes;
            float longest = 0f;
            foreach (var p in vehiclePrefabs) if (p) longest = Mathf.Max(longest, p.length);

            // Each road's lane sits left of its centre line (or divider); wide junctions push the
            // stop lines back so waiting vehicles stay clear of the road they are joining.
            laneOffsets.Clear();
            nodeHalf = new float[nodes.Count];
            for (int i = 0; i < nodeHalf.Length; i++) nodeHalf[i] = junctionHalf;
            for (int i = 0; i < roads.edges.Count; i++)
            {
                var e = roads.edges[i];
                float width = roads.WidthOf(i);
                laneOffsets[Key(e.x, e.y)] = LaneOffsetFor(width, laneOffset);
                float half = Mathf.Max(junctionHalf, width * 0.5f + 1.5f);
                nodeHalf[e.x] = Mathf.Max(nodeHalf[e.x], half);
                nodeHalf[e.y] = Mathf.Max(nodeHalf[e.y], half);
            }

            var kept = new List<Vector2Int>();
            var lengths = new List<float>();
            foreach (var e in roads.edges)
            {
                float len = Vector3.Distance(nodes[e.x], nodes[e.y]);
                if (len >= nodeHalf[e.x] + nodeHalf[e.y] + longest + 2f) { kept.Add(e); lengths.Add(len); }
            }
            float Clearance(Vector2Int a, Vector2Int b) => LaneOffset(a.x, a.y) + LaneOffset(b.x, b.y) + 2.4f + 1f;

            // Side-by-side roads: keep the longer one.
            var drop = new bool[kept.Count];
            for (int i = 0; i < kept.Count; i++)
            for (int j = i + 1; j < kept.Count; j++)
            {
                if (drop[i] || drop[j]) continue;
                Vector2Int a = kept[i], b = kept[j];
                int shared = a.x == b.x || a.x == b.y ? a.x : a.y == b.x || a.y == b.y ? a.y : -1;
                if (shared >= 0)
                {
                    // Roads meeting at a sharp angle: their lanes overlap beyond the junction.
                    float skip = nodeHalf[shared] + longest, clearance = Clearance(a, b);
                    if (!SharpFork(nodes, a, b, shared, skip, clearance) && !SharpFork(nodes, b, a, shared, skip, clearance)) continue;
                }
                else if (SegmentDistance(nodes[a.x], nodes[a.y], nodes[b.x], nodes[b.y]) >= Clearance(a, b)) continue;
                if (lengths[i] >= lengths[j]) drop[j] = true; else drop[i] = true;
            }
            laneEdges.Clear();
            for (int i = 0; i < kept.Count; i++) if (!drop[i]) laneEdges.Add(kept[i]);

            // Trim dead ends until none are left, and roads that lead to a divider with no
            // allowed way on (vehicles would have to cross it).
            var degree = new int[nodes.Count];
            var rules = roads.Rules;
            bool trimmed = true;
            while (trimmed)
            {
                System.Array.Clear(degree, 0, degree.Length);
                foreach (var e in laneEdges) { degree[e.x]++; degree[e.y]++; }
                int before = laneEdges.Count;
                laneEdges.RemoveAll(e => degree[e.x] < 2 || degree[e.y] < 2);
                if (rules != null && laneEdges.Count == before)
                {
                    var adj = new List<int>[nodes.Count];
                    foreach (var e in laneEdges)
                    {
                        (adj[e.x] ??= new List<int>()).Add(e.y);
                        (adj[e.y] ??= new List<int>()).Add(e.x);
                    }
                    bool Stuck(int from, int at)
                    {
                        if (!rules.DividerThrough(at)) return false;
                        foreach (int o in adj[at]) if (o != from && rules.CanTurn(from, at, o)) return false;
                        return true;
                    }
                    laneEdges.RemoveAll(e => Stuck(e.x, e.y) || Stuck(e.y, e.x));
                }
                trimmed = laneEdges.Count != before;
            }

            neighbours = new List<int>[nodes.Count];
            for (int i = 0; i < neighbours.Length; i++) neighbours[i] = new List<int>(4);
            foreach (var e in laneEdges)
            {
                neighbours[e.x].Add(e.y);
                neighbours[e.y].Add(e.x);
            }
        }

        /// <summary>
        /// True if two roads leaving the same junction stay closer than 'clearance' somewhere
        /// past 'skip' metres from it (where vehicles drive their lanes rather than turn).
        /// </summary>
        static bool SharpFork(List<Vector3> nodes, Vector2Int a, Vector2Int b, int shared, float skip, float clearance)
        {
            Vector3 n = nodes[shared];
            Vector3 pa = nodes[a.x == shared ? a.y : a.x], pb = nodes[b.x == shared ? b.y : b.x];
            float lenA = Vector3.Distance(n, pa);
            for (float d = skip; d <= lenA; d += 2f)
            {
                Vector3 p = Vector3.Lerp(n, pa, d / lenA);
                if (SegmentDistance(p, p, n, pb) < clearance) return true;
            }
            return false;
        }

        static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float PointTo(Vector3 p, Vector3 s0, Vector3 s1)
            {
                Vector3 seg = s1 - s0;
                seg.y = 0f;
                Vector3 rel = p - s0;
                rel.y = 0f;
                float t = Mathf.Clamp01(Vector3.Dot(rel, seg) / Mathf.Max(seg.sqrMagnitude, 1e-4f));
                return (rel - seg * t).magnitude;
            }
            // Crossing segments are 0 apart.
            float Cross(Vector3 o, Vector3 p, Vector3 q) => (p.x - o.x) * (q.z - o.z) - (p.z - o.z) * (q.x - o.x);
            if (Cross(a, b, c) * Cross(a, b, d) < 0f && Cross(c, d, a) * Cross(c, d, b) < 0f) return 0f;
            return Mathf.Min(Mathf.Min(PointTo(a, c, d), PointTo(b, c, d)), Mathf.Min(PointTo(c, a, b), PointTo(d, a, b)));
        }

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        /// <summary>
        /// Lane centre distance from the road's centre line for a road of this width: the
        /// standard offset on lanes, mid-carriageway on two-lane roads, and mid-way between the
        /// divider and the kerb on divided roads. Width 0 (not recorded) gives the standard offset.
        /// </summary>
        public static float LaneOffsetFor(float width, float standard)
        {
            if (width < 9f) return standard;
            if (width < RoadNetwork.DividedWidth) return width * 0.25f - 0.15f;
            float divider = World.CityGenerator.DividerWidth * 0.5f;
            return divider + (width * 0.5f - divider) * 0.5f;
        }

        /// <summary>Lane offset on the road between nodes a and b.</summary>
        public float LaneOffset(int a, int b) => laneOffsets.TryGetValue(Key(a, b), out float o) ? o : laneOffset;

        /// <summary>Distance from junction 'node' to where vehicle noses stop.</summary>
        public float JunctionHalfAt(int node) => nodeHalf != null && node >= 0 && node < nodeHalf.Length ? nodeHalf[node] : junctionHalf;

        /// <summary>Where vehicles coming into 'node' from 'from' stop: at a signal, that road's painted stop line.</summary>
        public float StopHalfAt(int node, int from)
        {
            float half = JunctionHalfAt(node);
            var signal = TrafficSignal.At(node);
            return signal ? Mathf.Max(half, signal.StopFrom(from)) : half;
        }

        /// <summary>Roads traffic drives on (see BuildLaneGraph).</summary>
        public IReadOnlyList<Vector2Int> LaneEdges => laneEdges;

        /// <summary>
        /// A node where only two lane roads meet is a bend, not a junction: vehicles from both
        /// directions use their own lanes, so nobody has to wait for it.
        /// </summary>
        public bool IsBend(int node) => neighbours != null && neighbours[node].Count == 2;

        /// <summary>True when the path a→b→c hardly turns (no need to slow down for it).</summary>
        public bool IsGentle(int a, int b, int c)
        {
            Vector3 d1 = TrafficLanes.Dir(roads.nodes[a], roads.nodes[b]);
            Vector3 d2 = TrafficLanes.Dir(roads.nodes[b], roads.nodes[c]);
            return Vector3.Dot(d1, d2) > 0.9f;
        }

        void SpawnAll(int count)
        {
            var scooter = FindFirstObjectByType<ScooterController>();
            Vector3 player = scooter ? scooter.transform.position : new Vector3(9999f, 0f, 9999f);
            var parent = new GameObject("Traffic").transform;
            int guard = 0;
            while (cars.Count < count && guard++ < count * 40)
            {
                var edge = laneEdges[Random.Range(0, laneEdges.Count)];
                bool flip = Random.value < 0.5f;
                int from = flip ? edge.y : edge.x, to = flip ? edge.x : edge.y;
                Vector3 a = roads.nodes[from], b = roads.nodes[to];
                float offset = LaneOffset(from, to);
                Vector3 start = TrafficLanes.LaneStart(a, b, offset, JunctionHalfAt(from));
                Vector3 stop = TrafficLanes.StopLine(a, b, offset, StopHalfAt(to, from));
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
            // Never across a divider (left in, left out where it runs past a lane).
            var rules = roads.Rules;
            if (rules != null && rules.DividerThrough(at))
            {
                var allowed = new List<int>(options.Count);
                foreach (int o in options) if (o != from && rules.CanTurn(from, at, o)) allowed.Add(o);
                if (allowed.Count > 0) return allowed[Random.Range(0, allowed.Count)];
            }
            int pick;
            do pick = options[Random.Range(0, options.Count)];
            while (pick == from);
            return pick;
        }

        public bool TryClaim(int junction, TrafficCar car)
        {
            if (IsBend(junction)) return true;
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

        public bool IsClaimedBy(int junction, TrafficCar car) => IsBend(junction) ||
            junctionOwner.TryGetValue(junction, out var owner) && owner == car;
    }
}
