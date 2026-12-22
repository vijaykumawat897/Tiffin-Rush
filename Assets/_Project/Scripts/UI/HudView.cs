using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Riding HUD: wallet, level and rating (top-left), shift clock, minimap (top-right), speed,
    /// fuel and scooter condition (bottom-right), prompts and toasts (bottom-centre), the controls
    /// panel (F1) and a small order card (bottom-left) that sums up the phone while it is away.
    /// </summary>
    public class HudView
    {
        public readonly UIScreen Screen;
        /// <summary>Set by GameUI: the order card hides while the phone is open.</summary>
        public System.Func<bool> PhoneOpen;
        const float CardWidth = 380f;

        readonly ScooterController scooter;
        readonly ScooterFuel fuel;

        TextMeshProUGUI money, level, rating, shiftLine, clock, clockTag;
        UIBar xpBar;

        RectTransform orderCard;
        TextMeshProUGUI orderStep, orderTimer, orderPlace, orderInfo, pillText;
        GameObject activeGroup, pillGroup, foodGroup;
        UIBar heatBar, conditionBar;
        TextMeshProUGUI heatValue, conditionValue;

        TextMeshProUGUI speed, fuelValue, fuelWarning;
        // Scooter condition: a little scooter in the tier's colour beside the label.
        RectTransform conditionIcon;
        readonly List<Image> conditionIconParts = new List<Image>();
        UIBar fuelBar;
        TextMeshProUGUI fuelLabel, fuelOut;
        Image fuelBlink;
        // Low-fuel blinking: a few blinks at 20% and 15%, nonstop under 10%, harder under 5%.
        float lastFuel01 = 1f, blinkUntil;

        Image promptBack;
        TextMeshProUGUI promptText;
        UIScreen toast;
        TextMeshProUGUI toastText;
        int lastMessageId = -1;

        UIScreen help;
        float helpHideAt;

        public HudView(RectTransform parent, Minimap minimap, float helpAutoHideSeconds)
        {
            scooter = Object.FindFirstObjectByType<ScooterController>();
            fuel = scooter ? scooter.GetComponent<ScooterFuel>() : null;

            var root = UIFactory.Rect(parent, "HUD").Stretch();
            root.gameObject.AddComponent<CanvasGroup>();
            Screen = root.gameObject.AddComponent<UIScreen>();

            BuildStats(root);
            BuildOrderCard(root);
            BuildSpeedAndFuel(root);
            BuildPromptAndToast(root);
            BuildHelp(root);
            if (minimap) minimap.BuildView(root);

            helpHideAt = Time.unscaledTime + helpAutoHideSeconds;
        }

        // ------------------------------------------------------------ build

        void BuildStats(RectTransform root)
        {
            var card = UIFactory.Panel(root, "Stats", UIPalette.Panel).rectTransform
                .Place(UIFactory.TopLeft, new Vector2(24f, -24f), new Vector2(330f, 160f));
            money = UIFactory.Text(card, "Money", "", 38f, UIPalette.Text, bold: true);
            money.rectTransform.TopStrip(10f, 46f, 20f, 20f);
            level = UIFactory.Text(card, "Level", "", 22f, UIPalette.Text, bold: true);
            level.rectTransform.Place(UIFactory.TopLeft, new Vector2(20f, -60f), new Vector2(110f, 30f));
            xpBar = UIFactory.Bar(card, "XP", UIPalette.Blue);
            xpBar.Root.Place(UIFactory.TopLeft, new Vector2(130f, -69f), new Vector2(180f, 12f));
            rating = UIFactory.Text(card, "Rating", "", 21f, UIPalette.Text);
            rating.rectTransform.TopStrip(90f, 28f, 20f, 20f);
            shiftLine = UIFactory.Text(card, "Shift", "", 18f, UIPalette.TextDim);
            shiftLine.rectTransform.TopStrip(120f, 26f, 20f, 20f);

            var clockCard = UIFactory.Panel(root, "Clock", UIPalette.Panel).rectTransform
                .Place(UIFactory.TopLeft, new Vector2(24f, -194f), new Vector2(330f, 58f));
            clock = UIFactory.Text(clockCard, "Time", "", 28f, UIPalette.Text, bold: true);
            clock.rectTransform.Stretch(20f, 0f, 150f, 0f);
            clockTag = UIFactory.Text(clockCard, "Tag", "", 15f, UIPalette.TextDim, TextAlignmentOptions.Right, true);
            clockTag.rectTransform.Stretch(176f, 0f, 16f, 0f);
            clockTag.enableAutoSizing = true; // long rush names shrink instead of running into the time
            clockTag.fontSizeMin = 11f;
            clockTag.fontSizeMax = 15f;
        }

        void BuildOrderCard(RectTransform root)
        {
            // Bottom-left, just above the "Tab Phone" hint, where the phone slides up.
            orderCard = UIFactory.Panel(root, "Order Card", UIPalette.Panel).rectTransform
                .Place(UIFactory.BottomLeft, new Vector2(24f, 88f), new Vector2(CardWidth, 196f));

            pillGroup = UIFactory.Rect(orderCard, "Pill").Stretch().gameObject;
            pillText = UIFactory.Text(pillGroup.transform, "Text", "", 22f, UIPalette.Text, TextAlignmentOptions.Center);
            pillText.rectTransform.Stretch(16f, 0f, 16f, 0f);

            var active = UIFactory.Rect(orderCard, "Active").Stretch();
            activeGroup = active.gameObject;
            orderStep = UIFactory.Text(active, "Step", "", 24f, UIPalette.Orange, bold: true);
            orderStep.rectTransform.TopStrip(12f, 34f, 20f, 160f);
            orderTimer = UIFactory.Text(active, "Timer", "", 30f, UIPalette.Text, TextAlignmentOptions.Right, true);
            orderTimer.rectTransform.TopStrip(10f, 38f, 160f, 20f);
            orderPlace = UIFactory.Text(active, "Place", "", 24f, UIPalette.Text);
            orderPlace.rectTransform.TopStrip(50f, 32f, 20f, 20f);
            orderInfo = UIFactory.Text(active, "Info", "", 19f, UIPalette.TextDim);
            orderInfo.rectTransform.TopStrip(84f, 28f, 20f, 20f);

            var food = UIFactory.Rect(active, "Food").TopStrip(122f, 64f);
            foodGroup = food.gameObject;
            heatBar = MeterRow(food, "Heat", 0f, out heatValue);
            conditionBar = MeterRow(food, "Condition", 30f, out conditionValue);
        }

        static UIBar MeterRow(RectTransform parent, string name, float top, out TextMeshProUGUI value)
        {
            var label = UIFactory.Text(parent, name, name, 18f, UIPalette.TextDim);
            label.rectTransform.Place(UIFactory.TopLeft, new Vector2(20f, -top), new Vector2(100f, 26f));
            var bar = UIFactory.Bar(parent, name + " Bar", UIPalette.Green);
            bar.Root.Place(UIFactory.TopLeft, new Vector2(120f, -top - 7f), new Vector2(CardWidth - 200f, 13f));
            value = UIFactory.Text(parent, name + " Value", "", 18f, UIPalette.Text, TextAlignmentOptions.Right);
            value.rectTransform.Place(UIFactory.TopLeft, new Vector2(CardWidth - 74f, -top), new Vector2(54f, 26f));
            return bar;
        }

        void BuildSpeedAndFuel(RectTransform root)
        {
            var speedCard = UIFactory.Panel(root, "Speed", UIPalette.Panel).rectTransform
                .Place(UIFactory.BottomRight, new Vector2(-24f, 24f), new Vector2(240f, 116f));
            speed = UIFactory.Text(speedCard, "Value", "0", 76f, UIPalette.Text, TextAlignmentOptions.Right, true);
            speed.rectTransform.Stretch(10f, 0f, 92f, 8f);
            var unit = UIFactory.Text(speedCard, "Unit", "km/h", 20f, UIPalette.TextDim, TextAlignmentOptions.BottomLeft);
            unit.rectTransform.Stretch(156f, 0f, 10f, 26f);

            // Same width as the speed card: "Fuel   62% · 7.4 km" over a full-width bar.
            var fuelCard = UIFactory.Panel(root, "Fuel", UIPalette.Panel).rectTransform
                .Place(UIFactory.BottomRight, new Vector2(-24f, 150f), new Vector2(240f, 66f));
            fuelBlink = UIFactory.Panel(fuelCard, "Blink", UIPalette.Red);
            fuelBlink.rectTransform.Stretch();
            fuelBlink.raycastTarget = false;
            fuelBlink.color = Color.clear;
            fuelOut = UIFactory.Text(fuelCard, "Out", "OUT OF FUEL", 24f, UIPalette.Red, TextAlignmentOptions.Center, true);
            fuelOut.rectTransform.Stretch();
            fuelOut.gameObject.SetActive(false);
            fuelLabel = UIFactory.Text(fuelCard, "Label", "Fuel", 20f, UIPalette.Text, bold: true);
            fuelLabel.rectTransform.TopStrip(8f, 28f, 14f, 120f);
            fuelValue = UIFactory.Text(fuelCard, "Value", "", 18f, UIPalette.Text, TextAlignmentOptions.Right);
            fuelValue.rectTransform.TopStrip(8f, 28f, 66f, 14f);
            fuelBar = UIFactory.Bar(fuelCard, "Bar", UIPalette.Green);
            fuelBar.Root.TopStrip(42f, 12f, 14f, 14f);

            // One line above the fuel card: the scooter's condition.
            fuelWarning = UIFactory.Text(root, "Fuel Warning", "", 21f, UIPalette.Red, TextAlignmentOptions.Right, true);
            fuelWarning.rectTransform.Place(UIFactory.BottomRight, new Vector2(-84f, 222f), new Vector2(620f, 34f));
            conditionIcon = UIFactory.Rect(root, "Condition Icon").Place(UIFactory.BottomRight, new Vector2(-28f, 224f), new Vector2(48f, 30f));
            void IconPart(string name, Vector2 at, Vector2 size, bool round)
            {
                var img = UIFactory.Solid(conditionIcon, name, UIPalette.Green);
                if (round) img.sprite = UIFactory.Circle;
                img.rectTransform.Place(UIFactory.Center, at, size);
                img.raycastTarget = false;
                conditionIconParts.Add(img);
            }
            IconPart("Wheel Back", new Vector2(-14f, -8f), new Vector2(13f, 13f), true);
            IconPart("Wheel Front", new Vector2(15f, -8f), new Vector2(13f, 13f), true);
            IconPart("Deck", new Vector2(-2f, -3f), new Vector2(30f, 6f), false);
            IconPart("Seat", new Vector2(-10f, 5f), new Vector2(16f, 5f), false);
            IconPart("Shield", new Vector2(11f, 2f), new Vector2(5f, 16f), false);
            IconPart("Bars", new Vector2(13f, 11f), new Vector2(10f, 3f), false);
            conditionIcon.gameObject.SetActive(false);
            fuelWarning.outlineWidth = 0.2f;
            fuelWarning.outlineColor = Color.black;
        }

        void BuildPromptAndToast(RectTransform root)
        {
            promptBack = UIFactory.Panel(root, "Prompt", UIPalette.Panel);
            promptBack.rectTransform.Place(UIFactory.BottomCenter, new Vector2(0f, 150f), new Vector2(680f, 60f));
            promptText = UIFactory.Text(promptBack.transform, "Text", "", 28f, UIPalette.Yellow, TextAlignmentOptions.Center, true);
            promptText.rectTransform.Stretch(16f, 0f, 16f, 0f);

            var toastBack = UIFactory.Panel(root, "Toast", UIPalette.Panel);
            toastBack.rectTransform.Place(UIFactory.BottomCenter, new Vector2(0f, 40f), new Vector2(860f, 74f));
            toastBack.gameObject.AddComponent<CanvasGroup>();
            toast = toastBack.gameObject.AddComponent<UIScreen>();
            toast.fadeSpeed = 4f;
            toastText = UIFactory.Text(toastBack.transform, "Text", "", 23f, UIPalette.Text, TextAlignmentOptions.Center);
            toastText.textWrappingMode = TextWrappingModes.Normal;
            toastText.rectTransform.Stretch(20f, 6f, 20f, 6f);
            toast.SetImmediate(false);
        }

        void BuildHelp(RectTransform root)
        {
            var panel = UIFactory.Panel(root, "Controls", UIPalette.Panel);
            panel.rectTransform.Place(UIFactory.TopRight, new Vector2(-24f, -396f), new Vector2(360f, 416f)); // ends above the scooter condition line
            panel.gameObject.AddComponent<CanvasGroup>();
            help = panel.gameObject.AddComponent<UIScreen>();

            var title = UIFactory.Text(panel.transform, "Title", "Controls", 24f, UIPalette.Text, bold: true);
            title.rectTransform.TopStrip(12f, 32f, 18f, 18f);
            string[,] lines =
            {
                { "W / S", "Throttle / brake" },
                { "A / D", "Steer" },
                { "Space", "Handbrake" },
                { "E", "Pick up / deliver / fuel" },
                { "Q", "Decline order (phone open)" },
                { "Tab", "Phone: accept with E" },
                { "M", "City map" },
                { "H", "Horn" },
                { "R", "Reset scooter" },
                { "Esc", "Pause" },
                { "F1", "Show / hide this panel" }
            };
            for (int i = 0; i < lines.GetLength(0); i++)
            {
                var key = UIFactory.Text(panel.transform, "Key", lines[i, 0], 18f, UIPalette.Yellow, bold: true);
                key.rectTransform.TopStrip(50f + i * 32f, 30f, 18f, 260f);
                var what = UIFactory.Text(panel.transform, "Action", lines[i, 1], 18f, UIPalette.Text);
                what.rectTransform.TopStrip(50f + i * 32f, 30f, 96f, 12f);
            }
        }

        // ------------------------------------------------------------ update

        public void Tick()
        {
            if (GameInput.HelpPressed) { help.Show(!help.Visible); helpHideAt = float.MaxValue; }
            if (help.Visible && Time.unscaledTime > helpHideAt) help.Show(false);

            UpdateStats();
            UpdateOrderCard();
            UpdateSpeedAndFuel();
            UpdatePromptAndToast();
        }

        void UpdateStats()
        {
            var profile = RiderProfile.Instance;
            if (profile)
            {
                money.text = UIFormat.Money(profile.Money);
                level.text = $"Level {profile.Level}";
                xpBar.Set(profile.LevelProgress);
                rating.text = profile.RatingCount > 0
                    ? $"Rating  <b>{profile.AverageRating:0.0}</b> / 5  <color=#A8AFBD>({profile.RatingCount})</color>"
                    : "Rating  -";
                shiftLine.text = $"Shift {profile.ShiftNumber}  \u00B7  {profile.Deliveries} deliveries";
            }

            var shift = ShiftManager.Instance;
            if (shift)
            {
                clock.text = shift.ClockText;
                if (shift.IsRush) { clockTag.text = $"{shift.RushName} x{shift.rushPayMultiplier:0.#}"; clockTag.color = UIPalette.Orange; }
                else if (shift.ClockFinished) { clockTag.text = "SHIFT OVER"; clockTag.color = UIPalette.Red; }
                else { clockTag.text = $"ends {ShiftManager.FormatHour(shift.endHour)}"; clockTag.color = UIPalette.TextDim; }
            }
        }

        void UpdateOrderCard()
        {
            var deliveries = DeliveryManager.Instance;
            bool phoneOpen = PhoneOpen != null && PhoneOpen();
            orderCard.gameObject.SetActive(deliveries && !phoneOpen);
            if (!deliveries || phoneOpen) return;

            var shift = ShiftManager.Instance;
            var state = deliveries.CurrentState;
            bool active = deliveries.HasOrder;
            activeGroup.SetActive(active);
            pillGroup.SetActive(!active);

            if (!active)
            {
                orderCard.sizeDelta = new Vector2(CardWidth, 56f);
                if (state == DeliveryManager.State.OrderOffered)
                    pillText.text = UIFormat.Colored("NEW ORDER", UIPalette.Yellow) + "   " +
                                    UIFormat.Colored("Tab", UIPalette.Yellow) + " to open your phone";
                else if (shift && shift.GoingHome)
                    pillText.text = "Shift over - ride home";
                else
                    pillText.text = shift && !shift.AcceptingOrders ? "Shift over - no more orders" : "Waiting for orders...";
                return;
            }

            var order = deliveries.CurrentOrder;
            bool pickup = state == DeliveryManager.State.GoingToRestaurant;
            orderCard.sizeDelta = new Vector2(CardWidth, pickup ? 122f : 196f);
            foodGroup.SetActive(!pickup);

            orderStep.text = pickup ? "PICK UP" : "DELIVER";
            orderStep.color = pickup ? UIPalette.Orange : UIPalette.Green;
            float t = deliveries.TimeLeft;
            orderTimer.text = t >= 0f ? UIFormat.Timer(t) : $"LATE {UIFormat.Timer(-t)}";
            orderTimer.color = t < 20f ? UIPalette.Red : UIPalette.Text;
            orderPlace.text = (pickup ? order.restaurant : order.customer).displayName;
            orderInfo.text = $"{UIFormat.Distance(Routing.GpsNavigator.DistanceOr(deliveries.DistanceToTarget))} away     Pay {UIFormat.Money(order.pay)}";
            orderPlace.enableAutoSizing = true;
            orderPlace.fontSizeMin = 18f;
            orderPlace.fontSizeMax = 24f;

            if (!pickup)
            {
                float heat = deliveries.FoodHeat, condition = 1f - deliveries.FoodDamage;
                heatBar.Set(heat, UIPalette.HeatColor(heat));
                heatValue.text = heat < 0.25f ? "cold" : heat < 0.5f ? "warm" : "hot";
                conditionBar.Set(condition, UIPalette.ConditionColor(condition));
                conditionValue.text = $"{condition * 100f:0}%";
            }
        }

        void UpdateSpeedAndFuel()
        {
            if (scooter) speed.text = $"{scooter.SpeedKmh:0}";
            if (!fuel) return;
            Color c = fuel.IsEmpty ? UIPalette.Red : fuel.IsLow ? UIPalette.Orange : UIPalette.Green;
            fuelBar.Set(fuel.Fuel01, c);
            fuelValue.text = $"{fuel.Fuel01 * 100f:0}% · {fuel.RangeLeftKm:0.0} km";
            fuelLabel.text = fuel.EnergyName;
            UpdateFuelBlink();
            var profile = RiderProfile.Instance;
            if (profile && profile.Condition < 0.995f)
            {
                var tier = UpgradeCatalog.TierOf(profile.Condition);
                Color tc = UIPalette.ScooterTierColor(tier);
                // Critical and wrecked flash so they catch the eye mid-ride.
                if (tier >= ConditionTier.Critical) tc.a = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
                fuelWarning.text = tier == ConditionTier.Critical ? $"CRITICAL · {profile.Condition * 100f:0}%"
                    : tier == ConditionTier.Wrecked ? "WRECKED · engine dead"
                    : $"{UpgradeCatalog.TierLabel(tier)} · {profile.Condition * 100f:0}%";
                fuelWarning.color = tc;
                conditionIcon.gameObject.SetActive(true);
                foreach (var part in conditionIconParts) part.color = tc;
            }
            else
            {
                fuelWarning.text = "";
                conditionIcon.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Low fuel shows on the card itself: 3 blinks when it drops under 20%, 3 more under 15%,
        /// nonstop under 10%, faster (but softer) under 5%. Empty: the card just says OUT OF FUEL.
        /// </summary>
        void UpdateFuelBlink()
        {
            float f = fuel.Fuel01, now = Time.unscaledTime;
            const float Period = 0.85f;
            if ((lastFuel01 >= 0.20f && f < 0.20f) || (lastFuel01 >= 0.15f && f < 0.15f)) blinkUntil = now + 3f * Period;
            lastFuel01 = f;

            bool empty = fuel.IsEmpty;
            fuelOut.gameObject.SetActive(empty);
            fuelOut.text = fuel.IsElectric ? "OUT OF CHARGE" : "OUT OF FUEL";
            fuelLabel.gameObject.SetActive(!empty);
            fuelValue.gameObject.SetActive(!empty);
            fuelBar.Root.gameObject.SetActive(!empty);

            float strength = 0f, period = Period;
            if (empty) strength = 0f;
            else if (f < 0.05f) { strength = 0.55f; period = 0.55f; }
            else if (f < 0.10f || now < blinkUntil) strength = 0.68f;
            float wave = strength > 0f ? Mathf.Clamp01(Mathf.Sin(now / period * Mathf.PI * 2f) * 0.5f + 0.5f) : 0f;
            var c = UIPalette.Red;
            c.a = strength * wave;
            fuelBlink.color = c;
        }

        void UpdatePromptAndToast()
        {
            var deliveries = DeliveryManager.Instance;
            string p = null;
            if (deliveries && deliveries.CurrentState != DeliveryManager.State.OrderOffered) p = deliveries.Prompt;
            if (string.IsNullOrEmpty(p))
            {
                foreach (var station in FuelStation.All)
                {
                    if (station.Prompt == null) continue;
                    p = station.Prompt;
                    break;
                }
                if (string.IsNullOrEmpty(p) && GarageZone.Instance) p = GarageZone.Instance.Prompt;
                if (string.IsNullOrEmpty(p) && HomeZone.Instance) p = HomeZone.Instance.Prompt;
                if (string.IsNullOrEmpty(p) && ScooterCondition.Instance) p = ScooterCondition.Instance.Prompt;
            }
            promptBack.gameObject.SetActive(!string.IsNullOrEmpty(p));
            promptText.text = p;

            if (!deliveries) return;
            if (deliveries.HasMessage)
            {
                if (deliveries.MessageId != lastMessageId)
                {
                    lastMessageId = deliveries.MessageId;
                    toastText.text = deliveries.Message;
                }
                if (!toast.Visible) toast.Show(true);
            }
            else if (toast.Visible) toast.Show(false);
        }
    }
}
