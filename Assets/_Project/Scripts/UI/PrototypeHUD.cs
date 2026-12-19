using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Prototype HUD drawn with IMGUI (no UI assets needed): stats, clock, fuel, order card
    /// with food meters, prompts, controls help, pause menu and end-of-shift summary.
    /// Replaced by the proper uGUI HUD and phone app in MVP batch 2.
    /// </summary>
    public class PrototypeHUD : MonoBehaviour
    {
        [Tooltip("Seconds the controls panel stays open at the start.")]
        public float helpAutoHideSeconds = 15f;

        static readonly Color Orange = new Color(1f, 0.6f, 0.24f);
        static readonly Color Green = new Color(0.44f, 0.88f, 0.54f);
        static readonly Color Red = new Color(1f, 0.42f, 0.42f);
        static readonly Color Yellow = new Color(1f, 0.83f, 0.3f);
        static readonly Color Blue = new Color(0.45f, 0.7f, 1f);

        ScooterController scooter;
        ScooterFuel fuel;
        DeliveryManager deliveries;
        bool showHelp = true;
        bool paused;
        bool confirmReset;
        float helpHideAt;

        GUIStyle panel, label, labelBold, big, small, centered, prompt, toast, timerStyle, title, button;
        Texture2D panelTexture;

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            fuel = scooter ? scooter.GetComponent<ScooterFuel>() : null;
            deliveries = DeliveryManager.Instance ? DeliveryManager.Instance : FindFirstObjectByType<DeliveryManager>();
            helpHideAt = Time.unscaledTime + helpAutoHideSeconds;
            if (!FindFirstObjectByType<Minimap>()) gameObject.AddComponent<Minimap>();
            if (RiderProfile.Instance) RiderProfile.Instance.LeveledUp += OnLeveledUp;
        }

        void OnDestroy()
        {
            if (RiderProfile.Instance) RiderProfile.Instance.LeveledUp -= OnLeveledUp;
        }

        void OnLeveledUp(int level)
        {
            if (deliveries) deliveries.ShowMessage($"LEVEL UP!  You are now level {level}.", 4f);
        }

        bool SummaryOpen => ShiftManager.Instance && ShiftManager.Instance.SummaryVisible;

        void Update()
        {
            if (GameInput.PausePressed && !SummaryOpen) SetPaused(!paused);
            if (GameInput.HelpPressed) { showHelp = !showHelp; helpHideAt = float.MaxValue; }
            if (showHelp && Time.unscaledTime > helpHideAt) showHelp = false;
        }

        void OnDisable()
        {
            if (paused) SetPaused(false);
        }

        void SetPaused(bool value)
        {
            paused = value;
            confirmReset = false;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (scooter) scooter.InputEnabled = !paused && !SummaryOpen;
        }

        void BuildStyles()
        {
            if (panel != null) return;
            panelTexture = new Texture2D(1, 1);
            panelTexture.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.55f));
            panelTexture.Apply();

            panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 12, 12) };
            panel.normal.background = panelTexture;

            label = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true };
            label.normal.textColor = Color.white;
            labelBold = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            small = new GUIStyle(label) { fontSize = 18 };
            big = new GUIStyle(label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            centered = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            prompt = new GUIStyle(label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            prompt.normal.textColor = Yellow;
            toast = new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            timerStyle = new GUIStyle(labelBold) { fontSize = 30, alignment = TextAnchor.UpperRight };
            title = new GUIStyle(prompt) { fontSize = 44 };
            button = new GUIStyle(GUI.skin.button) { fontSize = 26 };
        }

        void OnGUI()
        {
            BuildStyles();
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            const float h = 1080f;

            DrawStats();
            DrawClock();
            DrawSpeedAndFuel(w, h);
            DrawOrderCard(w);
            DrawPromptAndToast(w, h);
            if (showHelp) DrawHelp();
            if (SummaryOpen) DrawShiftSummary(w, h);
            else if (paused) DrawPause(w, h);
        }

        // ---------------------------------------------------------------- panels

        void DrawStats()
        {
            var profile = RiderProfile.Instance;
            if (!profile) return;
            GUI.Box(new Rect(20, 20, 320, 150), GUIContent.none, panel);
            GUI.Label(new Rect(36, 26, 290, 38), $"<b>₹ {profile.Money}</b>", new GUIStyle(label) { fontSize = 32 });
            GUI.Label(new Rect(36, 68, 290, 30), $"Level {profile.Level}", labelBold);
            Bar(new Rect(150, 78, 170, 14), profile.LevelProgress, Blue);
            string rating = profile.RatingCount > 0 ? $"{profile.AverageRating:0.0} / 5  ({profile.RatingCount})" : "-";
            GUI.Label(new Rect(36, 102, 290, 30), $"Rating: {rating}", label);
            GUI.Label(new Rect(36, 132, 290, 30), $"Shift {profile.ShiftNumber}   ·   {profile.Deliveries} deliveries", small);
        }

        void DrawClock()
        {
            var shift = ShiftManager.Instance;
            if (!shift) return;
            GUI.Box(new Rect(20, 180, 320, 56), GUIContent.none, panel);
            GUI.Label(new Rect(36, 188, 140, 40), shift.ClockText, new GUIStyle(labelBold) { fontSize = 26 });
            if (shift.IsRush)
                GUI.Label(new Rect(160, 192, 175, 34), $"<color=#ff9a3c>{shift.RushName} x{shift.rushPayMultiplier:0.#}</color>", new GUIStyle(labelBold) { fontSize = 18 });
            else if (shift.ClockFinished)
                GUI.Label(new Rect(160, 192, 175, 34), "<color=#ff6b6b>SHIFT OVER</color>", new GUIStyle(labelBold) { fontSize = 18 });
            else
                GUI.Label(new Rect(160, 192, 175, 34), $"ends {ShiftManager.FormatHour(shift.endHour)}", small);
        }

        void DrawSpeedAndFuel(float w, float h)
        {
            if (!scooter) return;
            GUI.Box(new Rect(w - 260, h - 140, 240, 120), GUIContent.none, panel);
            GUI.Label(new Rect(w - 250, h - 150, 200, 100), $"{scooter.SpeedKmh:0}", big);
            GUI.Label(new Rect(w - 80, h - 78, 60, 30), "km/h", small);

            if (!fuel) return;
            Color c = fuel.IsEmpty ? Red : fuel.IsLow ? Orange : Green;
            GUI.Box(new Rect(w - 260, h - 200, 240, 52), GUIContent.none, panel);
            GUI.Label(new Rect(w - 248, h - 192, 70, 34), "Fuel", labelBold);
            Bar(new Rect(w - 178, h - 180, 110, 14), fuel.Fuel01, c);
            GUI.Label(new Rect(w - 64, h - 192, 50, 34), $"{fuel.Fuel01 * 100f:0}%", small);
            if (fuel.IsEmpty)
                GUI.Label(new Rect(w - 520, h - 252, 500, 40), "<color=#ff6b6b>OUT OF FUEL - push to a pump (blue on the map)</color>",
                    new GUIStyle(labelBold) { alignment = TextAnchor.MiddleRight, fontSize = 20 });
            else if (fuel.IsLow)
                GUI.Label(new Rect(w - 520, h - 252, 500, 40), "<color=#ff9a3c>Low fuel - find a pump (blue on the map)</color>",
                    new GUIStyle(labelBold) { alignment = TextAnchor.MiddleRight, fontSize = 20 });
        }

        void DrawOrderCard(float w)
        {
            if (!deliveries) return;
            const float cardW = 560f;
            float x = (w - cardW) / 2f;
            var order = deliveries.CurrentOrder;
            var shift = ShiftManager.Instance;

            switch (deliveries.CurrentState)
            {
                case DeliveryManager.State.WaitingForOrder:
                    string waiting = shift && !shift.AcceptingOrders ? "Shift over - no more orders" : "Waiting for orders...";
                    GUI.Box(new Rect(x, 20, cardW, 56), GUIContent.none, panel);
                    GUI.Label(new Rect(x, 20, cardW, 56), waiting, centered);
                    break;

                case DeliveryManager.State.OrderOffered:
                    GUI.Box(new Rect(x, 20, cardW, 190), GUIContent.none, panel);
                    string rushTag = order.rush ? "   <color=#ff9a3c>RUSH PAY</color>" : "";
                    GUI.Label(new Rect(x + 18, 30, cardW, 32), $"<color=#ffd34d>NEW ORDER</color>{rushTag}", labelBold);
                    GUI.Label(new Rect(x, 30, cardW - 18, 32), $"{Mathf.CeilToInt(deliveries.OfferTimeLeft)}s", timerStyle);
                    GUI.Label(new Rect(x + 18, 68, cardW - 36, 30), $"Pickup:  {order.restaurant.displayName}", label);
                    GUI.Label(new Rect(x + 18, 100, cardW - 36, 30), $"Drop:  {order.customer.displayName}", label);
                    GUI.Label(new Rect(x + 18, 140, cardW - 36, 30),
                        $"{order.routeMeters / 1000f:0.0} km     Pay ₹{order.pay}     Time {FormatTime(order.timeLimit)}", labelBold);
                    break;

                case DeliveryManager.State.GoingToRestaurant:
                case DeliveryManager.State.GoingToCustomer:
                    bool pickup = deliveries.CurrentState == DeliveryManager.State.GoingToRestaurant;
                    float cardH = pickup ? 130f : 196f;
                    GUI.Box(new Rect(x, 20, cardW, cardH), GUIContent.none, panel);
                    string step = pickup ? "<color=#ff9a3c>PICK UP</color>" : "<color=#6fe08a>DELIVER</color>";
                    GUI.Label(new Rect(x + 18, 30, cardW, 32), step, labelBold);
                    float t = deliveries.TimeLeft;
                    string timer = t >= 0f
                        ? (t < 20f ? $"<color=#ff6b6b>{FormatTime(t)}</color>" : FormatTime(t))
                        : $"<color=#ff6b6b>LATE {FormatTime(-t)}</color>";
                    GUI.Label(new Rect(x, 28, cardW - 18, 36), timer, timerStyle);
                    var point = pickup ? order.restaurant : order.customer;
                    GUI.Label(new Rect(x + 18, 68, cardW - 36, 30), point.displayName, label);
                    GUI.Label(new Rect(x + 18, 102, cardW - 36, 30), $"{deliveries.DistanceToTarget:0} m away     Pay ₹{order.pay}", small);
                    if (!pickup)
                    {
                        float heat = deliveries.FoodHeat, condition = 1f - deliveries.FoodDamage;
                        GUI.Label(new Rect(x + 18, 136, 120, 28), "Heat", small);
                        Bar(new Rect(x + 130, 144, 300, 14), heat, heat < 0.25f ? Blue : heat < 0.5f ? Yellow : Orange);
                        GUI.Label(new Rect(x + 444, 136, 100, 28), heat < 0.25f ? "cold" : heat < 0.5f ? "warm" : "hot", small);
                        GUI.Label(new Rect(x + 18, 164, 120, 28), "Condition", small);
                        Bar(new Rect(x + 130, 172, 300, 14), condition, condition < 0.4f ? Red : condition < 0.7f ? Yellow : Green);
                        GUI.Label(new Rect(x + 444, 164, 100, 28), $"{condition * 100f:0}%", small);
                    }
                    break;
            }
        }

        void DrawPromptAndToast(float w, float h)
        {
            if (!deliveries) return;
            string p = deliveries.Prompt;
            if (deliveries.CurrentState == DeliveryManager.State.OrderOffered)
            {
                GUI.Label(new Rect(w / 2f - 300, 214, 600, 40), p, prompt);
                p = null;
            }
            if (string.IsNullOrEmpty(p))
            {
                foreach (var station in FuelStation.All)
                {
                    if (station.Prompt == null) continue;
                    p = station.Prompt;
                    break;
                }
            }
            if (!string.IsNullOrEmpty(p))
            {
                GUI.Box(new Rect(w / 2f - 320, h - 190, 640, 60), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 320, h - 190, 640, 60), p, prompt);
            }

            if (deliveries.HasMessage)
            {
                GUI.Box(new Rect(w / 2f - 420, h - 110, 840, 70), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 410, h - 110, 820, 70), deliveries.Message, toast);
            }
        }

        void DrawHelp()
        {
            GUI.Box(new Rect(20, 250, 360, 330), GUIContent.none, panel);
            GUI.Label(new Rect(36, 260, 330, 30), "Controls", labelBold);
            string[] lines =
            {
                "W / S      Throttle / brake",
                "A / D      Steer",
                "Space     Handbrake",
                "E            Accept / pick up / deliver / refuel",
                "Q            Decline order",
                "H            Horn",
                "R            Reset scooter",
                "Esc         Pause",
                "F1          Show / hide this panel"
            };
            for (int i = 0; i < lines.Length; i++)
                GUI.Label(new Rect(36, 296 + i * 30, 340, 30), lines[i], small);
        }

        void DrawPause(float w, float h)
        {
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none, panel);
            GUI.Label(new Rect(0, h / 2f - 230, w, 60), "Paused", title);
            float bx = w / 2f - 160, y = h / 2f - 150;
            if (GUI.Button(new Rect(bx, y, 320, 56), "Resume", button)) SetPaused(false);
            if (GUI.Button(new Rect(bx, y + 70, 320, 56), "Reset scooter", button))
            {
                SetPaused(false);
                if (scooter) scooter.ResetToSpawn();
            }
            if (ShiftManager.Instance && GUI.Button(new Rect(bx, y + 140, 320, 56), "End shift now", button))
            {
                SetPaused(false);
                ShiftManager.Instance.EndShiftNow();
            }
            string resetText = confirmReset ? "Really wipe progress?" : "Reset progress";
            if (RiderProfile.Instance && GUI.Button(new Rect(bx, y + 210, 320, 56), resetText, button))
            {
                if (!confirmReset) confirmReset = true;
                else
                {
                    RiderProfile.Instance.ResetProgress();
                    if (fuel) fuel.AddFuel(1f);
                    SetPaused(false);
                    if (deliveries) deliveries.ShowMessage("Progress reset. Fresh start!", 3f);
                }
            }
            if (GUI.Button(new Rect(bx, y + 280, 320, 56), "Save and quit", button)) Quit();
        }

        void DrawShiftSummary(float w, float h)
        {
            var shift = ShiftManager.Instance;
            var s = shift.Stats;
            var profile = RiderProfile.Instance;
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none, panel);

            const float pw = 620f, ph = 560f;
            float px = (w - pw) / 2f, py = (h - ph) / 2f;
            GUI.Box(new Rect(px, py, pw, ph), GUIContent.none, panel);
            GUI.Label(new Rect(px, py + 20, pw, 56), $"Shift {(profile ? profile.ShiftNumber : 1)} complete", title);

            float avg = s.deliveries > 0 ? s.starsTotal / (float)s.deliveries : 0f;
            int net = s.earned - s.fuelSpent;
            string[,] rows =
            {
                { "Deliveries", $"{s.deliveries}  ({s.onTime} on time)" },
                { "Earned", $"₹{s.earned}" },
                { "Fuel spent", $"-₹{s.fuelSpent}" },
                { "Take-home", $"<b>₹{net}</b>" },
                { "Average rating", s.deliveries > 0 ? $"{avg:0.0} / 5" : "-" },
                { "XP gained", $"+{s.xpGained}" },
                { "Level", profile ? (profile.Level > s.levelAtStart ? $"<color=#ffd34d>{s.levelAtStart} → {profile.Level}  LEVEL UP!</color>" : $"{profile.Level}") : "-" },
                { "Wallet", profile ? $"₹{profile.Money}" : "-" }
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float ry = py + 100 + i * 42;
                GUI.Label(new Rect(px + 60, ry, 260, 36), rows[i, 0], label);
                GUI.Label(new Rect(px + 300, ry, 280, 36), rows[i, 1], labelBold);
            }

            if (GUI.Button(new Rect(px + 50, py + ph - 90, 250, 60), "Start next shift", button)) shift.StartNextShift();
            if (GUI.Button(new Rect(px + pw - 300, py + ph - 90, 250, 60), "Save and quit", button)) Quit();
        }

        // ---------------------------------------------------------------- helpers

        static void Bar(Rect r, float value, Color fill)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = fill;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        void Quit()
        {
            if (RiderProfile.Instance) RiderProfile.Instance.Save();
            Time.timeScale = 1f;
            AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
