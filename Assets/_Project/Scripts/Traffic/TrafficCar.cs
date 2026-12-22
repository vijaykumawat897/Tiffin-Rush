using UnityEngine;
using TiffinRush.Vehicle;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// One AI vehicle. Drives its lane from junction to junction, keeps a safe gap to whatever
    /// is ahead (other traffic, the player, obstacles), waits at the stop line until the junction
    /// is free, then curves into a randomly chosen next road. Honks if the player blocks it.
    /// Moved kinematically, so it pushes nothing around but the player still collides with it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TrafficCar : MonoBehaviour
    {
        [Header("Driving")]
        [Tooltip("Cruising speed in km/h.")]
        public float cruiseKmh = 35f;
        public float turnSpeed = 4.5f;
        public float acceleration = 2.8f;
        public float braking = 7f;
        [Tooltip("Gap kept to the vehicle ahead, in metres.")]
        public float gap = 2.5f;

        [Header("Body")]
        public float length = 4.2f;
        public float width = 1.8f;
        [Tooltip("How often this vehicle type spawns relative to others.")]
        public float spawnWeight = 1f;

        [Header("Lights and horn")]
        public Renderer[] brakeLights;
        public Material brakeOn;
        public Material brakeOff;
        [Range(50f, 1000f)] public float hornPitchHz = 380f;

        enum Phase { Lane, Turn }

        TrafficManager manager;
        Rigidbody rb;
        AudioSource horn;
        Phase phase;
        int from, to, next = -1;
        Vector3 p0, c, p1;      // lane: p0 -> p1; turn: bezier p0, c, p1
        float pathLength, s;
        float speed;
        float blockedByPlayerFor, hornCooldown;
        bool braking_;

        public float Speed => speed;
        public bool WaitingAtJunction { get; private set; }
        public bool InJunction => phase == Phase.Turn;
        /// <summary>Seconds this vehicle has been standing still (diagnostics and tests).</summary>
        public float StoppedFor { get; private set; }
        /// <summary>What made it stop last: a collider name, "junction" or "".</summary>
        public string BlockedBy { get; private set; } = "";
        public string DebugState => $"{name}#{GetInstanceID()} {phase} {from}->{to}->{next} s={s:0.0}/{pathLength:0.0} v={speed:0.0} stopped={StoppedFor:0}s claim={(manager && manager.IsClaimedBy(to, this))} blockedBy={BlockedBy}";

        /// <summary>Metres left to the next stop line (0 while turning).</summary>
        public float DistanceToStopLine => phase == Phase.Lane ? pathLength - s : 0f;

        public void Init(TrafficManager owner, int fromNode, int toNode, float along)
        {
            manager = owner;
            rb = GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            from = fromNode;
            to = toNode;
            EnterLane();
            s = pathLength * Mathf.Clamp01(along);
            speed = CruiseSpeed * 0.7f;
            ApplyPose();

            horn = gameObject.AddComponent<AudioSource>();
            horn.clip = HornClip(hornPitchHz);
            horn.spatialBlend = 1f;
            horn.minDistance = 6f;
            horn.maxDistance = 70f;
            horn.rolloffMode = AudioRolloffMode.Linear;
            horn.playOnAwake = false;
            horn.volume = 0.55f;
        }

        float CruiseSpeed => cruiseKmh / 3.6f;

        /// <summary>
        /// Distance from a junction's centre to this vehicle's centre at the stop line: the nose
        /// stays outside the junction (JunctionHalfAt is where noses stop), so turning
        /// vehicles never have to squeeze past someone waiting.
        /// </summary>
        float JunctionHalf(int node) => manager.JunctionHalfAt(node) + length * 0.5f;
        float StopHalf(int node, int from) => manager.StopHalfAt(node, from) + length * 0.5f;

        /// <summary>One stretch of path: a straight lane or a curve through a junction.</summary>
        struct Piece
        {
            public bool curve;
            public Vector3 a, c, b;
            public float length;

            public void Eval(float d, out Vector3 pos, out Vector3 tangent)
            {
                float t = length > 0.001f ? Mathf.Clamp01(d / length) : 1f;
                if (curve)
                {
                    pos = TrafficLanes.Bezier(a, c, b, t);
                    tangent = TrafficLanes.BezierTangent(a, c, b, t);
                }
                else
                {
                    pos = Vector3.Lerp(a, b, t);
                    tangent = b - a;
                }
                tangent.y = 0f;
            }
        }

        Piece LanePiece(int fromNode, int toNode)
        {
            Vector3 a = manager.Node(fromNode), b = manager.Node(toNode);
            var p = new Piece
            {
                a = TrafficLanes.LaneStart(a, b, manager.LaneOffset(fromNode, toNode), JunctionHalf(fromNode)),
                b = TrafficLanes.StopLine(a, b, manager.LaneOffset(fromNode, toNode), StopHalf(toNode, fromNode))
            };
            p.length = Vector3.Distance(p.a, p.b);
            return p;
        }

        Piece TurnPiece(int fromNode, int atNode, int toNode)
        {
            Vector3 a = manager.Node(fromNode), b = manager.Node(atNode), n = manager.Node(toNode);
            var p = new Piece
            {
                curve = true,
                a = TrafficLanes.StopLine(a, b, manager.LaneOffset(fromNode, atNode), StopHalf(atNode, fromNode)),
                b = TrafficLanes.LaneStart(b, n, manager.LaneOffset(atNode, toNode), JunctionHalf(atNode))
            };
            p.c = TrafficLanes.TurnControl(p.a, TrafficLanes.Dir(a, b), p.b, TrafficLanes.Dir(b, n));
            p.length = TrafficLanes.BezierLength(p.a, p.c, p.b);
            return p;
        }

        Piece current;

        void EnterLane()
        {
            phase = Phase.Lane;
            SetCurrent(LanePiece(from, to));
            next = -1;
        }

        void EnterTurn()
        {
            phase = Phase.Turn;
            SetCurrent(TurnPiece(from, to, next));
        }

        void SetCurrent(Piece piece)
        {
            current = piece;
            p0 = piece.a;
            c = piece.c;
            p1 = piece.b;
            pathLength = piece.length;
            s = 0f;
        }

        readonly Piece[] ahead = new Piece[3];
        static readonly Collider[] overlaps = new Collider[8];
        static int vehicleMask;

        static int VehicleMask
        {
            get
            {
                if (vehicleMask == 0)
                {
                    int layer = LayerMask.NameToLayer("Vehicles");
                    vehicleMask = layer >= 0 ? 1 << layer : ~0;
                }
                return vehicleMask;
            }
        }

        /// <summary>
        /// Free distance in front of the nose along the path this vehicle will actually drive
        /// (round the bend, into the next road), up to maxDistance. Only other vehicles and the
        /// rider count: buildings and walls never stand in a lane.
        /// </summary>
        float Clearance(float maxDistance, out Collider blocker)
        {
            blocker = null;
            int count = 0;
            var rest = current;
            ahead[count++] = rest;
            if (phase == Phase.Lane && next >= 0)
            {
                ahead[count++] = TurnPiece(from, to, next);
                ahead[count++] = LanePiece(to, next);
            }
            else if (phase == Phase.Turn) ahead[count++] = LanePiece(to, next);

            const float step = 1.2f;
            var half = new Vector3(width * 0.5f, 0.5f, step * 0.5f);
            for (float d = 0f; d < maxDistance; d += step)
            {
                // Distance along the path from where we are to the middle of this sample box.
                float along = s + length * 0.5f + d + step * 0.5f;
                int i = 0;
                while (i < count - 1 && along > ahead[i].length)
                {
                    along -= ahead[i].length;
                    i++;
                }
                ahead[i].Eval(along, out Vector3 pos, out Vector3 tangent);
                var rot = tangent.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(tangent) : transform.rotation;
                int n = Physics.OverlapBoxNonAlloc(pos + Vector3.up * 0.8f, half, overlaps, rot, VehicleMask,
                    QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    if (overlaps[k].attachedRigidbody == rb) continue;
                    blocker = overlaps[k];
                    return d;
                }
            }
            return float.MaxValue;
        }

        void FixedUpdate()
        {
            if (!manager) return;
            float dt = Time.fixedDeltaTime;
            bool smoothBend = next >= 0 && manager.IsBend(to) && manager.IsGentle(from, to, next);
            float limit = phase == Phase.Lane || smoothBend ? CruiseSpeed : turnSpeed;
            WaitingAtJunction = false;
            BlockedBy = "";
            if (phase == Phase.Lane && next < 0)
            {
                next = manager.ChooseNext(from, to);
                smoothBend = manager.IsBend(to) && manager.IsGentle(from, to, next);
            }

            // Keep a gap to anything on our path that we can always stop within.
            float lookAhead = 3f + gap + speed * speed / (2f * braking);
            float clearAhead = Clearance(lookAhead, out Collider blocker);
            bool playerAhead = false;
            if (blocker)
            {
                limit = Mathf.Min(limit, TrafficLanes.StoppingSpeed(clearAhead - gap, braking));
                var body = blocker.attachedRigidbody;
                playerAhead = body && body.GetComponent<ScooterController>();
                BlockedBy = blocker.name + (body ? " (" + body.name + ")" : "");
            }

            if (phase == Phase.Lane && manager.IsBend(to))
            {
                // A bend: no one to wait for, just slow down for a sharp one.
                if (!smoothBend)
                    limit = Mathf.Min(limit, Mathf.Sqrt(turnSpeed * turnSpeed + 2f * braking * (pathLength - s)));
            }
            else if (phase == Phase.Lane)
            {
                float toStop = pathLength - s;
                bool claimed = manager.IsClaimedBy(to, this);

                // Traffic lights: stop on red, and on yellow when there is room to stop.
                bool lightSaysStop = false;
                var signal = TrafficSignal.At(to);
                if (signal)
                {
                    var light = signal.LightFrom(from);
                    // Left turns are free on red (traffic keeps left, so they cross nobody).
                    if (light != SignalLight.Green && next >= 0 &&
                        TrafficSignal.IsLeftTurn(manager.Node(from), manager.Node(to), manager.Node(next)))
                        light = SignalLight.Green;
                    float stopping = speed * speed / (2f * braking) + 0.5f;
                    if (light == SignalLight.Red) lightSaysStop = !claimed || toStop > stopping;
                    else if (light == SignalLight.Yellow) lightSaysStop = toStop > stopping;
                    if (lightSaysStop && claimed)
                    {
                        manager.Release(to, this);
                        claimed = false;
                    }
                }

                if (toStop < 12f && !lightSaysStop)
                {
                    // Enter only if the way through AND room on the far side are free
                    // ("don't block the box"); otherwise give the junction to someone else.
                    float needed = toStop + TurnPiece(from, to, next).length + length * 0.5f + gap;
                    bool clear = Clearance(needed, out _) >= needed;
                    if (clear && !claimed) claimed = manager.TryClaim(to, this);
                    else if (!clear && claimed)
                    {
                        manager.Release(to, this);
                        claimed = false;
                    }
                }
                if (claimed)
                    limit = Mathf.Min(limit, Mathf.Sqrt(turnSpeed * turnSpeed + 2f * braking * toStop));
                else
                {
                    limit = Mathf.Min(limit, TrafficLanes.StoppingSpeed(toStop - 0.3f, braking));
                    WaitingAtJunction = toStop < 3f;
                    if (BlockedBy.Length == 0 && toStop < 3f)
                        BlockedBy = lightSaysStop ? "red light at " + to : "junction " + to + " held by " + manager.OwnerOf(to);
                }
            }

            float rate = limit > speed ? acceleration : braking * (limit < speed - 3f ? 1.6f : 1f);
            speed = Mathf.MoveTowards(speed, Mathf.Max(0f, limit), rate * dt);
            SetBrakeLights(limit < speed - 0.1f || speed < 0.5f);

            UpdateHorn(playerAhead, dt);
            StoppedFor = speed < 0.3f ? StoppedFor + dt : 0f;

            s += speed * dt;
            if (s >= pathLength)
            {
                if (phase == Phase.Lane)
                {
                    if (manager.IsClaimedBy(to, this)) EnterTurn();
                    else { s = pathLength; speed = 0f; }
                }
                else
                {
                    manager.Release(to, this);
                    from = to;
                    to = next;
                    EnterLane();
                }
            }
            ApplyPose();
        }

        void ApplyPose()
        {
            float t = pathLength > 0.001f ? Mathf.Clamp01(s / pathLength) : 1f;
            Vector3 pos, tangent;
            if (phase == Phase.Lane)
            {
                pos = Vector3.Lerp(p0, p1, t);
                tangent = p1 - p0;
            }
            else
            {
                pos = TrafficLanes.Bezier(p0, c, p1, t);
                tangent = TrafficLanes.BezierTangent(p0, c, p1, t);
            }
            tangent.y = 0f;
            var rot = tangent.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(tangent) : transform.rotation;
            if (rb && rb.isKinematic && Application.isPlaying)
            {
                rb.MovePosition(pos);
                rb.MoveRotation(rot);
            }
            else transform.SetPositionAndRotation(pos, rot);
        }

        void UpdateHorn(bool playerAhead, float dt)
        {
            hornCooldown -= dt;
            blockedByPlayerFor = playerAhead && speed < 1f ? blockedByPlayerFor + dt : 0f;
            if (blockedByPlayerFor > 1.5f && hornCooldown <= 0f && horn)
            {
                horn.pitch = Random.Range(0.95f, 1.05f);
                horn.Play();
                hornCooldown = Random.Range(3f, 6f);
            }
        }

        void SetBrakeLights(bool on)
        {
            if (on == braking_ || brakeLights == null || !brakeOn || !brakeOff) return;
            braking_ = on;
            foreach (var r in brakeLights)
                if (r) r.sharedMaterial = on ? brakeOn : brakeOff;
        }

        void OnDestroy()
        {
            if (manager) manager.Release(to, this);
        }

        static readonly System.Collections.Generic.Dictionary<int, AudioClip> hornClips =
            new System.Collections.Generic.Dictionary<int, AudioClip>();

        /// <summary>Short two-tone car horn, generated (one clip per pitch, shared).</summary>
        static AudioClip HornClip(float hz)
        {
            int key = Mathf.RoundToInt(hz);
            if (hornClips.TryGetValue(key, out var cached) && cached) return cached;
            const int rate = 44100;
            int samples = (int)(rate * 0.45f);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((0.45f - t) / 0.08f);
                float wave = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * hz * t)) * 0.5f
                             + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * hz * 1.26f * t)) * 0.5f;
                data[i] = wave * env * 0.25f;
            }
            var clip = AudioClip.Create("Car Horn", samples, 1, rate, false);
            clip.SetData(data, 0);
            hornClips[key] = clip;
            return clip;
        }
    }
}
