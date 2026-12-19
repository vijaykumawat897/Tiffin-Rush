using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.Routing
{
    /// <summary>
    /// Who may turn where, given the dividers on divided roads. A divider opens at junctions
    /// with other main roads (11 m and up), at the map's edge, and at U-turn gaps; it runs
    /// straight through bends and past colony lanes. Where it runs through, only moves that stay
    /// on one side of it are allowed: with traffic on the left that means left in and left out.
    /// Shared by the city builder (where to draw the divider), traffic and the GPS.
    /// Pure C#, tested in edit mode.
    /// </summary>
    public class RoadRules
    {
        /// <summary>Roads at least this wide are divided.</summary>
        public const float DividedWidth = 13f;
        /// <summary>Side roads at least this wide get a gap in the divider.</summary>
        public const float MainRoadWidth = 9f;

        readonly Vector2[] pos;
        readonly Vector2Int[] edges;
        readonly bool[] divided;
        readonly bool[] through;
        readonly int[] throughA, throughB; // the far ends of the two divided roads at a through node
        readonly HashSet<int> gaps;

        public bool AnyDivided { get; }

        public RoadRules(IReadOnlyList<Vector2> nodes, IReadOnlyList<Vector2Int> edges, IReadOnlyList<float> widths, IEnumerable<int> gaps = null)
        {
            pos = new Vector2[nodes.Count];
            for (int i = 0; i < pos.Length; i++) pos[i] = nodes[i];
            this.edges = new Vector2Int[edges.Count];
            divided = new bool[edges.Count];
            this.gaps = gaps != null ? new HashSet<int>(gaps) : new HashSet<int>();

            var dividedCount = new int[pos.Length];
            var mainSide = new bool[pos.Length];
            throughA = new int[pos.Length];
            throughB = new int[pos.Length];
            for (int i = 0; i < pos.Length; i++) throughA[i] = throughB[i] = -1;
            for (int e = 0; e < edges.Count; e++)
            {
                var ed = edges[e];
                this.edges[e] = ed;
                float w = widths != null && e < widths.Count ? widths[e] : 0f;
                if (w >= DividedWidth)
                {
                    divided[e] = true;
                    AnyDivided = true;
                    foreach (var (n, other) in new[] { (ed.x, ed.y), (ed.y, ed.x) })
                    {
                        if (dividedCount[n] == 0) throughA[n] = other; else throughB[n] = other;
                        dividedCount[n]++;
                    }
                }
                else if (w >= MainRoadWidth) { mainSide[ed.x] = true; mainSide[ed.y] = true; }
            }
            through = new bool[pos.Length];
            for (int n = 0; n < pos.Length; n++)
                through[n] = dividedCount[n] == 2 && !mainSide[n] && !this.gaps.Contains(n);
        }

        public bool IsDivided(int edge) => edge >= 0 && edge < divided.Length && divided[edge];

        public bool IsGap(int node) => gaps.Contains(node);

        /// <summary>True where the divider carries on past the node (a bend, or a junction with colony lanes only).</summary>
        public bool DividerThrough(int node) => node >= 0 && node < through.Length && through[node];

        /// <summary>May a vehicle arriving at 'at' from 'from' leave towards 'to'?</summary>
        public bool CanTurn(int from, int at, int to)
        {
            if (!DividerThrough(at)) return true;
            int d1 = throughA[at], d2 = throughB[at];
            Vector2 p = pos[at];
            // Direction of the divided road through the node, from d1's side to d2's side.
            Vector2 r = ((p - pos[d1]).normalized + (pos[d2] - p).normalized).normalized;
            Vector2 left = new Vector2(-r.y, r.x);
            int SideOf(int n) => Vector2.Dot(pos[n] - p, left) >= 0f ? 1 : -1;
            // Traffic keeps left: arriving from d1 (travelling along r) you are on the +left side,
            // leaving towards d2 likewise; the other direction is on the -left side.
            int inSide = from == d1 ? 1 : from == d2 ? -1 : SideOf(from);
            int outSide = to == d2 ? 1 : to == d1 ? -1 : SideOf(to);
            return inSide == outSide;
        }

        /// <summary>Which side of the road a→b point p is on: positive = left of travel from a to b.</summary>
        public static float Side(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = (b - a).normalized;
            return Vector2.Dot(p - a, new Vector2(-d.y, d.x));
        }
    }
}
