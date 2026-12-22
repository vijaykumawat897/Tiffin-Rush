using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TiffinRush.UI
{
    /// <summary>Shared colours for every screen, so the look stays consistent.</summary>
    public static class UIPalette
    {
        public static readonly Color Brand = new Color(0.93f, 0.33f, 0.16f);       // delivery-app orange-red
        public static readonly Color Panel = new Color(0.06f, 0.07f, 0.09f, 0.82f);
        public static readonly Color PanelSolid = new Color(0.09f, 0.10f, 0.13f, 0.98f);
        public static readonly Color Dim = new Color(0f, 0f, 0f, 0.6f);
        public static readonly Color Card = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color Text = new Color(0.96f, 0.96f, 0.96f);
        public static readonly Color TextDim = new Color(0.66f, 0.69f, 0.74f);
        public static readonly Color Orange = new Color(1f, 0.6f, 0.24f);
        public static readonly Color Green = new Color(0.44f, 0.88f, 0.54f);
        public static readonly Color Red = new Color(1f, 0.42f, 0.42f);
        public static readonly Color Yellow = new Color(1f, 0.83f, 0.3f);
        public static readonly Color Blue = new Color(0.45f, 0.7f, 1f);
        public static readonly Color BarBack = new Color(0f, 0f, 0f, 0.55f);
        public static readonly Color Button = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color ButtonHover = new Color(1f, 1f, 1f, 0.22f);

        public static Color HeatColor(float heat) => heat < 0.25f ? Blue : heat < 0.5f ? Yellow : Orange;
        public static Color ConditionColor(float c) => c < 0.4f ? Red : c < 0.7f ? Yellow : Green;
        /// <summary>Scooter condition tiers: green while scratched, yellow battered, orange heavily damaged, red after.</summary>
        public static Color ScooterTierColor(TiffinRush.Core.ConditionTier tier) =>
            tier <= TiffinRush.Core.ConditionTier.Scratched ? Green : tier == TiffinRush.Core.ConditionTier.Battered ? Yellow :
            tier == TiffinRush.Core.ConditionTier.HeavilyDamaged ? Orange : Red;
    }

    public static class UIFormat
    {
        static bool? hasRupeeGlyph;

        /// <summary>₹ amount, or "Rs" if the font has no rupee sign.</summary>
        public static string Money(int amount)
        {
            if (hasRupeeGlyph == null)
            {
                var font = TMP_Settings.defaultFontAsset;
                hasRupeeGlyph = font && font.HasCharacter('\u20B9', true, true);
            }
            string sign = amount < 0 ? "-" : "";
            return sign + (hasRupeeGlyph.Value ? "\u20B9" : "Rs ") + Mathf.Abs(amount);
        }

        public static string Timer(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        public static string Distance(float metres) =>
            metres >= 1000f ? $"{metres / 1000f:0.0} km" : $"{metres:0} m";

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static string Colored(string text, Color c) => $"<color={Hex(c)}>{text}</color>";
    }

    /// <summary>A horizontal bar: dark background with a fill stretched by anchors.</summary>
    public class UIBar
    {
        public RectTransform Root;
        public Image Fill;

        public void Set(float value)
        {
            Fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        public void Set(float value, Color color)
        {
            Set(value);
            Fill.color = color;
        }
    }
}
