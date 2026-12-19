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
            Refresh();
        }

        public void Refresh()
        {
            var roads = RoadNetwork.Instance;
            var manager = DeliveryManager.Instance;
            var target = manager ? manager.CurrentTargetPoint : null;
            if (!roads || !scooter || !target)
            {
                route.Clear();
                RouteDistance = -1f;
                NextTurn = default;
                return;
            }

            Vector3 from = scooter.transform.position, to = target.transform.position;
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

        /// <summary>Road distance when known, otherwise the given straight-line distance.</summary>
        public static float DistanceOr(float straightLine)
        {
            var gps = Instance;
            return gps && gps.RouteDistance >= 0f ? gps.RouteDistance : straightLine;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
