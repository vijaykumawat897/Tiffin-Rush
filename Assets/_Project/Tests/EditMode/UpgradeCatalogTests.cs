using NUnit.Framework;
using TiffinRush.Core;

namespace TiffinRush.Tests
{
    /// <summary>Garage economy and upgrade effects.</summary>
    public class UpgradeCatalogTests
    {
        [Test]
        public void CanBuy_ChecksMaxLevelAndMoney()
        {
            Assert.AreEqual(BuyCheck.Ok, UpgradeCatalog.CanBuy(UpgradeId.Engine, 0, 1, 600));
            Assert.AreEqual(BuyCheck.NotEnoughMoney, UpgradeCatalog.CanBuy(UpgradeId.Engine, 0, 1, 599));
            Assert.AreEqual(BuyCheck.NeedsLevel, UpgradeCatalog.CanBuy(UpgradeId.Engine, 1, 2, 99999));
            Assert.AreEqual(BuyCheck.Ok, UpgradeCatalog.CanBuy(UpgradeId.Engine, 1, 3, 1400));
            Assert.AreEqual(BuyCheck.Maxed, UpgradeCatalog.CanBuy(UpgradeId.Engine, 3, 99, 99999));
        }

        [Test]
        public void EveryUpgrade_GetsPricierAndNeverEasierToUnlock()
        {
            foreach (var def in UpgradeCatalog.All)
            {
                Assert.AreEqual(def.id, UpgradeCatalog.Get(def.id).id, "catalog order must match the enum");
                for (int i = 1; i < def.tiers.Length; i++)
                {
                    Assert.Greater(def.tiers[i].price, def.tiers[i - 1].price, def.name);
                    Assert.GreaterOrEqual(def.tiers[i].minLevel, def.tiers[i - 1].minLevel, def.name);
                }
            }
        }

        [Test]
        public void Upgrades_ImproveTheScooter()
        {
            for (int level = 1; level <= 3; level++)
            {
                Assert.Greater(UpgradeCatalog.TopSpeedKmh(level), UpgradeCatalog.TopSpeedKmh(level - 1));
                Assert.Greater(UpgradeCatalog.Acceleration(level, false), UpgradeCatalog.Acceleration(level - 1, false));
                Assert.Less(UpgradeCatalog.HeatLossFactor(level), UpgradeCatalog.HeatLossFactor(level - 1));
            }
            Assert.Greater(UpgradeCatalog.BrakeDeceleration(2), UpgradeCatalog.BrakeDeceleration(0));
            Assert.Less(UpgradeCatalog.CrashDamageFactor(2), UpgradeCatalog.CrashDamageFactor(0));
            Assert.AreEqual(60f, UpgradeCatalog.TopSpeedKmh(0), "base scooter stays as it was");
            Assert.AreEqual(1f, UpgradeCatalog.HeatLossFactor(0));
            Assert.AreEqual(UpgradeCatalog.TopSpeedKmh(3), UpgradeCatalog.TopSpeedKmh(9), "levels past the max clamp");
        }

        [Test]
        public void BiggerTank_SameCostPerKilometre()
        {
            foreach (bool electric in new[] { false, true })
            {
                float perKm0 = UpgradeCatalog.FullTankPrice(0, electric) / UpgradeCatalog.RangeKm(0, electric);
                for (int tank = 1; tank <= 2; tank++)
                {
                    Assert.Greater(UpgradeCatalog.RangeKm(tank, electric), UpgradeCatalog.RangeKm(tank - 1, electric));
                    float perKm = UpgradeCatalog.FullTankPrice(tank, electric) / UpgradeCatalog.RangeKm(tank, electric);
                    Assert.AreEqual(perKm0, perKm, 0.3f);
                }
            }
        }

        [Test]
        public void Petrol_IsInLitres_12KmPerLitre_1LitreTank_PumpPrice()
        {
            Assert.AreEqual("L", UpgradeCatalog.EnergyUnit(false));
            Assert.AreEqual(1f, UpgradeCatalog.TankCapacity(0, false));
            Assert.AreEqual(12f, UpgradeCatalog.Efficiency(false));
            Assert.AreEqual(12f, UpgradeCatalog.RangeKm(0, false), 0.001f);
            Assert.AreEqual(105, UpgradeCatalog.FullTankPrice(0, false));
            Assert.AreEqual(1.35f, UpgradeCatalog.TankCapacity(1, false), 0.001f, "Bigger tank: 1.35 L");
        }

        [Test]
        public void ScooterWear_Is20PercentLess()
        {
            Assert.AreEqual(0.25f * 0.8f, UpgradeCatalog.ConditionLoss(100f), 0.0001f, "Worst crash");
            Assert.AreEqual(0.04f * 0.8f, UpgradeCatalog.ConditionLoss(0.1f), 0.0001f, "Light bump");
        }

        [Test]
        public void Electric_IsCheaperToRun_AndQuicker()
        {
            float petrol = UpgradeCatalog.FullTankPrice(0, false) / UpgradeCatalog.RangeKm(0, false);
            float electric = UpgradeCatalog.FullTankPrice(0, true) / UpgradeCatalog.RangeKm(0, true);
            Assert.Less(electric, petrol * 0.5f);
            Assert.Greater(UpgradeCatalog.Acceleration(0, true), UpgradeCatalog.Acceleration(0, false));
        }

        [Test]
        public void Condition_SlowsAWornScooter_AndRepairsCostMore()
        {
            Assert.AreEqual(1f, UpgradeCatalog.ConditionSpeedFactor(1f));
            Assert.AreEqual(1f, UpgradeCatalog.ConditionSpeedFactor(UpgradeCatalog.WornCondition));
            Assert.Less(UpgradeCatalog.ConditionSpeedFactor(0.3f), 1f);
            Assert.AreEqual(0.5f, UpgradeCatalog.ConditionSpeedFactor(0.1f), 0.001f);
            Assert.AreEqual(0.7f, UpgradeCatalog.ConditionSpeedFactor(0.4f), 0.001f);

            Assert.AreEqual(0, UpgradeCatalog.RepairCost(1f));
            Assert.AreEqual(220, UpgradeCatalog.RepairCost(0f));
            Assert.Greater(UpgradeCatalog.RepairCost(0.3f), UpgradeCatalog.RepairCost(0.8f));

            Assert.Greater(UpgradeCatalog.ConditionLoss(15f), UpgradeCatalog.ConditionLoss(5f));
            Assert.LessOrEqual(UpgradeCatalog.ConditionLoss(100f), 0.25f, "one crash never wrecks the scooter");
        }

        [Test]
        public void ConditionTiers_FollowTheVehicleRules()
        {
            Assert.AreEqual(ConditionTier.Good, UpgradeCatalog.TierOf(1f));
            Assert.AreEqual(ConditionTier.Scratched, UpgradeCatalog.TierOf(0.99f));
            Assert.AreEqual(ConditionTier.Scratched, UpgradeCatalog.TierOf(0.75f));
            Assert.AreEqual(ConditionTier.Battered, UpgradeCatalog.TierOf(0.74f));
            Assert.AreEqual(ConditionTier.Battered, UpgradeCatalog.TierOf(0.5f));
            Assert.AreEqual(ConditionTier.HeavilyDamaged, UpgradeCatalog.TierOf(0.49f));
            Assert.AreEqual(ConditionTier.HeavilyDamaged, UpgradeCatalog.TierOf(0.25f));
            Assert.AreEqual(ConditionTier.Critical, UpgradeCatalog.TierOf(0.24f));
            Assert.AreEqual(ConditionTier.Critical, UpgradeCatalog.TierOf(0.01f));
            Assert.AreEqual(ConditionTier.Wrecked, UpgradeCatalog.TierOf(0f));

            // Scratched: cosmetic only. Battered: wobble, slower pick-up. Heavily damaged: top speed down.
            Assert.AreEqual(1f, UpgradeCatalog.ConditionAccelFactor(0.8f));
            Assert.AreEqual(0f, UpgradeCatalog.ConditionWobble(0.8f));
            Assert.Less(UpgradeCatalog.ConditionAccelFactor(0.6f), 1f);
            Assert.Greater(UpgradeCatalog.ConditionWobble(0.6f), 0f);
            Assert.AreEqual(1f, UpgradeCatalog.ConditionSpeedFactor(0.6f), "Battered keeps full speed");
            Assert.Less(UpgradeCatalog.ConditionSpeedFactor(0.4f), 1f);
            Assert.Less(UpgradeCatalog.ConditionSpeedFactor(0.1f), UpgradeCatalog.ConditionSpeedFactor(0.4f));
            Assert.Greater(UpgradeCatalog.ConditionWobble(0.1f), UpgradeCatalog.ConditionWobble(0.6f), "Worse wobbles more");
            foreach (ConditionTier t in System.Enum.GetValues(typeof(ConditionTier)))
                Assert.IsNotEmpty(UpgradeCatalog.TierLabel(t));
        }
    }
}
