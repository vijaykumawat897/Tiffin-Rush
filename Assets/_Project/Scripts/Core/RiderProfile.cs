using System;
using UnityEngine;

namespace TiffinRush.Core
{
    /// <summary>
    /// The player's lasting progress: money, XP and level, rating, totals, and the garage
    /// (upgrades, paint, electric scooter, scooter condition).
    /// Loads on start and saves after each delivery, at the end of a shift, after garage
    /// purchases and on quit.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class RiderProfile : MonoBehaviour
    {
        public static RiderProfile Instance { get; private set; }

        [Tooltip("Money for a brand-new rider (rupees).")]
        // TESTING: Rs 100000 so everything can be tried. Set back to 150 before launch.
        public int startingMoney = 100000;

        public int Money { get; private set; }
        public int TotalXp { get; private set; }
        public int Deliveries { get; private set; }
        public int ShiftNumber { get; private set; } = 1;
        public int RatingCount { get; private set; }
        public float AverageRating => RatingCount > 0 ? ratingSum / RatingCount : 0f;
        public int Level => ProgressionRules.LevelForXp(TotalXp);
        public float LevelProgress => ProgressionRules.ProgressToNextLevel(TotalXp);

        /// <summary>Petrol level from the save file, applied to the scooter on start.</summary>
        public float SavedFuel { get; private set; } = 1f;
        /// <summary>Electric scooter charge from the save file.</summary>
        public float SavedBattery { get; private set; } = 1f;

        /// <summary>Raised with the new level number.</summary>
        public event Action<int> LeveledUp;

        /// <summary>Raised when upgrades, paint, vehicle or condition change.</summary>
        public event Action GarageChanged;

        /// <summary>Lets the profile read the current petrol and charge when saving.</summary>
        public Func<float> FuelProvider { get; set; }
        public Func<float> BatteryProvider { get; set; }

        // Garage
        public float Condition { get; private set; } = 1f;
        public int Paint { get; private set; }
        public bool OwnsElectric { get; private set; }
        public bool UseElectric { get; private set; }

        float ratingSum;
        int paintsOwned = 1;
        readonly int[] upgrades = new int[UpgradeCatalog.Count];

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

        /// <summary>A complaint (hitting a pedestrian): counts as a 1-star rating, no delivery.</summary>
        public void RecordComplaint()
        {
            ratingSum += 1;
            RatingCount++;
        }

        public void NextShift() => ShiftNumber++;

        // ------------------------------------------------------------------ Garage

        public int UpgradeLevel(UpgradeId id) => upgrades[(int)id];

        public BuyCheck CheckUpgrade(UpgradeId id) => UpgradeCatalog.CanBuy(id, UpgradeLevel(id), Level, Money);

        public bool TryBuyUpgrade(UpgradeId id)
        {
            if (CheckUpgrade(id) != BuyCheck.Ok) return false;
            var tier = UpgradeCatalog.Get(id).tiers[UpgradeLevel(id)];
            if (!TrySpend(tier.price)) return false;
            upgrades[(int)id]++;
            GarageSaved();
            return true;
        }

        public bool OwnsPaint(int index) => index >= 0 && index < 31 && (paintsOwned & (1 << index)) != 0;

        /// <summary>Paints the scooter: free for a colour already bought, otherwise costs PaintPrice.</summary>
        public bool TryPaint(int index)
        {
            if (index < 0 || index >= UpgradeCatalog.Paints.Length) return false;
            if (!OwnsPaint(index))
            {
                if (!TrySpend(UpgradeCatalog.PaintPrice)) return false;
                paintsOwned |= 1 << index;
            }
            Paint = index;
            GarageSaved();
            return true;
        }

        public bool CanBuyElectric => !OwnsElectric && Level >= UpgradeCatalog.ElectricMinLevel && Money >= UpgradeCatalog.ElectricPrice;

        public bool TryBuyElectric()
        {
            if (!CanBuyElectric || !TrySpend(UpgradeCatalog.ElectricPrice)) return false;
            OwnsElectric = true;
            UseElectric = true;
            GarageSaved();
            return true;
        }

        public bool SelectVehicle(bool electric)
        {
            if (electric && !OwnsElectric) return false;
            if (UseElectric == electric) return true;
            UseElectric = electric;
            GarageSaved();
            return true;
        }

        /// <summary>Crash wear. Raises GarageChanged so the scooter slows down when worn.</summary>
        public void DamageScooter(float amount)
        {
            if (amount <= 0f) return;
            Condition = Mathf.Max(0f, Condition - amount);
            GarageChanged?.Invoke();
        }

        public int RepairCost => UpgradeCatalog.RepairCost(Condition);

        public bool TryRepair()
        {
            int cost = RepairCost;
            if (cost <= 0 || !TrySpend(cost)) return false;
            if (ShiftManager.Instance) ShiftManager.Instance.RecordFuelExpense(cost);
            Condition = 1f;
            GarageSaved();
            return true;
        }

        void GarageSaved()
        {
            GarageChanged?.Invoke();
            Save();
        }

        // ------------------------------------------------------------------ Save / load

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
                fuel = FuelProvider != null ? FuelProvider() : SavedFuel,
                upgrades = (int[])upgrades.Clone(),
                condition = Condition,
                paint = Paint,
                paintsOwned = paintsOwned,
                ownsElectric = OwnsElectric,
                useElectric = UseElectric,
                battery = BatteryProvider != null ? BatteryProvider() : SavedBattery
            });
        }

        public void Load()
        {
            var data = SaveSystem.Load();
            ApplyNew();
            if (data == null) return;

            Money = Mathf.Max(0, data.money);
            TotalXp = Mathf.Max(0, data.totalXp);
            Deliveries = Mathf.Max(0, data.deliveries);
            ratingSum = Mathf.Max(0f, data.ratingSum);
            RatingCount = Mathf.Max(0, data.ratingCount);
            ShiftNumber = Mathf.Max(1, data.shiftNumber);
            SavedFuel = Mathf.Clamp01(data.fuel);

            if (data.upgrades != null)
                for (int i = 0; i < upgrades.Length && i < data.upgrades.Length; i++)
                    upgrades[i] = Mathf.Clamp(data.upgrades[i], 0, UpgradeCatalog.All[i].MaxLevel);
            Condition = Mathf.Clamp01(data.condition);
            paintsOwned = data.paintsOwned | 1;
            Paint = OwnsPaint(data.paint) && data.paint < UpgradeCatalog.Paints.Length ? data.paint : 0;
            OwnsElectric = data.ownsElectric;
            UseElectric = data.ownsElectric && data.useElectric;
            SavedBattery = Mathf.Clamp01(data.battery);
        }

        /// <summary>Wipes the save and starts over as a new rider.</summary>
        public void ResetProgress()
        {
            SaveSystem.Delete();
            ApplyNew();
            Save();
            GarageChanged?.Invoke();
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
            SavedBattery = 1f;
            for (int i = 0; i < upgrades.Length; i++) upgrades[i] = 0;
            Condition = 1f;
            Paint = 0;
            paintsOwned = 1;
            OwnsElectric = false;
            UseElectric = false;
        }

        // ------------------------------------------------------------------ Tests

        /// <summary>Tests only: give money and XP without playing.</summary>
        public void DebugGrant(int money, int xp)
        {
            Money += Mathf.Max(0, money);
            AddXp(xp);
        }
    }
}
