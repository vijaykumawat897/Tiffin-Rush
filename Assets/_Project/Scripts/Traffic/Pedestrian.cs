using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Vehicle;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// One person on the footpaths: walks the middle of a footpath, follows the waypoints
    /// PedestrianManager plans at junctions, waits at the kerb for a gap before crossing, and
    /// falls over when the rider hits them. Moved kinematically like the traffic.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Pedestrian : MonoBehaviour
    {
        struct Waypoint
        {
            public Vector3 pos;
            public bool onRoad;
        }

        enum Mode { Walk, Route, Down }

        PedestrianManager manager;
        Rigidbody rb;
        Collider body;
        Transform figure, legL, legR, armL, armR;

        readonly List<Waypoint> route = new List<Waypoint>();
        int wp;
        int nextEdge, nextSide;
        bool nextForward;
        float nextD;

        Mode mode, modeBeforeFall;
        float d, jaywalkAt = -1f;
        float hurryUntil, waited, patience;
        bool crossStarted, blocked;
        float blockedFor, nextBlockCheck;
        float phase, hopHeight, hopVelocity;
        float downFor, fallAngle;
        Vector3 fallAxis, pos, facing = Vector3.forward;
        static readonly Collider[] hits = new Collider[8];

        public int Edge { get; private set; }
        public int Side { get; private set; }
        public bool Forward { get; private set; }
        public float WalkSpeed { get; private set; } = 1.3f;
        /// <summary>How fast they moved last step (m/s).</summary>
        public float CurrentSpeed { get; private set; }
        /// <summary>Out on the road, crossing it.</summary>
        public bool Crossing => mode == Mode.Route && wp < route.Count && route[wp].onRoad && crossStarted;
        /// <summary>At the kerb, waiting for a gap in the traffic.</summary>
        public bool WaitingToCross => mode == Mode.Route && wp < route.Count && route[wp].onRoad && !crossStarted;
        public bool IsDown => mode == Mode.Down;
        /// <summary>Walking along a footpath (not rounding a corner, crossing or down).</summary>
        public bool Walking => mode == Mode.Walk;
        public bool Hurrying => Time.time < hurryUntil;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            body = GetComponent<Collider>();
        }

        /// <summary>Hooks up the body parts PedestrianLooks built.</summary>
        public void SetParts(Transform figure, Transform legL, Transform legR, Transform armL, Transform armR)
        {
            this.figure = figure;
            this.legL = legL;
            this.legR = legR;
            this.armL = armL;
            this.armR = armR;
        }

        public void SetWalkSpeed(float speed) => WalkSpeed = speed;

        public void Init(PedestrianManager owner, int edge, int side, bool forward, float along, float speed)
        {
            manager = owner;
            WalkSpeed = speed;
            route.Clear();
            wp = 0;
            crossStarted = false;
            BeginWalk(edge, side, forward, along);
            pos = manager.SidePoint(edge, side, along);
            pos.y = GroundY(pos, pos.y);
            facing = Heading();
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(facing));
            if (rb) { rb.position = pos; rb.rotation = transform.rotation; }
            if (body) body.enabled = true;
            if (figure) figure.localRotation = Quaternion.identity;
            hurryUntil = 0f;
            blocked = false;
            blockedFor = 0f;
        }

        // ------------------------------------------------------------------ Route building (manager)

        public void ClearRoute()
        {
            route.Clear();
            wp = 0;
            crossStarted = false;
        }

        public void AddWaypoint(Vector3 at, bool onRoad) => route.Add(new Waypoint { pos = at, onRoad = onRoad });

        public void SetNext(int edge, int side, bool forward, float along)
        {
            nextEdge = edge;
            nextSide = side;
            nextForward = forward;
            nextD = along;
        }

        void BeginRoute()
        {
            mode = Mode.Route;
            wp = 0;
            crossStarted = false;
            waited = 0f;
            patience = Random.Range(4f, 9f);
            if (route.Count == 0) BeginWalk(nextEdge, nextSide, nextForward, nextD);
        }

        void BeginWalk(int edge, int side, bool forward, float along)
        {
            mode = Mode.Walk;
            Edge = edge;
            Side = side;
            Forward = forward;
            d = along;
            jaywalkAt = -1f;
            float start = manager.StartD(edge), end = manager.EndD(edge);
            if (end - start > 25f && manager.Valid(edge, -side) && Random.value < manager.jaywalkChance)
            {
                float lo = Forward ? Mathf.Max(d, start) + 5f : start + 5f;
                float hi = Forward ? end - 5f : Mathf.Min(d, end) - 5f;
                if (hi > lo) jaywalkAt = Random.Range(lo, hi);
            }
        }

        /// <summary>Cross the road right here (tests, and jaywalkers).</summary>
        public void CrossNow()
        {
            if (mode != Mode.Walk) return;
            manager.PlanJaywalk(this, d);
            BeginRoute();
        }

        Vector3 Heading()
        {
            Vector3 a = manager.SidePoint(Edge, Side, 0f), b = manager.SidePoint(Edge, Side, 1f);
            Vector3 dir = Forward ? b - a : a - b;
            dir.y = 0f;
            return dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
        }

        // ------------------------------------------------------------------ Moving

        void FixedUpdate()
        {
            if (!manager) return;
            float dt = Time.fixedDeltaTime;
            if (mode == Mode.Down)
            {
                UpdateDown(dt);
                return;
            }

            CheckBlocked(dt);
            float speed = WalkSpeed * (Hurrying ? 2.4f : 1f);
            Vector3 before = pos;

            if (mode == Mode.Walk)
            {
                if (jaywalkAt >= 0f && (Forward ? d >= jaywalkAt : d <= jaywalkAt))
                {
                    jaywalkAt = -1f;
                    manager.PlanJaywalk(this, d);
                    BeginRoute();
                }
                else
                {
                    if (blocked) speed = 0f;
                    float end = Forward ? manager.EndD(Edge) : manager.StartD(Edge);
                    d = Mathf.MoveTowards(d, end, speed * dt);
                    Vector3 p = manager.SidePoint(Edge, Side, d);
                    pos = new Vector3(p.x, pos.y, p.z);
                    facing = Heading();
                    if (Mathf.Approximately(d, end))
                    {
                        manager.PlanAtNode(this, manager.EndNode(Edge, Forward));
                        BeginRoute();
                    }
                }
            }
            else if (mode == Mode.Route)
            {
                if (wp >= route.Count) BeginWalk(nextEdge, nextSide, nextForward, nextD);
                else
                {
                    var w = route[wp];
                    Vector3 to = w.pos - pos;
                    to.y = 0f;
                    if (w.onRoad && !crossStarted)
                    {
                        waited += dt;
                        if (to.sqrMagnitude > 0.01f) facing = to.normalized; // look across the road
                        if (manager.ClearToCross(pos, w.pos) || waited > patience) crossStarted = true;
                        else speed = 0f;
                    }
                    else if (!w.onRoad && blocked) speed = 0f;

                    float step = speed * dt;
                    if (to.magnitude <= step + 0.02f)
                    {
                        pos = new Vector3(w.pos.x, pos.y, w.pos.z);
                        wp++;
                        crossStarted = false;
                        waited = 0f;
                        if (wp >= route.Count) BeginWalk(nextEdge, nextSide, nextForward, nextD);
                    }
                    else if (step > 0f)
                    {
                        pos += to.normalized * step;
                        facing = to.normalized;
                    }
                }
            }

            pos.y = GroundY(pos, pos.y);
            Vector3 moved = pos - before;
            moved.y = 0f;
            CurrentSpeed = moved.magnitude / dt;
            rb.MovePosition(pos);
            if (facing.sqrMagnitude > 1e-4f)
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.LookRotation(facing), dt * 8f));
        }

        // Something in the way on the footpath (a parked scooter, a stopped car): stop, then turn back.
        void CheckBlocked(float dt)
        {
            if (Crossing) { blocked = false; blockedFor = 0f; return; } // traffic waits for people on the road
            if (Time.time >= nextBlockCheck)
            {
                nextBlockCheck = Time.time + 0.2f;
                blocked = false;
                Vector3 ahead = pos + facing * 0.75f + Vector3.up * 0.9f;
                int n = Physics.OverlapSphereNonAlloc(ahead, 0.3f, hits, PedestrianManager.VehicleMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (hits[i] == body || hits[i].GetComponentInParent<Pedestrian>()) continue;
                    blocked = true;
                    break;
                }
            }
            blockedFor = blocked ? blockedFor + dt : 0f;
            if (blockedFor > 3f)
            {
                blockedFor = 0f;
                blocked = false;
                if (mode == Mode.Walk)
                {
                    Forward = !Forward;
                    jaywalkAt = -1f;
                }
                else nextBlockCheck = Time.time + 3f; // on a corner: squeeze past
            }
        }

        float GroundY(Vector3 at, float fallback)
        {
            if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, ~PedestrianManager.VehicleMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return fallback;
        }

        // ------------------------------------------------------------------ Reactions

        /// <summary>The horn: someone crossing hurries (with a startled hop), someone at the kerb holds back. Walkers on the footpath carry on.</summary>
        public void Startle()
        {
            if (mode == Mode.Down) return;
            if (Crossing)
            {
                if (!Hurrying && hopHeight <= 0.001f) hopVelocity = 2.2f;
                hurryUntil = Time.time + 6f;
            }
            else if (WaitingToCross)
            {
                waited = 0f;
                patience += 2f;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (mode == Mode.Down || !manager) return;
            var hitter = collision.rigidbody ? collision.rigidbody.GetComponent<ScooterController>() : null;
            if (!hitter) return;
            if (collision.relativeVelocity.magnitude < 2.2f)
            {
                Startle();
                return;
            }
            KnockDown(collision.relativeVelocity);
            manager.OnHit(this);
        }

        /// <summary>Falls over, away from the hit; gets up again after a few seconds.</summary>
        public void KnockDown(Vector3 push)
        {
            modeBeforeFall = mode;
            mode = Mode.Down;
            downFor = 0f;
            fallAngle = 0f;
            push.y = 0f;
            if (push.sqrMagnitude < 0.01f) push = -facing;
            // The head goes the way of the push: rotating about up x push tips the top along push.
            Vector3 local = transform.InverseTransformDirection(push.normalized);
            fallAxis = Vector3.Cross(Vector3.up, local).normalized;
            if (fallAxis.sqrMagnitude < 0.01f) fallAxis = Vector3.right;
            if (body) body.enabled = false; // the scooter rolls on past
            CurrentSpeed = 0f;
        }

        void UpdateDown(float dt)
        {
            downFor += dt;
            float target = downFor < 4f ? 85f : 0f;
            fallAngle = Mathf.MoveTowards(fallAngle, target, dt * (target > 0f ? 300f : 140f));
            if (figure) figure.localRotation = Quaternion.AngleAxis(fallAngle, fallAxis);
            if (downFor >= 4f && fallAngle <= 0.01f)
            {
                var scooter = manager.Scooter;
                if (scooter && Vector3.Distance(scooter.transform.position, pos) < 1.6f) return; // wait until it moves off
                if (body) body.enabled = true;
                mode = modeBeforeFall;
                hurryUntil = Time.time + 2f; // hurry away
            }
        }

        // ------------------------------------------------------------------ Animation

        void Update()
        {
            if (!figure) return;
            float dt = Time.deltaTime;
            if (hopVelocity != 0f || hopHeight > 0f)
            {
                hopVelocity -= 12f * dt;
                hopHeight += hopVelocity * dt;
                if (hopHeight <= 0f) { hopHeight = 0f; hopVelocity = 0f; }
            }
            if (mode == Mode.Down) return;

            float speed = CurrentSpeed;
            phase += speed * dt * 4.2f;
            float amount = Mathf.Clamp01(speed / 1.2f);
            float swing = Mathf.Sin(phase) * (Hurrying ? 45f : 30f) * amount;
            if (legL) legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (legR) legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (armL) armL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 0f);
            if (armR) armR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 0f);
            float bob = Mathf.Abs(Mathf.Cos(phase)) * 0.04f * amount;
            figure.localPosition = new Vector3(0f, hopHeight + bob, 0f);
        }
    }
}
