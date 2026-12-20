using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Routing;
using TiffinRush.Vehicle;

namespace TiffinRush.Delivery
{
    /// <summary>
    /// Runs the core loop: offer an order, ride to the restaurant, pick up,
    /// ride to the customer, deliver, get paid. One order at a time.
    /// Food cools from pickup and gets damaged in crashes.
    /// </summary>
    public class DeliveryManager : MonoBehaviour
    {
        public static DeliveryManager Instance { get; private set; }

        public enum State
        {
            WaitingForOrder,
            OrderOffered,
            GoingToRestaurant,
            GoingToCustomer
        }

        public class Order
        {
            public DeliveryPoint restaurant;
            public DeliveryPoint customer;
            public float routeMeters;
            public float timeLimit;
            public int pay;
            public bool rush;
        }

        [Header("Order offers")]
        [Tooltip("Seconds between orders (min, max). Halved in rush hour.")]
        public Vector2 offerDelay = new Vector2(3f, 7f);
        [Tooltip("Seconds the player has to accept an offer.")]
        public float offerTimeout = 15f;
        [Tooltip("Customers closer than this to the restaurant are skipped (metres).")]
        public float minCustomerDistance = 80f;

        [Header("Time limit")]
        public float baseTime = 25f;
        [Tooltip("Assumed average speed in m/s used to set the time limit.")]
        public float averageSpeedMs = 8f;
        [Tooltip("Straight-line distance x this = estimated road distance.")]
        public float routeFactor = 1.35f;

        [Header("Pay (rupees)")]
        public int basePay = 20;
        public float payPerKm = 14f;

        [Header("Food")]
        [Tooltip("Heat lost over one full time limit after pickup (0.5 = half). Insulated box upgrade lowers this.")]
        public float heatLossPerTimeLimit = 0.5f;

        [Header("Interaction")]
        [Tooltip("Must be slower than this (km/h) to pick up or hand over food.")]
        public float maxInteractSpeedKmh = 8f;

        [Header("Cancelling")]
        [Tooltip("Fine in rupees for dropping an order after accepting it.")]
        public int cancelPenalty = 20;

        readonly List<Vector3> routeBuffer = new List<Vector3>();

        public State CurrentState { get; private set; }
        public Order CurrentOrder { get; private set; }
        public float TimeLeft { get; private set; }
        public float OfferTimeLeft { get; private set; }
        /// <summary>1 = hot, 0 = cold. Only meaningful while carrying food.</summary>
        public float FoodHeat { get; private set; } = 1f;
        /// <summary>0 = perfect, 1 = ruined. Only meaningful while carrying food.</summary>
        public float FoodDamage { get; private set; }
        public bool HasOrder => CurrentState == State.GoingToRestaurant || CurrentState == State.GoingToCustomer;
        public bool CarryingFood => CurrentState == State.GoingToCustomer;
        public DeliveryResult? LastResult { get; private set; }

        public string Message { get; private set; }
        public bool HasMessage => Time.time < messageUntil;
        /// <summary>Goes up by one every time a new message is shown.</summary>
        public int MessageId { get; private set; }

        public DeliveryPoint CurrentTargetPoint =>
            CurrentState == State.GoingToRestaurant ? CurrentOrder.restaurant :
            CurrentState == State.GoingToCustomer ? CurrentOrder.customer : null;

        public Transform CurrentTarget => CurrentTargetPoint ? CurrentTargetPoint.transform : null;

        public float DistanceToTarget =>
            CurrentTarget && scooter ? Vector3.Distance(scooter.transform.position, CurrentTarget.position) : 0f;

        /// <summary>What the player should press right now, for the HUD.</summary>
        public string Prompt
        {
            get
            {
                if (CurrentState == State.OrderOffered) return "E / (A)  Accept      Q / (X)  Decline";
                var point = CurrentTargetPoint;
                if (point && point.PlayerInside)
                {
                    if (!SlowEnough) return "Slow down to stop";
                    return CurrentState == State.GoingToRestaurant
                        ? "Press E / (A) to pick up the food"
                        : "Press E / (A) to hand over the food";
                }
                return null;
            }
        }

        /// <summary>
        /// Set by the UI: whether the phone is open. Offers are answered with E / Q only while it
        /// is, so with the phone away E goes to the pump, garage or home instead.
        /// </summary>
        public bool PhoneOpen { get; set; } = true;

        /// <summary>True when E / Q answer an order offer this frame.</summary>
        public bool OfferTakesInput => CurrentState == State.OrderOffered && PhoneOpen;

        bool SlowEnough => scooter && scooter.SpeedKmh <= maxInteractSpeedKmh;
        bool AcceptingOrders => !ShiftManager.Instance || ShiftManager.Instance.AcceptingOrders;

        ScooterController scooter;
        readonly List<DeliveryPoint> restaurants = new List<DeliveryPoint>();
        readonly List<DeliveryPoint> customers = new List<DeliveryPoint>();
        float nextOfferAt;
        float messageUntil;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (scooter) scooter.Crashed -= OnCrash;
        }

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            if (scooter) scooter.Crashed += OnCrash;

            foreach (var p in FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None))
            {
                p.SetHighlighted(false);
                (p.kind == DeliveryPointKind.Restaurant ? restaurants : customers).Add(p);
            }

            if (restaurants.Count == 0 || customers.Count == 0)
                Debug.LogWarning("[DeliveryManager] Scene needs at least one restaurant and one customer DeliveryPoint.");

            ShowMessage("Shift started. Wait for an order on your phone.", 4f);
            ScheduleNextOffer();
        }

        void Update()
        {
            if (Time.timeScale == 0f) return;
            float dt = Time.deltaTime;

            switch (CurrentState)
            {
                case State.WaitingForOrder:
                    if (AcceptingOrders && Time.time >= nextOfferAt) CreateOffer();
                    break;

                case State.OrderOffered:
                    OfferTimeLeft -= dt;
                    if (!AcceptingOrders) DropOffer("Shift is over. No more orders.");
                    else if (PhoneOpen && GameInput.InteractPressed) AcceptCurrentOffer();
                    else if (PhoneOpen && GameInput.DeclinePressed) DeclineCurrentOffer();
                    else if (OfferTimeLeft <= 0f) DropOffer("Order missed. Another one will come.");
                    break;

                case State.GoingToRestaurant:
                    TimeLeft -= dt;
                    if (CanInteractAt(CurrentOrder.restaurant)) PickUp();
                    break;

                case State.GoingToCustomer:
                    TimeLeft -= dt;
                    FoodHeat = Mathf.Max(0f, FoodHeat - heatLossPerTimeLimit * HeatLossFactor / CurrentOrder.timeLimit * dt);
                    if (CanInteractAt(CurrentOrder.customer)) Complete();
                    break;
            }
        }

        bool CanInteractAt(DeliveryPoint point) =>
            point.PlayerInside && SlowEnough && GameInput.InteractPressed;

        void ScheduleNextOffer()
        {
            CurrentState = State.WaitingForOrder;
            CurrentOrder = null;
            bool rush = ShiftManager.Instance && ShiftManager.Instance.IsRush;
            float factor = rush ? ShiftManager.Instance.rushOfferDelayMultiplier : 1f;
            nextOfferAt = Time.time + Random.Range(offerDelay.x, offerDelay.y) * factor;
        }

        void CreateOffer()
        {
            if (restaurants.Count == 0 || customers.Count == 0 || !scooter)
            {
                nextOfferAt = Time.time + 5f;
                return;
            }

            var restaurant = restaurants[Random.Range(0, restaurants.Count)];
            var candidates = customers.FindAll(c =>
                Vector3.Distance(c.transform.position, restaurant.transform.position) >= minCustomerDistance);
            if (candidates.Count == 0) candidates = customers;
            var customer = candidates[Random.Range(0, candidates.Count)];

            float straight = Vector3.Distance(scooter.transform.position, restaurant.transform.position)
                             + Vector3.Distance(restaurant.transform.position, customer.transform.position);
            float route = straight * routeFactor;
            var roads = RoadNetwork.Instance;
            if (roads)
            {
                // Real road distances when the town has a road graph (the estimate above is the fallback).
                float leg1 = roads.Plan(scooter.transform.position, restaurant.transform.position, routeBuffer);
                float leg2 = roads.Plan(restaurant.transform.position, customer.transform.position, routeBuffer);
                if (leg1 >= 0f && leg2 >= 0f) route = leg1 + leg2;
            }
            var shift = ShiftManager.Instance;
            bool rush = shift && shift.IsRush;
            float multiplier = shift ? shift.PayMultiplier : 1f;

            CurrentOrder = new Order
            {
                restaurant = restaurant,
                customer = customer,
                routeMeters = route,
                timeLimit = baseTime + route / averageSpeedMs,
                pay = Mathf.RoundToInt((basePay + route / 1000f * payPerKm) * multiplier),
                rush = rush
            };
            OfferTimeLeft = offerTimeout;
            CurrentState = State.OrderOffered;
        }

        public void DeclineCurrentOffer()
        {
            if (CurrentState == State.OrderOffered) DropOffer("Order declined.");
        }

        public void AcceptCurrentOffer()
        {
            if (CurrentState != State.OrderOffered) return;
            TimeLeft = CurrentOrder.timeLimit;
            CurrentOrder.restaurant.SetHighlighted(true);
            CurrentState = State.GoingToRestaurant;
            ShowMessage($"Order accepted. Ride to {CurrentOrder.restaurant.displayName}.", 3f);
        }

        /// <summary>Drops the accepted order for a fine (the phone's Cancel button).</summary>
        public void CancelOrder()
        {
            if (!HasOrder) return;
            CurrentOrder.restaurant.SetHighlighted(false);
            CurrentOrder.customer.SetHighlighted(false);
            int fine = 0;
            var profile = RiderProfile.Instance;
            if (profile)
            {
                fine = Mathf.Min(cancelPenalty, profile.Money);
                if (fine > 0 && profile.TrySpend(fine))
                {
                    if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(fine);
                    profile.Save();
                }
            }
            ShowMessage(fine > 0 ? $"Order cancelled. Fine ₹{fine}." : "Order cancelled.", 3f);
            ScheduleNextOffer();
        }

        void DropOffer(string reason)
        {
            ShowMessage(reason, 2.5f);
            ScheduleNextOffer();
        }

        void PickUp()
        {
            CurrentOrder.restaurant.SetHighlighted(false);
            CurrentOrder.customer.SetHighlighted(true);
            FoodHeat = 1f;
            FoodDamage = 0f;
            CurrentState = State.GoingToCustomer;
            ShowMessage($"Food picked up, hot and fresh. Deliver to {CurrentOrder.customer.displayName}.", 3f);
        }

        void Complete()
        {
            var order = CurrentOrder;
            order.customer.SetHighlighted(false);

            var r = DeliveryScoring.Score(order.pay, order.timeLimit, TimeLeft, FoodHeat, FoodDamage, Random.value);
            LastResult = r;

            var profile = RiderProfile.Instance;
            if (profile)
            {
                profile.AddMoney(r.total);
                profile.AddXp(r.xp);
                profile.RecordDelivery(r.stars);
            }
            if (ShiftManager.Instance) ShiftManager.Instance.RecordDelivery(r, order.customer.displayName);

            string timing = r.onTime ? $"on time (+₹{r.timeBonus})" : $"late (-₹{r.latePenalty})";
            string tipText = r.tip > 0 ? $", tip ₹{r.tip}" : "";
            string damage = r.damagePenalty > 0 ? $", damage -₹{r.damagePenalty}" : "";
            ShowMessage($"Delivered {timing}{tipText}{damage}.  Earned ₹{r.total}  ·  {r.stars}/5 stars  ·  +{r.xp} XP", 5f);

            if (profile) profile.Save();
            ScheduleNextOffer();
        }

        /// <summary>Cancels the current order without pay (used when a shift is ended early).</summary>
        public void AbandonOrder()
        {
            if (CurrentOrder != null)
            {
                CurrentOrder.restaurant.SetHighlighted(false);
                CurrentOrder.customer.SetHighlighted(false);
            }
            ScheduleNextOffer();
        }

        /// <summary>Starts offering orders again soon (new shift).</summary>
        public void Restart()
        {
            AbandonOrder();
            nextOfferAt = Time.time + 2f;
        }

        void OnCrash(float impact)
        {
            string wear = ScooterSetup.Instance ? ScooterSetup.Instance.ApplyCrash(impact) : null;
            string tail = wear != null ? "  " + wear : "";
            if (CurrentState == State.GoingToCustomer)
            {
                FoodDamage = Mathf.Min(1f, FoodDamage + DeliveryScoring.CrashDamage(impact) * CrashDamageFactor);
                ShowMessage($"Crash! Food damaged ({FoodDamage * 100f:0}%).{tail}", wear != null ? 3.5f : 2f);
            }
            else
            {
                ShowMessage("Crash! Careful out there." + tail, wear != null ? 3.5f : 1.5f);
            }
        }

        static float HeatLossFactor => RiderProfile.Instance
            ? UpgradeCatalog.HeatLossFactor(RiderProfile.Instance.UpgradeLevel(UpgradeId.InsulatedBox)) : 1f;

        static float CrashDamageFactor => RiderProfile.Instance
            ? UpgradeCatalog.CrashDamageFactor(RiderProfile.Instance.UpgradeLevel(UpgradeId.PaddedBox)) : 1f;

        public void ShowMessage(string text, float seconds)
        {
            Message = text;
            messageUntil = Time.time + seconds;
            MessageId++;
        }
    }
}
