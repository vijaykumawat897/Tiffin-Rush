using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Vehicle;

namespace TiffinRush.Delivery
{
    /// <summary>
    /// Runs the core loop: offer an order, ride to the restaurant, pick up,
    /// ride to the customer, deliver, get paid. Prototype version: one order at a time.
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
        }

        [Header("Order offers")]
        [Tooltip("Seconds between orders (min, max).")]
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
        public int crashPenalty = 5;

        [Header("Interaction")]
        [Tooltip("Must be slower than this (km/h) to pick up or hand over food.")]
        public float maxInteractSpeedKmh = 8f;

        public State CurrentState { get; private set; }
        public Order CurrentOrder { get; private set; }
        public float TimeLeft { get; private set; }
        public float OfferTimeLeft { get; private set; }
        public int Money { get; private set; }
        public int Deliveries { get; private set; }
        public int CrashesThisOrder { get; private set; }
        public float AverageRating => ratingCount > 0 ? ratingSum / ratingCount : 0f;

        public string Message { get; private set; }
        public bool HasMessage => Time.time < messageUntil;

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

        bool SlowEnough => scooter && scooter.SpeedKmh <= maxInteractSpeedKmh;

        ScooterController scooter;
        readonly List<DeliveryPoint> restaurants = new List<DeliveryPoint>();
        readonly List<DeliveryPoint> customers = new List<DeliveryPoint>();
        float nextOfferAt;
        float messageUntil;
        float ratingSum;
        int ratingCount;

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
                    if (Time.time >= nextOfferAt) CreateOffer();
                    break;

                case State.OrderOffered:
                    OfferTimeLeft -= dt;
                    if (GameInput.InteractPressed) AcceptOffer();
                    else if (GameInput.DeclinePressed) DropOffer("Order declined.");
                    else if (OfferTimeLeft <= 0f) DropOffer("Order missed. Another one will come.");
                    break;

                case State.GoingToRestaurant:
                    TimeLeft -= dt;
                    if (CanInteractAt(CurrentOrder.restaurant)) PickUp();
                    break;

                case State.GoingToCustomer:
                    TimeLeft -= dt;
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
            nextOfferAt = Time.time + Random.Range(offerDelay.x, offerDelay.y);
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

            CurrentOrder = new Order
            {
                restaurant = restaurant,
                customer = customer,
                routeMeters = route,
                timeLimit = baseTime + route / averageSpeedMs,
                pay = basePay + Mathf.RoundToInt(route / 1000f * payPerKm)
            };
            OfferTimeLeft = offerTimeout;
            CurrentState = State.OrderOffered;
        }

        void AcceptOffer()
        {
            TimeLeft = CurrentOrder.timeLimit;
            CrashesThisOrder = 0;
            CurrentOrder.restaurant.SetHighlighted(true);
            CurrentState = State.GoingToRestaurant;
            ShowMessage($"Order accepted. Ride to {CurrentOrder.restaurant.displayName}.", 3f);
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
            CrashesThisOrder = 0;
            CurrentState = State.GoingToCustomer;
            ShowMessage($"Food picked up. Deliver to {CurrentOrder.customer.displayName}.", 3f);
        }

        void Complete()
        {
            var order = CurrentOrder;
            order.customer.SetHighlighted(false);

            bool onTime = TimeLeft >= 0f;
            int timeBonus = onTime ? Mathf.RoundToInt(order.pay * 0.3f * TimeLeft / order.timeLimit) : 0;
            int latePenalty = onTime ? 0 : order.pay / 2;
            int damagePenalty = Mathf.Min(CrashesThisOrder * crashPenalty, order.pay / 2);
            int stars = Mathf.Clamp(5 - CrashesThisOrder - (onTime ? 0 : 2), 1, 5);
            int tip = onTime && stars >= 4 ? Random.Range(5, 21) : 0;
            int total = Mathf.Max(0, order.pay + timeBonus + tip - latePenalty - damagePenalty);

            Money += total;
            Deliveries++;
            ratingSum += stars;
            ratingCount++;

            string timing = onTime ? $"on time (+₹{timeBonus} bonus)" : $"late (-₹{latePenalty})";
            string tipText = tip > 0 ? $", tip ₹{tip}" : "";
            string damage = damagePenalty > 0 ? $", food damage -₹{damagePenalty}" : "";
            ShowMessage($"Delivered {timing}{tipText}{damage}.  Earned ₹{total}.  Rating {stars}/5", 5f);

            ScheduleNextOffer();
        }

        void OnCrash(float impact)
        {
            if (CurrentState == State.GoingToCustomer)
            {
                CrashesThisOrder++;
                ShowMessage("Crash! The food got bumped.", 2f);
            }
            else
            {
                ShowMessage("Crash! Careful out there.", 1.5f);
            }
        }

        void ShowMessage(string text, float seconds)
        {
            Message = text;
            messageUntil = Time.time + seconds;
        }
    }
}
