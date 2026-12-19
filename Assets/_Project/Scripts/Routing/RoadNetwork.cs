using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.Routing
{
    /// <summary>
    /// The town's roads as a graph: intersections (nodes) joined by road centre lines (edges).
    /// The scene builder fills it; the GPS plans routes on it.
    /// </summary>
    public class RoadNetwork : MonoBehaviour
    {
        public static RoadNetwork Instance { get; private set; }

        public List<Vector3> nodes = new List<Vector3>();
        public List<Vector2Int> edges = new List<Vector2Int>();
        [Tooltip("Width of each edge's road in metres (map cities). Empty: every road is the standard width.")]
        public List<float> widths = new List<float>();
        [Tooltip("Nodes where a divided road has a U-turn gap in its divider.")]
        public List<int> dividerGaps = new List<int>();

        /// <summary>Roads at least this wide have a raised divider down the middle.</summary>
        public const float DividedWidth = RoadRules.DividedWidth;

        RoadRules rules;
        bool rulesBuilt;

        /// <summary>Turn rules from the dividers, or null when the town has no divided roads.</summary>
        public RoadRules Rules
        {
            get
            {
                if (!rulesBuilt)
                {
                    rulesBuilt = true;
                    if (widths.Count == edges.Count && edges.Count > 0)
                    {
                        var flat = new List<Vector2>(nodes.Count);
                        foreach (var n in nodes) flat.Add(new Vector2(n.x, n.z));
                        var r = new RoadRules(flat, edges, widths, dividerGaps);
                        rules = r.AnyDivided ? r : null;
                    }
                }
                return rules;
            }
        }

        /// <summary>Width of edge i's road, or 0 when the network does not record widths.</summary>
        public float WidthOf(int edge) => edge >= 0 && edge < widths.Count ? widths[edge] : 0f;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public float Plan(Vector3 from, Vector3 to, List<Vector3> route) => RoutePlanner.Plan(nodes, edges, from, to, route, Rules);

        /// <summary>Fills the graph with a regular grid of roads (used by the scene builder).</summary>
        public void BuildGrid(Vector3 origin, float spacing, int countX, int countZ)
        {
            nodes.Clear();
            edges.Clear();
            for (int z = 0; z < countZ; z++)
            for (int x = 0; x < countX; x++)
                nodes.Add(origin + new Vector3(x * spacing, 0f, z * spacing));
            for (int z = 0; z < countZ; z++)
            for (int x = 0; x < countX; x++)
            {
                int i = z * countX + x;
                if (x + 1 < countX) edges.Add(new Vector2Int(i, i + 1));
                if (z + 1 < countZ) edges.Add(new Vector2Int(i, i + countX));
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            foreach (var e in edges)
                if (e.x < nodes.Count && e.y < nodes.Count)
                    Gizmos.DrawLine(nodes[e.x] + Vector3.up * 0.3f, nodes[e.y] + Vector3.up * 0.3f);
        }
    }
}
