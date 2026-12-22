using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Vehicle;
using TiffinRush.World;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// People on the footpaths. They walk beside the roads of the road network, turn corners
    /// at junctions, cross at junctions (waiting for a gap in traffic) and now and then jaywalk
    /// mid-block. They live on the Vehicles layer, so traffic stops for them like for anything
    /// else in its lane. The horn hurries them along; hitting one knocks them down and costs a
    /// fine. Only the streets round the rider have people: anyone left behind reappears 80-110 m
    /// ahead (beside the road the rider is on, mostly), so the crowd keeps its density wherever the
    /// rider goes and there are always people coming up on both footpaths.
    ///
    /// Footpaths: each road has one each side, its centre line <see cref="Offset"/> from the road
    /// centre line, ending <see cref="setback"/> metres short of each junction where the corner
    /// curves round to the next road.
    /// </summary>
    public class PedestrianManager : MonoBehaviour
    {
        public static PedestrianManager Instance { get; private set; }

        /// <summary>Tests set this to change how many people spawn (riding tests use 0).</summary>
        public static int? CountOverride;
        /// <summary>People the rider has knocked down this session (tests).</summary>
        public static int PedestriansHit { get; set; }

        [Tooltip("People on the streets round the rider.")]
        public int count = 30;
        [Tooltip("People stay within this distance of the rider...")]
        public float activeRadius = 115f;
        [Tooltip("...anyone further than this reappears ahead of the rider.")]
        public float despawnRadius = 130f;
        public float respawnMin = 60f;
        [Tooltip("New people appear this far ahead of the rider (in the haze, too small to see pop in).")]
        public float aheadMin = 80f, aheadMax = 110f;
        [Tooltip("People further behind a moving rider than this, out of view, are moved up ahead.")]
        public float behindRadius = 50f;
        [Tooltip("A newly placed person keeps at least this far from everyone else (no queues of new arrivals).")]
        public float minSpacing = 7f;
        [Tooltip("At most this many people are moved up ahead every half second, so they spread along the road.")]
        public int maxMovesPerTick = 3;
        [Tooltip("Road width used when the road network records none (grid town).")]
        public float defaultRoadWidth = 10f;
        public float footpathWidth = 1.5f;
        [Tooltip("Radius of the kerb curve at junction corners (0: square corners).")]
        public float kerbRadius = 0f;
        [Tooltip("Only road sides whose footpath stands on a collider with this name have walkers (grid town: the block rings). Empty: every road side has a footpath.")]
        public string footpathColliderName = "";
        [Tooltip("Lit material the people's clothes and skin are tinted from.")]
        public Material baseMaterial;
        public int hitFine = 100;
        [Range(0f, 1f)] public float crossChance = 0.35f;
        [Range(0f, 1f)] public float jaywalkChance = 0.12f;

        RoadNetwork roads;
        List<int>[] nodeEdges; // edges at each node, counter-clockwise from above
        float[] setback;
        float[] trim;                  // per edge end (e*2: A end, e*2+1: B end): where its straight footpath starts
        List<Vector3>[][] cornerPaths; // per node, per corner (from nodeEdges[n][k] to the next): the footpath's middle
        bool[] validSide;
        readonly List<Pedestrian> people = new List<Pedestrian>();
        ScooterController scooter;
        Rigidbody scooterBody;
        string pendingMessage;
        float pendingAt;

        public IReadOnlyList<Pedestrian> People => people;
        public RoadNetwork Roads => roads;
        public ScooterController Scooter => scooter;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            roads = RoadNetwork.Instance ? RoadNetwork.Instance : FindFirstObjectByType<RoadNetwork>();
            scooter = FindFirstObjectByType<ScooterController>();
            if (scooter) scooterBody = scooter.GetComponent<Rigidbody>();
            if (!roads || roads.edges.Count == 0) return;
            BuildGraph();
            Spawn(CountOverride ?? count);
        }

        void Update()
        {
            if (pendingMessage != null && Time.time >= pendingAt)
            {
                // Shortly after the crash, so the crash and scooter warnings do not hide it.
                if (DeliveryManager.Instance) DeliveryManager.Instance.ShowMessage(pendingMessage, 4f);
                pendingMessage = null;
            }
            if (Time.time >= nextRecycle)
            {
                nextRecycle = Time.time + 0.5f;
                Recycle();
            }
            if (scooter && scooter.InputEnabled && Time.timeScale > 0f && GameInput.HornPressed)
                Honk(scooter.transform.position, scooter.transform.forward);
        }

        // ------------------------------------------------------------------ Footpath geometry

        Vector3 Node(int i) => roads.nodes[i];
        int A(int e) => roads.edges[e].x;
        int B(int e) => roads.edges[e].y;

        public float Length(int e)
        {
            Vector3 d = Node(B(e)) - Node(A(e));
            d.y = 0f;
            return d.magnitude;
        }

        Vector3 Dir(int e)
        {
            Vector3 d = Node(B(e)) - Node(A(e));
            d.y = 0f;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
        }

        /// <summary>Right of the road's A→B direction. Side +1 is this side, side -1 the other.</summary>
        Vector3 Normal(int e)
        {
            var d = Dir(e);
            return new Vector3(d.z, 0f, -d.x);
        }

        float Half(int e)
        {
            float w = roads.WidthOf(e);
            return (w > 0f ? w : defaultRoadWidth) * 0.5f;
        }

        /// <summary>Distance from the road's centre line to the middle of its footpaths.</summary>
        public float Offset(int e) => Half(e) + footpathWidth * 0.5f;

        /// <summary>A point on the middle of a footpath: road e, side ±1, d metres from its A end.</summary>
        public Vector3 SidePoint(int e, int side, float d) => Node(A(e)) + Dir(e) * d + Normal(e) * (side * Offset(e));

        /// <summary>Where the footpath's straight part starts and ends (it curves round the corners beyond).</summary>
        public float StartD(int e)
        {
            float len = Length(e), a = trim[e * 2], b = trim[e * 2 + 1];
            return a + b <= len ? a : len * a / Mathf.Max(0.01f, a + b);
        }

        public float EndD(int e)
        {
            float len = Length(e), a = trim[e * 2], b = trim[e * 2 + 1];
            return a + b <= len ? len - b : len * a / Mathf.Max(0.01f, a + b);
        }

        public float NodeD(int e, int node) => node == A(e) ? StartD(e) : EndD(e);
        public bool Valid(int e, int side) => validSide[e * 2 + (side > 0 ? 1 : 0)];
        public int EndNode(int e, bool forward) => forward ? B(e) : A(e);
        public int StartNode(int e, bool forward) => forward ? A(e) : B(e);

        Vector3 Out(int e, int node) => node == A(e) ? Dir(e) : -Dir(e);

        /// <summary>Side of road e facing the next road counter-clockwise round the node.</summary>
        static int LeftSide(int e, int node, int a) => node == a ? -1 : 1;
        int LeftSide(int e, int node) => LeftSide(e, node, A(e));

        void BuildGraph()
        {
            int nodes = roads.nodes.Count, edges = roads.edges.Count;
            nodeEdges = new List<int>[nodes];
            for (int i = 0; i < nodes; i++) nodeEdges[i] = new List<int>();
            for (int e = 0; e < edges; e++)
            {
                if (Length(e) < 0.5f) continue;
                nodeEdges[A(e)].Add(e);
                nodeEdges[B(e)].Add(e);
            }
            setback = new float[nodes];
            for (int n = 0; n < nodes; n++)
            {
                var list = nodeEdges[n];
                int node = n;
                list.Sort((p, q) =>
                {
                    Vector3 u = Out(p, node), v = Out(q, node);
                    return Mathf.Atan2(u.z, u.x).CompareTo(Mathf.Atan2(v.z, v.x));
                });
                if (list.Count >= 3)
                {
                    float widest = 0f;
                    foreach (int e in list) widest = Mathf.Max(widest, Half(e));
                    setback[n] = widest + kerbRadius + footpathWidth * 0.5f;
                }
                else setback[n] = 0.5f;
            }

            trim = new float[edges * 2];
            for (int e = 0; e < edges; e++)
            {
                trim[e * 2] = setback[A(e)];
                trim[e * 2 + 1] = setback[B(e)];
            }
            if (kerbRadius > 0f) BuildCorners();

            validSide = new bool[edges * 2];
            int mask = ~VehicleMask;
            for (int e = 0; e < edges; e++)
            for (int s = -1; s <= 1; s += 2)
            {
                bool ok = Length(e) >= 0.5f;
                if (ok && !string.IsNullOrEmpty(footpathColliderName))
                {
                    int hits = 0;
                    for (int k = 1; k <= 3; k++)
                    {
                        Vector3 p = SidePoint(e, s, Length(e) * k / 4f);
                        if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore)
                            && hit.collider.name == footpathColliderName) hits++;
                    }
                    ok = hits >= 2;
                }
                validSide[e * 2 + (s > 0 ? 1 : 0)] = ok;
            }
        }

        /// <summary>
        /// Rounded kerbs (map cities): the exact footpath corners the city was drawn with
        /// (JunctionShape, as CityGenerator uses it), so people follow the curve of the kerb and
        /// start each straight stretch where it really starts.
        /// </summary>
        IReadOnlyList<int> NeighbourNodes(int node)
        {
            var list = new List<int>(nodeEdges[node].Count);
            foreach (int e in nodeEdges[node]) list.Add(A(e) == node ? B(e) : A(e));
            return list;
        }

        Vector2 Flat2(int node) => new Vector2(roads.nodes[node].x, roads.nodes[node].z);

        void BuildCorners()
        {
            cornerPaths = new List<Vector3>[roads.nodes.Count][];
            var arms = new List<JunctionShape.Arm>();
            var roadRing = new List<Vector2>();
            var footRing = new List<Vector2>();
            for (int n = 0; n < roads.nodes.Count; n++)
            {
                var list = nodeEdges[n];
                int m = list.Count;
                if (m < 2) continue;
                Vector3 c3 = Node(n);
                var c = new Vector2(c3.x, c3.z);
                arms.Clear();
                foreach (int e in list)
                {
                    Vector3 u = Out(e, n);
                    int far = A(e) == n ? B(e) : A(e);
                    float run = JunctionShape.StraightRun(n, far, NeighbourNodes, Flat2, out bool toJunction);
                    arms.Add(new JunctionShape.Arm { dir = new Vector2(u.x, u.z), half = Half(e), length = run, farIsBend = !toJunction });
                }
                var roadTrim = new float[m];
                var footTrim = new float[m];
                var walk = new List<Vector2>[m];
                JunctionShape.Build(c, arms, footpathWidth, kerbRadius, roadRing, footRing, roadTrim, footTrim, walk);
                cornerPaths[n] = new List<Vector3>[m];
                for (int k = 0; k < m; k++)
                {
                    int e = list[k];
                    trim[e * 2 + (n == A(e) ? 0 : 1)] = footTrim[k] + 0.2f;
                    var pts = new List<Vector3>(walk[k].Count);
                    foreach (var p in walk[k]) pts.Add(new Vector3(p.x, c3.y, p.y));
                    cornerPaths[n][k] = pts;
                }
            }
        }

        static int vehicleMask;
        public static int VehicleMask
        {
            get
            {
                if (vehicleMask == 0)
                {
                    int layer = LayerMask.NameToLayer("Vehicles");
                    vehicleMask = layer >= 0 ? 1 << layer : 0;
                }
                return vehicleMask;
            }
        }

        static bool Intersect(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2, out Vector3 at)
        {
            at = default;
            float cross = d1.x * d2.z - d1.z * d2.x;
            if (Mathf.Abs(cross) < 0.08f) return false; // (nearly) parallel
            float t = ((p2.x - p1.x) * d2.z - (p2.z - p1.z) * d2.x) / cross;
            at = p1 + d1 * t;
            return true;
        }

        /// <summary>A point on the curve of the corner between two footpaths meeting at a node, or null to walk straight.</summary>
        Vector3? CornerMid(int e1, int s1, int e2, int s2, int node)
        {
            Vector3 c = Node(node);
            Vector3 u1 = Out(e1, node), u2 = Out(e2, node);
            if (!Intersect(c + Normal(e1) * (s1 * Offset(e1)), u1, c + Normal(e2) * (s2 * Offset(e2)), u2, out var foot))
                return null;
            Vector3 mid = foot;
            float r = nodeEdges[node].Count >= 3 ? kerbRadius : 0f;
            if (r > 0f && Intersect(c + Normal(e1) * (s1 * (Half(e1) + r)), u1, c + Normal(e2) * (s2 * (Half(e2) + r)), u2, out var centre))
            {
                Vector3 toFoot = foot - centre;
                if (toFoot.sqrMagnitude > 1e-4f) mid = centre + toFoot.normalized * Mathf.Max(0f, r - footpathWidth * 0.5f);
            }
            float far = (mid - c).magnitude;
            if (far > setback[node] * 2f + 4f) return null; // a very sharp angle: no sensible corner
            mid.y = c.y;
            return mid;
        }

        // ------------------------------------------------------------------ Routes

        /// <summary>
        /// Someone has reached the end of a footpath at a junction: turn the corner onto the next
        /// road, cross one of the roads, or (dead end) turn back.
        /// </summary>
        public void PlanAtNode(Pedestrian p, int node)
        {
            int e = p.Edge, s = p.Side;
            var list = nodeEdges[node];
            int m = list.Count;
            p.ClearRoute();
            int k = list.IndexOf(e);
            if (m <= 1 || k < 0)
            {
                if (Valid(e, -s) && Random.value < 0.4f)
                {
                    p.AddWaypoint(SidePoint(e, -s, NodeD(e, node)), true);
                    p.SetNext(e, -s, node == A(e), NodeD(e, node));
                }
                else p.SetNext(e, s, node == A(e), NodeD(e, node));
                return;
            }

            int corner = s == LeftSide(e, node) ? k : (k - 1 + m) % m;
            // Options: stay on this corner (turn onto its other road) or cross to a neighbouring corner.
            bool canStay = CornerValid(node, corner);
            int ccw = (corner + 1) % m, cw = (corner - 1 + m) % m;
            bool canCcw = m >= 3 && CornerValid(node, ccw);
            bool canCw = m >= 3 && CornerValid(node, cw);

            bool cross = (canCcw || canCw) && (!canStay || Random.value < crossChance);
            if (cross)
            {
                bool goCcw = canCcw && (!canCw || Random.value < 0.5f);
                int target = goCcw ? ccw : cw;
                int road = goCcw ? list[ccw] : list[corner];   // the road between the two corners
                int roadSideHere = goCcw ? -LeftSide(road, node) : LeftSide(road, node);
                if (road != e) Corner(p, e, s, road, roadSideHere, node, false);
                p.AddWaypoint(SidePoint(road, -roadSideHere, NodeD(road, node)), true);
                // On the far corner, carry on along its other road.
                int next = goCcw ? list[(target + 1) % m] : list[target];
                int nextSide = goCcw ? -LeftSide(next, node) : LeftSide(next, node);
                Corner(p, road, -roadSideHere, next, nextSide, node, true);
                return;
            }
            if (canStay)
            {
                int next = corner == k ? list[(k + 1) % m] : list[(k - 1 + m) % m];
                int nextSide = corner == k ? -LeftSide(next, node) : LeftSide(next, node);
                Corner(p, e, s, next, nextSide, node, true);
                return;
            }
            p.SetNext(e, s, node == A(e), NodeD(e, node)); // nowhere to go: back the way they came
        }

        bool CornerValid(int node, int corner)
        {
            var list = nodeEdges[node];
            int m = list.Count;
            int a = list[corner], b = list[(corner + 1) % m];
            return Valid(a, LeftSide(a, node)) && Valid(b, -LeftSide(b, node));
        }

        // Round the corner from one footpath to the next; optionally walk on along the second one.
        void Corner(Pedestrian p, int e1, int s1, int e2, int s2, int node, bool thenWalk)
        {
            if (!AddCornerPath(p, e1, s1, e2, node))
            {
                var mid = CornerMid(e1, s1, e2, s2, node);
                if (mid.HasValue) p.AddWaypoint(mid.Value, false);
            }
            p.AddWaypoint(SidePoint(e2, s2, NodeD(e2, node)), false);
            if (thenWalk) p.SetNext(e2, s2, node == A(e2), NodeD(e2, node));
        }

        // The kerb-following corner from the city's own junction shape, forwards or backwards.
        bool AddCornerPath(Pedestrian p, int e1, int s1, int e2, int node)
        {
            if (cornerPaths == null || cornerPaths[node] == null) return false;
            var list = nodeEdges[node];
            int m = list.Count;
            for (int k = 0; k < m; k++)
            {
                int a = list[k], b = list[(k + 1) % m];
                var path = cornerPaths[node][k];
                if (a == e1 && b == e2 && s1 == LeftSide(e1, node))
                {
                    for (int i = 0; i < path.Count; i++) p.AddWaypoint(path[i], false);
                    return true;
                }
                if (a == e2 && b == e1 && s1 == -LeftSide(e1, node))
                {
                    for (int i = path.Count - 1; i >= 0; i--) p.AddWaypoint(path[i], false);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Straight across the road here, then on in the same direction on the far side.</summary>
        public void PlanJaywalk(Pedestrian p, float d)
        {
            p.ClearRoute();
            p.AddWaypoint(SidePoint(p.Edge, -p.Side, d), true);
            p.SetNext(p.Edge, -p.Side, p.Forward, d);
        }

        /// <summary>No vehicle bearing down on the crossing from a to b.</summary>
        public bool ClearToCross(Vector3 a, Vector3 b)
        {
            Vector3 mid = (a + b) * 0.5f;
            float half = Vector3.Distance(a, b) * 0.5f;
            if (TrafficManager.Instance)
                foreach (var car in TrafficManager.Instance.Cars)
                    if (car && Threatens(car.transform.position, car.transform.forward * car.Speed, mid, half, 16f)) return false;
            if (scooterBody && Threatens(scooterBody.position, scooterBody.linearVelocity, mid, half, 22f)) return false;
            return true;
        }

        static bool Threatens(Vector3 at, Vector3 velocity, Vector3 mid, float half, float range)
        {
            Vector3 to = mid - at;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist < half + 2.5f) return true; // on the crossing already
            velocity.y = 0f;
            if (velocity.magnitude < 1.5f || dist > range + half) return false;
            return Vector3.Dot(velocity.normalized, to / dist) > 0.35f;
        }

        // ------------------------------------------------------------------ Horn and hits

        /// <summary>The rider honks: people crossing ahead hurry, people at the kerb hold back. Walkers ignore it.</summary>
        public void Honk(Vector3 from, Vector3 forward)
        {
            foreach (var p in people)
            {
                if (!p) continue;
                Vector3 to = p.transform.position - from;
                to.y = 0f;
                float dist = to.magnitude;
                if (dist > 20f) continue;
                if (dist < 6f || Vector3.Dot(forward, to / Mathf.Max(dist, 0.01f)) > 0.3f) p.Startle();
            }
        }

        /// <summary>The rider knocked someone down: fine and a message.</summary>
        public void OnHit(Pedestrian p)
        {
            PedestriansHit++;
            int fine = hitFine;
            var profile = RiderProfile.Instance;
            if (profile)
            {
                fine = Mathf.Min(fine, profile.Money);
                if (fine > 0 && profile.TrySpend(fine))
                {
                    if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(fine);
                }
                else fine = 0;
                profile.Save();
            }
            pendingMessage = "You hit a pedestrian!" + (fine > 0 ? $" Fine Rs {fine}." : "");
            pendingAt = Time.time + 0.3f; // after the crash and scooter-condition messages
        }

        // ------------------------------------------------------------------ People round the rider

        readonly List<(int e, int s)> spots = new List<(int e, int s)>();
        readonly List<(int e, int s)> nearby = new List<(int e, int s)>();
        PedestrianLooks looks;
        float nextRecycle;

        /// <summary>Where the crowd gathers: the scooter, or the main camera on the menus.</summary>
        Vector3 Centre
        {
            get
            {
                if (scooter) return scooter.transform.position;
                var cam = Camera.main;
                return cam ? cam.transform.position : Vector3.zero;
            }
        }

        void Spawn(int n)
        {
            spots.Clear();
            for (int e = 0; e < roads.edges.Count; e++)
            for (int s = -1; s <= 1; s += 2)
                if (Valid(e, s) && EndD(e) - StartD(e) >= 3f) spots.Add((e, s));
            if (spots.Count == 0) return;

            looks = new PedestrianLooks(baseMaterial);
            Vector3 centre = Centre;
            for (int i = 0; i < n; i++)
            {
                var person = looks.Build(transform, i);
                person.SetWalkSpeed(Random.Range(1.05f, 1.5f));
                people.Add(person);
                if (!Relocate(person, centre, 10f, activeRadius, false)) Relocate(person, centre, 0f, float.MaxValue, false);
            }
        }

        void Recycle()
        {
            if (spots.Count == 0) return;
            Vector3 centre = Centre;
            Vector3 heading = Heading(out bool moving);
            var cam = Camera.main;
            int far = 0;
            foreach (var p in people)
                if (p && Flat(p.transform.position - centre) > despawnRadius) far++;
            // The rider jumped (a tow, a new shift): fill the streets round them straight away.
            bool everywhere = far > people.Count / 2;
            int moves = 0;
            foreach (var p in people)
            {
                if (!everywhere && moves >= maxMovesPerTick) break;
                if (!p) continue;
                Vector3 to = p.transform.position - centre;
                float dist = Flat(to);
                bool gone = dist > despawnRadius;
                if (!gone && (p.IsDown || p.Crossing)) continue; // never vanish mid-road in view
                // Left behind a moving rider and out of view: no use there, move them up ahead.
                bool behind = moving && dist > behindRadius && Vector3.Dot(to / Mathf.Max(dist, 0.01f), heading) < -0.2f
                              && !InView(cam, p.transform.position);
                if (!gone && !behind) continue;
                moves++;
                if (everywhere) Relocate(p, centre, 10f, activeRadius, false);
                else if (!RelocateAhead(p, centre, heading)) Relocate(p, centre, respawnMin, activeRadius, true);
            }
        }

        /// <summary>Which way the rider is going: their velocity, or where the camera looks when stopped.</summary>
        Vector3 Heading(out bool moving)
        {
            moving = false;
            if (scooterBody)
            {
                Vector3 v = scooterBody.linearVelocity;
                v.y = 0f;
                if (v.magnitude > 2.5f) { moving = true; return v.normalized; }
            }
            var cam = Camera.main;
            Vector3 f = cam ? cam.transform.forward : (scooter ? scooter.transform.forward : Vector3.forward);
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        static bool InView(Camera cam, Vector3 at)
        {
            if (!cam) return false;
            Vector3 v = cam.WorldToViewportPoint(at + Vector3.up);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        /// <summary>
        /// Puts someone on a footpath 80-110 m ahead: mostly beside the road the rider is on (either
        /// side), sometimes in the streets ahead. That far off, in the haze, they are a few pixels tall.
        /// </summary>
        bool RelocateAhead(Pedestrian p, Vector3 centre, Vector3 heading)
        {
            nearby.Clear();
            foreach (var spot in spots)
                if (DistanceToSide(spot.e, spot.s, centre) <= aheadMax) nearby.Add(spot);
            if (nearby.Count == 0) return false;
            Vector3 right = new Vector3(heading.z, 0f, -heading.x);
            for (int tries = 0; tries < 60; tries++)
            {
                var spot = nearby[Random.Range(0, nearby.Count)];
                float d = Random.Range(StartD(spot.e), EndD(spot.e));
                Vector3 at = SidePoint(spot.e, spot.s, d);
                Vector3 to = at - centre;
                to.y = 0f;
                float along = Vector3.Dot(to, heading), across = Mathf.Abs(Vector3.Dot(to, right));
                if (along < aheadMin || to.magnitude > aheadMax) continue;
                if (tries < 40 && across > 18f) continue; // first try the road straight ahead
                if (across > along) continue;             // ahead, not off to the side
                if (Crowded(at, p)) continue;
                p.Init(this, spot.e, spot.s, Random.value < 0.5f, d, p.WalkSpeed);
                return true;
            }
            return false;
        }

        static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        /// <summary>Puts someone on a footpath between min and max metres from centre (out of the camera's view if asked).</summary>
        bool Relocate(Pedestrian p, Vector3 centre, float min, float max, bool unseen)
        {
            nearby.Clear();
            foreach (var spot in spots)
                if (DistanceToSide(spot.e, spot.s, centre) <= max) nearby.Add(spot);
            if (nearby.Count == 0) return false;
            var cam = Camera.main;
            for (int tries = 0; tries < 50; tries++)
            {
                var spot = nearby[Random.Range(0, nearby.Count)];
                float d = Random.Range(StartD(spot.e), EndD(spot.e));
                Vector3 at = SidePoint(spot.e, spot.s, d);
                float dist = Flat(at - centre);
                if (dist < min || dist > max) continue;
                if (tries < 40 && Crowded(at, p)) continue; // the last tries take any spot: better close than stranded
                if (unseen && cam)
                {
                    Vector3 v = cam.WorldToViewportPoint(at + Vector3.up);
                    if (v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f) continue;
                }
                p.Init(this, spot.e, spot.s, Random.value < 0.5f, d, p.WalkSpeed);
                return true;
            }
            return false;
        }

        bool Crowded(Vector3 at, Pedestrian self)
        {
            float min2 = minSpacing * minSpacing;
            foreach (var other in people)
            {
                if (!other || other == self) continue;
                Vector3 d = other.transform.position - at;
                d.y = 0f;
                if (d.sqrMagnitude < min2) return true;
            }
            return false;
        }

        float DistanceToSide(int e, int s, Vector3 p)
        {
            Vector3 a = SidePoint(e, s, StartD(e)), b = SidePoint(e, s, EndD(e));
            Vector3 ab = b - a, ap = p - a;
            ab.y = 0f;
            ap.y = 0f;
            float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
            return (ap - ab * t).magnitude;
        }

        /// <summary>Puts someone on a footpath (tests).</summary>
        public void Place(Pedestrian p, int edge, int side, float d, bool forward) =>
            p.Init(this, edge, side, forward, d, p.WalkSpeed);

        /// <summary>The edges meeting at a node (tests).</summary>
        public IReadOnlyList<int> EdgesAt(int node) => nodeEdges[node];
    }
}
