using System;
using UnityEngine;
using TiffinRush.Core;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// Arcade scooter physics. The rigidbody stays upright (no roll or pitch), and the
    /// visual model leans into turns. This is far more stable for two-wheelers than
    /// WheelColliders and is easy to tune from the Inspector.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ScooterController : MonoBehaviour
    {
        [Header("Speed")]
        [Tooltip("Top speed in km/h.")]
        public float maxSpeedKmh = 60f;
        [Tooltip("Acceleration from standstill, m/s². Fades out near top speed.")]
        public float acceleration = 5.5f;
        public float brakeDeceleration = 11f;
        public float reverseMaxSpeed = 3f;
        [Tooltip("Slow-down when no pedal is pressed, m/s².")]
        public float rollingDrag = 0.8f;

        [Header("No engine power (out of fuel: rider pushes)")]
        public float pushMaxSpeedKmh = 6f;
        public float pushAcceleration = 1.5f;

        [Header("Steering")]
        [Tooltip("Turn rate at low speed, degrees per second.")]
        public float maxTurnRate = 95f;
        [Tooltip("Turn rate at top speed, degrees per second.")]
        public float highSpeedTurnRate = 45f;
        [Tooltip("How fast the handlebar reaches full lock.")]
        public float steerResponse = 6f;

        [Header("Grip")]
        [Tooltip("How quickly sideways sliding is removed. Higher = more grip.")]
        public float lateralGrip = 10f;
        public float handbrakeGrip = 2f;

        [Header("Ground check")]
        public LayerMask groundMask = ~0;
        public float groundCheckDistance = 0.4f;

        [Header("Visuals")]
        public Transform leanPivot;
        public Transform frontWheel;
        public Transform rearWheel;
        public float wheelRadius = 0.25f;
        public float maxLean = 25f;
        public float maxSteerVisualAngle = 20f;

        [Header("Crashes")]
        [Tooltip("Impact speed (m/s) that counts as a crash.")]
        public float crashImpactSpeed = 4f;

        /// <summary>Raised when the scooter hits something hard. Argument: impact speed in m/s.</summary>
        public event Action<float> Crashed;

        public float SpeedMs => forwardSpeed;
        public float SpeedKmh => Mathf.Abs(forwardSpeed) * 3.6f;
        public bool IsGrounded { get; private set; }
        public float ThrottleInput { get; private set; }
        public bool InputEnabled { get; set; } = true;
        /// <summary>False when out of fuel: the scooter can only be pushed slowly.</summary>
        public bool HasPower { get; set; } = true;
        /// <summary>False when the scooter is wrecked: the engine is dead, the rider pushes.</summary>
        public bool EngineWorks { get; set; } = true;
        /// <summary>Engine power, 0..1: dips while a failing engine sputters.</summary>
        public float PowerFactor { get; set; } = 1f;
        /// <summary>Fuel in the tank and an engine that runs.</summary>
        public bool Powered => HasPower && EngineWorks;
        /// <summary>A battered scooter drifts off line: degrees per second at full wobble.</summary>
        public float Wobble { get; set; }

        Rigidbody rb;
        float forwardSpeed;
        float steer;
        float lean;
        float wheelAngle;
        Vector3 spawnPosition;
        Quaternion spawnRotation;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
        }

        void Update()
        {
            if (InputEnabled && GameInput.ResetPressed) ResetToRoad();
            if (transform.position.y < -10f) ResetToSpawn();
            UpdateVisuals();
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            float throttle = InputEnabled ? GameInput.Throttle : 0f;
            float brake = InputEnabled ? GameInput.Brake : 0f;
            float steerInput = InputEnabled ? GameInput.Steer : 0f;
            bool handbrake = InputEnabled && GameInput.Handbrake;

            ThrottleInput = throttle;
            steer = Mathf.MoveTowards(steer, steerInput, steerResponse * dt);

            // Ray starts inside our own collider, which Physics.Raycast ignores.
            IsGrounded = Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down,
                0.2f + groundCheckDistance, groundMask, QueryTriggerInteraction.Ignore);

            Vector3 v = rb.linearVelocity;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            forwardSpeed = Vector3.Dot(v, fwd);
            bool powered = Powered;
            float maxSpeed = (powered ? maxSpeedKmh : pushMaxSpeedKmh) / 3.6f;
            float driveAcceleration = powered ? acceleration * Mathf.Clamp01(PowerFactor) : pushAcceleration;

            if (!IsGrounded)
            {
                rb.angularVelocity = new Vector3(0f, rb.angularVelocity.y * 0.98f, 0f);
                return;
            }

            // --- Longitudinal: throttle, brake, reverse, coasting ---
            float accel = 0f;
            if (throttle > 0.01f)
            {
                if (forwardSpeed > -0.5f)
                    accel += driveAcceleration * throttle * (forwardSpeed < maxSpeed
                        ? Mathf.Clamp01(1f - forwardSpeed / maxSpeed)
                        : -Mathf.Min(1f, (forwardSpeed - maxSpeed) * 0.5f)); // ran out of fuel at speed: slow down
                else
                    accel += brakeDeceleration * throttle; // braking out of reverse
            }
            if (brake > 0.01f)
            {
                if (forwardSpeed > 0.5f) accel -= brakeDeceleration * brake;
                else if (forwardSpeed > -reverseMaxSpeed) accel -= acceleration * 0.5f * brake;
            }
            if (throttle < 0.01f && brake < 0.01f)
                accel -= Mathf.Sign(forwardSpeed) * Mathf.Min(rollingDrag, Mathf.Abs(forwardSpeed) / dt);
            if (handbrake)
                accel -= Mathf.Sign(forwardSpeed) * Mathf.Min(brakeDeceleration * 0.6f, Mathf.Abs(forwardSpeed) / dt);

            v += fwd * (accel * dt);

            // --- Lateral grip: kill sideways sliding (less with handbrake = small drift) ---
            float lateral = Vector3.Dot(v, right);
            float grip = handbrake ? handbrakeGrip : lateralGrip;
            v -= right * (lateral * Mathf.Clamp01(grip * dt));
            rb.linearVelocity = v;

            // --- Steering: yaw rate depends on speed; no turning on the spot ---
            float speedAbs = Mathf.Abs(forwardSpeed);
            float lowSpeedFactor = Mathf.Clamp01(speedAbs / 4f);
            float turnRate = Mathf.Lerp(maxTurnRate, highSpeedTurnRate, speedAbs / maxSpeed);
            float direction = forwardSpeed >= 0f ? 1f : -1f;
            float yaw = steer * turnRate * lowSpeedFactor * direction;
            if (handbrake) yaw *= 1.4f;
            if (Wobble > 0f) // a bent frame pulls one way, then the other
                yaw += (Mathf.PerlinNoise(Time.time * 0.9f, 3.7f) * 2f - 1f) * Wobble * Mathf.Clamp01(speedAbs / 6f);
            rb.angularVelocity = new Vector3(0f, yaw * Mathf.Deg2Rad, 0f);
        }

        void UpdateVisuals()
        {
            float dt = Time.deltaTime;
            float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 8f);
            float targetLean = steer * maxLean * speedFactor;
            lean = Mathf.Lerp(lean, targetLean, dt * 8f);
            if (leanPivot) leanPivot.localRotation = Quaternion.Euler(0f, 0f, -lean);

            wheelAngle += forwardSpeed / wheelRadius * Mathf.Rad2Deg * dt;
            wheelAngle %= 360f;
            if (rearWheel) rearWheel.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f);
            if (frontWheel)
                frontWheel.localRotation = Quaternion.Euler(0f, steer * maxSteerVisualAngle, 0f) *
                                           Quaternion.Euler(wheelAngle, 0f, 0f);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            Vector3 normal = collision.GetContact(0).normal;
            if (normal.y > 0.6f) return; // landing on the ground is not a crash
            float impact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
            if (impact >= crashImpactSpeed) Crashed?.Invoke(impact);
        }

        /// <summary>Puts the scooter back upright where it is (unstick from walls, flips).</summary>
        public void ResetToRoad()
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = transform.position + Vector3.up * 0.5f;
            rb.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            steer = 0f;
        }

        /// <summary>Moves the scooter, stopped, to a new place (a tow).</summary>
        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = position;
            rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            steer = 0f;
        }

        public void ResetToSpawn()
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = spawnPosition;
            rb.rotation = spawnRotation;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            steer = 0f;
        }
    }
}
