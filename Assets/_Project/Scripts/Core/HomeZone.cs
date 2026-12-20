using UnityEngine;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.Core
{
    /// <summary>
    /// The rider's home. Every shift starts here. When the shift is over (restaurants close at
    /// the end of the day), the rider rides home and presses E here to end the day and see
    /// the summary. The marker over the house lights up while the rider is heading home.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class HomeZone : MonoBehaviour
    {
        public static HomeZone Instance { get; private set; }

        public string displayName = "Home";
        public float maxSpeedKmh = 3f;
        [Tooltip("Tall marker shown while the rider should head home.")]
        public GameObject beacon;

        public bool PlayerInside { get; private set; }

        ScooterController scooter;

        void Awake()
        {
            Instance = this;
            GetComponent<Collider>().isTrigger = true;
            if (beacon) beacon.SetActive(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        static bool GoingHome => ShiftManager.Instance && ShiftManager.Instance.GoingHome;

        /// <summary>Text for the HUD while the player is here, or null.</summary>
        public string Prompt
        {
            get
            {
                if (!PlayerInside || !scooter || !GoingHome) return null;
                if (scooter.SpeedKmh > maxSpeedKmh) return "Stop to park at home";
                return "Press E / (A) to park and end your shift";
            }
        }

        void Update()
        {
            if (beacon && beacon.activeSelf != GoingHome) beacon.SetActive(GoingHome);
            if (!PlayerInside || !scooter || Time.timeScale == 0f || !GoingHome) return;
            var flow = GameFlow.Instance;
            if (flow && flow.State != GameState.Playing) return;
            if (GameInput.InteractPressed && scooter.SpeedKmh <= maxSpeedKmh) ShiftManager.Instance.FinishAtHome();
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
