using System;
using UnityEngine;

namespace TiffinRush.Core
{
    /// <summary>
    /// The player's lasting progress: money, XP and level, rating, totals.
    /// Loads on start and saves after each delivery, at the end of a shift and on quit.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class RiderProfile : MonoBehaviour
    {
        public static RiderProfile Instance { get; private set; }

        [Tooltip("Money for a brand-new rider (rupees).")]
        public int startingMoney = 150;

        public int Money { get; private set; }
        public int TotalXp { get; private set; }
        public int Deliveries { get; private set; }
        public int ShiftNumber { get; private set; } = 1;
        public int RatingCount { get; private set; }
        public float AverageRating => RatingCount > 0 ? ratingSum / RatingCount : 0f;
        public int Level => ProgressionRules.LevelForXp(TotalXp);
        public float LevelProgress => ProgressionRules.ProgressToNextLevel(TotalXp);

        /// <summary>Fuel level from the save file, applied to the scooter on start.</summary>
        public float SavedFuel { get; private set; } = 1f;

        /// <summary>Raised with the new level number.</summary>
        public event Action<int> LeveledUp;

        /// <summary>Lets the profile read the current fuel when saving.</summary>
        public Func<float> FuelProvider { get; set; }

        float ratingSum;

        void Awake()
        {
            Instance = this;
            Load();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnApplicationQuit() => Save();

        public void AddMoney(int amount)
        {
            if (amount > 0) Money += amount;
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0 || amount > Money) return false;
            Money -= amount;
            return true;
        }

        public void AddXp(int amount)
        {
            if (amount <= 0) return;
            int before = Level;
            TotalXp += amount;
            int after = Level;
            if (after > before) LeveledUp?.Invoke(after);
        }

        public void RecordDelivery(int stars)
        {
            Deliveries++;
            ratingSum += stars;
            RatingCount++;
        }

        public void NextShift() => ShiftNumber++;

        public void Save()
        {
            SaveSystem.Save(new SaveData
            {
                money = Money,
                totalXp = TotalXp,
                deliveries = Deliveries,
                ratingSum = ratingSum,
                ratingCount = RatingCount,
                shiftNumber = ShiftNumber,
                fuel = FuelProvider != null ? FuelProvider() : SavedFuel
            });
        }

        public void Load()
        {
            var data = SaveSystem.Load();
            if (data == null)
            {
                ApplyNew();
                return;
            }
            Money = Mathf.Max(0, data.money);
            TotalXp = Mathf.Max(0, data.totalXp);
            Deliveries = Mathf.Max(0, data.deliveries);
            ratingSum = Mathf.Max(0f, data.ratingSum);
            RatingCount = Mathf.Max(0, data.ratingCount);
            ShiftNumber = Mathf.Max(1, data.shiftNumber);
            SavedFuel = Mathf.Clamp01(data.fuel);
        }

        /// <summary>Wipes the save and starts over as a new rider.</summary>
        public void ResetProgress()
        {
            SaveSystem.Delete();
            ApplyNew();
            Save();
        }

        void ApplyNew()
        {
            Money = startingMoney;
            TotalXp = 0;
            Deliveries = 0;
            ratingSum = 0f;
            RatingCount = 0;
            ShiftNumber = 1;
            SavedFuel = 1f;
        }
    }
}
