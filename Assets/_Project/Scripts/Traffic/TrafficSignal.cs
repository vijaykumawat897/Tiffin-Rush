using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Vehicle;

namespace TiffinRush.Traffic
{
    public enum SignalLight { Green, Yellow, Red }

    /// <summary>
    /// Traffic lights at one junction. Roads pointing the same way share a group; the groups take
    /// turns: green, yellow, then a short all-red; the widest road gets the longest green. Traffic
    /// stops at the stop line on red (and on yellow when it can), except to turn left, which is
    /// always free. A rider who goes straight or turns right on red gets a fine.
    /// The scene builder places the poles and fills in the approaches.
    /// </summary>
    public class TrafficSignal : MonoBehaviour
    {
        static readonly Dictionary<int, TrafficSignal> byNode = new Dictionary<int, TrafficSignal>();
        static readonly List<TrafficSignal> all = new List<TrafficSignal>();

        /// <summary>The signal at road-graph node 'node', or null.</summary>
        public static TrafficSignal At(int node) => byNode.TryGetValue(node, out var s) && s ? s : null;
        public static IReadOnlyList<TrafficSignal> All => all;

        [Header("Junction")]
        public int node;
        [Tooltip("Neighbour node of each road coming in.")]
        public int[] approaches = new int[0];
        [Tooltip("Light group of each approach (same index as approaches).")]
        public int[] groups = new int[0];
        [Tooltip("Half width of each approach road, metres.")]
        public float[] halfWidths = new float[0];
        [Tooltip("Metres from the junction centre to the stop lines.")]
        public float stopDistance = 5.5f;
        [Tooltip("Stop line of each approach (same index as approaches); empty = stopDistance for all.")]
        public float[] stopDistances = new float[0];

        /// <summary>Metres from the centre to approach i's stop line.</summary>
        public float StopAt(int i) => stopDistances != null && i >= 0 && i < stopDistances.Length ? stopDistances[i] : stopDistance;

        /// <summary>Stop line of the road coming in from neighbour node 'from'.</summary>
        public float StopFrom(int from)
        {
            for (int i = 0; i < approaches.Length; i++) if (approaches[i] == from) return StopAt(i);
            return stopDistance;
        }

        [Header("Timing (seconds)")]
        [Tooltip("Green time of each light group (same index as the group numbers).")]
        public float[] groupGreen = new float[0];
        [Tooltip("Green time of a group not listed in groupGreen.")]
        public float green = 10f;
        public float yellow = 2f;
        public float allRed = 1f;
        [Tooltip("Where in the cycle this junction starts, so neighbours are not in step.")]
        public float offset;

        [Header("Lights (3 per approach: red, yellow, green)")]
        public Renderer[] lamps = new Renderer[0];
        public Material redOn, yellowOn, greenOn, lampOff;

        [Header("Fine")]
        public int redLightFine = 20;

        int shownPhase = -1;
        ScooterController scooter;
        int riderApproach = -1;   // the road the rider is on, near this junction
        int jumpedFrom = -1;      // crossed this road's stop line on red; judged by where they leave
        float jumpedTimer;
        float fineCooldown;
        Vector3[] dirs;           // junction centre -> each road

        int groupCount
        {
            get
            {
                int n = 1;
                foreach (int g in groups) n = Mathf.Max(n, g + 1);
                return n;
            }
        }

        public int GroupCount => groupCount;
        public Vector3 Center => transform.position;

        public float GreenOf(int group) => group >= 0 && group < groupGreen.Length && groupGreen[group] > 0f ? groupGreen[group] : green;
        float Slot(int group) => GreenOf(group) + yellow + allRed;

        public float CycleLength
        {
            get
            {
                float t = 0f;
                for (int g = 0; g < groupCount; g++) t += Slot(g);
                return t;
            }
        }

        void OnEnable()
        {
            byNode[node] = this;
            if (!all.Contains(this)) all.Add(this);
        }

        void OnDisable()
        {
            if (byNode.TryGetValue(node, out var s) && s == this) byNode.Remove(node);
            all.Remove(this);
        }

        void PhaseAt(float t, out int active, out float inSlot)
        {
            float c = Mathf.Repeat(t + offset, CycleLength);
            int count = groupCount;
            active = 0;
            while (active < count - 1 && c >= Slot(active)) { c -= Slot(active); active++; }
            inSlot = c;
        }

        /// <summary>The light group 'group' sees at time t.</summary>
        public SignalLight LightFor(int group, float t)
        {
            PhaseAt(t, out int active, out float inSlot);
            if (active != group) return SignalLight.Red;
            float g = GreenOf(group);
            return inSlot < g ? SignalLight.Green : inSlot < g + yellow ? SignalLight.Yellow : SignalLight.Red;
        }

        float Now => Time.time;

        /// <summary>The light for traffic arriving from neighbour node 'fromNode' (green if not an approach).</summary>
        public SignalLight LightFrom(int fromNode)
        {
            int i = System.Array.IndexOf(approaches, fromNode);
            return i < 0 ? SignalLight.Green : LightFor(groups[i], Now);
        }

        /// <summary>
        /// Traffic keeps left, so a left turn crosses nobody's path: it is free on red.
        /// True when going from 'a' through 'at' to 'b' bends left by more than about 30 degrees.
        /// </summary>
        public static bool IsLeftTurn(Vector3 a, Vector3 at, Vector3 b)
        {
            Vector3 dIn = TrafficLanes.Dir(a, at), dOut = TrafficLanes.Dir(at, b);
            return Vector3.Dot(dOut, TrafficLanes.Left(dIn)) > 0.5f;
        }

        void Update()
        {
            UpdateLamps();
            WatchRider();
        }

        void UpdateLamps()
        {
            // The phase changes only a few times a cycle; repaint then.
            PhaseAt(Now, out int active, out float inSlot);
            float g = GreenOf(active);
            int phase = active * 3 + (inSlot < g ? 0 : inSlot < g + yellow ? 1 : 2);
            if (phase == shownPhase) return;
            shownPhase = phase;
            for (int i = 0; i < approaches.Length; i++)
            {
                var light = LightFor(groups[i], Now);
                SetLamp(i * 3 + 0, light == SignalLight.Red ? redOn : lampOff);
                SetLamp(i * 3 + 1, light == SignalLight.Yellow ? yellowOn : lampOff);
                SetLamp(i * 3 + 2, light == SignalLight.Green ? greenOn : lampOff);
            }
        }

        void SetLamp(int index, Material m)
        {
            if (index < lamps.Length && lamps[index] && m) lamps[index].sharedMaterial = m;
        }

        // ------------------------------------------------------------------ red-light fines

        Vector3 DirTo(int i)
        {
            if (dirs == null || dirs.Length != approaches.Length)
            {
                var roads = RoadNetwork.Instance;
                if (!roads) return Vector3.forward;
                dirs = new Vector3[approaches.Length];
                for (int k = 0; k < dirs.Length; k++) dirs[k] = TrafficLanes.Dir(Center, roads.nodes[approaches[k]]);
            }
            return dirs[i];
        }

        /// <summary>
        /// Which road a point is on (beyond its stop line, within its width), or -1.
        /// 'along' is the distance from the junction centre along that road.
        /// </summary>
        public int ApproachAt(Vector3 p, out float along)
        {
            along = 0f;
            if (!RoadNetwork.Instance) return -1;
            Vector3 rel = p - Center;
            rel.y = 0f;
            for (int i = 0; i < approaches.Length; i++)
            {
                Vector3 u = DirTo(i);
                float a = Vector3.Dot(rel, u);
                float side = Mathf.Abs(Vector3.Dot(rel, TrafficLanes.Left(u)));
                if (a > StopAt(i) - 0.5f && a < StopAt(i) + 30f && side < halfWidths[i] + 0.5f)
                {
                    along = a;
                    return i;
                }
            }
            return -1;
        }

        /// <summary>From road index 'from' into road index 'to': a left turn?</summary>
        public bool IsLeftTurnBetween(int from, int to)
        {
            // Coming in along -DirTo(from), leaving along DirTo(to).
            return Vector3.Dot(DirTo(to), TrafficLanes.Left(-DirTo(from))) > 0.5f;
        }

        /// <summary>Would riding from road 'from' to road 'to' right now cost a fine?</summary>
        public bool WouldFine(int from, int to) =>
            LightFor(groups[from], Now) == SignalLight.Red && to != from && !IsLeftTurnBetween(from, to);

        void WatchRider()
        {
            fineCooldown -= Time.deltaTime;
            if (!scooter) scooter = FindFirstObjectByType<ScooterController>();
            if (!scooter) return;
            Vector3 p = scooter.transform.position;
            if ((p - Center).sqrMagnitude > (stopDistance + 35f) * (stopDistance + 35f))
            {
                riderApproach = -1;
                jumpedFrom = -1;
                return;
            }

            int now = ApproachAt(p, out _);
            if (now >= 0)
            {
                // Out of the junction onto a road: if they jumped a red, was it a (free) left turn?
                if (jumpedFrom >= 0 && now != jumpedFrom)
                {
                    if (!IsLeftTurnBetween(jumpedFrom, now) && fineCooldown <= 0f)
                    {
                        fineCooldown = 5f;
                        IssueFine();
                    }
                }
                jumpedFrom = -1; // judged, or backed out the way they came
                riderApproach = now;
                return;
            }
            if (jumpedFrom >= 0 && (jumpedTimer -= Time.deltaTime) <= 0f) jumpedFrom = -1;
            if (riderApproach < 0) return;

            // Left the road: into the junction (crossed the stop line) or off to the side?
            int i = riderApproach;
            riderApproach = -1;
            Vector3 u = DirTo(i);
            Vector3 rel = p - Center;
            rel.y = 0f;
            bool crossed = Vector3.Dot(rel, u) < StopAt(i) - 0.5f &&
                           Mathf.Abs(Vector3.Dot(rel, TrafficLanes.Left(u))) < halfWidths[i] + 1f;
            if (!crossed || scooter.SpeedKmh < 3f) return;
            if (LightFor(groups[i], Now) != SignalLight.Red) return;
            jumpedFrom = i;
            jumpedTimer = 10f;
        }

        void IssueFine()
        {
            int fine = redLightFine;
            var profile = RiderProfile.Instance;
            if (profile)
            {
                fine = Mathf.Min(fine, profile.Money);
                if (fine > 0 && profile.TrySpend(fine))
                {
                    if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(fine);
                    profile.Save();
                }
            }
            RedLightsRun++;
            if (DeliveryManager.Instance)
                DeliveryManager.Instance.ShowMessage(fine > 0 ? $"Jumped a red light! Fine ₹{fine}." : "Jumped a red light!", 3f);
        }

        /// <summary>Red lights the rider has run this session (tests).</summary>
        public static int RedLightsRun { get; set; }

        /// <summary>Tests: ride from road 'from' to road 'to' right now; fined if that breaks the light.</summary>
        public void DebugRide(int from, int to)
        {
            if (WouldFine(from, to)) IssueFine();
        }

        // ------------------------------------------------------------------ geometry shared with the builder

        /// <summary>Width of the road between two nodes (or 'fallback' when not recorded).</summary>
        public static float RoadWidth(RoadNetwork roads, int a, int b, float fallback)
        {
            for (int e = 0; e < roads.edges.Count; e++)
            {
                var edge = roads.edges[e];
                if ((edge.x == a && edge.y == b) || (edge.x == b && edge.y == a))
                {
                    float w = roads.WidthOf(e);
                    return w > 0f ? w : fallback;
                }
            }
            return fallback;
        }

        /// <summary>
        /// Stop-line distance at a junction: the same rule traffic uses for where noses stop
        /// (TrafficManager.JunctionHalfAt).
        /// </summary>
        /// <summary>A pole stands this far past where the straight footpath starts (rounded kerbs).</summary>
        public const float PoleBack = 0.6f;
        /// <summary>The stop line is this far before the pole, so a rider waiting at it sees the light just ahead.</summary>
        public const float LineBeforePole = 2.5f;

        /// <summary>Where an approach's pole stands: past the junction box, and past the kerb curve (rounded kerbs).</summary>
        public static float PoleDistance(float junctionStop, float footTrim) => Mathf.Max(junctionStop + 1f, footTrim + PoleBack);

        /// <summary>An approach's stop line, before its pole (see PoleDistance).</summary>
        public static float StopLine(float junctionStop, float footTrim) => PoleDistance(junctionStop, footTrim) + LineBeforePole;

        public static float StopDistanceAt(RoadNetwork roads, int node, float junctionHalf = 5.5f)
        {
            float half = junctionHalf;
            for (int e = 0; e < roads.edges.Count; e++)
            {
                var edge = roads.edges[e];
                if (edge.x != node && edge.y != node) continue;
                half = Mathf.Max(half, roads.WidthOf(e) * 0.5f + 1.5f);
            }
            return half;
        }

        /// <summary>
        /// Groups approaches that point roughly the same way (straight across from each other):
        /// they share a green.
        /// </summary>
        public static int[] GroupApproaches(Vector3 center, IList<Vector3> neighbours)
        {
            var result = new int[neighbours.Count];
            var axes = new List<Vector3>();
            for (int i = 0; i < neighbours.Count; i++)
            {
                Vector3 d = TrafficLanes.Dir(center, neighbours[i]);
                int g = axes.FindIndex(a => Mathf.Abs(Vector3.Dot(a, d)) > 0.8f);
                if (g < 0) { axes.Add(d); g = axes.Count - 1; }
                result[i] = g;
            }
            return result;
        }
    }
}
