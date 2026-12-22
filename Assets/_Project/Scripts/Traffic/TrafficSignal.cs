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
    /// turns: green, yellow, then a short all-red. Traffic stops at the stop line on red (and on
    /// yellow when it can). A rider who crosses a stop line on red gets a fine.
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

        [Header("Timing (seconds)")]
        public float green = 10f;
        public float yellow = 2.5f;
        public float allRed = 1.5f;
        [Tooltip("Where in the cycle this junction starts, so neighbours are not in step.")]
        public float offset;

        [Header("Lights (3 per approach: red, yellow, green)")]
        public Renderer[] lamps = new Renderer[0];
        public Material redOn, yellowOn, greenOn, lampOff;

        [Header("Fine")]
        public int redLightFine = 50;

        int shownPhase = -1;
        ScooterController scooter;
        int riderApproach = -1;
        float fineCooldown;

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

        public float CycleLength => groupCount * (green + yellow + allRed);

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

        /// <summary>The light group 'group' sees at time t.</summary>
        public SignalLight LightFor(int group, float t)
        {
            float slot = green + yellow + allRed;
            float c = Mathf.Repeat(t + offset, slot * groupCount);
            int active = Mathf.FloorToInt(c / slot);
            if (active != group) return SignalLight.Red;
            float inSlot = c - active * slot;
            return inSlot < green ? SignalLight.Green : inSlot < green + yellow ? SignalLight.Yellow : SignalLight.Red;
        }

        float Now => Time.time;

        /// <summary>The light for traffic arriving from neighbour node 'fromNode' (green if not an approach).</summary>
        public SignalLight LightFrom(int fromNode)
        {
            int i = System.Array.IndexOf(approaches, fromNode);
            return i < 0 ? SignalLight.Green : LightFor(groups[i], Now);
        }

        /// <summary>Seconds of yellow left for that approach (0 when not yellow).</summary>
        public float YellowLeft(int fromNode)
        {
            int i = System.Array.IndexOf(approaches, fromNode);
            if (i < 0) return 0f;
            float slot = green + yellow + allRed;
            float c = Mathf.Repeat(Now + offset, slot * groupCount) - groups[i] * slot;
            return c >= green && c < green + yellow ? green + yellow - c : 0f;
        }

        void Update()
        {
            UpdateLamps();
            WatchRider();
        }

        void UpdateLamps()
        {
            // Phase index changes only a few times a cycle; repaint then.
            float slot = green + yellow + allRed;
            float c = Mathf.Repeat(Now + offset, slot * groupCount);
            int active = Mathf.FloorToInt(c / slot);
            float inSlot = c - active * slot;
            int phase = active * 3 + (inSlot < green ? 0 : inSlot < green + yellow ? 1 : 2);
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

        /// <summary>
        /// Which approach a point is on (beyond its stop line, within its road), or -1.
        /// 'along' is the distance from the junction centre along that road.
        /// </summary>
        public int ApproachAt(Vector3 p, out float along)
        {
            along = 0f;
            var roads = RoadNetwork.Instance;
            if (!roads) return -1;
            Vector3 rel = p - Center;
            rel.y = 0f;
            for (int i = 0; i < approaches.Length; i++)
            {
                Vector3 u = TrafficLanes.Dir(Center, roads.nodes[approaches[i]]);
                float a = Vector3.Dot(rel, u);
                float side = Mathf.Abs(Vector3.Dot(rel, TrafficLanes.Left(u)));
                if (a > stopDistance - 0.5f && a < stopDistance + 30f && side < halfWidths[i] + 0.5f)
                {
                    along = a;
                    return i;
                }
            }
            return -1;
        }

        void WatchRider()
        {
            fineCooldown -= Time.deltaTime;
            if (!scooter) scooter = FindFirstObjectByType<ScooterController>();
            if (!scooter) return;
            Vector3 p = scooter.transform.position;
            if ((p - Center).sqrMagnitude > (stopDistance + 35f) * (stopDistance + 35f)) { riderApproach = -1; return; }

            int now = ApproachAt(p, out _);
            if (now >= 0) { riderApproach = now; return; }
            if (riderApproach < 0) return;

            // Left the approach: into the junction (crossed the stop line) or off to the side?
            var roads = RoadNetwork.Instance;
            int i = riderApproach;
            riderApproach = -1;
            Vector3 u = TrafficLanes.Dir(Center, roads.nodes[approaches[i]]);
            Vector3 rel = p - Center;
            rel.y = 0f;
            bool crossed = Vector3.Dot(rel, u) < stopDistance - 0.5f &&
                           Mathf.Abs(Vector3.Dot(rel, TrafficLanes.Left(u))) < halfWidths[i] + 1f;
            if (!crossed || fineCooldown > 0f || scooter.SpeedKmh < 3f) return;
            if (LightFor(groups[i], Now) != SignalLight.Red) return;
            fineCooldown = 5f;
            IssueFine();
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

        /// <summary>Tests: run the fine check as if the rider just crossed approach i's stop line.</summary>
        public void DebugCrossFrom(int approachIndex)
        {
            if (LightFor(groups[approachIndex], Now) == SignalLight.Red) IssueFine();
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
