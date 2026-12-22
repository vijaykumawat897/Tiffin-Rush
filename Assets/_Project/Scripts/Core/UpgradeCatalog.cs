using UnityEngine;

namespace TiffinRush.Core
{
    public enum UpgradeId
    {
        Engine,
        Brakes,
        InsulatedBox,
        PaddedBox,
        FuelTank
    }

    /// <summary>One purchasable step of an upgrade.</summary>
    public readonly struct UpgradeTier
    {
        public readonly int price;
        public readonly int minLevel;
        public readonly string effect;

        public UpgradeTier(int price, int minLevel, string effect)
        {
            this.price = price;
            this.minLevel = minLevel;
            this.effect = effect;
        }
    }

    public class UpgradeDef
    {
        public UpgradeId id;
        public string name;
        public string description;
        public UpgradeTier[] tiers;
        public int MaxLevel => tiers.Length;
    }

    public enum BuyCheck
    {
        Ok,
        Maxed,
        NeedsLevel,
        NotEnoughMoney
    }

    /// <summary>How beaten up the scooter is (see UpgradeCatalog.TierOf).</summary>
    public enum ConditionTier { Good, Scratched, Battered, HeavilyDamaged, Critical, Wrecked }

    /// <summary>
    /// Garage prices and what every upgrade does to the scooter. Pure numbers and rules,
    /// tested in edit mode; tune the economy here.
    /// </summary>
    public static class UpgradeCatalog
    {
        public static readonly UpgradeDef[] All =
        {
            new UpgradeDef
            {
                id = UpgradeId.Engine, name = "Engine tune",
                description = "Higher top speed and quicker pickup.",
                tiers = new[]
                {
                    new UpgradeTier(600, 1, "Top speed 65 km/h"),
                    new UpgradeTier(1400, 3, "Top speed 71 km/h"),
                    new UpgradeTier(2800, 5, "Top speed 78 km/h")
                }
            },
            new UpgradeDef
            {
                id = UpgradeId.Brakes, name = "Brakes and tyres",
                description = "Stop shorter and grip harder in corners.",
                tiers = new[]
                {
                    new UpgradeTier(400, 1, "Disc brakes"),
                    new UpgradeTier(1000, 3, "Sport tyres")
                }
            },
            new UpgradeDef
            {
                id = UpgradeId.InsulatedBox, name = "Insulated box",
                description = "Food stays hot for longer.",
                tiers = new[]
                {
                    new UpgradeTier(350, 1, "Heat loss -25%"),
                    new UpgradeTier(800, 2, "Heat loss -45%"),
                    new UpgradeTier(1600, 4, "Heat loss -60%")
                }
            },
            new UpgradeDef
            {
                id = UpgradeId.PaddedBox, name = "Padded box",
                description = "Crashes spill less food.",
                tiers = new[]
                {
                    new UpgradeTier(450, 2, "Crash damage -30%"),
                    new UpgradeTier(1100, 4, "Crash damage -55%")
                }
            },
            new UpgradeDef
            {
                id = UpgradeId.FuelTank, name = "Bigger tank",
                description = "Ride further between fill-ups (battery too).",
                tiers = new[]
                {
                    new UpgradeTier(300, 1, "Range +35%"),
                    new UpgradeTier(800, 3, "Range +70%")
                }
            }
        };

        public static UpgradeDef Get(UpgradeId id) => All[(int)id];
        public static int Count => All.Length;

        /// <summary>Can a rider of this level with this money buy the next step?</summary>
        public static BuyCheck CanBuy(UpgradeId id, int currentLevel, int riderLevel, int money)
        {
            var def = Get(id);
            if (currentLevel >= def.MaxLevel) return BuyCheck.Maxed;
            var tier = def.tiers[currentLevel];
            if (riderLevel < tier.minLevel) return BuyCheck.NeedsLevel;
            if (money < tier.price) return BuyCheck.NotEnoughMoney;
            return BuyCheck.Ok;
        }

        static float Step(float[] values, int level) => values[Mathf.Clamp(level, 0, values.Length - 1)];

        // ------------------------------------------------------------------ Scooter stats

        static readonly float[] TopSpeeds = { 60f, 65f, 71f, 78f };
        static readonly float[] Accelerations = { 5.5f, 6.1f, 6.8f, 7.6f };
        static readonly float[] Brakings = { 11f, 13f, 15.5f };
        static readonly float[] Grips = { 10f, 12f, 14.5f };
        static readonly float[] HeatLoss = { 1f, 0.75f, 0.55f, 0.4f };
        static readonly float[] CrashFactors = { 1f, 0.7f, 0.45f };
        static readonly float[] TankFactors = { 1f, 1.35f, 1.7f };

        public const string PetrolName = "Rush 110";
        public const string ElectricName = "Volt E1";
        public const int ElectricMinLevel = 5;
        public const int ElectricPrice = 4000;

        public static float TopSpeedKmh(int engine) => Step(TopSpeeds, engine);

        public static float Acceleration(int engine, bool electric) =>
            Step(Accelerations, engine) * (electric ? 1.25f : 1f);

        public static float BrakeDeceleration(int brakes) => Step(Brakings, brakes);
        public static float Grip(int brakes) => Step(Grips, brakes);

        /// <summary>Multiplier on how fast food cools (1 = no insulation).</summary>
        public static float HeatLossFactor(int insulated) => Step(HeatLoss, insulated);

        /// <summary>Multiplier on food damage from crashes.</summary>
        public static float CrashDamageFactor(int padded) => Step(CrashFactors, padded);

        static float TankFactor(int tank) => Step(TankFactors, tank);

        // Fuel is in real units so riders can relate: petrol in litres, charge in kWh.
        // Distances in the game city are short, so a 1 litre tank is plenty for a shift or two.
        public const float PetrolKmPerLitre = 12f;
        public const float PetrolTankLitres = 1f;
        public const float PetrolPricePerLitre = 105f;   // about the pump price in Jaipur
        public const float ElectricKmPerKwh = 6f;
        public const float ElectricBatteryKwh = 2f;
        public const float ElectricPricePerKwh = 20f;    // public charger rate

        /// <summary>"L" for petrol, "kWh" for the battery.</summary>
        public static string EnergyUnit(bool electric) => electric ? "kWh" : "L";

        /// <summary>Tank size in litres, or battery size in kWh.</summary>
        public static float TankCapacity(int tank, bool electric) =>
            (electric ? ElectricBatteryKwh : PetrolTankLitres) * TankFactor(tank);

        /// <summary>Kilometres per litre (or per kWh) at normal riding.</summary>
        public static float Efficiency(bool electric) => electric ? ElectricKmPerKwh : PetrolKmPerLitre;

        /// <summary>Price of one litre (or one kWh).</summary>
        public static float PricePerUnit(bool electric) => electric ? ElectricPricePerKwh : PetrolPricePerLitre;

        public static float RangeKm(int tank, bool electric) => TankCapacity(tank, electric) * Efficiency(electric);

        /// <summary>Price of filling an empty tank (or full charge).</summary>
        public static int FullTankPrice(int tank, bool electric) =>
            Mathf.RoundToInt(TankCapacity(tank, electric) * PricePerUnit(electric));

        // ------------------------------------------------------------------ Condition and repairs

        /// <summary>Scooter wear from one crash at this impact speed (m/s).</summary>
        public static float ConditionLoss(float impactSpeed) => Mathf.Clamp(impactSpeed / 30f, 0.04f, 0.25f) * 0.8f;

        /// <summary>Below this condition (Heavily damaged and worse) the scooter loses top speed.</summary>
        public const float WornCondition = 0.5f;

        /// <summary>What a tow to the garage costs when the scooter is wrecked.</summary>
        public const int TowFee = 100;

        /// <summary>The scooter's condition tier: 100% Good, 75%+ Scratched, 50%+ Battered, 25%+ Heavily damaged, above 0 Critical, 0 Wrecked.</summary>
        public static ConditionTier TierOf(float condition) =>
            condition >= 0.995f ? ConditionTier.Good :
            condition >= 0.75f ? ConditionTier.Scratched :
            condition >= 0.5f ? ConditionTier.Battered :
            condition >= 0.25f ? ConditionTier.HeavilyDamaged :
            condition > 0.0001f ? ConditionTier.Critical : ConditionTier.Wrecked;

        public static string TierLabel(ConditionTier tier) => tier switch
        {
            ConditionTier.Good => "Like new",
            ConditionTier.Scratched => "Scratched",
            ConditionTier.Battered => "Battered",
            ConditionTier.HeavilyDamaged => "Heavily damaged",
            ConditionTier.Critical => "Critical",
            _ => "Wrecked"
        };

        /// <summary>The message when the scooter drops into this tier.</summary>
        public static string TierWarning(ConditionTier tier) => tier switch
        {
            ConditionTier.Scratched => "Scooter scratched. Just dents for now.",
            ConditionTier.Battered => "Scooter battered: it wobbles and picks up speed slower.",
            ConditionTier.HeavilyDamaged => "Heavily damaged: top speed down. Repair soon at Rush Garage.",
            ConditionTier.Critical => "CRITICAL: the engine is failing! Get to Rush Garage.",
            ConditionTier.Wrecked => "Scooter wrecked! The engine is dead.",
            _ => ""
        };

        /// <summary>Top-speed multiplier: full speed while Battered or better, 85% Heavily damaged, 70% Critical.</summary>
        public static float ConditionSpeedFactor(float condition) => TierOf(condition) switch
        {
            ConditionTier.HeavilyDamaged => 0.85f,
            ConditionTier.Critical or ConditionTier.Wrecked => 0.7f,
            _ => 1f
        };

        /// <summary>Acceleration multiplier: 85% Battered, 75% Heavily damaged, 60% Critical.</summary>
        public static float ConditionAccelFactor(float condition) => TierOf(condition) switch
        {
            ConditionTier.Battered => 0.85f,
            ConditionTier.HeavilyDamaged => 0.75f,
            ConditionTier.Critical or ConditionTier.Wrecked => 0.6f,
            _ => 1f
        };

        /// <summary>How much a battered scooter wobbles off line, degrees per second at full wobble.</summary>
        public static float ConditionWobble(float condition) => TierOf(condition) switch
        {
            ConditionTier.Battered => 4f,
            ConditionTier.HeavilyDamaged => 7f,
            ConditionTier.Critical => 11f,
            _ => 0f
        };

        public static int RepairCost(float condition) =>
            Mathf.CeilToInt((1f - Mathf.Clamp01(condition)) * 220f - 0.0001f);

        // ------------------------------------------------------------------ Paint

        public const int PaintPrice = 150;

        public static readonly (string name, Color color)[] Paints =
        {
            ("Rush Red", new Color(0.85f, 0.12f, 0.12f)),
            ("Sky Blue", new Color(0.25f, 0.55f, 0.9f)),
            ("Mint Green", new Color(0.3f, 0.78f, 0.55f)),
            ("Sunflower", new Color(0.98f, 0.78f, 0.12f)),
            ("Rani Pink", new Color(0.9f, 0.25f, 0.55f)),
            ("Pearl White", new Color(0.93f, 0.93f, 0.9f)),
            ("Midnight", new Color(0.1f, 0.11f, 0.14f))
        };
    }
}
