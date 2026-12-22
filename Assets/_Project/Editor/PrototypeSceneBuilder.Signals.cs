using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Routing;
using TiffinRush.Traffic;

namespace TiffinRush.EditorTools
{
    /// <summary>
    /// Traffic lights: a pole on the left kerb of every road into a signalled junction (traffic
    /// keeps left), with a red / yellow / green head facing the oncoming lane and a white stop line
    /// across that lane.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        /// <summary>Grid town: every other 4-way junction inside the ring road.</summary>
        static List<int> GridSignalNodes(int countX, int countZ)
        {
            var list = new List<int>();
            for (int z = 1; z < countZ - 1; z += 2)
            for (int x = 1; x < countX - 1; x += 2)
                list.Add(z * countX + x);
            return list;
        }

        /// <summary>
        /// Map city, when the road picker did not mark the signals by hand. A junction of 3+ roads
        /// gets lights when:
        ///  - a 15 m divided road meets there and its divider is open (a gap you can cross), or
        ///  - otherwise, an 11 m road crosses (or meets) another 11 m or 15 m road.
        /// Colony-lane-only junctions never get lights.
        /// </summary>
        static List<int> MapSignalNodes(RoadNetwork roads)
        {
            var rules = roads.Rules;
            var arms = new List<int>[roads.nodes.Count];
            for (int i = 0; i < arms.Length; i++) arms[i] = new List<int>();
            for (int e = 0; e < roads.edges.Count; e++) { arms[roads.edges[e].x].Add(e); arms[roads.edges[e].y].Add(e); }

            var chosen = new List<int>();
            var points = new List<Vector3>();
            for (int n = 0; n < arms.Length; n++)
            {
                if (arms[n].Count < 3) continue;
                float widest = 0f, shortest = float.MaxValue;
                points.Clear();
                foreach (int e in arms[n])
                {
                    var edge = roads.edges[e];
                    int other = edge.x == n ? edge.y : edge.x;
                    widest = Mathf.Max(widest, roads.WidthOf(e));
                    shortest = Mathf.Min(shortest, Vector3.Distance(roads.nodes[n], roads.nodes[other]));
                    points.Add(roads.nodes[other]);
                }
                if (widest >= RoadNetwork.DividedWidth)
                {
                    if (rules != null && rules.DividerThrough(n)) continue; // no gap: side roads are left-in, left-out
                }
                else if (widest >= RoadRules.MainRoadWidth)
                {
                    // Two different 11 m+ roads: straight-across arms share a group, so count groups.
                    var groups = TrafficSignal.GroupApproaches(roads.nodes[n], points);
                    var wideGroups = new HashSet<int>();
                    for (int i = 0; i < groups.Length; i++)
                        if (roads.WidthOf(arms[n][i]) >= RoadRules.MainRoadWidth) wideGroups.Add(groups[i]);
                    if (wideGroups.Count < 2) continue;
                }
                else continue;
                if (shortest < TrafficSignal.StopDistanceAt(roads, n) + 3f) continue; // no room for a pole
                chosen.Add(n);
            }
            return chosen;
        }

        /// <param name="kerbRadius">Rounded kerbs (map cities, 0 for the grid town): poles stand back where the straight footpath starts, not out in the curve of the road.</param>
        /// <summary>
        /// The point 'dist' metres from 'node' along the road through 'next', carrying on through
        /// bends (nodes with two roads), and the road's direction (away from the junction) there.
        /// </summary>
        static Vector3 AlongRoad(RoadNetwork roads, int node, int next, float dist, out Vector3 dir)
        {
            int prev = node, at = next;
            Vector3 from = roads.nodes[node];
            for (int guard = 0; guard < 16; guard++)
            {
                Vector3 to = roads.nodes[at];
                Vector3 seg = to - from;
                seg.y = 0f;
                float len = seg.magnitude;
                dir = len > 1e-3f ? seg / len : Vector3.forward;
                if (dist <= len) return from + dir * dist;
                var onward = Neighbours(roads, at);
                if (onward.Count != 2) return from + dir * dist; // carry on straight past a junction or dead end
                dist -= len;
                int nextAt = onward[0] == prev ? onward[1] : onward[0];
                prev = at;
                from = to;
                at = nextAt;
            }
            dir = TrafficLanes.Dir(roads.nodes[node], roads.nodes[next]);
            return roads.nodes[node] + dir * dist;
        }

        static List<int> Neighbours(RoadNetwork roads, int node)
        {
            var list = new List<int>();
            foreach (var e in roads.edges)
            {
                if (e.x == node) list.Add(e.y);
                else if (e.y == node) list.Add(e.x);
            }
            return list;
        }

        static void BuildSignals(RoadNetwork roads, List<int> signalNodes, float fallbackWidth, float kerbRadius = 0f, float footWidth = 1.5f)
        {
            var parent = new GameObject("Traffic Signals").transform;
            var poleMat = Mat("Signal Pole", new Color(0.18f, 0.19f, 0.2f));
            var headMat = Mat("Signal Head", new Color(0.08f, 0.08f, 0.09f));
            var off = Mat("Signal Lamp Off", new Color(0.16f, 0.16f, 0.15f));
            var red = Mat("Signal Red", new Color(1f, 0.12f, 0.08f), unlit: true);
            var yellow = Mat("Signal Yellow", new Color(1f, 0.78f, 0.1f), unlit: true);
            var green = Mat("Signal Green", new Color(0.15f, 1f, 0.35f), unlit: true);
            var paint = Mat("Road Paint", new Color(0.95f, 0.95f, 0.92f));
            float paintY = CurbHeight > 0f ? 0.012f : 0.055f;

            var neighbours = new List<int>();
            var points = new List<Vector3>();
            int index = 0;
            foreach (int node in signalNodes)
            {
                Vector3 c = roads.nodes[node];
                neighbours.Clear();
                foreach (var e in roads.edges)
                {
                    if (e.x == node) neighbours.Add(e.y);
                    else if (e.y == node) neighbours.Add(e.x);
                }
                if (neighbours.Count < 3) continue;
                points.Clear();
                foreach (int n in neighbours) points.Add(roads.nodes[n]);

                var root = new GameObject($"Signal {node}").transform;
                root.SetParent(parent, false);
                root.position = c;
                var signal = root.gameObject.AddComponent<TrafficSignal>();
                signal.node = node;
                signal.approaches = neighbours.ToArray();
                signal.groups = TrafficSignal.GroupApproaches(c, points);
                float baseStop = TrafficSignal.StopDistanceAt(roads, node);
                signal.halfWidths = new float[neighbours.Count];
                var footTrim = new float[neighbours.Count];
                if (kerbRadius > 0f)
                {
                    var arms = new List<World.JunctionShape.Arm>();
                    for (int i = 0; i < neighbours.Count; i++)
                    {
                        Vector3 d = points[i] - c;
                        d.y = 0f;
                        arms.Add(new World.JunctionShape.Arm
                        {
                            dir = new Vector2(d.x, d.z).normalized,
                            half = TrafficSignal.RoadWidth(roads, node, neighbours[i], fallbackWidth) * 0.5f,
                            length = World.JunctionShape.StraightRun(node, neighbours[i], k => Neighbours(roads, k),
                                k => new Vector2(roads.nodes[k].x, roads.nodes[k].z), out bool toJunction),
                            farIsBend = !toJunction
                        });
                    }
                    World.JunctionShape.Build(new Vector2(c.x, c.z), arms, footWidth, kerbRadius,
                        new List<Vector2>(), new List<Vector2>(), new float[arms.Count], footTrim);
                }
                // Poles stand just past the junction; the stop lines sit before them, so the
                // light is in front of a rider waiting at the line, not beside or behind them.
                // Each road gets its own line, so a wide road doesn't push the narrow ones' lines out.
                var poleD = new float[neighbours.Count];
                signal.stopDistances = new float[neighbours.Count];
                signal.stopDistance = 0f;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    float armLength = Vector3.Distance(c, points[i]);
                    poleD[i] = TrafficSignal.PoleDistance(baseStop, kerbRadius > 0f ? footTrim[i] : 0f);
                    // A short road squeezes the gap between line and pole; the pole stays on the footpath.
                    signal.stopDistances[i] = Mathf.Max(poleD[i] + 1f, Mathf.Min(poleD[i] + TrafficSignal.LineBeforePole, armLength - 6f));
                    signal.stopDistance = Mathf.Max(signal.stopDistance, signal.stopDistances[i]);
                }
                int groupCount = 1;
                foreach (int g in signal.groups) groupCount = Mathf.Max(groupCount, g + 1);
                // The widest road gets the long green (10 s); narrower cross roads get 5 s.
                // Equal roads both get 10 s.
                var groupWidth = new float[groupCount];
                float widest = 0f;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    float w = TrafficSignal.RoadWidth(roads, node, neighbours[i], fallbackWidth);
                    groupWidth[signal.groups[i]] = Mathf.Max(groupWidth[signal.groups[i]], w);
                    widest = Mathf.Max(widest, w);
                }
                signal.groupGreen = new float[groupCount];
                for (int g = 0; g < groupCount; g++) signal.groupGreen[g] = groupWidth[g] >= widest - 0.5f ? 10f : 5f;
                // Spread the cycles so neighbouring junctions are not in step (fixed per junction).
                signal.offset = (index * 7.3f) % signal.CycleLength;
                signal.redOn = red;
                signal.yellowOn = yellow;
                signal.greenOn = green;
                signal.lampOff = off;
                var lamps = new Renderer[neighbours.Count * 3];

                for (int i = 0; i < neighbours.Count; i++)
                {
                    float width = TrafficSignal.RoadWidth(roads, node, neighbours[i], fallbackWidth);
                    float half = width * 0.5f;
                    signal.halfWidths[i] = half;
                    Vector3 outward = TrafficLanes.Dir(c, points[i]);   // junction -> this road
                    Vector3 inward = -outward;                            // direction of traffic coming in
                    Vector3 left = TrafficLanes.Left(inward);             // its kerb side (keep left)

                    var arm = new GameObject($"Approach {neighbours[i]}").transform;
                    arm.SetParent(root, false);
                    // Follow the road through a gentle bend: a pole past it stays on its footpath.
                    Vector3 poleAt = AlongRoad(roads, node, neighbours[i], poleD[i], out Vector3 poleDir);
                    arm.position = poleAt + TrafficLanes.Left(-poleDir) * (half + 0.8f);
                    arm.rotation = Quaternion.LookRotation(poleDir); // head faces the oncoming rider

                    Part(PrimitiveType.Cylinder, "Pole", arm, new Vector3(0f, 1.7f, 0f), new Vector3(0.16f, 1.7f, 0.16f), poleMat);
                    var head = Part(PrimitiveType.Cube, "Head", arm, new Vector3(0f, 3.05f, 0.05f), new Vector3(0.42f, 1.15f, 0.3f), headMat).transform;
                    var visorRot = Quaternion.Euler(90f, 0f, 0f);
                    for (int k = 0; k < 3; k++)
                    {
                        float y = 3.43f - k * 0.38f;
                        var lamp = Part(PrimitiveType.Cylinder, k == 0 ? "Red" : k == 1 ? "Yellow" : "Green", arm,
                            new Vector3(0f, y, 0.21f), new Vector3(0.26f, 0.02f, 0.26f), off, visorRot);
                        lamps[i * 3 + k] = lamp.GetComponent<Renderer>();
                    }

                    // Stop line across the incoming lane: from the centre line (or divider) to the kerb.
                    float inner = width >= RoadNetwork.DividedWidth ? World.CityGenerator.DividerWidth * 0.5f : 0f;
                    Vector3 lineAt = AlongRoad(roads, node, neighbours[i], signal.stopDistances[i], out Vector3 lineDir);
                    Vector3 mid = lineAt + TrafficLanes.Left(-lineDir) * ((inner + half) * 0.5f);
                    var line = Part(PrimitiveType.Cube, "Stop Line", root, Vector3.zero, new Vector3(half - inner - 0.3f, 0.01f, 0.45f), paint);
                    line.transform.position = new Vector3(mid.x, paintY, mid.z);
                    line.transform.rotation = Quaternion.LookRotation(lineDir);
                }
                signal.lamps = lamps;
                index++;
            }
        }

        /// <summary>
        /// Where the divider gaps and signals ended up, for the road picker to start from
        /// (Logs/, which git ignores: it is the real street layout).
        /// </summary>
        static void WriteMarkers(World.CityLayout layout, List<int> signalNodes)
        {
            var sb = new System.Text.StringBuilder();
            string Pt(int n) => "[" + layout.Nodes[n].x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "," +
                                layout.Nodes[n].y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "]";
            sb.Append("{\"gaps\":[");
            for (int i = 0; i < layout.DividerGaps.Count; i++) sb.Append(i > 0 ? "," : "").Append(Pt(layout.DividerGaps[i]));
            sb.Append("],\"signals\":[");
            for (int i = 0; i < signalNodes.Count; i++) sb.Append(i > 0 ? "," : "").Append(Pt(signalNodes[i]));
            sb.Append("]}");
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, layout.File.name.ToLowerInvariant() + "_markers.json"), sb.ToString());
        }
    }
}
