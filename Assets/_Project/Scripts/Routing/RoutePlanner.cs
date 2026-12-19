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

        /// <summary>
        /// Like Plan, but obeying dividers: no turns across a divider, and on a divided road you
        /// start off the way your side of the road runs and arrive on the destination's side.
        /// Searches over (came from, at) pairs, since what you may do next depends on how you got there.
        /// </summary>
        public static float Plan(IReadOnlyList<Vector3> nodes, IReadOnlyList<Vector2Int> edges, Vector3 from, Vector3 to,
            List<Vector3> route, RoadRules rules)
        {
            if (rules == null || !rules.AnyDivided) return Plan(nodes, edges, from, to, route);
            route.Clear();
            if (!NearestOnGraph(nodes, edges, from, out int startEdge, out Vector3 start) ||
                !NearestOnGraph(nodes, edges, to, out int endEdge, out Vector3 end))
                return -1f;

            Vector2 F(Vector3 v) => new Vector2(v.x, v.z);
            int sa = edges[startEdge].x, sb = edges[startEdge].y, ea = edges[endEdge].x, eb = edges[endEdge].y;
            bool startToB = true, startToA = true, endFromA = true, endFromB = true;
            if (rules.IsDivided(startEdge))
            {
                float side = RoadRules.Side(F(from), F(nodes[sa]), F(nodes[sb]));
                if (side > 0.8f) startToA = false; else if (side < -0.8f) startToB = false;
            }
            if (rules.IsDivided(endEdge))
            {
                float side = RoadRules.Side(F(to), F(nodes[ea]), F(nodes[eb]));
                if (side > 0.5f) endFromB = false; else if (side < -0.5f) endFromA = false;
            }

            if (startEdge == endEdge)
            {
                float ts = Vector3.Dot(start - nodes[sa], nodes[sb] - nodes[sa]);
                float te = Vector3.Dot(end - nodes[sa], nodes[sb] - nodes[sa]);
                if ((te >= ts && startToB && endFromA) || (te <= ts && startToA && endFromB))
                {
                    route.Add(start);
                    route.Add(end);
                    return Vector3.Distance(start, end);
                }
            }

            var at = new List<int>[nodes.Count];
            for (int i = 0; i < at.Length; i++) at[i] = new List<int>(4);
            for (int e = 0; e < edges.Count; e++) { at[edges[e].x].Add(edges[e].y); at[edges[e].y].Add(edges[e].x); }

            // States: (came from, at node). Ids are handed out as states are first reached.
            var ids = new Dictionary<long, int>();
            var stateFrom = new List<int>();
            var stateAt = new List<int>();
            var dist = new List<float>();
            var prev = new List<int>();
            const int StartState = -2;
            float endDist = float.MaxValue;
            int endPrev = -1;
            var heap = new SortedSet<(float d, int id)>();

            void Reach(int fromNode, int atNode, float d, int parent)
            {
                long key = ((long)fromNode << 32) | (uint)atNode;
                if (!ids.TryGetValue(key, out int id))
                {
                    id = stateFrom.Count;
                    ids[key] = id;
                    stateFrom.Add(fromNode); stateAt.Add(atNode); dist.Add(float.MaxValue); prev.Add(-1);
                }
                if (d >= dist[id]) return;
                if (dist[id] < float.MaxValue) heap.Remove((dist[id], id));
                dist[id] = d;
                prev[id] = parent;
                heap.Add((d, id));
            }
            if (startToB) Reach(sa, sb, Vector3.Distance(start, nodes[sb]), StartState);
            if (startToA) Reach(sb, sa, Vector3.Distance(start, nodes[sa]), StartState);

            while (heap.Count > 0)
            {
                var (d, id) = heap.Min;
                heap.Remove(heap.Min);
                if (d >= endDist) break;
                int u = stateAt[id], p = stateFrom[id];
                // Onto the destination's road?
                if (u == ea && endFromA && rules.CanTurn(p, ea, eb))
                {
                    float total = d + Vector3.Distance(nodes[ea], end);
                    if (total < endDist) { endDist = total; endPrev = id; }
                }
                if (u == eb && endFromB && rules.CanTurn(p, eb, ea))
                {
                    float total = d + Vector3.Distance(nodes[eb], end);
                    if (total < endDist) { endDist = total; endPrev = id; }
                }
                foreach (int v in at[u])
                {
                    if (!rules.CanTurn(p, u, v)) continue;
                    Reach(u, v, d + Vector3.Distance(nodes[u], nodes[v]), id);
                }
            }
            if (endPrev < 0) return -1f;

            route.Add(end);
            for (int s = endPrev; s != StartState && s >= 0; s = prev[s]) route.Add(nodes[stateAt[s]]);
            route.Add(start);
            route.Reverse();
            return endDist;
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
