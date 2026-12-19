using UnityEngine;
using TiffinRush.Vehicle;

namespace TiffinRush.Delivery
{
    public enum DeliveryPointKind
    {
        Restaurant,
        Customer
    }

    /// <summary>
    /// A pickup (restaurant) or drop-off (customer) zone. Needs a trigger collider.
    /// The beacon is shown only while this point is the current target.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DeliveryPoint : MonoBehaviour
    {
        public DeliveryPointKind kind;
        public string displayName = "Unnamed";
        [Tooltip("Tall marker shown while this point is the active target.")]
        public GameObject beacon;

        public bool PlayerInside { get; private set; }

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            SetHighlighted(false);
        }

        public void SetHighlighted(bool on)
        {
            if (beacon) beacon.SetActive(on);
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsScooter(other)) PlayerInside = true;
        }

        void OnTriggerExit(Collider other)
        {
            if (IsScooter(other)) PlayerInside = false;
        }

        static bool IsScooter(Collider other) =>
            other.attachedRigidbody && other.attachedRigidbody.GetComponent<ScooterController>();
    }
}
