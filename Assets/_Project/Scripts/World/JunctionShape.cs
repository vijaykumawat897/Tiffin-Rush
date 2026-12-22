using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.World
{
    /// <summary>
    /// The outline of a junction where roads of different widths meet: each road's edges run on
    /// until they meet the neighbouring road's edges (no round blob that bulges past a narrow
    /// lane), and each corner is rounded like a kerb. The footpath outline is worked out from the
    /// same kerb curves (same centres, a footpath's width further out), so the two always line up.
    /// Also says how far from the junction's centre each road's own strips start.
    /// Pure maths, tested in edit mode.
    /// </summary>
    public static class JunctionShape
    {
        public struct Arm
        {
            public Vector2 dir;   // unit, from the junction along the road
            public float half;    // half the road's width
            public float length;  // the road's length, to keep corners from running past its far end
            public bool farIsBend; // its far end is only a bend or dead end, not another junction: a corner may use the whole road
        }

        /// <summary>Asphalt outline only (no footpath), with corners rounded to 'cornerRadius' (0 = sharp).</summary>
        public static void Build(Vector2 centre, IReadOnlyList<Arm> arms, List<Vector2> ring, float[] trim, float cornerRadius = 0f)
        {
            var footRing = new List<Vector2>();
            var footTrim = new float[arms.Count];
            Build(centre, arms, 0f, cornerRadius, ring, footRing, trim, footTrim);
        }

        /// <summary>
        /// Fills the asphalt and footpath outlines (counter-clockwise seen from above, x right,
        /// z up) and how far along each arm its asphalt and footpath strips start. A dead end (one
        /// arm) has no outline and no trim: the road simply ends square at the node.
        /// 'kerbRadius' is the kerb curve where roads meet at right angles; sharper corners get a
        /// wider curve so they never end in a spike.
        /// </summary>
        public static void Build(Vector2 centre, IReadOnlyList<Arm> arms, float footWidth, float kerbRadius,
            List<Vector2> roadRing, List<Vector2> footRing, float[] roadTrim, float[] footTrim) =>
            Build(centre, arms, footWidth, kerbRadius, roadRing, footRing, roadTrim, footTrim, null);

        /// <summary>
        /// As above, and the path down the middle of the footpath round each corner, for people
        /// walking it: walk[i] runs from arm i's counter-clockwise side to the next arm round
        /// (empty where the footpaths simply meet in a straight line). Each arm's straight
        /// footpath starts footTrim[i] from the centre.
        /// </summary>
        public static void Build(Vector2 centre, IReadOnlyList<Arm> arms, float footWidth, float kerbRadius,
            List<Vector2> roadRing, List<Vector2> footRing, float[] roadTrim, float[] footTrim, List<Vector2>[] walk)
        {
            if (walk != null)
                for (int i = 0; i < walk.Length; i++) (walk[i] ??= new List<Vector2>()).Clear();
            roadRing.Clear();
            footRing.Clear();
            int m = arms.Count;
            for (int i = 0; i < m; i++) roadTrim[i] = footTrim[i] = 0f;
            if (m < 2) return;

            var order = new List<int>(m);
            for (int i = 0; i < m; i++) order.Add(i);
            order.Sort((x, y) => Angle(arms[x].dir).CompareTo(Angle(arms[y].dir)));

            var roadCorner = new List<Vector2>[m];
            var footCorner = new List<Vector2>[m];
            for (int k = 0; k < m; k++)
            {
                int i = order[k], j = order[(k + 1) % m];
                var A = arms[i];
                var B = arms[j];
                Vector2 li = Left(A.dir), lj = Left(B.dir);
                // A's side facing B is +li, B's side facing A is -lj.
                Vector2 edgeA = centre + li * A.half, edgeB = centre - lj * B.half;
                Vector2 footA = centre + li * (A.half + footWidth), footB = centre - lj * (B.half + footWidth);
                // A corner may reach almost to a road's far end (overlapping junction pieces draw
                // fine), but its kerb curve keeps to the nearer half so the far junction's fits too.
                float limA = Mathf.Min(A.length - 0.5f, MaxReach), limB = Mathf.Min(B.length - 0.5f, MaxReach);
                // A short road to the next junction shares its length with that junction's corners;
                // one that only bends at its far end has the whole road to itself.
                float halfA = Mathf.Min(A.farIsBend ? limA : A.length * 0.5f, MaxReach);
                float halfB = Mathf.Min(B.farIsBend ? limB : B.length * 0.5f, MaxReach);
                var road = roadCorner[k] = new List<Vector2>();
                var foot = footCorner[k] = new List<Vector2>();
                var path = walk != null && i < walk.Length ? walk[i] : null;
                Vector2 midA = centre + li * (A.half + footWidth * 0.5f), midB = centre - lj * (B.half + footWidth * 0.5f);
                float cross = A.dir.x * B.dir.y - A.dir.y * B.dir.x;
                bool done = false;

                if (Mathf.Abs(cross) > 0.05f && cross > 0f)
                {
                    Intersect(edgeA, A.dir, edgeB, B.dir, cross, out float s, out float u);
                    // A narrow road on the wide side of an angled junction can meet the other
                    // road's edge a little behind the centre (negative s or u): still a corner.
                    if (s >= -BehindReach && u >= -BehindReach && s <= limA && u <= limB)
                    {
                        Vector2 p = edgeA + A.dir * s;
                        float angle = Mathf.Acos(Mathf.Clamp(Vector2.Dot(A.dir, B.dir), -1f, 1f));
                        float tanHalf = Mathf.Tan(angle * 0.5f);
                        float radius = kerbRadius / Mathf.Max(Mathf.Sin(angle), 0.5f);
                        float t = radius > 0.01f ? radius / tanHalf : 0f;
                        float room = Mathf.Max(Mathf.Min(halfA - s, halfB - u), Mathf.Min(1.5f, Mathf.Min(limA - s, limB - u)));
                        if (t > room) { t = Mathf.Max(0f, room); radius = t * tanHalf; }

                        if (radius > 0.05f)
                        {
                            // Kerb curve centre, inside the corner block, 'radius' from both asphalt edges.
                            Vector2 o = p + (A.dir + B.dir).normalized * (radius / Mathf.Sin(angle * 0.5f));
                            Arc(o, o - li * radius, o + lj * radius, radius, road);
                            roadTrim[i] = Mathf.Max(roadTrim[i], Mathf.Max(0f, s + t));
                            roadTrim[j] = Mathf.Max(roadTrim[j], Mathf.Max(0f, u + t));
                            float footRadius = radius - footWidth;
                            if (footRadius > 0.3f)
                            {
                                Vector2 fa = o - li * footRadius, fb = o + lj * footRadius;
                                Arc(o, fa, fb, footRadius, foot);
                                if (path != null)
                                {
                                    float mid = radius - footWidth * 0.5f;
                                    Arc(o, o - li * mid, o + lj * mid, mid, path);
                                }
                                footTrim[i] = Mathf.Max(footTrim[i], Vector2.Dot(fa - centre, A.dir));
                                footTrim[j] = Mathf.Max(footTrim[j], Vector2.Dot(fb - centre, B.dir));
                            }
                            else
                            {
                                SharpFoot(footA, A.dir, footB, B.dir, cross, i, j, foot, footTrim);
                                SharpPath(midA, A.dir, midB, B.dir, cross, path);
                            }
                        }
                        else
                        {
                            road.Add(p);
                            roadTrim[i] = Mathf.Max(roadTrim[i], Mathf.Max(0f, s));
                            roadTrim[j] = Mathf.Max(roadTrim[j], Mathf.Max(0f, u));
                            SharpFoot(footA, A.dir, footB, B.dir, cross, i, j, foot, footTrim);
                            SharpPath(midA, A.dir, midB, B.dir, cross, path);
                        }
                        done = true;
                    }
                    else if (s > limA || u > limB)
                    {
                        // Very sharp fork on short roads: cut the corner off where the roads part.
                        float ta = Mathf.Min(limA, Mathf.Max(0f, s)), tb = Mathf.Min(limB, Mathf.Max(0f, u));
                        road.Add(edgeA + A.dir * ta);
                        road.Add(edgeB + B.dir * tb);
                        foot.Add(footA + A.dir * ta);
                        foot.Add(footB + B.dir * tb);
                        path?.Add(midA + A.dir * ta);
                        path?.Add(midB + B.dir * tb);
                        roadTrim[i] = Mathf.Max(roadTrim[i], ta);
                        roadTrim[j] = Mathf.Max(roadTrim[j], tb);
                        footTrim[i] = Mathf.Max(footTrim[i], ta);
                        footTrim[j] = Mathf.Max(footTrim[j], tb);
                        done = true;
                    }
                }
                if (!done)
                {
                    // The outside of a bend, or a straight run past a side road: bevel across.
                    road.Add(edgeA);
                    road.Add(edgeB);
                    foot.Add(footA);
                    foot.Add(footB);
                }
            }

            for (int k = 0; k < m; k++)
            {
                int i = order[k];
                var A = arms[i];
                Vector2 l = Left(A.dir);
                Vector2 roadEnd = centre + A.dir * roadTrim[i], footEnd = centre + A.dir * footTrim[i];
                roadRing.Add(roadEnd - l * A.half);
                roadRing.Add(roadEnd + l * A.half);
                roadRing.AddRange(roadCorner[k]);
                footRing.Add(footEnd - l * (A.half + footWidth));
                footRing.Add(footEnd + l * (A.half + footWidth));
                footRing.AddRange(footCorner[k]);
            }
        }

        /// <summary>
        /// How far a road runs on roughly straight from 'node' through 'next', following nodes
        /// with only two roads where it carries on straight (within 2 degrees), up to the furthest a corner may reach.
        /// 'endsAtJunction' says whether it ran into another junction (whose corners share the
        /// run) rather than a real turn or dead end. Arm.length and Arm.farIsBend come from this.
        /// </summary>
        public static float StraightRun(int node, int next, System.Func<int, IReadOnlyList<int>> neighbours,
            System.Func<int, Vector2> pos, out bool endsAtJunction)
        {
            Vector2 start = pos(node);
            float run = Vector2.Distance(start, pos(next));
            int prev = node, at = next;
            endsAtJunction = false;
            for (int guard = 0; guard < 16 && run < MaxReach; guard++)
            {
                var around = neighbours(at);
                if (around.Count >= 3) { endsAtJunction = true; break; }
                if (around.Count < 2) break;
                int onward = around[0] == prev ? around[1] : around[0];
                Vector2 d1 = (pos(at) - pos(prev)).normalized, d2 = (pos(onward) - pos(at)).normalized;
                if (Vector2.Dot(d1, d2) < Mathf.Cos(2f * Mathf.Deg2Rad)) break; // only through straight runs (see CityLayout.StraightenNearJunctions)
                run += Vector2.Distance(pos(at), pos(onward));
                prev = at;
                at = onward;
            }
            return Mathf.Min(run, MaxReach + 1f);
        }

        /// <summary>The furthest a junction reaches along any road, however sharp the corner.</summary>
        const float MaxReach = 40f;

        /// <summary>How far behind the centre two edges may meet and still make a corner.</summary>
        const float BehindReach = 10f;

        static void Intersect(Vector2 pa, Vector2 da, Vector2 pb, Vector2 db, float cross, out float s, out float u)
        {
            // pa + s*da = pb + u*db
            Vector2 q = pb - pa;
            s = (q.x * db.y - q.y * db.x) / cross;
            u = (q.x * da.y - q.y * da.x) / cross;
        }

        static void SharpFoot(Vector2 footA, Vector2 da, Vector2 footB, Vector2 db, float cross, int i, int j, List<Vector2> foot, float[] footTrim)
        {
            Intersect(footA, da, footB, db, cross, out float s, out float u);
            foot.Add(footA + da * s);
            footTrim[i] = Mathf.Max(footTrim[i], Mathf.Max(0f, s));
            footTrim[j] = Mathf.Max(footTrim[j], Mathf.Max(0f, u));
        }

        static void SharpPath(Vector2 midA, Vector2 da, Vector2 midB, Vector2 db, float cross, List<Vector2> path)
        {
            if (path == null) return;
            Intersect(midA, da, midB, db, cross, out float s, out _);
            path.Add(midA + da * s);
        }

        /// <summary>Points along the short arc round 'o' from 'from' to 'to'.</summary>
        static void Arc(Vector2 o, Vector2 from, Vector2 to, float radius, List<Vector2> pts)
        {
            float a0 = Mathf.Atan2(from.y - o.y, from.x - o.x), a1 = Mathf.Atan2(to.y - o.y, to.x - o.x);
            float sweep = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(sweep) / 0.15f), 2, 16);
            for (int k = 0; k <= steps; k++)
            {
                float a = a0 + sweep * k / steps;
                pts.Add(o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
        }

        static Vector2 Left(Vector2 d) => new Vector2(-d.y, d.x);

        static float Angle(Vector2 d) => Mathf.Atan2(d.y, d.x);
    }
}
