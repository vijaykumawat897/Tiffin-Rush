using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.Routing
{
    /// <summary>
    /// Keeps a road route from the scooter to the current pickup or drop-off, refreshed a few
    /// times a second (so a wrong turn simply produces a new route). The minimap draws it and
    /// the HUD shows the next turn.
    /// </summary>
    public class GpsNavigator : MonoBehaviour
    {
        public static GpsNavigator Instance { get; private set; }

        [Tooltip("Seconds between route updates.")]
        public float refreshInterval = 0.25f;

        readonly List<Vector3> route = new List<Vector3>();
        ScooterController scooter;
        float nextRefresh;

        /// <summary>Road points from the scooter's nearest road position to the target's.</summary>
        public IReadOnlyList<Vector3> Route => route;
        public bool HasRoute => route.Count >= 2;
        /// <summary>Distance by road to the target in metres (-1 when there is no route).</summary>
        public float RouteDistance { get; private set; } = -1f;
        public TurnHint NextTurn { get; private set; }

        [Tooltip("A waypoint counts as reached within this many metres.")]
        public float arriveRadius = 12f;

        /// <summary>A place picked on the city map. While set, the GPS routes here instead of to the order.</summary>
        public bool HasWaypoint { get; private set; }
        public Vector3 WaypointPosition { get; private set; }
        public string WaypointName { get; private set; } = "";

        /// <summary>Where the GPS is heading: the waypoint, else the current pickup or drop-off.</summary>
        public bool TryGetTarget(out Vector3 position)
        {
            if (HasWaypoint) { position = WaypointPosition; return true; }
            var manager = DeliveryManager.Instance;
            var point = manager ? manager.CurrentTargetPoint : null;
            position = point ? point.transform.position : Vector3.zero;
            return point;
        }

        public void SetWaypoint(Vector3 position, string name)
        {
            HasWaypoint = true;
            WaypointPosition = position;
            WaypointName = string.IsNullOrEmpty(name) ? "Pin" : name;
            Refresh();
        }

        public void ClearWaypoint()
        {
            if (!HasWaypoint) return;
            HasWaypoint = false;
            WaypointName = "";
            Refresh();
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start() => scooter = FindFirstObjectByType<ScooterController>();

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshInterval;
            CheckWaypointReached();
            Refresh();
        }

        public void Refresh()
        {
            var roads = RoadNetwork.Instance;
            bool hasTarget = TryGetTarget(out Vector3 to);
            if (!roads || !scooter || !hasTarget)
            {
                route.Clear();
                RouteDistance = -1f;
                NextTurn = default;
                return;
            }

            Vector3 from = scooter.transform.position;
            float length = roads.Plan(from, to, route);
            if (length < 0f)
            {
                RouteDistance = -1f;
                NextTurn = default;
                return;
            }
            // Add the short hops on and off the road so the total matches the real trip.
            RouteDistance = length + Flat(route[route.Count - 1] - to).magnitude;
            var hint = RoutePlanner.NextTurn(route, scooter.transform.forward);
            if (hint.kind == TurnKind.Arrive) hint.distance = RouteDistance;
            NextTurn = hint;
        }

        void CheckWaypointReached()
        {
            if (!HasWaypoint || !scooter) return;
            if (Flat(scooter.transform.position - WaypointPosition).magnitude > arriveRadius) return;
            string name = WaypointName;
            ClearWaypoint();
            if (DeliveryManager.Instance)
                DeliveryManager.Instance.ShowMessage(DeliveryManager.Instance.HasOrder
                    ? $"Arrived at {name}. GPS is back on your order."
                    : $"Arrived at {name}.", 3f);
        }

        /// <summary>
        /// Road distance to the order target when the GPS is routing there, otherwise the given
        /// straight-line distance (for example while heading to a waypoint instead).
        /// </summary>
        public static float DistanceOr(float straightLine)
        {
            var gps = Instance;
            return gps && !gps.HasWaypoint && gps.RouteDistance >= 0f ? gps.RouteDistance : straightLine;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
