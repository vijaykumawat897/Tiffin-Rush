using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// The garage forecourt. Stop inside and press E to open the garage screen
    /// (upgrades, paint, repairs, electric scooter). E accepts a waiting order first.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class GarageZone : MonoBehaviour
    {
        public static GarageZone Instance { get; private set; }

        public string displayName = "Rush Garage";
        public float maxSpeedKmh = 3f;

        public bool PlayerInside { get; private set; }

        ScooterController scooter;

        void Awake()
        {
            Instance = this;
            GetComponent<Collider>().isTrigger = true;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Text for the HUD while the player is here, or null.</summary>
        public string Prompt
        {
            get
            {
                if (!PlayerInside || !scooter) return null;
                if (scooter.SpeedKmh > maxSpeedKmh) return $"Stop to enter {displayName}";
                var profile = RiderProfile.Instance;
                string repair = profile && profile.Condition < 0.995f ? $"   (scooter {profile.Condition * 100f:0}%)" : "";
                return $"Press E / (A) to open {displayName}{repair}";
            }
        }

        void Update()
        {
            if (!PlayerInside || !scooter || Time.timeScale == 0f) return;
            var flow = GameFlow.Instance;
            if (!flow || flow.State != GameState.Playing) return;
            bool offerOpen = DeliveryManager.Instance &&
                             DeliveryManager.Instance.CurrentState == DeliveryManager.State.OrderOffered;
            if (!offerOpen && GameInput.InteractPressed && scooter.SpeedKmh <= maxSpeedKmh) flow.OpenGarage();
        }

        void OnTriggerEnter(Collider other)
        {
            var s = other.attachedRigidbody ? other.attachedRigidbody.GetComponent<ScooterController>() : null;
            if (!s) return;
            scooter = s;
            PlayerInside = true;
        }

        void OnTriggerExit(Collider other)
        {
            var s = other.attachedRigidbody ? other.attachedRigidbody.GetComponent<ScooterController>() : null;
            if (s) PlayerInside = false;
        }
    }
}
