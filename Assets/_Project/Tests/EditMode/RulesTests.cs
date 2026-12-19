using System.IO;
using NUnit.Framework;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.Tests
{
    public class DeliveryScoringTests
    {
        [Test]
        public void PerfectFastDelivery_FiveStars_BonusAndTip()
        {
            var r = DeliveryScoring.Score(pay: 50, timeLimit: 200f, timeLeft: 100f, heat: 0.9f, damage: 0f, tipRoll: 1f);
            Assert.IsTrue(r.onTime);
            Assert.AreEqual(5, r.stars);
            Assert.AreEqual(8, r.timeBonus);          // 50 * 0.3 * 0.5 = 7.5 -> 8
            Assert.AreEqual(22, r.tip);               // 25 * 0.9 = 22.5, rounds to 22
            Assert.AreEqual(0, r.latePenalty);
            Assert.AreEqual(0, r.damagePenalty);
            Assert.AreEqual(r.pay + r.timeBonus + r.tip, r.total);
            Assert.AreEqual(25, r.xp);                // 10 + 2*5 + 5
        }

        [Test]
        public void LateColdDamaged_LowStars_NoTip_Penalties()
        {
            var r = DeliveryScoring.Score(pay: 60, timeLimit: 200f, timeLeft: -45f, heat: 0.2f, damage: 0.7f, tipRoll: 1f);
            Assert.IsFalse(r.onTime);
            Assert.AreEqual(1, r.stars);              // 5 - 2 (very late) - 2 (cold) - 2 (badly damaged), clamped
            Assert.AreEqual(0, r.tip);
            Assert.AreEqual(0, r.timeBonus);
            Assert.That(r.latePenalty, Is.InRange(15, 30));
            Assert.AreEqual(21, r.damagePenalty);     // 60 * 0.5 * 0.7 = 21
            Assert.GreaterOrEqual(r.total, 0);
        }

        [Test]
        public void SlightlyLate_LosesOneStar()
        {
            var r = DeliveryScoring.Score(pay: 40, timeLimit: 120f, timeLeft: -10f, heat: 0.8f, damage: 0f, tipRoll: 0.5f);
            Assert.AreEqual(4, r.stars);
            Assert.Greater(r.tip, 0, "Four stars still earns a tip");
        }

        [Test]
        public void Total_NeverNegative()
        {
            var r = DeliveryScoring.Score(pay: 10, timeLimit: 60f, timeLeft: -500f, heat: 0f, damage: 1f, tipRoll: 0f);
            Assert.AreEqual(0, r.total);
        }

        [Test]
        public void CrashDamage_ScalesAndIsCapped()
        {
            Assert.AreEqual(0.08f, DeliveryScoring.CrashDamage(1f), 1e-4f);
            Assert.AreEqual(0.25f, DeliveryScoring.CrashDamage(5f), 1e-4f);
            Assert.AreEqual(0.4f, DeliveryScoring.CrashDamage(50f), 1e-4f);
        }
    }

    public class ProgressionRulesTests
    {
        [TestCase(0, 1)]
        [TestCase(99, 1)]
        [TestCase(100, 2)]
        [TestCase(299, 2)]
        [TestCase(300, 3)]
        [TestCase(1000, 5)]
        public void LevelForXp(int xp, int level) => Assert.AreEqual(level, ProgressionRules.LevelForXp(xp));

        [Test]
        public void ProgressToNextLevel_IsFraction()
        {
            Assert.AreEqual(0f, ProgressionRules.ProgressToNextLevel(100), 1e-4f);
            Assert.AreEqual(0.5f, ProgressionRules.ProgressToNextLevel(200), 1e-4f);
        }
    }

    public class SaveSystemTests
    {
        string path;

        [SetUp]
        public void SetUp()
        {
            path = Path.Combine(Application.temporaryCachePath, "editmode_test_save.json");
            SaveSystem.PathOverride = path;
            SaveSystem.Delete();
        }

        [TearDown]
        public void TearDown()
        {
            SaveSystem.Delete();
            SaveSystem.PathOverride = null;
        }

        [Test]
        public void SaveThenLoad_RoundTrips()
        {
            SaveSystem.Save(new SaveData { money = 345, totalXp = 420, deliveries = 17, ratingSum = 70f, ratingCount = 16, shiftNumber = 3, fuel = 0.4f });
            SaveSystem.Save(new SaveData { money = 999, totalXp = 1 }); // overwrite works too
            var data = SaveSystem.Load();
            Assert.AreEqual(999, data.money);
            Assert.AreEqual(1, data.totalXp);
        }

        [Test]
        public void MissingOrCorruptSave_ReturnsNull()
        {
            Assert.IsNull(SaveSystem.Load());
            File.WriteAllText(path, "{ this is not json");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsNull(SaveSystem.Load());
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }
    }
}
