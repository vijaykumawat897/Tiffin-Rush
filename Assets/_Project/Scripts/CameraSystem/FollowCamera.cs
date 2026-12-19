using UnityEngine;
using TiffinRush.Vehicle;

namespace TiffinRush.CameraSystem
{
    /// <summary>
    /// Smooth third-person camera behind the scooter. Sits close and high when the
    /// rider is stopped, and eases back (and slightly higher, with a wider view) as
    /// speed builds. Moves in when a wall is in the way.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FollowCamera : MonoBehaviour
    {
        public Transform target;

        [Header("Standing still")]
        [Tooltip("Distance behind the rider when stopped (metres).")]
        public float idleDistance = 3.2f;
        [Tooltip("Camera height above the ground when stopped (metres).")]
        public float idleHeight = 2.6f;

        [Header("At top speed")]
        public float fastDistance = 5.5f;
        public float fastHeight = 3.2f;

        [Header("Framing")]
        [Tooltip("Point on the rider the camera looks at (height in metres).")]
        public float lookHeight = 1.3f;
        [Tooltip("How gradually the camera pulls back and comes in again (seconds).")]
        public float zoomSmoothTime = 0.8f;

        [Header("Smoothing")]
        public float positionSmoothTime = 0.12f;
        public float yawSmoothTime = 0.25f;

        [Header("Field of view")]
        public float baseFov = 60f;
        public float maxFov = 70f;

        [Header("Obstacles")]
        public LayerMask obstacleMask = ~0;
        public float cameraRadius = 0.25f;

        Camera cam;
        ScooterController scooter;
        float yaw;
        float yawVelocity;
        float zoom;          // 0 = standing still, 1 = top speed (smoothed)
        float zoomVelocity;
        Vector3 velocity;

        void Awake() => cam = GetComponent<Camera>();

        void Start()
        {
            if (target) SnapToTarget();
        }

        /// <summary>Jump straight to the resting position behind the target, no smoothing.</summary>
        public void SnapToTarget()
        {
            if (!target) return;
            if (!cam) cam = GetComponent<Camera>();
            scooter = target.GetComponent<ScooterController>();
            yaw = target.eulerAngles.y;
            yawVelocity = 0f;
            zoom = 0f;
            zoomVelocity = 0f;
            velocity = Vector3.zero;
            transform.position = DesiredPosition();
            transform.rotation = Quaternion.LookRotation(LookPoint() - transform.position);
            cam.fieldOfView = baseFov;
        }

        void LateUpdate()
        {
            if (!target) return;
            if (!scooter) scooter = target.GetComponent<ScooterController>();

            float speedT = scooter ? Mathf.Clamp01(scooter.SpeedKmh / scooter.maxSpeedKmh) : 0f;
            zoom = Mathf.SmoothDamp(zoom, speedT, ref zoomVelocity, zoomSmoothTime);
            yaw = Mathf.SmoothDampAngle(yaw, target.eulerAngles.y, ref yawVelocity, yawSmoothTime);

            Vector3 look = LookPoint();
            Vector3 desired = DesiredPosition();

            Vector3 toCamera = desired - look;
            float dist = toCamera.magnitude;
            if (dist > 0.01f && Physics.SphereCast(look, cameraRadius, toCamera / dist, out RaycastHit hit, dist,
                    obstacleMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(target))
            {
                desired = look + toCamera / dist * Mathf.Max(hit.distance, 1f);
            }

            transform.position = Vector3.SmoothDamp(transform.position, desired, ref velocity, positionSmoothTime);
            transform.rotation = Quaternion.LookRotation(look - transform.position);
            cam.fieldOfView = Mathf.Lerp(baseFov, maxFov, zoom);
        }

        Vector3 DesiredPosition()
        {
            float distance = Mathf.Lerp(idleDistance, fastDistance, zoom);
            float height = Mathf.Lerp(idleHeight, fastHeight, zoom);
            return target.position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, height, -distance);
        }

        Vector3 LookPoint() => target.position + Vector3.up * lookHeight;
    }
}
