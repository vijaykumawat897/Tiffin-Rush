using UnityEngine;
using TiffinRush.Core;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// Fuel tank. Burns fuel per kilometre ridden (more on full throttle). When empty,
    /// the engine cuts out and the rider can only push the scooter slowly to a pump.
    /// </summary>
    [RequireComponent(typeof(ScooterController))]
    public class ScooterFuel : MonoBehaviour
    {
        [Range(0f, 1f)] public float fuel = 1f;
        [Tooltip("Kilometres on a full tank at steady throttle.")]
        public float tankRangeKm = 6f;
        [Tooltip("Below this the HUD warns and the minimap shows the nearest pump.")]
        [Range(0f, 1f)] public float lowFuelThreshold = 0.2f;
        [Tooltip("Cost of filling an empty tank (rupees).")]
        public int fullTankPrice = 100;

        public float Fuel01 => fuel;
        public bool IsEmpty => fuel <= 0f;
        public bool IsLow => fuel < lowFuelThreshold;

        ScooterController scooter;
        Rigidbody rb;
        Vector3 lastPosition;

        void Awake()
        {
            scooter = GetComponent<ScooterController>();
            rb = GetComponent<Rigidbody>();
        }

        void Start()
        {
            var profile = RiderProfile.Instance;
            if (profile)
            {
                fuel = profile.SavedFuel;
                profile.FuelProvider = () => fuel;
            }
            lastPosition = rb.position;
            scooter.HasPower = fuel > 0f;
        }

        void FixedUpdate()
        {
            Vector3 p = rb.position;
            Vector3 moved = p - lastPosition;
            lastPosition = p;
            moved.y = 0f;
            float metres = moved.magnitude;
            if (metres > 2f) metres = 0f; // teleport / reset, not driving

            if (scooter.IsGrounded && scooter.HasPower && metres > 0f)
            {
                float throttleFactor = 0.6f + 0.4f * scooter.ThrottleInput;
                fuel = Mathf.Max(0f, fuel - metres / 1000f / tankRangeKm * throttleFactor);
            }
            scooter.HasPower = fuel > 0f;
        }

        /// <summary>Rupees to buy this much fuel (fraction of a tank), rounded up.</summary>
        public int CostFor(float amount) => Mathf.CeilToInt(Mathf.Clamp01(amount) * fullTankPrice - 0.0001f);

        public void AddFuel(float amount)
        {
            fuel = Mathf.Clamp01(fuel + Mathf.Max(0f, amount));
            scooter.HasPower = fuel > 0f;
        }
    }
}
