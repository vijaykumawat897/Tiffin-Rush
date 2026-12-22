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
        /// Map city: junctions of 3+ roads where at least one is a two-lane or divided road, the
        /// busiest first, at least 'spacing' metres apart. Roads too short for a pole are skipped.
        /// </summary>
        static List<int> MapSignalNodes(RoadNetwork roads, float spacing, int max)
        {
            var degree = new int[roads.nodes.Count];
            var widest = new float[roads.nodes.Count];
            var total = new float[roads.nodes.Count];
            var shortest = new float[roads.nodes.Count];
            for (int i = 0; i < shortest.Length; i++) shortest[i] = float.MaxValue;
            for (int e = 0; e < roads.edges.Count; e++)
            {
                var edge = roads.edges[e];
                float w = roads.WidthOf(e), len = Vector3.Distance(roads.nodes[edge.x], roads.nodes[edge.y]);
                foreach (int n in new[] { edge.x, edge.y })
                {
                    degree[n]++;
                    widest[n] = Mathf.Max(widest[n], w);
                    total[n] += w;
                    shortest[n] = Mathf.Min(shortest[n], len);
                }
            }
            var candidates = new List<int>();
            for (int n = 0; n < degree.Length; n++)
                if (degree[n] >= 3 && degree[n] <= 5 && widest[n] >= 9f &&
                    shortest[n] >= TrafficSignal.StopDistanceAt(roads, n) + 10f)
                    candidates.Add(n);
            candidates.Sort((a, b) => total[b].CompareTo(total[a]));

            var chosen = new List<int>();
            foreach (int n in candidates)
            {
                if (chosen.Count >= max) break;
                if (chosen.Exists(c => Vector3.Distance(roads.nodes[c], roads.nodes[n]) < spacing)) continue;
                chosen.Add(n);
            }
            return chosen;
        }

        static void BuildSignals(RoadNetwork roads, List<int> signalNodes, float fallbackWidth)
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
                signal.stopDistance = TrafficSignal.StopDistanceAt(roads, node);
                signal.halfWidths = new float[neighbours.Count];
                int groupCount = 1;
                foreach (int g in signal.groups) groupCount = Mathf.Max(groupCount, g + 1);
                signal.green = groupCount > 2 ? 8f : 10f;
                // Spread the cycles so neighbouring junctions are not in step (fixed per junction).
                signal.offset = (index * 7.3f) % (groupCount * (signal.green + signal.yellow + signal.allRed));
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
                    arm.position = c + outward * (signal.stopDistance + 1f) + left * (half + 0.8f);
                    arm.rotation = Quaternion.LookRotation(outward); // head faces the oncoming rider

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
                    Vector3 mid = c + outward * signal.stopDistance + left * ((inner + half) * 0.5f);
                    var line = Part(PrimitiveType.Cube, "Stop Line", root, Vector3.zero, new Vector3(half - inner - 0.3f, 0.01f, 0.45f), paint);
                    line.transform.position = new Vector3(mid.x, paintY, mid.z);
                    line.transform.rotation = Quaternion.LookRotation(outward);
                }
                signal.lamps = lamps;
                index++;
            }
        }
    }
}
