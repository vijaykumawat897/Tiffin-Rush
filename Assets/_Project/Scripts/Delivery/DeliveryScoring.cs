using UnityEngine;

namespace TiffinRush.Delivery
{
    public struct DeliveryResult
    {
        public bool onTime;
        public float lateSeconds;
        public int pay;
        public int timeBonus;
        public int tip;
        public int latePenalty;
        public int damagePenalty;
        public int stars;
        public int xp;
        public int total;
    }

    /// <summary>
    /// Pure rules for paying and rating a delivery. No Unity objects, so it is easy to
    /// unit-test and to rebalance.
    /// </summary>
    public static class DeliveryScoring
    {
        /// <param name="pay">Order pay, already including any rush-hour bonus.</param>
        /// <param name="timeLimit">Seconds allowed for the whole order.</param>
        /// <param name="timeLeft">Seconds left on arrival (negative = late).</param>
        /// <param name="heat">Food heat, 1 = fresh from the kitchen, 0 = cold.</param>
        /// <param name="damage">Food damage, 0 = perfect, 1 = ruined.</param>
        /// <param name="tipRoll">Random 0..1 that sets how generous the customer is.</param>
        public static DeliveryResult Score(int pay, float timeLimit, float timeLeft, float heat, float damage, float tipRoll)
        {
            heat = Mathf.Clamp01(heat);
            damage = Mathf.Clamp01(damage);
            var r = new DeliveryResult { pay = pay, onTime = timeLeft >= 0f, lateSeconds = Mathf.Max(0f, -timeLeft) };

            r.timeBonus = r.onTime && timeLimit > 0f ? Mathf.RoundToInt(pay * 0.3f * timeLeft / timeLimit) : 0;
            // Late: lose 25% of the pay, rising to 50% when a minute or more late.
            r.latePenalty = r.onTime ? 0 : Mathf.RoundToInt(pay * (0.25f + 0.25f * Mathf.Clamp01(r.lateSeconds / 60f)));
            r.damagePenalty = Mathf.RoundToInt(pay * 0.5f * damage);

            int stars = 5;
            if (!r.onTime) stars -= r.lateSeconds > 30f ? 2 : 1;
            if (heat < 0.5f) stars--;
            if (heat < 0.25f) stars--;
            if (damage >= 0.3f) stars--;
            if (damage >= 0.6f) stars--;
            r.stars = Mathf.Clamp(stars, 1, 5);

            r.tip = r.stars >= 4 ? Mathf.RoundToInt(Mathf.Lerp(5f, 25f, Mathf.Clamp01(tipRoll)) * heat) : 0;
            r.total = Mathf.Max(0, pay + r.timeBonus + r.tip - r.latePenalty - r.damagePenalty);
            r.xp = 10 + 2 * r.stars + (r.onTime ? 5 : 0);
            return r;
        }

        /// <summary>Damage added to the food by a crash at this impact speed (m/s).</summary>
        public static float CrashDamage(float impactSpeed) => Mathf.Clamp(impactSpeed / 20f, 0.08f, 0.4f);
    }
}
