using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// Petrol pump zone. Stop inside, press E to start filling; fuel flows gradually and is
    /// paid rupee by rupee. Filling stops when the tank is full, money runs out, the rider
    /// rides off, or E is pressed again.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class FuelStation : MonoBehaviour
    {
        public static readonly List<FuelStation> All = new List<FuelStation>();

        public string displayName = "Fuel Station";
        [Tooltip("Fraction of a tank added per second.")]
        public float fillRatePerSecond = 0.25f;
        public float maxSpeedKmh = 3f;

        public bool PlayerInside { get; private set; }
        public bool Refuelling { get; private set; }

        ScooterFuel fuel;
        ScooterController scooter;
        float paidFuel; // fuel already paid for but not yet poured

        void Awake() => GetComponent<Collider>().isTrigger = true;
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Text for the HUD while the player is at this pump, or null.</summary>
        public string Prompt
        {
            get
            {
                if (!PlayerInside || !fuel) return null;
                if (Refuelling) return $"Refuelling...  {fuel.Fuel01 * 100f:0}%   (E to stop)";
                if (fuel.Fuel01 >= 0.995f) return "Tank is full";
                if (scooter.SpeedKmh > maxSpeedKmh) return "Stop to refuel";
                int fillCost = fuel.CostFor(1f - fuel.Fuel01);
                return $"Press E / (A) to refuel   (full tank ₹{fillCost})";
            }
        }

        void Update()
        {
            if (!PlayerInside || !fuel || Time.timeScale == 0f) { Refuelling = false; return; }

            bool offerOpen = DeliveryManager.Instance &&
                             DeliveryManager.Instance.CurrentState == DeliveryManager.State.OrderOffered;
            bool pressed = !offerOpen && GameInput.InteractPressed; // E accepts orders first

            if (!Refuelling)
            {
                if (pressed && fuel.Fuel01 < 0.995f && scooter.SpeedKmh <= maxSpeedKmh) Refuelling = true;
                return;
            }

            if (pressed || scooter.SpeedKmh > maxSpeedKmh) { Stop(null); return; }

            float want = Mathf.Min(fillRatePerSecond * Time.deltaTime, 1f - fuel.Fuel01);
            // Pay in whole rupees: buy 1% of a tank for each rupee as needed.
            float rupeeWorth = 1f / fuel.fullTankPrice;
            while (paidFuel < want)
            {
                var profile = RiderProfile.Instance;
                if (profile && !profile.TrySpend(1)) { Stop("Not enough money for fuel."); return; }
                if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(1);
                paidFuel += rupeeWorth;
            }
            fuel.AddFuel(want);
            paidFuel -= want;

            if (fuel.Fuel01 >= 0.995f) Stop("Tank full.");
        }

        void Stop(string message)
        {
            Refuelling = false;
            if (message != null && DeliveryManager.Instance) DeliveryManager.Instance.ShowMessage(message, 2.5f);
        }

        void OnTriggerEnter(Collider other)
        {
            var s = other.attachedRigidbody ? other.attachedRigidbody.GetComponent<ScooterController>() : null;
            if (!s) return;
            scooter = s;
            fuel = s.GetComponent<ScooterFuel>();
            PlayerInside = true;
        }

        void OnTriggerExit(Collider other)
        {
            var s = other.attachedRigidbody ? other.attachedRigidbody.GetComponent<ScooterController>() : null;
            if (!s) return;
            PlayerInside = false;
            Refuelling = false;
        }
    }
}
