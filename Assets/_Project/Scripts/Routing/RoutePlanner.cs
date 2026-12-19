using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.Routing
{
    public enum TurnKind
    {
        None,
        Straight,
        Left,
        Right,
        TurnAround,
        Arrive
    }

    public struct TurnHint
    {
        public TurnKind kind;
        public float distance; // metres along the route to the turn (or to the destination)
    }

    /// <summary>
    /// Shortest routes on a road graph (nodes joined by straight edges), plus turn-by-turn
    /// hints. Pure C#, no scene needed, so it is tested directly in edit mode.
    /// </summary>
    public static class RoutePlanner
    {
        /// <summary>Closest point on any edge. Returns false if the graph has no edges.</summary>
        public static bool NearestOnGraph(IReadOnlyList<Vector3> nodes, IReadOnlyList<Vector2Int> edges, Vector3 p,
            out int edge, out Vector3 point)
        {
            edge = -1;
            point = p;
            float best = float.MaxValue;
            for (int e = 0; e < edges.Count; e++)
            {
                Vector3 a = nodes[edges[e].x], b = nodes[edges[e].y];
                Vector3 q = ClosestOnSegment(a, b, p);
                float d = Flat(q - p).sqrMagnitude;
                if (d < best) { best = d; edge = e; point = q; }
            }
            return edge >= 0;
        }

        /// <summary>
        /// Route along the roads from 'from' to 'to'. The result starts at the road point
        /// nearest 'from', runs through intersections and ends at the road point nearest 'to'.
        /// Fills 'route' and returns its length in metres (or -1 when no route exists).
        /// </summary>
        public static float Plan(IReadOnlyList<Vector3> nodes, IReadOnlyList<Vector2Int> edges, Vector3 from, Vector3 to,
            List<Vector3> route)
        {
            route.Clear();
            if (!NearestOnGraph(nodes, edges, from, out int startEdge, out Vector3 start) ||
                !NearestOnGraph(nodes, edges, to, out int endEdge, out Vector3 end))
                return -1f;

            if (startEdge == endEdge)
            {
                route.Add(start);
                route.Add(end);
                return Vector3.Distance(start, end);
            }

            // Dijkstra over the intersections. Two extra nodes stand for the start and end points.
            int n = nodes.Count, startId = n, endId = n + 1;
            var adjacency = new List<(int to, float cost)>[n + 2];
            for (int i = 0; i < adjacency.Length; i++) adjacency[i] = new List<(int, float)>(4);
            for (int e = 0; e < edges.Count; e++)
            {
                int a = edges[e].x, b = edges[e].y;
                float cost = Vector3.Distance(nodes[a], nodes[b]);
                adjacency[a].Add((b, cost));
                adjacency[b].Add((a, cost));
            }
            void Link(int id, Vector3 p, int e)
            {
                int a = edges[e].x, b = edges[e].y;
                float ca = Vector3.Distance(p, nodes[a]), cb = Vector3.Distance(p, nodes[b]);
                adjacency[id].Add((a, ca));
                adjacency[id].Add((b, cb));
                adjacency[a].Add((id, ca));
                adjacency[b].Add((id, cb));
            }
            Link(startId, start, startEdge);
            Link(endId, end, endEdge);

            var dist = new float[n + 2];
            var prev = new int[n + 2];
            var done = new bool[n + 2];
            for (int i = 0; i < dist.Length; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            dist[startId] = 0f;

            for (int iter = 0; iter < dist.Length; iter++)
            {
                int u = -1;
                float best = float.MaxValue;
                for (int i = 0; i < dist.Length; i++)
                    if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
                if (u < 0 || u == endId) break;
                done[u] = true;
                foreach (var (v, cost) in adjacency[u])
                {
                    float d = dist[u] + cost;
                    if (d < dist[v]) { dist[v] = d; prev[v] = u; }
                }
            }
            if (dist[endId] == float.MaxValue) return -1f;

            for (int v = endId; v >= 0; v = prev[v])
                route.Add(v == startId ? start : v == endId ? end : nodes[v]);
            route.Reverse();
            return dist[endId];
        }

        public static float Length(IReadOnlyList<Vector3> route)
        {
            float total = 0f;
            for (int i = 1; i < route.Count; i++) total += Vector3.Distance(route[i - 1], route[i]);
            return total;
        }

        /// <summary>
        /// The next instruction for a rider facing 'heading': turn around if the route starts
        /// behind them, otherwise the first left or right bend (over 30 degrees), or arrival.
        /// </summary>
        public static TurnHint NextTurn(IReadOnlyList<Vector3> route, Vector3 heading)
        {
            if (route == null || route.Count < 2) return new TurnHint { kind = TurnKind.None };

            float total = Length(route);
            int first = FirstStep(route);
            if (first > 0 && total > 15f)
            {
                Vector3 firstDir = Flat(route[first] - route[first - 1]);
                if (Vector3.Dot(firstDir.normalized, Flat(heading).normalized) < -0.5f)
                    return new TurnHint { kind = TurnKind.TurnAround, distance = 0f };
            }

            // Joining the route at an angle (e.g. standing in a junction facing a side road).
            if (first > 0)
            {
                Vector3 firstDir = Flat(route[first] - route[first - 1]);
                float join = Vector3.SignedAngle(Flat(heading), firstDir, Vector3.up);
                if (Mathf.Abs(join) > 45f && Mathf.Abs(join) <= 135f && total > 15f)
                    return new TurnHint { kind = join > 0f ? TurnKind.Right : TurnKind.Left, distance = 0f };
            }

            float along = 0f;
            for (int i = 1; i < route.Count - 1; i++)
            {
                along += Vector3.Distance(route[i - 1], route[i]);
                Vector3 dirIn = Flat(route[i] - route[i - 1]);
                Vector3 dirOut = Flat(route[i + 1] - route[i]);
                if (dirIn.sqrMagnitude < 0.01f || dirOut.sqrMagnitude < 0.01f) continue;
                float angle = Vector3.SignedAngle(dirIn, dirOut, Vector3.up); // positive = clockwise = right
                if (Mathf.Abs(angle) > 30f)
                    return new TurnHint { kind = angle > 0f ? TurnKind.Right : TurnKind.Left, distance = along };
            }
            return new TurnHint { kind = TurnKind.Arrive, distance = total };
        }

        static int FirstStep(IReadOnlyList<Vector3> route)
        {
            for (int i = 1; i < route.Count; i++)
                if (Flat(route[i] - route[i - 1]).sqrMagnitude > 0.25f) return i;
            return -1;
        }

        public static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-6f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            return a + ab * t;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
