using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// The garage screen: buy upgrades, paint the scooter, repair it, and buy or switch to
    /// the electric scooter. Every purchase saves at once.
    /// </summary>
    public class GarageView
    {
        public readonly UIScreen Screen;
        public Selectable FirstButton => rows[0].buy;

        const float CardW = 1480f, CardH = 860f;
        const float LeftW = 860f;     // upgrades column, from x = 40
        const float RightX = 940f;    // scooter column

        class Row
        {
            public UpgradeId id;
            public TextMeshProUGUI name, detail;
            public Image[] pips;
            public Button buy;
        }

        class Stat
        {
            public TextMeshProUGUI value;
            public UIBar bar;
        }

        readonly Row[] rows;
        readonly Button[] swatches;
        readonly Image[] swatchFrames;
        readonly TextMeshProUGUI[] swatchTags;
        readonly TextMeshProUGUI title, wallet, status, paintName, vehicleName;
        readonly Stat topSpeed, accel, braking, heat, crash, range;
        readonly UIBar conditionBar;
        readonly TextMeshProUGUI conditionValue;
        readonly Button repairButton, petrolButton, electricButton, backButton;
        float statusUntil;

        public GarageView(RectTransform parent)
        {
            Screen = MenuParts.Overlay(parent, "Garage", UIPalette.Dim, out var root);
            var card = MenuParts.Card(root, new Vector2(CardW, CardH));

            // Header
            var stripe = UIFactory.Solid(card, "Stripe", UIPalette.Brand).rectTransform;
            stripe.TopStrip(0f, 6f, 30f, 30f);
            title = UIFactory.Text(card, "Title", "", 44f, UIPalette.Text, bold: true);
            title.rectTransform.TopStrip(26f, 56f, 40f, 700f);
            var sub = UIFactory.Text(card, "Sub", "Upgrades last forever. Everything saves straight away.", 20f, UIPalette.TextDim);
            sub.rectTransform.TopStrip(82f, 28f, 42f, 700f);
            wallet = UIFactory.Text(card, "Wallet", "", 34f, UIPalette.Yellow, TextAlignmentOptions.Right, true);
            wallet.rectTransform.TopStrip(30f, 48f, 800f, 40f);
            status = UIFactory.Text(card, "Status", "", 21f, UIPalette.Green, TextAlignmentOptions.Right);
            status.rectTransform.TopStrip(82f, 28f, 700f, 40f);

            // Upgrades
            Section(card, "Upgrades", 126f, 40f);
            rows = new Row[UpgradeCatalog.Count];
            for (int i = 0; i < rows.Length; i++) rows[i] = BuildRow(card, UpgradeCatalog.All[i].id, 162f + i * 96f);

            // Paint
            float paintTop = 162f + rows.Length * 96f + 14f;
            Section(card, "Paint", paintTop, 40f);
            paintName = UIFactory.Text(card, "Paint Name", "", 20f, UIPalette.TextDim);
            paintName.rectTransform.TopStrip(paintTop + 2f, 28f, 130f, CardW - 40f - LeftW);
            int n = UpgradeCatalog.Paints.Length;
            swatches = new Button[n];
            swatchFrames = new Image[n];
            swatchTags = new TextMeshProUGUI[n];
            for (int i = 0; i < n; i++)
            {
                int index = i;
                float x = 40f + i * 82f;
                swatchFrames[i] = UIFactory.Panel(card, "Swatch Frame", Color.white, UIFactory.RoundedSmall);
                swatchFrames[i].rectTransform.Place(UIFactory.TopLeft, new Vector2(x - 5f, -(paintTop + 35f)), new Vector2(72f, 72f));
                var img = UIFactory.Panel(card, "Swatch", Color.white, UIFactory.RoundedSmall);
                img.raycastTarget = true;
                img.rectTransform.Place(UIFactory.TopLeft, new Vector2(x, -(paintTop + 40f)), new Vector2(62f, 62f));
                var b = img.gameObject.AddComponent<Button>();
                var colors = b.colors;
                Color paint = UpgradeCatalog.Paints[i].color;
                colors.normalColor = paint;
                colors.highlightedColor = Color.Lerp(paint, Color.white, 0.35f);
                colors.selectedColor = colors.highlightedColor;
                colors.pressedColor = Color.Lerp(paint, Color.black, 0.25f);
                b.colors = colors;
                b.onClick.AddListener(() => OnPaint(index));
                swatches[i] = b;
                swatchTags[i] = UIFactory.Text(card, "Swatch Tag", "", 16f, UIPalette.TextDim, TextAlignmentOptions.Center);
                swatchTags[i].rectTransform.Place(UIFactory.TopLeft, new Vector2(x - 9f, -(paintTop + 110f)), new Vector2(80f, 22f));
            }

            // Scooter panel
            var panel = UIFactory.Panel(card, "Scooter", UIPalette.Card).rectTransform;
            panel.TopStrip(126f, 556f, RightX, 40f);
            var head = UIFactory.Text(panel, "Head", "YOUR SCOOTER", 18f, UIPalette.TextDim, bold: true);
            head.rectTransform.TopStrip(18f, 24f, 24f, 24f);
            vehicleName = UIFactory.Text(panel, "Vehicle", "", 32f, UIPalette.Text, bold: true);
            vehicleName.rectTransform.TopStrip(42f, 42f, 24f, 24f);
            topSpeed = StatRow(panel, "Top speed", 100f);
            accel = StatRow(panel, "Acceleration", 152f);
            braking = StatRow(panel, "Braking and grip", 204f);
            heat = StatRow(panel, "Keeps food hot", 256f);
            crash = StatRow(panel, "Crash protection", 308f);
            range = StatRow(panel, "Range", 360f);

            var condLabel = UIFactory.Text(panel, "Condition", "Condition", 22f, UIPalette.Text, bold: true);
            condLabel.rectTransform.TopStrip(428f, 30f, 24f, 200f);
            conditionValue = UIFactory.Text(panel, "Condition Value", "", 22f, UIPalette.Text, TextAlignmentOptions.Right, true);
            conditionValue.rectTransform.TopStrip(428f, 30f, 200f, 24f);
            conditionBar = UIFactory.Bar(panel, "Condition Bar", UIPalette.Green);
            conditionBar.Root.TopStrip(464f, 12f, 24f, 24f);
            repairButton = UIFactory.Button(panel, "Repair", OnRepair, 22f);
            repairButton.GetComponent<RectTransform>().TopStrip(488f, 50f, 24f, 24f);

            // Vehicle choice
            var vehicleLabel = UIFactory.Text(card, "Vehicle Label", "RIDE", 18f, UIPalette.TextDim, bold: true);
            vehicleLabel.rectTransform.TopStrip(692f, 22f, RightX + 4f, 40f);
            petrolButton = UIFactory.Button(card, UpgradeCatalog.PetrolName, () => OnVehicle(false), 20f);
            petrolButton.GetComponent<RectTransform>().Place(UIFactory.TopLeft, new Vector2(RightX, -716f), new Vector2(240f, 52f));
            electricButton = UIFactory.Button(card, UpgradeCatalog.ElectricName, () => OnVehicle(true), 20f);
            electricButton.GetComponent<RectTransform>().Place(UIFactory.TopLeft, new Vector2(RightX + 256f, -716f), new Vector2(244f, 52f));

            backButton = UIFactory.Button(card, "Back to the road  (Esc)", () => GameFlow.Instance?.CloseGarage(), 24f, true);
            backButton.GetComponent<RectTransform>().Place(UIFactory.BottomRight, new Vector2(-40f, 24f), new Vector2(500f, 60f));
        }

        static void Section(RectTransform card, string text, float top, float left)
        {
            var t = UIFactory.Text(card, text, text.ToUpperInvariant(), 18f, UIPalette.TextDim, bold: true);
            t.rectTransform.TopStrip(top, 28f, left, CardW - left - LeftW);
        }

        Row BuildRow(RectTransform card, UpgradeId id, float top)
        {
            var row = new Row { id = id };
            var back = UIFactory.Panel(card, "Row " + id, UIPalette.Card, UIFactory.RoundedSmall).rectTransform;
            back.TopStrip(top, 88f, 40f, CardW - 40f - LeftW);
            row.name = UIFactory.Text(back, "Name", UpgradeCatalog.Get(id).name, 25f, UIPalette.Text, bold: true);
            row.name.rectTransform.TopStrip(12f, 32f, 20f, 340f);
            row.detail = UIFactory.Text(back, "Detail", "", 18f, UIPalette.TextDim);
            row.detail.rectTransform.TopStrip(48f, 26f, 20f, 244f);

            int max = UpgradeCatalog.Get(id).MaxLevel;
            row.pips = new Image[max];
            for (int i = 0; i < max; i++)
            {
                row.pips[i] = UIFactory.Panel(back, "Pip", UIPalette.BarBack, UIFactory.RoundedSmall);
                row.pips[i].rectTransform.Place(UIFactory.TopRight, new Vector2(-(246f + (max - 1 - i) * 30f), -23f), new Vector2(24f, 12f));
            }

            row.buy = UIFactory.Button(back, "Buy", () => OnBuy(id), 21f);
            row.buy.GetComponent<RectTransform>().Place(UIFactory.TopRight, new Vector2(-14f, -14f), new Vector2(216f, 60f));
            return row;
        }

        static Stat StatRow(RectTransform panel, string label, float top)
        {
            var l = UIFactory.Text(panel, label, label, 20f, UIPalette.TextDim);
            l.rectTransform.TopStrip(top, 26f, 24f, 220f);
            var stat = new Stat
            {
                value = UIFactory.Text(panel, label + " Value", "", 20f, UIPalette.Text, TextAlignmentOptions.Right, true),
                bar = UIFactory.Bar(panel, label + " Bar", UIPalette.Blue)
            };
            stat.value.rectTransform.TopStrip(top, 26f, 220f, 24f);
            stat.bar.Root.TopStrip(top + 30f, 8f, 24f, 24f);
            return stat;
        }

        // ------------------------------------------------------------------ Actions

        void OnBuy(UpgradeId id)
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            var def = UpgradeCatalog.Get(id);
            int level = p.UpgradeLevel(id);
            switch (p.CheckUpgrade(id))
            {
                case BuyCheck.Ok:
                    string effect = def.tiers[level].effect;
                    if (p.TryBuyUpgrade(id)) Say($"Fitted: {def.name} - {effect}", UIPalette.Green);
                    break;
                case BuyCheck.NeedsLevel:
                    Say($"{def.name} needs rider level {def.tiers[level].minLevel}.", UIPalette.Orange);
                    break;
                case BuyCheck.NotEnoughMoney:
                    Say($"Not enough money for {def.name}.", UIPalette.Red);
                    break;
            }
            Refresh();
        }

        void OnPaint(int index)
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            bool owned = p.OwnsPaint(index);
            string name = UpgradeCatalog.Paints[index].name;
            if (p.TryPaint(index)) Say(owned ? $"Painted {name}." : $"New paint: {name}.", UIPalette.Green);
            else Say($"Not enough money for {name} paint.", UIPalette.Red);
            Refresh();
        }

        void OnRepair()
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            if (p.RepairCost <= 0) Say("Scooter is already in top shape.", UIPalette.TextDim);
            else if (p.TryRepair()) Say("Repaired. Good as new.", UIPalette.Green);
            else Say("Not enough money for the repair.", UIPalette.Red);
            Refresh();
        }

        void OnVehicle(bool electric)
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            if (electric && !p.OwnsElectric)
            {
                if (p.Level < UpgradeCatalog.ElectricMinLevel)
                    Say($"The {UpgradeCatalog.ElectricName} unlocks at rider level {UpgradeCatalog.ElectricMinLevel}.", UIPalette.Orange);
                else if (p.TryBuyElectric())
                    Say($"Bought the {UpgradeCatalog.ElectricName}! Charge it at any pump.", UIPalette.Green);
                else
                    Say($"The {UpgradeCatalog.ElectricName} costs {UIFormat.Money(UpgradeCatalog.ElectricPrice)}.", UIPalette.Red);
            }
            else if (p.SelectVehicle(electric))
                Say($"Riding the {(electric ? UpgradeCatalog.ElectricName : UpgradeCatalog.PetrolName)}.", UIPalette.Green);
            Refresh();
        }

        void Say(string text, Color color)
        {
            status.text = text;
            status.color = color;
            statusUntil = Time.unscaledTime + 4f;
        }

        // ------------------------------------------------------------------ Refresh

        public void Open()
        {
            status.text = "";
            Refresh();
        }

        public void Tick()
        {
            if (status.text.Length > 0 && Time.unscaledTime > statusUntil) status.text = "";
        }

        public void Refresh()
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            title.text = GarageZone.Instance ? GarageZone.Instance.displayName.ToUpperInvariant() : "GARAGE";
            wallet.text = UIFormat.Money(p.Money);

            foreach (var row in rows) RefreshRow(row, p);

            for (int i = 0; i < swatches.Length; i++)
            {
                bool selected = p.Paint == i;
                swatchFrames[i].color = selected ? Color.white : new Color(1f, 1f, 1f, 0f);
                swatchTags[i].text = selected ? UIFormat.Colored("On", UIPalette.Green)
                    : p.OwnsPaint(i) ? "Owned" : UIFormat.Money(UpgradeCatalog.PaintPrice);
            }
            paintName.text = $"{UpgradeCatalog.Paints[p.Paint].name}   \u00B7   new colours {UIFormat.Money(UpgradeCatalog.PaintPrice)}, owned ones are free";

            bool electric = p.UseElectric;
            int engine = p.UpgradeLevel(UpgradeId.Engine);
            int brakes = p.UpgradeLevel(UpgradeId.Brakes);
            int tank = p.UpgradeLevel(UpgradeId.FuelTank);
            float worn = UpgradeCatalog.ConditionSpeedFactor(p.Condition);
            vehicleName.text = electric
                ? $"{UpgradeCatalog.ElectricName}  {UIFormat.Colored("electric", UIPalette.Green)}"
                : $"{UpgradeCatalog.PetrolName}  {UIFormat.Colored("petrol", UIPalette.TextDim)}";

            float speed = UpgradeCatalog.TopSpeedKmh(engine) * worn;
            SetStat(topSpeed, worn < 1f ? $"{speed:0} km/h  {UIFormat.Colored("(worn)", UIPalette.Orange)}" : $"{speed:0} km/h", speed / 80f);
            float a = UpgradeCatalog.Acceleration(engine, electric);
            SetStat(accel, $"0-40 in {40f / 3.6f / (a * 0.75f):0.0} s", a / 9.5f);
            float b = UpgradeCatalog.BrakeDeceleration(brakes);
            SetStat(braking, $"Stops from 50 in {Mathf.Pow(50f / 3.6f, 2f) / (2f * b):0.0} m", b / 15.5f);
            float h = UpgradeCatalog.HeatLossFactor(p.UpgradeLevel(UpgradeId.InsulatedBox));
            SetStat(heat, h < 1f ? $"Cools {(1f - h) * 100f:0}% slower" : "Basic box", 0.1f + (1f - h) / 0.6f * 0.9f);
            float c = UpgradeCatalog.CrashDamageFactor(p.UpgradeLevel(UpgradeId.PaddedBox));
            SetStat(crash, c < 1f ? $"Spills {(1f - c) * 100f:0}% less" : "None", 0.1f + (1f - c) / 0.55f * 0.9f);
            float km = UpgradeCatalog.RangeKm(tank, electric);
            string unit = UpgradeCatalog.EnergyUnit(electric);
            SetStat(range, $"{UpgradeCatalog.TankCapacity(tank, electric):0.##} {unit}, {UpgradeCatalog.Efficiency(electric):0} km/{unit}: {km:0.#} km", km / 20.4f);

            conditionValue.text = $"{p.Condition * 100f:0}%";
            conditionValue.color = UIPalette.ConditionColor(p.Condition);
            conditionBar.Set(p.Condition, UIPalette.ConditionColor(p.Condition));
            int cost = p.RepairCost;
            repairButton.Label().text = cost > 0 ? $"Repair   {UIFormat.Money(cost)}" : "No repairs needed";
            repairButton.interactable = cost > 0;

            petrolButton.Label().text = !electric ? UpgradeCatalog.PetrolName + UIFormat.Colored("  (riding)", UIPalette.Green) : UpgradeCatalog.PetrolName;
            string e = UpgradeCatalog.ElectricName;
            electricButton.Label().text = p.OwnsElectric
                ? (electric ? e + UIFormat.Colored("  (riding)", UIPalette.Green) : e)
                : p.Level < UpgradeCatalog.ElectricMinLevel
                    ? $"{e}  {UIFormat.Colored($"Lvl {UpgradeCatalog.ElectricMinLevel}", UIPalette.Orange)}"
                    : $"{e}  {UIFormat.Money(UpgradeCatalog.ElectricPrice)}";
        }

        static void SetStat(Stat stat, string text, float bar)
        {
            stat.value.text = text;
            stat.bar.Set(Mathf.Clamp01(bar), UIPalette.Blue);
        }

        static void RefreshRow(Row row, RiderProfile p)
        {
            var def = UpgradeCatalog.Get(row.id);
            int level = p.UpgradeLevel(row.id);
            for (int i = 0; i < row.pips.Length; i++)
                row.pips[i].color = i < level ? UIPalette.Brand : UIPalette.BarBack;

            var label = row.buy.Label();
            switch (p.CheckUpgrade(row.id))
            {
                case BuyCheck.Maxed:
                    row.detail.text = $"{def.description}   {UIFormat.Colored("Fully upgraded", UIPalette.Green)}";
                    label.text = UIFormat.Colored("MAX", UIPalette.Green);
                    break;
                case BuyCheck.NeedsLevel:
                    row.detail.text = $"{def.description}  {UIFormat.Colored("Next: " + def.tiers[level].effect, UIPalette.Text)}";
                    label.text = UIFormat.Colored($"Needs level {def.tiers[level].minLevel}", UIPalette.Orange);
                    break;
                case BuyCheck.NotEnoughMoney:
                    row.detail.text = $"{def.description}  {UIFormat.Colored("Next: " + def.tiers[level].effect, UIPalette.Text)}";
                    label.text = UIFormat.Colored(UIFormat.Money(def.tiers[level].price), UIPalette.Red);
                    break;
                default:
                    row.detail.text = $"{def.description}  {UIFormat.Colored("Next: " + def.tiers[level].effect, UIPalette.Text)}";
                    label.text = $"Buy   {UIFormat.Money(def.tiers[level].price)}";
                    break;
            }
        }
    }
}
