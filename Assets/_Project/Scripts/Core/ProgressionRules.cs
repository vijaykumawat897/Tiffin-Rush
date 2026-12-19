using UnityEngine;

namespace TiffinRush.Core
{
    /// <summary>Rider level maths. Level 2 at 100 XP, 3 at 300, 4 at 600, 5 at 1000 (+100 more each level).</summary>
    public static class ProgressionRules
    {
        /// <summary>Total XP needed to reach a level (level 1 = 0 XP).</summary>
        public static int XpForLevel(int level)
        {
            level = Mathf.Max(1, level);
            return 50 * level * (level - 1);
        }

        public static int LevelForXp(int totalXp)
        {
            int level = 1;
            while (XpForLevel(level + 1) <= totalXp) level++;
            return level;
        }

        /// <summary>0..1 progress from the current level to the next.</summary>
        public static float ProgressToNextLevel(int totalXp)
        {
            int level = LevelForXp(totalXp);
            int from = XpForLevel(level), to = XpForLevel(level + 1);
            return Mathf.Clamp01((totalXp - from) / (float)(to - from));
        }
    }
}
