using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.World
{
    /// <summary>
    /// The outline of a junction where roads of different widths meet: each road's edges run on
    /// until they meet the neighbouring road's edges, giving sharp corners (no round blob that
    /// bulges past a narrow lane). Also says how far from the junction's centre each road's own
    /// strip should start. Pure maths, tested in edit mode.
    /// </summary>
    public static class JunctionShape
    {
        public struct Arm
        {
            public Vector2 dir;   // unit, from the junction along the road
            public float half;    // half the road's width (plus footpath, for footpath outlines)
            public float length;  // the road's length, to keep corners from running past its far end
        }

        /// <summary>
        /// Fills 'ring' with the outline, counter-clockwise seen from above (x right, z up), and
        /// 'trim' with how far along each arm its strip starts. A dead end (one arm) has no outline
        /// and no trim: the road simply ends square at the node.
        /// </summary>
        public static void Build(Vector2 centre, IReadOnlyList<Arm> arms, List<Vector2> ring, float[] trim)
        {
            ring.Clear();
            int m = arms.Count;
            for (int i = 0; i < m; i++) trim[i] = 0f;
            if (m < 2) return;

            var order = new List<int>(m);
            for (int i = 0; i < m; i++) order.Add(i);
            order.Sort((x, y) => Angle(arms[x].dir).CompareTo(Angle(arms[y].dir)));

            // Corners between neighbouring arms (in counter-clockwise order).
            var cornerPts = new List<Vector2>[m];
            for (int k = 0; k < m; k++)
            {
                int i = order[k], j = order[(k + 1) % m];
                var A = arms[i];
                var B = arms[j];
                Vector2 li = Left(A.dir), lj = Left(B.dir);
                Vector2 edgeA = centre + li * A.half;   // A's side facing B
                Vector2 edgeB = centre - lj * B.half;   // B's side facing A
                float limit = Mathf.Min(Mathf.Max(A.half, B.half) * 4f, Mathf.Min(A.length, B.length) * 0.45f);
                var pts = new List<Vector2>(2);
                float cross = A.dir.x * B.dir.y - A.dir.y * B.dir.x;
                bool solved = false;
                if (Mathf.Abs(cross) > 0.05f && (m > 2 || cross > 0f))
                {
                    // edgeA + s*A.dir = edgeB + u*B.dir
                    Vector2 q = edgeB - edgeA;
                    float s = (q.x * B.dir.y - q.y * B.dir.x) / cross;
                    float u = (q.x * A.dir.y - q.y * A.dir.x) / cross;
                    if (s >= 0f && u >= 0f && s <= limit && u <= limit)
                    {
                        pts.Add(edgeA + A.dir * s);
                        trim[i] = Mathf.Max(trim[i], s);
                        trim[j] = Mathf.Max(trim[j], u);
                        solved = true;
                    }
                    else if (s > limit || u > limit)
                    {
                        // Very sharp fork: cut the corner off where the roads part.
                        float t = Mathf.Min(limit, Mathf.Max(s, u));
                        pts.Add(edgeA + A.dir * t);
                        pts.Add(edgeB + B.dir * t);
                        trim[i] = Mathf.Max(trim[i], t);
                        trim[j] = Mathf.Max(trim[j], t);
                        solved = true;
                    }
                }
                if (!solved)
                {
                    // The outside of a bend, or a straight run past a side road: bevel across.
                    pts.Add(edgeA);
                    pts.Add(edgeB);
                }
                cornerPts[k] = pts;
            }

            for (int k = 0; k < m; k++)
            {
                int i = order[k];
                var A = arms[i];
                Vector2 l = Left(A.dir), end = centre + A.dir * trim[i];
                ring.Add(end - l * A.half);   // right edge, where the strip starts
                ring.Add(end + l * A.half);   // left edge
                ring.AddRange(cornerPts[k]);
            }
        }

        static Vector2 Left(Vector2 d) => new Vector2(-d.y, d.x);

        static float Angle(Vector2 d) => Mathf.Atan2(d.y, d.x);
    }
}
