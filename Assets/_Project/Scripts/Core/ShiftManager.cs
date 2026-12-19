using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.Core
{
    /// <summary>
    /// The working day. An in-game clock runs from 11:00 to 22:00 (about 22 real minutes).
    /// Lunch and dinner rush hours pay more and bring orders faster. The sun moves and the
    /// light warms through the evening. When the shift ends, no new orders come; once the
    /// current order is done, the end-of-shift summary is shown and progress is saved.
    /// </summary>
    public class ShiftManager : MonoBehaviour
    {
        public static ShiftManager Instance { get; private set; }

        [Header("Clock")]
        public float startHour = 11f;
        public float endHour = 22f;
        [Tooltip("In-game minutes that pass per real second (0.5 = a shift of about 22 real minutes).")]
        public float gameMinutesPerRealSecond = 0.5f;

        [Header("Rush hours (pay more, orders come faster)")]
        public Vector2 lunchRush = new Vector2(12f, 14f);
        public Vector2 dinnerRush = new Vector2(19f, 21.5f);
        public float rushPayMultiplier = 1.5f;
        [Range(0.1f, 1f)] public float rushOfferDelayMultiplier = 0.5f;

        [Header("Lighting")]
        public bool driveLighting = true;

        public struct ShiftStats
        {
            public int deliveries;
            public int earned;
            public int fuelSpent;
            public int starsTotal;
            public int xpGained;
            public int onTime;
            public int levelAtStart;
        }

        public float Hour { get; private set; }
        public bool IsRush => InRange(Hour, lunchRush) || InRange(Hour, dinnerRush);
        public string RushName => InRange(Hour, lunchRush) ? "LUNCH RUSH" : InRange(Hour, dinnerRush) ? "DINNER RUSH" : null;
        public float PayMultiplier => IsRush ? rushPayMultiplier : 1f;
        public bool ClockFinished => Hour >= endHour;
        public bool AcceptingOrders => !ClockFinished && !SummaryVisible;
        public bool SummaryVisible { get; private set; }
        public ShiftStats Stats => stats;
        public string ClockText => FormatHour(Hour);

        public struct DeliveryRecord
        {
            public string place;
            public int total;
            public int stars;
            public bool onTime;
        }

        /// <summary>Deliveries made this shift, oldest first (shown in the phone app).</summary>
        public readonly List<DeliveryRecord> History = new List<DeliveryRecord>();

        ShiftStats stats;
        bool warnedShiftOver;
        Light sun;
        Color baseAmbientSky, baseAmbientEquator, baseAmbientGround;
        float baseSunIntensity;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            sun = RenderSettings.sun;
            if (sun) baseSunIntensity = sun.intensity;
            baseAmbientSky = RenderSettings.ambientSkyColor;
            baseAmbientEquator = RenderSettings.ambientEquatorColor;
            baseAmbientGround = RenderSettings.ambientGroundColor;
            BeginShift();
        }

        void BeginShift()
        {
            Hour = startHour;
            stats = new ShiftStats { levelAtStart = RiderProfile.Instance ? RiderProfile.Instance.Level : 1 };
            warnedShiftOver = false;
            SummaryVisible = false;
            History.Clear();
            UpdateLighting();
        }

        /// <summary>Starts the current shift over from the beginning (new game).</summary>
        public void RestartShift() => BeginShift();

        void Update()
        {
            if (Time.timeScale == 0f || SummaryVisible) return;

            bool wasRush = IsRush;
            Hour = Mathf.Min(endHour, Hour + Time.deltaTime * gameMinutesPerRealSecond / 60f);
            if (!wasRush && IsRush) Announce($"{RushName}! Pay x{rushPayMultiplier:0.#} and more orders.", 4f);
            UpdateLighting();

            if (ClockFinished)
            {
                var deliveries = DeliveryManager.Instance;
                bool busy = deliveries && deliveries.HasOrder;
                if (busy && !warnedShiftOver)
                {
                    Announce("Shift over! Finish your current delivery.", 4f);
                    warnedShiftOver = true;
                }
                if (!busy) EndShift();
            }
        }

        public void RecordDelivery(DeliveryResult r, string place = null)
        {
            History.Add(new DeliveryRecord { place = place, total = r.total, stars = r.stars, onTime = r.onTime });
            stats.deliveries++;
            stats.earned += r.total;
            stats.starsTotal += r.stars;
            stats.xpGained += r.xp;
            if (r.onTime) stats.onTime++;
        }

        public void RecordFuelExpense(int rupees) => stats.fuelSpent += rupees;

        /// <summary>Ends the shift right away (pause menu). Any order in progress is cancelled.</summary>
        public void EndShiftNow()
        {
            if (DeliveryManager.Instance) DeliveryManager.Instance.AbandonOrder();
            EndShift();
        }

        void EndShift()
        {
            if (SummaryVisible) return;
            SummaryVisible = true;
            if (GameFlow.Instance) GameFlow.Instance.Enter(GameState.ShiftSummary);
            else SetScooterInput(false);
            if (RiderProfile.Instance) RiderProfile.Instance.Save();
        }

        /// <summary>Called from the summary screen.</summary>
        public void StartNextShift()
        {
            if (RiderProfile.Instance)
            {
                RiderProfile.Instance.NextShift();
                RiderProfile.Instance.Save();
            }
            BeginShift();
            if (GameFlow.Instance) GameFlow.Instance.Enter(GameState.Playing);
            else SetScooterInput(true);
            if (DeliveryManager.Instance)
            {
                DeliveryManager.Instance.Restart();
                DeliveryManager.Instance.ShowMessage("New shift started. Good luck!", 3f);
            }
        }

        static void SetScooterInput(bool on)
        {
            var scooter = FindFirstObjectByType<ScooterController>();
            if (scooter) scooter.InputEnabled = on;
        }

        void Announce(string text, float seconds)
        {
            if (DeliveryManager.Instance) DeliveryManager.Instance.ShowMessage(text, seconds);
        }

        void UpdateLighting()
        {
            if (!driveLighting || !sun) return;
            // Sun climbs to its highest around 13:00 and sinks low by 21:00; light warms and dims in the evening.
            float elevation = Mathf.Lerp(60f, 8f, Mathf.InverseLerp(13f, 21.5f, Hour));
            float evening = Mathf.InverseLerp(17f, 21.5f, Hour);
            sun.transform.rotation = Quaternion.Euler(elevation, -35f + (Hour - 13f) * 12f, 0f);
            sun.color = Color.Lerp(new Color(1f, 0.95f, 0.85f), new Color(1f, 0.55f, 0.3f), evening);
            sun.intensity = baseSunIntensity * Mathf.Lerp(1f, 0.45f, evening);
            float ambient = Mathf.Lerp(1f, 0.55f, evening);
            RenderSettings.ambientSkyColor = baseAmbientSky * ambient;
            RenderSettings.ambientEquatorColor = baseAmbientEquator * ambient;
            RenderSettings.ambientGroundColor = baseAmbientGround * ambient;
        }

        static bool InRange(float h, Vector2 range) => h >= range.x && h < range.y;

        public static string FormatHour(float hour)
        {
            int totalMinutes = Mathf.FloorToInt(hour * 60f);
            int h = totalMinutes / 60 % 24, m = totalMinutes % 60;
            string ampm = h >= 12 ? "PM" : "AM";
            int h12 = h % 12 == 0 ? 12 : h % 12;
            return $"{h12}:{m:00} {ampm}";
        }
    }
}
