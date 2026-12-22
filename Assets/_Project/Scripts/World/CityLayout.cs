using System;
using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.World
{
    /// <summary>A city file made by Tools/osm2city.js: roads as a graph, in metres from the SW corner.</summary>
    [Serializable]
    public class CityFile
    {
        public string name;
        public float size;
        public string attribution;
        public CityNode[] nodes;
        public CityEdge[] edges;
        [Tooltip("True when the road picker marked the divider gaps and signals by hand.")]
        public bool markers;
        /// <summary>Nodes with a gap in the divider (when markers is set).</summary>
        public int[] dividerGaps;
        /// <summary>Nodes with traffic lights (when markers is set).</summary>
        public int[] signals;
    }

    [Serializable]
    public class CityNode
    {
        public float x, z;
    }

    [Serializable]
    public class CityEdge
    {
        public int a, b;
        public string kind;
        public float width;
    }

    /// <summary>A place by the road: a point on an edge's centre line and the side facing away from it.</summary>
    public struct RoadSpot
    {
        public int edge;
        public Vector2 roadPoint;   // on the centre line
        public Vector2 along;       // unit, along the road
        public Vector2 outward;     // unit, from the road towards the plot
        public float halfWidth;

        public Vector3 At(float fromCenter, float y = 0f)
        {
            Vector2 p = roadPoint + outward * fromCenter;
            return new Vector3(p.x, y, p.y);
        }

        /// <summary>Facing away from the road (the way places are built: forward = towards the plot).</summary>
        public Quaternion Facing => Quaternion.LookRotation(new Vector3(outward.x, 0f, outward.y));
    }

    /// <summary>One building plot: a box set back from the road, facing it.</summary>
    public struct Lot
    {
        public Vector2 center;
        public Vector2 along;       // unit, parallel to the road
        public Vector2 outward;     // unit, away from the road
        public float halfFront, halfDepth, height;
        public int color;
        public bool shop;
        public bool tank;
        public int awning;
    }

    /// <summary>
    /// Shared maths for cities built from map data: where the roads are, which roadside spots
    /// have room for a building behind them, and the building plots that fill the gaps.
    /// The editor uses it to place restaurants and pumps; CityGenerator uses it at load time.
    /// Same file + same seed = the same city every time.
    /// </summary>
    public class CityLayout
    {
        public const float FootpathWidth = 1.5f;
        public const float BuildingSetback = 2.5f; // from the road edge to the building front

        struct Segment
        {
            public Vector2 a, b;
            public float half;
        }

        public readonly CityFile File;
        public readonly float Size;
        public readonly Vector2[] Nodes;
        public readonly float[] NodeRadius;  // half the widest road meeting there
        readonly List<Segment> segments = new List<Segment>();
        readonly Dictionary<long, List<int>> segmentCells = new Dictionary<long, List<int>>();
        const float Cell = 25f;
        const float Reach = 20f; // RoadClearance is exact up to this far from a road

        /// <summary>
        /// A stretch of divider between openings gets one U-turn gap per full this-many metres,
        /// spaced evenly (a 435 m stretch gets 2, a 385 m stretch 1, a 190 m stretch none).
        /// </summary>
        public const float UTurnSpacing = 200f;
        /// <summary>A U-turn gap moves to a colony lane junction this close to its ideal spot.</summary>
        const float GapSnap = 35f;

        /// <summary>Nodes with a U-turn gap in the divider.</summary>
        public readonly List<int> DividerGaps = new List<int>();
        /// <summary>Junctions marked for traffic lights in the road picker (when HasMarkers).</summary>
        public readonly List<int> MarkedSignals = new List<int>();
        /// <summary>Divider gaps and signals were placed by hand: use them instead of the automatic rules.</summary>
        public bool HasMarkers => File.markers;
        /// <summary>Turn rules from the dividers (null when the city has no divided roads).</summary>
        public readonly Routing.RoadRules Rules;

        public CityLayout(CityFile file)
        {
            File = file;
            Size = file.size;
            if (file.markers)
            {
                if (file.dividerGaps != null)
                    foreach (int n in file.dividerGaps) if (n >= 0 && n < file.nodes.Length) DividerGaps.Add(n);
                if (file.signals != null)
                    foreach (int n in file.signals) if (n >= 0 && n < file.nodes.Length) MarkedSignals.Add(n);
            }
            else AddUTurnGaps(file, DividerGaps);
            Nodes = new Vector2[file.nodes.Length];
            for (int i = 0; i < Nodes.Length; i++) Nodes[i] = new Vector2(file.nodes[i].x, file.nodes[i].z);
            NodeRadius = new float[Nodes.Length];
            foreach (var e in file.edges)
            {
                NodeRadius[e.a] = Mathf.Max(NodeRadius[e.a], e.width * 0.5f);
                NodeRadius[e.b] = Mathf.Max(NodeRadius[e.b], e.width * 0.5f);
                AddSegment(Nodes[e.a], Nodes[e.b], e.width * 0.5f);
            }
            var rules = MakeRules(file, DividerGaps);
            Rules = rules.AnyDivided ? rules : null;
        }

        static Routing.RoadRules MakeRules(CityFile file, IEnumerable<int> gaps)
        {
            var nodes = new List<Vector2>(file.nodes.Length);
            foreach (var n in file.nodes) nodes.Add(new Vector2(n.x, n.z));
            var edges = new List<Vector2Int>(file.edges.Length);
            var widths = new List<float>(file.edges.Length);
            foreach (var e in file.edges) { edges.Add(new Vector2Int(e.a, e.b)); widths.Add(e.width); }
            return new Routing.RoadRules(nodes, edges, widths, gaps);
        }

        /// <summary>
        /// Gives every unbroken stretch of divider evenly spaced U-turn gaps (see UTurnSpacing): at a colony lane junction near the ideal spot if there is one, otherwise at
        /// a new node in the road's middle. Changes the file's nodes and edges in place.
        /// </summary>
        static void AddUTurnGaps(CityFile file, List<int> gaps)
        {
            if (file.edges == null) return;
            var rules = MakeRules(file, null);
            if (!rules.AnyDivided) return;
            Vector2 P(int n) => new Vector2(file.nodes[n].x, file.nodes[n].z);
            var at = new List<int>[file.nodes.Length];
            for (int i = 0; i < at.Length; i++) at[i] = new List<int>();
            for (int e = 0; e < file.edges.Length; e++) { at[file.edges[e].a].Add(e); at[file.edges[e].b].Add(e); }

            var seen = new bool[file.edges.Length];
            var splits = new List<(int edge, Vector2 point)>();
            for (int s = 0; s < file.edges.Length; s++)
            {
                if (seen[s] || !rules.IsDivided(s)) continue;
                // Grow the run both ways through nodes the divider runs past.
                seen[s] = true;
                var path = new LinkedList<(int node, int edge)>(); // node, and the edge leading to it
                path.AddLast((file.edges[s].a, -1));
                path.AddLast((file.edges[s].b, s));
                for (int dir = 0; dir < 2; dir++)
                {
                    int node = dir == 0 ? file.edges[s].b : file.edges[s].a;
                    int came = s;
                    while (rules.DividerThrough(node))
                    {
                        int next = -1;
                        foreach (int e in at[node]) if (e != came && rules.IsDivided(e) && !seen[e]) { next = e; break; }
                        if (next < 0) break;
                        seen[next] = true;
                        node = file.edges[next].a == node ? file.edges[next].b : file.edges[next].a;
                        if (dir == 0) path.AddLast((node, next));
                        else
                        {
                            // Prepending: the edge belongs to the node that was first so far.
                            var first = path.First.Value;
                            path.RemoveFirst();
                            path.AddFirst((first.node, next));
                            path.AddFirst((node, -1));
                        }
                        came = next;
                    }
                }
                var list = new List<(int node, int edge)>(path);
                var along = new float[list.Count];
                for (int i = 1; i < list.Count; i++) along[i] = along[i - 1] + Vector2.Distance(P(list[i - 1].node), P(list[i].node));
                float length = along[along.Length - 1];
                int count = Mathf.FloorToInt(length / UTurnSpacing);
                for (int k = 1; k <= count; k++)
                {
                    float target = length * k / (count + 1);
                    int best = -1;
                    float bestOff = GapSnap;
                    for (int i = 1; i < list.Count - 1; i++)
                    {
                        if (at[list[i].node].Count < 3) continue; // a colony lane junction, not a bare bend
                        float off = Mathf.Abs(along[i] - target);
                        if (off < bestOff) { bestOff = off; best = list[i].node; }
                    }
                    if (best >= 0) { gaps.Add(best); continue; }
                    for (int i = 1; i < list.Count; i++)
                        if (along[i] >= target)
                        {
                            float t = (target - along[i - 1]) / Mathf.Max(0.01f, along[i] - along[i - 1]);
                            splits.Add((list[i].edge, Vector2.Lerp(P(list[i - 1].node), P(list[i].node), t)));
                            break;
                        }
                }
            }
            if (splits.Count == 0) return;

            var nodes = new List<CityNode>(file.nodes);
            var edges = new List<CityEdge>(file.edges);
            foreach (var (edge, point) in splits)
            {
                // The edge may already have been split: use whichever piece is nearest the point.
                int e = edge;
                float bestD = float.MaxValue;
                for (int i = 0; i < edges.Count; i++)
                {
                    if (i != edge && i < file.edges.Length) continue;
                    if (edges[i].width != file.edges[edge].width) continue;
                    var a = new Vector2(nodes[edges[i].a].x, nodes[edges[i].a].z);
                    var b = new Vector2(nodes[edges[i].b].x, nodes[edges[i].b].z);
                    Vector2 ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                    float d = Vector2.Distance(a + ab * t, point);
                    if (d < bestD) { bestD = d; e = i; }
                }
                var old = edges[e];
                int n = nodes.Count;
                nodes.Add(new CityNode { x = point.x, z = point.y });
                edges[e] = new CityEdge { a = old.a, b = n, kind = old.kind, width = old.width };
                edges.Add(new CityEdge { a = n, b = old.b, kind = old.kind, width = old.width });
                gaps.Add(n);
            }
            file.nodes = nodes.ToArray();
            file.edges = edges.ToArray();
        }

        public static CityLayout FromJson(string json) => new CityLayout(JsonUtility.FromJson<CityFile>(json));

        public bool IsWide(int edge) => File.edges[edge].width >= 9f;
        public float EdgeLength(int edge) => Vector2.Distance(Nodes[File.edges[edge].a], Nodes[File.edges[edge].b]);

        // ------------------------------------------------------------------ Road lookups

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        void AddSegment(Vector2 a, Vector2 b, float half)
        {
            int id = segments.Count;
            segments.Add(new Segment { a = a, b = b, half = half });
            float pad = half + Reach;
            int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - pad) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + pad) / Cell);
            int y0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - pad) / Cell), y1 = Mathf.FloorToInt((Mathf.Max(a.y, b.y) + pad) / Cell);
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
            {
                long k = Key(x, y);
                if (!segmentCells.TryGetValue(k, out var list)) segmentCells[k] = list = new List<int>();
                list.Add(id);
            }
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Distance from p to the nearest road surface (negative = on a road). At most Reach.</summary>
        public float RoadClearance(Vector2 p)
        {
            float best = Reach;
            if (!segmentCells.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var list)) return best;
            foreach (int i in list)
            {
                var s = segments[i];
                best = Mathf.Min(best, DistanceToSegment(p, s.a, s.b) - s.half);
            }
            return best;
        }

        public bool InsideTown(Vector2 p, float margin) =>
            p.x >= margin && p.y >= margin && p.x <= Size - margin && p.y <= Size - margin;

        // ------------------------------------------------------------------ Roadside spots

        /// <summary>
        /// Spots along every road (both sides, every 'step' metres, clear of the junctions)
        /// where a plot 'depth' deep and 2 × 'halfWidth' wide behind the footpath is free of roads.
        /// </summary>
        public List<RoadSpot> Spots(float step, float depth, float halfWidth, Func<int, bool> edgeFilter = null)
        {
            var spots = new List<RoadSpot>();
            for (int e = 0; e < File.edges.Length; e++)
            {
                if (edgeFilter != null && !edgeFilter(e)) continue;
                var edge = File.edges[e];
                Vector2 a = Nodes[edge.a], b = Nodes[edge.b];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f);
                Vector2 left = new Vector2(-dir.y, dir.x);
                float half = edge.width * 0.5f;
                float start = NodeRadius[edge.a] + halfWidth + 3f, end = len - NodeRadius[edge.b] - halfWidth - 3f;
                for (float t = start; t <= end; t += step)
                foreach (float side in new[] { 1f, -1f })
                {
                    var spot = new RoadSpot
                    {
                        edge = e, roadPoint = a + dir * t, along = dir, outward = left * side, halfWidth = half
                    };
                    if (PlotIsFree(spot, depth, halfWidth)) spots.Add(spot);
                }
            }
            return spots;
        }

        bool PlotIsFree(RoadSpot s, float depth, float halfWidth)
        {
            float front = s.halfWidth + 0.5f;
            for (float d = 0f; d <= depth; d += 2.5f)
            for (float w = -halfWidth; w <= halfWidth; w += 2f)
            {
                Vector2 p = s.roadPoint + s.outward * (front + d) + s.along * w;
                if (!InsideTown(p, 4f)) return false;
                // Points over the spot's own road edge are fine; anything else must be off the roads.
                if (d > 0.1f && RoadClearance(p) < 0.5f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ Buildings

        /// <summary>
        /// Building plots along both sides of every road, set back behind the footpath, never on
        /// a road, never overlapping each other or the keep-clear circles (x, z, radius).
        /// </summary>
        public List<Lot> PlanBuildings(int seed, IList<Vector3> keepClear, int wallColors, int awningColors)
        {
            var rng = new System.Random(seed);
            float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);
            var lots = new List<Lot>();
            var lotCells = new Dictionary<long, List<int>>();

            for (int e = 0; e < File.edges.Length; e++)
            {
                var edge = File.edges[e];
                Vector2 a = Nodes[edge.a], b = Nodes[edge.b];
                float len = Vector2.Distance(a, b);
                if (len < 6f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 left = new Vector2(-dir.y, dir.x);
                float half = edge.width * 0.5f;
                bool wide = edge.width >= 9f;
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector2 outward = left * side;
                    float t = NodeRadius[edge.a] + 2f, end = len - NodeRadius[edge.b] - 2f;
                    while (t < end - 4f)
                    {
                        float front = Mathf.Min(Range(7f, 13f), end - t);
                        if (front < 4.5f) break;
                        float depth = wide ? Range(10f, 18f) : Range(8f, 15f);
                        bool placed = false;
                        foreach (float tryDepth in new[] { depth, depth * 0.55f })
                        {
                            var lot = new Lot
                            {
                                along = dir,
                                outward = outward,
                                halfFront = front * 0.5f - 0.25f,
                                halfDepth = tryDepth * 0.5f,
                                center = a + dir * (t + front * 0.5f) + outward * (half + BuildingSetback + tryDepth * 0.5f)
                            };
                            if (!LotFits(lot, lots, lotCells, keepClear)) continue;
                            float floors = wide ? rng.Next(2, 6) : rng.Next(1, 4);
                            lot.height = floors * 3.2f + Range(0f, 0.6f);
                            lot.color = rng.Next(wallColors);
                            lot.shop = wide && rng.NextDouble() < 0.65;
                            lot.awning = rng.Next(Mathf.Max(1, awningColors));
                            lot.tank = rng.NextDouble() < 0.5;
                            AddLot(lot, lots, lotCells);
                            placed = true;
                            break;
                        }
                        t += placed ? front + (rng.NextDouble() < 0.15 ? Range(1f, 3f) : 0f) : 3f;
                    }
                }
            }
            return lots;
        }

        static void LotBounds(Lot l, out Vector2 min, out Vector2 max)
        {
            Vector2 ext = new Vector2(Mathf.Abs(l.along.x) * l.halfFront + Mathf.Abs(l.outward.x) * l.halfDepth,
                Mathf.Abs(l.along.y) * l.halfFront + Mathf.Abs(l.outward.y) * l.halfDepth);
            min = l.center - ext;
            max = l.center + ext;
        }

        void AddLot(Lot lot, List<Lot> lots, Dictionary<long, List<int>> cells)
        {
            int id = lots.Count;
            lots.Add(lot);
            LotBounds(lot, out var min, out var max);
            for (int x = Mathf.FloorToInt(min.x / Cell); x <= Mathf.FloorToInt(max.x / Cell); x++)
            for (int y = Mathf.FloorToInt(min.y / Cell); y <= Mathf.FloorToInt(max.y / Cell); y++)
            {
                long k = Key(x, y);
                if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<int>();
                list.Add(id);
            }
        }

        bool LotFits(Lot lot, List<Lot> lots, Dictionary<long, List<int>> cells, IList<Vector3> keepClear)
        {
            // Off every road: sample the outline and the middle.
            for (float u = -1f; u <= 1.001f; u += 0.25f)
            {
                foreach (var p in new[]
                {
                    lot.center + lot.along * (u * lot.halfFront) - lot.outward * lot.halfDepth,
                    lot.center + lot.along * (u * lot.halfFront) + lot.outward * lot.halfDepth,
                    lot.center + lot.outward * (u * lot.halfDepth) - lot.along * lot.halfFront,
                    lot.center + lot.outward * (u * lot.halfDepth) + lot.along * lot.halfFront
                })
                {
                    if (!InsideTown(p, 3f) || RoadClearance(p) < BuildingSetback - 0.6f) return false;
                }
            }
            if (RoadClearance(lot.center) < 1f) return false;

            if (keepClear != null)
                foreach (var k in keepClear)
                    if (DistanceToLot(lot, new Vector2(k.x, k.y)) < k.z) return false;

            LotBounds(lot, out var min, out var max);
            var checkedIds = new HashSet<int>();
            for (int x = Mathf.FloorToInt(min.x / Cell); x <= Mathf.FloorToInt(max.x / Cell); x++)
            for (int y = Mathf.FloorToInt(min.y / Cell); y <= Mathf.FloorToInt(max.y / Cell); y++)
            {
                if (!cells.TryGetValue(Key(x, y), out var list)) continue;
                foreach (int id in list)
                    if (checkedIds.Add(id) && Overlaps(lot, lots[id])) return false;
            }
            return true;
        }

        static float DistanceToLot(Lot l, Vector2 p)
        {
            Vector2 d = p - l.center;
            float u = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, l.along)) - l.halfFront);
            float v = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, l.outward)) - l.halfDepth);
            return Mathf.Sqrt(u * u + v * v);
        }

        /// <summary>Separating-axis test for two rotated rectangles (a little slack so walls may touch).</summary>
        static bool Overlaps(Lot p, Lot q)
        {
            foreach (var axis in new[] { p.along, p.outward, q.along, q.outward })
            {
                float rp = Mathf.Abs(Vector2.Dot(p.along, axis)) * p.halfFront + Mathf.Abs(Vector2.Dot(p.outward, axis)) * p.halfDepth;
                float rq = Mathf.Abs(Vector2.Dot(q.along, axis)) * q.halfFront + Mathf.Abs(Vector2.Dot(q.outward, axis)) * q.halfDepth;
                if (Mathf.Abs(Vector2.Dot(q.center - p.center, axis)) > rp + rq - 0.3f) return false;
            }
            return true;
        }
    }
}
