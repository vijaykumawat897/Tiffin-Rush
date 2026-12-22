using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Traffic;
using UnityEngine.Rendering;

namespace TiffinRush.World
{
    /// <summary>
    /// Builds a map-based city's roads and buildings from its city file when the scene loads
    /// (and in the editor, so the scene shows the city while you work). Nothing it makes is
    /// saved into the scene, which keeps the scene file small; the same file and seed always
    /// give the same city. Restaurants, pumps and the garage are placed by the scene builder,
    /// which hands over keep-clear circles so no building lands on them.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-200)]
    public class CityGenerator : MonoBehaviour
    {
        public TextAsset cityFile;
        public int seed = 1;

        [Header("Materials")]
        public Material asphalt;
        public Material footpath;
        public Material roadPaint;
        public Material[] walls;
        public Material[] awnings;
        public Material waterTank;
        [Tooltip("Raised divider down the middle of divided roads: kerb sides and planted top.")]
        public Material dividerKerb;
        public Material dividerTop;

        /// <summary>Divider: width, kerb height, and how far it stops short of a junction's edge.</summary>
        public const float DividerWidth = 1.2f, DividerHeight = 0.3f, DividerGap = 1.5f;
        /// <summary>Radius of the kerb curve at junction corners (the footpath curves round the same centre).</summary>
        public const float KerbRadius = 4f;

        /// <summary>Half the length of a U-turn gap.</summary>
        public const float UTurnGapHalf = 6f;

        [Tooltip("No buildings inside these circles (x, z, radius): restaurants, pumps, the garage.")]
        public List<Vector3> keepClear = new List<Vector3>();

        public int BuildingCount { get; private set; }
        public CityLayout Layout { get; private set; }

        GameObject generated;
        const float FootpathY = 0.015f, AsphaltY = 0.03f, PaintY = 0.045f;
        const float TileSize = 128f;

        void OnEnable() => Generate();

        void OnDisable() => Clear();

        void Clear()
        {
            if (!generated) return;
            if (Application.isPlaying) Destroy(generated);
            else DestroyImmediate(generated);
            generated = null;
        }

        public void Generate()
        {
            Clear();
            if (!cityFile || walls == null || walls.Length == 0) return;
            Layout = CityLayout.FromJson(cityFile.text);
            generated = new GameObject("Generated City");
            generated.hideFlags = HideFlags.DontSave;
            generated.transform.SetParent(transform, false);
            BuildRoads();
            BuildBuildings();
        }

        // ------------------------------------------------------------------ Roads

        /// <summary>
        /// Roads come in three kinds by width: colony lanes (no markings), two-lane roads with a
        /// dashed white centre line, and divided roads with a raised, planted divider. The divider
        /// opens at junctions with other main roads and at U-turn gaps (see RoadRules); it runs on
        /// past colony lanes, which can only turn left in and left out.
        /// </summary>
        void BuildRoads()
        {
            var file = Layout.File;
            var foot = new MeshBuilder();
            var road = new MeshBuilder();
            var paint = new MeshBuilder();
            var kerb = new MeshBuilder();
            var top = new MeshBuilder();
            Transform dividerColliders = null;
            if (Application.isPlaying)
            {
                dividerColliders = new GameObject("Divider Colliders").transform;
                dividerColliders.SetParent(generated.transform, false);
            }

            var degree = new int[Layout.Nodes.Length];
            foreach (var e in file.edges) { degree[e.a]++; degree[e.b]++; }
            var rules = Layout.Rules;
            var footTrimAt = new float[file.edges.Length, 2];
            // The divider runs on past bends and colony lanes and to the map's edge; it stops
            // short of junctions with main roads, and leaves a U-turn gap where one is planned.
            float DividerStop(int node, int edge, int end)
            {
                if (degree[node] == 1 || (rules != null && rules.DividerThrough(node))) return 0f;
                // A mid-road U-turn gap stays narrow; a junction marked as a gap opens like any junction.
                if (rules != null && rules.IsGap(node) && degree[node] <= 2) return UTurnGapHalf;
                // Open from just past this road's stop line (see TrafficSignal), so turning is roomy.
                float junctionStop = 5.5f;
                for (int i = 0; i < file.edges.Length; i++)
                    if (file.edges[i].a == node || file.edges[i].b == node) junctionStop = Mathf.Max(junctionStop, file.edges[i].width * 0.5f + 1.5f);
                return Mathf.Max(Layout.NodeRadius[node] + DividerGap, TrafficSignal.StopLine(junctionStop, footTrimAt[edge, end]) + 0.5f);
            }

            // Junctions: cornered outlines for asphalt and footpath, and where each road's strip starts.
            var roadTrim = new float[file.edges.Length, 2];
            var footTrim = footTrimAt;
            BuildJunctions(road, foot, roadTrim, footTrim);

            for (int i = 0; i < file.edges.Length; i++)
            {
                var e = file.edges[i];
                Vector2 a = Layout.Nodes[e.a], b = Layout.Nodes[e.b];
                float half = e.width * 0.5f;
                TrimmedStrip(foot, a, b, footTrim[i, 0], footTrim[i, 1], half + CityLayout.FootpathWidth, FootpathY);
                TrimmedStrip(road, a, b, roadTrim[i, 0], roadTrim[i, 1], half, AsphaltY);
                if (e.width >= Routing.RoadNetwork.DividedWidth)
                    Divider(kerb, top, dividerColliders, a, b, DividerStop(e.a, i, 0), DividerStop(e.b, i, 1));
                else if (e.width >= 9f)
                    Dashes(paint, a, b, roadTrim[i, 0] + 2f, roadTrim[i, 1] + 2f);
            }
            // Fill the joint where a divider bends.
            for (int i = 0; i < Layout.Nodes.Length; i++)
                if (rules != null && rules.DividerThrough(i))
                    DividerPost(kerb, top, dividerColliders, Layout.Nodes[i]);
            AddMesh("Footpaths", foot.ToMesh("Footpaths"), footpath);
            AddMesh("Roads", road.ToMesh("Roads"), asphalt);
            AddMesh("Road Markings", paint.ToMesh("Road Markings"), roadPaint);
            AddMesh("Dividers", kerb.ToMesh("Dividers"), dividerKerb ? dividerKerb : footpath);
            AddMesh("Divider Planting", top.ToMesh("Divider Planting"), dividerTop ? dividerTop : footpath);
        }

        /// <summary>
        /// Fills every junction with its asphalt and footpath outlines (see JunctionShape) and
        /// records, per edge end, how far from the node that road's strips start.
        /// </summary>
        void BuildJunctions(MeshBuilder road, MeshBuilder foot, float[,] roadTrims, float[,] footTrims)
        {
            var file = Layout.File;
            var at = new List<(int edge, int end)>[Layout.Nodes.Length];
            for (int i = 0; i < file.edges.Length; i++)
            {
                (at[file.edges[i].a] ??= new List<(int, int)>()).Add((i, 0));
                (at[file.edges[i].b] ??= new List<(int, int)>()).Add((i, 1));
            }
            var arms = new List<JunctionShape.Arm>();
            var roadRing = new List<Vector2>();
            var footRing = new List<Vector2>();
            var around = new List<int>[Layout.Nodes.Length];
            for (int i = 0; i < around.Length; i++) around[i] = new List<int>();
            foreach (var e in file.edges) { around[e.a].Add(e.b); around[e.b].Add(e.a); }
            for (int n = 0; n < at.Length; n++)
            {
                if (at[n] == null || at[n].Count < 2) continue;
                arms.Clear();
                Vector2 c = Layout.Nodes[n];
                foreach (var (edge, end) in at[n])
                {
                    var e = file.edges[edge];
                    Vector2 other = Layout.Nodes[end == 0 ? e.b : e.a];
                    float len = Vector2.Distance(c, other);
                    int farNode = end == 0 ? e.b : e.a;
                    float run = JunctionShape.StraightRun(n, farNode, k => around[k], k => Layout.Nodes[k], out bool toJunction);
                    arms.Add(new JunctionShape.Arm
                    {
                        dir = (other - c) / Mathf.Max(len, 0.01f), half = e.width * 0.5f, length = run,
                        farIsBend = !toJunction
                    });
                }
                var roadTrim = new float[arms.Count];
                var footTrim = new float[arms.Count];
                JunctionShape.Build(c, arms, CityLayout.FootpathWidth, KerbRadius, roadRing, footRing, roadTrim, footTrim);
                for (int k = 0; k < arms.Count; k++)
                {
                    roadTrims[at[n][k].edge, at[n][k].end] = roadTrim[k];
                    footTrims[at[n][k].edge, at[n][k].end] = footTrim[k];
                }
                road.Fan(c, roadRing, AsphaltY);
                foot.Fan(c, footRing, FootpathY);
            }
        }

        static void TrimmedStrip(MeshBuilder mb, Vector2 a, Vector2 b, float trimA, float trimB, float half, float y)
        {
            float len = Vector2.Distance(a, b);
            if (len - trimA - trimB < 0.05f) return;
            Vector2 dir = (b - a) / len;
            mb.Strip(a + dir * trimA, b - dir * trimB, half, y);
        }

        static void Divider(MeshBuilder kerb, MeshBuilder top, Transform colliders, Vector2 a, Vector2 b, float skipStart, float skipEnd)
        {
            float len = Vector2.Distance(a, b);
            if (len - skipStart - skipEnd < 1f) return;
            Vector2 dir = (b - a) / len;
            Vector2 p0 = a + dir * skipStart, p1 = b - dir * skipEnd;
            Vector2 mid = (p0 + p1) * 0.5f;
            float pieceLen = Vector2.Distance(p0, p1);
            var rot = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
            DividerBlock(kerb, top, colliders, mid, rot, pieceLen);
        }

        static void DividerPost(MeshBuilder kerb, MeshBuilder top, Transform colliders, Vector2 at)
        {
            // An octagon-ish post from two crossed blocks covers any bend angle.
            DividerBlock(kerb, top, colliders, at, Quaternion.identity, DividerWidth);
            DividerBlock(kerb, top, colliders, at, Quaternion.Euler(0f, 45f, 0f), DividerWidth);
        }

        static void DividerBlock(MeshBuilder kerb, MeshBuilder top, Transform colliders, Vector2 at, Quaternion rot, float length)
        {
            var c = new Vector3(at.x, 0f, at.y);
            kerb.Box(c + Vector3.up * (DividerHeight * 0.5f), rot, new Vector3(DividerWidth, DividerHeight, length));
            top.Box(c + Vector3.up * (DividerHeight + 0.01f), rot, new Vector3(DividerWidth - 0.3f, 0.04f, Mathf.Max(0.1f, length - 0.3f)));
            if (!colliders) return;
            // Taller than it looks, so a scooter cannot hop it.
            var col = new GameObject("Divider").transform;
            col.SetParent(colliders, false);
            col.SetPositionAndRotation(c + Vector3.up * 0.6f, rot);
            col.gameObject.AddComponent<BoxCollider>().size = new Vector3(DividerWidth, 1.2f, length);
        }

        static void Dashes(MeshBuilder mb, Vector2 a, Vector2 b, float skipStart, float skipEnd)
        {
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a) / Mathf.Max(len, 0.01f);
            for (float t = skipStart; t + 3f <= len - skipEnd; t += 6f)
                mb.Strip(a + dir * t, a + dir * (t + 3f), 0.08f, PaintY);
        }

        void AddMesh(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(generated.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ Buildings

        void BuildBuildings()
        {
            var lots = Layout.PlanBuildings(seed, keepClear, walls.Length, awnings != null ? awnings.Length : 0);
            BuildingCount = lots.Count;

            // One mesh per 128 m tile, with a sub-mesh per material: few draw calls, small culling units.
            var tiles = new Dictionary<Vector2Int, Dictionary<Material, MeshBuilder>>();
            MeshBuilder Batch(Vector2 p, Material m)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.y / TileSize));
                if (!tiles.TryGetValue(key, out var byMat)) tiles[key] = byMat = new Dictionary<Material, MeshBuilder>();
                if (!byMat.TryGetValue(m, out var mb)) byMat[m] = mb = new MeshBuilder();
                return mb;
            }

            Transform colliders = null;
            if (Application.isPlaying)
            {
                colliders = new GameObject("Building Colliders").transform;
                colliders.SetParent(generated.transform, false);
            }

            foreach (var lot in lots)
            {
                var wall = walls[lot.color];
                var rot = Quaternion.LookRotation(new Vector3(lot.outward.x, 0f, lot.outward.y));
                Vector3 c = new Vector3(lot.center.x, 0f, lot.center.y);
                var size = new Vector3(lot.halfFront * 2f, lot.height, lot.halfDepth * 2f);
                var mb = Batch(lot.center, wall);
                mb.Box(c + Vector3.up * (lot.height * 0.5f), rot, size);
                mb.Box(c + Vector3.up * (lot.height + 0.3f), rot, new Vector3(size.x + 0.3f, 0.6f, size.z + 0.3f)); // parapet
                if (lot.tank && waterTank)
                {
                    Vector3 tank = c + rot * new Vector3(lot.halfFront * 0.4f, 0f, lot.halfDepth * 0.3f) + Vector3.up * (lot.height + 1.1f);
                    Batch(lot.center, waterTank).Box(tank, rot, new Vector3(1.4f, 1.4f, 1.4f));
                }
                if (lot.shop && awnings != null && awnings.Length > 0)
                {
                    // Shop awning over the footpath, above the rider's head.
                    Vector3 awning = c + rot * new Vector3(0f, 0f, -lot.halfDepth - 0.9f) + Vector3.up * 3.3f;
                    Batch(lot.center, awnings[lot.awning % awnings.Length]).Box(awning, rot, new Vector3(size.x - 0.6f, 0.15f, 1.8f));
                }

                if (colliders)
                {
                    var col = new GameObject("Building").transform;
                    col.SetParent(colliders, false);
                    col.SetPositionAndRotation(c + Vector3.up * (lot.height * 0.5f), rot);
                    col.gameObject.AddComponent<BoxCollider>().size = size;
                }
            }

            foreach (var tile in tiles)
            {
                var go = new GameObject($"Buildings {tile.Key.x},{tile.Key.y}");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(generated.transform, false);
                var mats = new List<Material>();
                var parts = new List<MeshBuilder>();
                foreach (var kv in tile.Value) { mats.Add(kv.Key); parts.Add(kv.Value); }
                go.AddComponent<MeshFilter>().sharedMesh = MeshBuilder.Combine(go.name, parts);
                go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
            }
        }

        // ------------------------------------------------------------------ Mesh helper

        /// <summary>Collects quads and boxes into a mesh (flat-shaded, normals per face).</summary>
        public class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int> tris = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                normals.Add(n); normals.Add(n); normals.Add(n); normals.Add(n);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            /// <summary>A flat strip along a→b (facing up), 'half' wide on each side.</summary>
            public void Strip(Vector2 a, Vector2 b, float half, float y)
            {
                Vector2 dir = (b - a).normalized;
                Vector2 side = new Vector2(-dir.y, dir.x) * half;
                Vector3 V(Vector2 p) => new Vector3(p.x, y, p.y);
                Quad(V(a - side), V(a + side), V(b + side), V(b - side), Vector3.up);
            }

            /// <summary>A flat 16-sided disc (fills the joins between strips at a junction).</summary>
            public void Disc(Vector2 c, float r, float y)
            {
                int start = verts.Count;
                verts.Add(new Vector3(c.x, y, c.y));
                normals.Add(Vector3.up);
                const int sides = 16;
                for (int k = 0; k < sides; k++)
                {
                    float ang = -k * Mathf.PI * 2f / sides;
                    verts.Add(new Vector3(c.x + Mathf.Cos(ang) * r, y, c.y + Mathf.Sin(ang) * r));
                    normals.Add(Vector3.up);
                }
                for (int k = 0; k < sides; k++)
                {
                    tris.Add(start);
                    tris.Add(start + 1 + k);
                    tris.Add(start + 1 + (k + 1) % sides);
                }
            }

            /// <summary>A flat polygon fanned from 'c' (ring counter-clockwise seen from above), facing up.</summary>
            public void Fan(Vector2 c, List<Vector2> ring, float y)
            {
                if (ring.Count < 3) return;
                int start = verts.Count;
                verts.Add(new Vector3(c.x, y, c.y));
                normals.Add(Vector3.up);
                foreach (var p in ring)
                {
                    verts.Add(new Vector3(p.x, y, p.y));
                    normals.Add(Vector3.up);
                }
                for (int k = 0; k < ring.Count; k++)
                {
                    // Reversed (clockwise) so the faces point up, as in Disc.
                    tris.Add(start);
                    tris.Add(start + 1 + (k + 1) % ring.Count);
                    tris.Add(start + 1 + k);
                }
            }

            /// <summary>An upright box (no bottom face).</summary>
            public void Box(Vector3 center, Quaternion rot, Vector3 size)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * h.x, y * h.y, z * h.z);
                Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, u = Vector3.up;
                Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), u);      // top
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), f);      // back (+z)
                Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), -f); // front (-z)
                Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), r);      // right
                Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), -r); // left
            }

            public Mesh ToMesh(string name) => Combine(name, new List<MeshBuilder> { this });

            public static Mesh Combine(string name, List<MeshBuilder> parts)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                var v = new List<Vector3>();
                var n = new List<Vector3>();
                foreach (var p in parts) { v.AddRange(p.verts); n.AddRange(p.normals); }
                if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.subMeshCount = parts.Count;
                int offset = 0;
                for (int i = 0; i < parts.Count; i++)
                {
                    mesh.SetTriangles(parts[i].tris, i, true, offset);
                    offset += parts[i].verts.Count;
                }
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
