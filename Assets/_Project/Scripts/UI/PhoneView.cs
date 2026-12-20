using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.UI
{
    /// <summary>
    /// The rider's phone with the delivery app. Tab opens and closes it; it pops up by itself
    /// when an order comes in. Three tabs: Orders (offer, accept / decline, current job),
    /// Earnings (this shift) and Profile. The game keeps running while it is open.
    /// </summary>
    public class PhoneView
    {
        enum Tab { Orders, Earnings, Profile }

        const float Width = 380f, Height = 700f, Margin = 24f;
        const int HistoryRows = 6;

        public bool IsOpen { get; private set; }

        readonly RectTransform phone;
        readonly GameObject closedHint;
        readonly Image hintBadge;
        readonly System.Action notify;

        Tab tab = Tab.Orders;
        bool autoOpened;
        DeliveryManager.State lastState;
        readonly Button[] tabButtons = new Button[3];
        readonly GameObject[] pages = new GameObject[3];

        TextMeshProUGUI statusClock;

        // Orders page
        GameObject waitingGroup, offerGroup, activeGroup;
        TextMeshProUGUI waitingTitle, waitingSub;
        TextMeshProUGUI offerSeconds;
        TextMeshProUGUI offerTag, offerRestaurant, offerCustomer, offerDistance, offerTime, offerPay;
        UIBar offerCountdown;
        Button acceptButton, declineButton, cancelButton;
        float cancelArmedUntil = -1f;
        TextMeshProUGUI step1, step2, activePlace, activeDistance, activeTimer, activeHint;
        GameObject activeFood;
        UIBar activeHeat, activeCondition;

        // Earnings page
        TextMeshProUGUI earnTitle, earnTotal, earnDetails;
        readonly List<TextMeshProUGUI[]> historyRows = new List<TextMeshProUGUI[]>();
        TextMeshProUGUI historyEmpty;

        // Profile page
        TextMeshProUGUI profLevel, profXp, profRating, profStats;
        UIBar profXpBar;

        public PhoneView(RectTransform parent, System.Action onNotify)
        {
            notify = onNotify;

            // Small "Tab Phone" hint while closed, with a badge when an order is waiting.
            var hint = UIFactory.Panel(parent, "Phone Hint", UIPalette.Panel);
            hint.rectTransform.Place(UIFactory.BottomLeft, new Vector2(Margin, Margin), new Vector2(200f, 52f));
            closedHint = hint.gameObject;
            var hintText = UIFactory.Text(hint.transform, "Text", UIFormat.Colored("Tab", UIPalette.Yellow) + "   Phone", 22f, UIPalette.Text, TextAlignmentOptions.Center, true);
            hintText.rectTransform.Stretch();
            hintBadge = UIFactory.Solid(hint.transform, "Badge", UIPalette.Brand);
            hintBadge.sprite = UIFactory.Circle;
            hintBadge.rectTransform.Place(UIFactory.TopRight, new Vector2(8f, 8f), new Vector2(22f, 22f));

            // Phone body
            var body = UIFactory.Panel(parent, "Phone", new Color(0.02f, 0.02f, 0.03f, 1f));
            phone = body.rectTransform.Place(UIFactory.BottomLeft, new Vector2(Margin, -Height - 40f), new Vector2(Width, Height));
            body.raycastTarget = true; // clicks on the phone never fall through
            var screen = UIFactory.Panel(phone, "Screen", UIPalette.PanelSolid).rectTransform.Stretch(8f, 8f, 8f, 8f);

            statusClock = UIFactory.Text(screen, "Clock", "", 17f, UIPalette.Text, bold: true);
            statusClock.rectTransform.TopStrip(6f, 24f, 18f, 18f);
            var signal = UIFactory.Text(screen, "Signal", "4G   82%", 15f, UIPalette.TextDim, TextAlignmentOptions.Right);
            signal.rectTransform.TopStrip(6f, 24f, 18f, 18f);

            var header = UIFactory.Solid(screen, "App Header", UIPalette.Brand).rectTransform.TopStrip(34f, 60f);
            var appName = UIFactory.Text(header, "App", GameBranding.DeliveryAppName, 30f, Color.white, bold: true);
            appName.rectTransform.Stretch(18f, 0f, 120f, 0f);
            var online = UIFactory.Panel(header, "Online", new Color(0f, 0f, 0f, 0.25f), UIFactory.RoundedSmall);
            online.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(96f, 30f));
            var onlineText = UIFactory.Text(online.transform, "Text", "ONLINE", 15f, UIPalette.Green, TextAlignmentOptions.Center, true);
            onlineText.rectTransform.Stretch();

            var content = UIFactory.Rect(screen, "Content").Stretch(0f, 94f, 0f, 70f);
            pages[0] = BuildOrdersPage(content);
            pages[1] = BuildEarningsPage(content);
            pages[2] = BuildProfilePage(content);

            var tabBar = UIFactory.Solid(screen, "Tabs", new Color(0f, 0f, 0f, 0.35f)).rectTransform;
            tabBar.anchorMin = Vector2.zero;
            tabBar.anchorMax = new Vector2(1f, 0f);
            tabBar.pivot = new Vector2(0.5f, 0f);
            tabBar.offsetMin = Vector2.zero;
            tabBar.offsetMax = new Vector2(0f, 70f);
            string[] names = { "Orders", "Earnings", "Profile" };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var b = UIFactory.Button(tabBar, names[i], () => { SetTab((Tab)index); UIFactory.Deselect(); }, 18f);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = new Vector2(i / 3f, 0f);
                rt.anchorMax = new Vector2((i + 1) / 3f, 1f);
                rt.offsetMin = new Vector2(4f, 8f);
                rt.offsetMax = new Vector2(-4f, -8f);
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                tabButtons[i] = b;
            }
            SetTab(Tab.Orders);
        }

        // ------------------------------------------------------------ pages

        GameObject BuildOrdersPage(RectTransform content)
        {
            var page = UIFactory.Rect(content, "Orders").Stretch(16f, 12f, 16f, 12f);

            var waiting = UIFactory.Rect(page, "Waiting").Stretch();
            waitingGroup = waiting.gameObject;
            waitingTitle = UIFactory.Text(waiting, "Title", "", 26f, UIPalette.Text, TextAlignmentOptions.Center, true);
            waitingTitle.rectTransform.TopStrip(170f, 40f);
            waitingSub = UIFactory.Text(waiting, "Sub", "", 19f, UIPalette.TextDim, TextAlignmentOptions.Center);
            waitingSub.textWrappingMode = TextWrappingModes.Normal;
            waitingSub.rectTransform.TopStrip(216f, 80f, 10f, 10f);

            var offer = UIFactory.Rect(page, "Offer").Stretch();
            offerGroup = offer.gameObject;
            offerTag = UIFactory.Text(offer, "Tag", "", 24f, UIPalette.Yellow, bold: true);
            offerTag.rectTransform.TopStrip(0f, 32f, 0f, 60f);
            offerSeconds = UIFactory.Text(offer, "Seconds", "", 22f, UIPalette.Text, TextAlignmentOptions.Right, true);
            offerSeconds.rectTransform.TopStrip(0f, 32f, 250f, 0f);
            offerCountdown = UIFactory.Bar(offer, "Countdown", UIPalette.Yellow);
            offerCountdown.Root.TopStrip(38f, 8f);
            offerRestaurant = LabelledLine(offer, "PICK UP FROM", 62f, UIPalette.Orange);
            offerCustomer = LabelledLine(offer, "DELIVER TO", 140f, UIPalette.Green);
            var statsCard = UIFactory.Panel(offer, "Numbers", UIPalette.Card).rectTransform.TopStrip(222f, 92f);
            offerDistance = StatCell(statsCard, 0, "DISTANCE");
            offerTime = StatCell(statsCard, 1, "TIME");
            offerPay = StatCell(statsCard, 2, "PAY");
            declineButton = UIFactory.Button(offer, "Decline (Q)", Decline, 19f);
            ((RectTransform)declineButton.transform).Place(UIFactory.BottomLeft, Vector2.zero, new Vector2(150f, 60f));
            acceptButton = UIFactory.Button(offer, "Accept (E)", Accept, 24f, true);
            ((RectTransform)acceptButton.transform).Place(UIFactory.BottomRight, Vector2.zero, new Vector2(176f, 60f));
            declineButton.navigation = acceptButton.navigation = new Navigation { mode = Navigation.Mode.None };

            var active = UIFactory.Rect(page, "Active").Stretch();
            activeGroup = active.gameObject;
            step1 = UIFactory.Text(active, "Step 1", "1  Pick up", 20f, UIPalette.TextDim, bold: true);
            step1.rectTransform.TopStrip(0f, 30f, 0f, 170f);
            step2 = UIFactory.Text(active, "Step 2", "2  Deliver", 20f, UIPalette.TextDim, TextAlignmentOptions.Right, true);
            step2.rectTransform.TopStrip(0f, 30f, 170f, 0f);
            activePlace = UIFactory.Text(active, "Place", "", 28f, UIPalette.Text, bold: true);
            activePlace.textWrappingMode = TextWrappingModes.Normal;
            activePlace.rectTransform.TopStrip(48f, 72f);
            activeDistance = UIFactory.Text(active, "Distance", "", 22f, UIPalette.Text);
            activeDistance.rectTransform.TopStrip(126f, 30f);
            activeTimer = UIFactory.Text(active, "Timer", "", 22f, UIPalette.Text, TextAlignmentOptions.Right, true);
            activeTimer.rectTransform.TopStrip(126f, 30f);
            var food = UIFactory.Rect(active, "Food").TopStrip(176f, 110f);
            activeFood = food.gameObject;
            var foodTitle = UIFactory.Text(food, "Title", "FOOD", 15f, UIPalette.TextDim, bold: true);
            foodTitle.rectTransform.TopStrip(0f, 22f);
            activeHeat = SmallMeter(food, "Heat", 28f);
            activeCondition = SmallMeter(food, "Condition", 64f);
            activeHint = UIFactory.Text(active, "Hint", "", 18f, UIPalette.TextDim, TextAlignmentOptions.Center);
            activeHint.textWrappingMode = TextWrappingModes.Normal;
            activeHint.rectTransform.anchorMin = Vector2.zero;
            activeHint.rectTransform.anchorMax = new Vector2(1f, 0f);
            activeHint.rectTransform.pivot = new Vector2(0.5f, 0f);
            activeHint.rectTransform.offsetMin = new Vector2(0f, 60f);
            activeHint.rectTransform.offsetMax = new Vector2(0f, 126f);

            // Turn the job down after accepting: first tap asks, second tap cancels for a fine.
            cancelButton = UIFactory.Button(active, "Cancel order", CancelOrder, 19f);
            var cancelRt = (RectTransform)cancelButton.transform;
            cancelRt.anchorMin = Vector2.zero;
            cancelRt.anchorMax = new Vector2(1f, 0f);
            cancelRt.pivot = new Vector2(0.5f, 0f);
            cancelRt.offsetMin = Vector2.zero;
            cancelRt.offsetMax = new Vector2(0f, 50f);
            cancelButton.navigation = new Navigation { mode = Navigation.Mode.None };
            return page.gameObject;
        }

        static TextMeshProUGUI LabelledLine(RectTransform parent, string label, float top, Color labelColor)
        {
            var l = UIFactory.Text(parent, label, label, 15f, labelColor, bold: true);
            l.rectTransform.TopStrip(top, 22f);
            var value = UIFactory.Text(parent, label + " Value", "", 24f, UIPalette.Text, bold: true);
            value.textWrappingMode = TextWrappingModes.Normal;
            value.rectTransform.TopStrip(top + 22f, 56f);
            return value;
        }

        static TextMeshProUGUI StatCell(RectTransform card, int column, string label)
        {
            var cell = UIFactory.Rect(card, label);
            cell.anchorMin = new Vector2(column / 3f, 0f);
            cell.anchorMax = new Vector2((column + 1) / 3f, 1f);
            cell.offsetMin = cell.offsetMax = Vector2.zero;
            var l = UIFactory.Text(cell, "Label", label, 14f, UIPalette.TextDim, TextAlignmentOptions.Center, true);
            l.rectTransform.TopStrip(14f, 20f);
            var v = UIFactory.Text(cell, "Value", "", 26f, UIPalette.Text, TextAlignmentOptions.Center, true);
            v.rectTransform.TopStrip(38f, 40f);
            return v;
        }

        static UIBar SmallMeter(RectTransform parent, string name, float top)
        {
            var l = UIFactory.Text(parent, name, name, 18f, UIPalette.Text);
            l.rectTransform.TopStrip(top, 28f, 0f, 200f);
            var bar = UIFactory.Bar(parent, name + " Bar", UIPalette.Green);
            bar.Root.anchorMin = new Vector2(0f, 1f);
            bar.Root.anchorMax = new Vector2(1f, 1f);
            bar.Root.pivot = new Vector2(0.5f, 1f);
            bar.Root.offsetMin = new Vector2(110f, -top - 21f);
            bar.Root.offsetMax = new Vector2(0f, -top - 7f);
            return bar;
        }

        GameObject BuildEarningsPage(RectTransform content)
        {
            var page = UIFactory.Rect(content, "Earnings").Stretch(16f, 12f, 16f, 12f);
            earnTitle = UIFactory.Text(page, "Title", "", 17f, UIPalette.TextDim, bold: true);
            earnTitle.rectTransform.TopStrip(0f, 24f);
            earnTotal = UIFactory.Text(page, "Total", "", 52f, UIPalette.Green, bold: true);
            earnTotal.rectTransform.TopStrip(24f, 62f);
            earnDetails = UIFactory.Text(page, "Details", "", 18f, UIPalette.Text);
            earnDetails.textWrappingMode = TextWrappingModes.Normal;
            earnDetails.lineSpacing = 8f;
            earnDetails.rectTransform.TopStrip(92f, 100f);

            var listTitle = UIFactory.Text(page, "Recent", "RECENT DELIVERIES", 15f, UIPalette.TextDim, bold: true);
            listTitle.rectTransform.TopStrip(204f, 22f);
            for (int i = 0; i < HistoryRows; i++)
            {
                var row = UIFactory.Panel(page, "Row", UIPalette.Card, UIFactory.RoundedSmall).rectTransform.TopStrip(232f + i * 44f, 38f);
                var place = UIFactory.Text(row, "Place", "", 17f, UIPalette.Text);
                place.rectTransform.Stretch(12f, 0f, 150f, 0f);
                var stars = UIFactory.Text(row, "Stars", "", 16f, UIPalette.Yellow, TextAlignmentOptions.Right);
                stars.rectTransform.Stretch(180f, 0f, 76f, 0f);
                var amount = UIFactory.Text(row, "Amount", "", 17f, UIPalette.Green, TextAlignmentOptions.Right, true);
                amount.rectTransform.Stretch(200f, 0f, 12f, 0f);
                historyRows.Add(new[] { place, stars, amount });
            }
            historyEmpty = UIFactory.Text(page, "Empty", "No deliveries yet this shift.", 18f, UIPalette.TextDim, TextAlignmentOptions.Center);
            historyEmpty.rectTransform.TopStrip(240f, 30f);
            return page.gameObject;
        }

        GameObject BuildProfilePage(RectTransform content)
        {
            var page = UIFactory.Rect(content, "Profile").Stretch(16f, 12f, 16f, 12f);
            var avatar = UIFactory.Solid(page, "Avatar", UIPalette.Brand);
            avatar.sprite = UIFactory.Circle;
            avatar.rectTransform.Place(UIFactory.TopCenter, new Vector2(0f, -8f), new Vector2(96f, 96f));
            var initials = UIFactory.Text(avatar.transform, "Initial", "R", 46f, Color.white, TextAlignmentOptions.Center, true);
            initials.rectTransform.Stretch();
            var title = UIFactory.Text(page, "Name", "Rider", 24f, UIPalette.Text, TextAlignmentOptions.Center, true);
            title.rectTransform.TopStrip(112f, 32f);
            profLevel = UIFactory.Text(page, "Level", "", 20f, UIPalette.Blue, TextAlignmentOptions.Center, true);
            profLevel.rectTransform.TopStrip(146f, 28f);
            profXpBar = UIFactory.Bar(page, "XP", UIPalette.Blue);
            profXpBar.Root.TopStrip(182f, 12f, 20f, 20f);
            profXp = UIFactory.Text(page, "XP Text", "", 16f, UIPalette.TextDim, TextAlignmentOptions.Center);
            profXp.rectTransform.TopStrip(198f, 24f);
            profRating = UIFactory.Text(page, "Rating", "", 34f, UIPalette.Yellow, TextAlignmentOptions.Center, true);
            profRating.rectTransform.TopStrip(236f, 44f);
            profStats = UIFactory.Text(page, "Stats", "", 19f, UIPalette.Text, TextAlignmentOptions.Center);
            profStats.textWrappingMode = TextWrappingModes.Normal;
            profStats.lineSpacing = 10f;
            profStats.rectTransform.TopStrip(292f, 130f);
            return page.gameObject;
        }

        // ------------------------------------------------------------ behaviour

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (!open) autoOpened = false;
        }

        void SetTab(Tab t)
        {
            tab = t;
            for (int i = 0; i < 3; i++)
            {
                pages[i].SetActive(i == (int)t);
                var img = tabButtons[i] ? tabButtons[i].GetComponent<Image>() : null;
                if (img) img.color = i == (int)t ? UIPalette.Brand : Color.white;
            }
        }

        void Accept()
        {
            UIFactory.Deselect();
            if (DeliveryManager.Instance) DeliveryManager.Instance.AcceptCurrentOffer();
        }

        void CancelOrder()
        {
            UIFactory.Deselect();
            var deliveries = DeliveryManager.Instance;
            if (!deliveries || !deliveries.HasOrder) return;
            if (Time.unscaledTime > cancelArmedUntil) { cancelArmedUntil = Time.unscaledTime + 3f; return; }
            cancelArmedUntil = -1f;
            deliveries.CancelOrder();
        }

        void Decline()
        {
            UIFactory.Deselect();
            if (DeliveryManager.Instance) DeliveryManager.Instance.DeclineCurrentOffer();
        }

        /// <summary>Per-frame update while riding (input, pop-up, contents).</summary>
        public void Tick(bool playing)
        {
            var deliveries = DeliveryManager.Instance;
            var state = deliveries ? deliveries.CurrentState : DeliveryManager.State.WaitingForOrder;

            if (playing)
            {
                if (GameInput.PhonePressed) SetOpen(!IsOpen);
                if (IsOpen)
                {
                    int key = GameInput.PhoneTabKey;
                    if (key >= 0) SetTab((Tab)key);
                    int cycle = GameInput.PhoneTabCycle;
                    if (cycle != 0) SetTab((Tab)(((int)tab + cycle + 3) % 3));
                }

                // A new offer pops the phone up on the Orders tab; it tucks itself away again
                // once the offer is answered, if it was not open before.
                if (state == DeliveryManager.State.OrderOffered && lastState != DeliveryManager.State.OrderOffered)
                {
                    notify?.Invoke();
                    if (!IsOpen) { SetOpen(true); autoOpened = true; }
                    SetTab(Tab.Orders);
                }
                else if (lastState == DeliveryManager.State.OrderOffered && state != DeliveryManager.State.OrderOffered && autoOpened)
                {
                    SetOpen(false);
                }
                lastState = state;
            }

            // Slide in and out.
            float targetY = IsOpen && playing ? Margin : -Height - 40f;
            var pos = phone.anchoredPosition;
            pos.y = Mathf.Lerp(pos.y, targetY, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
            phone.anchoredPosition = pos;
            phone.gameObject.SetActive(pos.y > -Height - 30f || IsOpen);
            closedHint.SetActive(playing && !IsOpen);
            hintBadge.gameObject.SetActive(state == DeliveryManager.State.OrderOffered);

            if (!phone.gameObject.activeSelf) return;
            var shift = ShiftManager.Instance;
            statusClock.text = shift ? shift.ClockText : "";
            switch (tab)
            {
                case Tab.Orders: UpdateOrders(deliveries, shift); break;
                case Tab.Earnings: UpdateEarnings(shift); break;
                case Tab.Profile: UpdateProfile(); break;
            }
        }

        void UpdateOrders(DeliveryManager deliveries, ShiftManager shift)
        {
            var state = deliveries ? deliveries.CurrentState : DeliveryManager.State.WaitingForOrder;
            waitingGroup.SetActive(state == DeliveryManager.State.WaitingForOrder);
            offerGroup.SetActive(state == DeliveryManager.State.OrderOffered);
            activeGroup.SetActive(deliveries && deliveries.HasOrder);
            if (!deliveries) return;

            switch (state)
            {
                case DeliveryManager.State.WaitingForOrder:
                    if (shift && !shift.AcceptingOrders)
                    {
                        waitingTitle.text = "Restaurants closed";
                        waitingSub.text = shift.GoingHome
                            ? "The shift is over. Ride home and park to end your day."
                            : "The shift is over. Great work today!";
                    }
                    else
                    {
                        int dots = 1 + (int)(Time.unscaledTime * 2f) % 3;
                        waitingTitle.text = "Finding orders" + new string('.', dots);
                        waitingSub.text = shift && shift.IsRush
                            ? UIFormat.Colored($"{shift.RushName}: x{shift.rushPayMultiplier:0.#} pay and more orders.", UIPalette.Orange)
                            : "Stay near the restaurants to get orders faster.";
                    }
                    break;

                case DeliveryManager.State.OrderOffered:
                {
                    var o = deliveries.CurrentOrder;
                    offerTag.text = "NEW ORDER" + (o.rush ? "   " + UIFormat.Colored("RUSH PAY", UIPalette.Orange) : "");
                    offerSeconds.text = $"{Mathf.CeilToInt(deliveries.OfferTimeLeft)}s";
                    offerCountdown.Set(deliveries.OfferTimeLeft / Mathf.Max(0.01f, deliveries.offerTimeout));
                    offerRestaurant.text = o.restaurant.displayName;
                    offerCustomer.text = o.customer.displayName;
                    offerDistance.text = UIFormat.Distance(o.routeMeters);
                    offerTime.text = UIFormat.Timer(o.timeLimit);
                    offerPay.text = UIFormat.Colored(UIFormat.Money(o.pay), UIPalette.Green);
                    break;
                }

                case DeliveryManager.State.GoingToRestaurant:
                case DeliveryManager.State.GoingToCustomer:
                {
                    var o = deliveries.CurrentOrder;
                    bool pickup = state == DeliveryManager.State.GoingToRestaurant;
                    step1.color = pickup ? UIPalette.Orange : UIPalette.TextDim;
                    step1.text = pickup ? "1  Pick up" : "1  Picked up";
                    step2.color = pickup ? UIPalette.TextDim : UIPalette.Green;
                    activePlace.text = (pickup ? o.restaurant : o.customer).displayName;
                    activeDistance.text = UIFormat.Distance(Routing.GpsNavigator.DistanceOr(deliveries.DistanceToTarget));
                    float t = deliveries.TimeLeft;
                    activeTimer.text = t >= 0f ? UIFormat.Timer(t) + " left" : "LATE " + UIFormat.Timer(-t);
                    activeTimer.color = t < 20f ? UIPalette.Red : UIPalette.Text;
                    activeFood.SetActive(!pickup);
                    if (!pickup)
                    {
                        activeHeat.Set(deliveries.FoodHeat, UIPalette.HeatColor(deliveries.FoodHeat));
                        float condition = 1f - deliveries.FoodDamage;
                        activeCondition.Set(condition, UIPalette.ConditionColor(condition));
                    }
                    int fine = Mathf.Min(deliveries.cancelPenalty, RiderProfile.Instance ? RiderProfile.Instance.Money : deliveries.cancelPenalty);
                    var cancelLabel = cancelButton.Label();
                    bool armed = Time.unscaledTime <= cancelArmedUntil;
                    cancelLabel.text = armed
                        ? UIFormat.Colored($"Tap again to cancel ({UIFormat.Money(fine)} fine)", UIPalette.Red)
                        : $"Cancel order   {UIFormat.Colored($"{UIFormat.Money(fine)} fine", UIPalette.TextDim)}";
                    activeHint.text = pickup
                        ? $"Follow the {UIFormat.Colored("orange", UIPalette.Orange)} marker on the map. Pay {UIFormat.Money(o.pay)}."
                        : $"Follow the {UIFormat.Colored("green", UIPalette.Green)} marker. Ride smooth: crashes damage the food.";
                    break;
                }
            }
        }

        void UpdateEarnings(ShiftManager shift)
        {
            if (!shift) return;
            var s = shift.Stats;
            var profile = RiderProfile.Instance;
            earnTitle.text = $"TODAY  \u00B7  SHIFT {(profile ? profile.ShiftNumber : 1)}";
            earnTotal.text = UIFormat.Money(s.earned);
            float avg = s.deliveries > 0 ? s.starsTotal / (float)s.deliveries : 0f;
            earnDetails.text =
                $"{s.deliveries} deliveries  \u00B7  {s.onTime} on time\n" +
                $"Costs  {UIFormat.Colored(UIFormat.Money(-s.fuelSpent), UIPalette.Red)}   \u00B7   Take-home  <b>{UIFormat.Money(s.earned - s.fuelSpent)}</b>\n" +
                (s.deliveries > 0 ? $"Average rating  {avg:0.0} / 5" : "Average rating  -");

            var history = shift.History;
            historyEmpty.gameObject.SetActive(history.Count == 0);
            for (int i = 0; i < historyRows.Count; i++)
            {
                int index = history.Count - 1 - i; // newest first
                var row = historyRows[i];
                bool used = index >= 0;
                row[0].transform.parent.gameObject.SetActive(used);
                if (!used) continue;
                var h = history[index];
                row[0].text = h.place ?? "Delivery";
                row[1].text = $"{h.stars}/5" + (h.onTime ? "" : UIFormat.Colored(" late", UIPalette.Red));
                row[2].text = UIFormat.Money(h.total);
            }
        }

        void UpdateProfile()
        {
            var p = RiderProfile.Instance;
            if (!p) return;
            profLevel.text = $"LEVEL {p.Level}";
            profXpBar.Set(p.LevelProgress);
            int next = ProgressionRules.XpForLevel(p.Level + 1);
            profXp.text = $"{p.TotalXp} / {next} XP";
            profRating.text = p.RatingCount > 0 ? $"{p.AverageRating:0.0} / 5" : "No ratings yet";
            profStats.text =
                $"{p.Deliveries} deliveries  \u00B7  {p.RatingCount} ratings\n" +
                $"Wallet  <b>{UIFormat.Money(p.Money)}</b>\n" +
                $"Shift {p.ShiftNumber}";
        }
    }
}
