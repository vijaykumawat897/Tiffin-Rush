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

        /// <summary>Where this vehicle's centre stops before a junction: further back for long vehicles, so they never poke into the cross lane.</summary>
        float JunctionHalf => manager.junctionHalf + Mathf.Max(0f, length * 0.5f - 2.5f);

        void EnterLane()
        {
            phase = Phase.Lane;
            Vector3 a = manager.Node(from), b = manager.Node(to);
            p0 = TrafficLanes.LaneStart(a, b, manager.laneOffset, JunctionHalf);
            p1 = TrafficLanes.StopLine(a, b, manager.laneOffset, JunctionHalf);
            pathLength = Vector3.Distance(p0, p1);
            s = 0f;
            next = -1;
        }

        void EnterTurn()
        {
            phase = Phase.Turn;
            Vector3 a = manager.Node(from), b = manager.Node(to), n = manager.Node(next);
            Vector3 entry = TrafficLanes.StopLine(a, b, manager.laneOffset, JunctionHalf);
            Vector3 exit = TrafficLanes.LaneStart(b, n, manager.laneOffset, JunctionHalf);
            p0 = entry;
            p1 = exit;
            c = TrafficLanes.TurnControl(entry, TrafficLanes.Dir(a, b), exit, TrafficLanes.Dir(b, n));
            pathLength = TrafficLanes.BezierLength(p0, c, p1);
            s = 0f;
        }

        void FixedUpdate()
        {
            if (!manager) return;
            float dt = Time.fixedDeltaTime;
            float limit = phase == Phase.Lane ? CruiseSpeed : turnSpeed;
            WaitingAtJunction = false;

            // Anything ahead? Keep a gap that we can always stop within.
            float lookAhead = 3f + gap + speed * speed / (2f * braking);
            Vector3 forward = transform.forward;
            Vector3 origin = transform.position + Vector3.up * 0.8f + forward * (length * 0.5f + 0.15f);
            var half = new Vector3(width * 0.45f, 0.45f, 0.1f);
            bool playerAhead = false;
            float clearAhead = float.MaxValue;
            if (Physics.BoxCast(origin, half, forward, out RaycastHit hit, transform.rotation, lookAhead,
                    ~0, QueryTriggerInteraction.Ignore))
            {
                clearAhead = hit.distance;
                limit = Mathf.Min(limit, TrafficLanes.StoppingSpeed(hit.distance - gap, braking));
                playerAhead = hit.rigidbody && hit.rigidbody.GetComponent<ScooterController>();
            }

            if (phase == Phase.Lane)
            {
                if (next < 0) next = manager.ChooseNext(from, to);
                float toStop = pathLength - s;
                bool claimed = manager.IsClaimedBy(to, this);
                // Only the front vehicle of a queue may claim the junction.
                if (!claimed && toStop < 12f && clearAhead > toStop) claimed = manager.TryClaim(to, this);
                if (claimed)
                    limit = Mathf.Min(limit, Mathf.Sqrt(turnSpeed * turnSpeed + 2f * braking * toStop));
                else
                {
                    limit = Mathf.Min(limit, TrafficLanes.StoppingSpeed(toStop - 0.3f, braking));
                    WaitingAtJunction = toStop < 3f;
                }
            }


            float rate = limit > speed ? acceleration : braking * (limit < speed - 3f ? 1.6f : 1f);
            speed = Mathf.MoveTowards(speed, Mathf.Max(0f, limit), rate * dt);
            SetBrakeLights(limit < speed - 0.1f || speed < 0.5f);

            UpdateHorn(playerAhead, dt);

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
