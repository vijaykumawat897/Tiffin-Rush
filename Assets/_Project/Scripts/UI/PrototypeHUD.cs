using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Quick prototype HUD drawn with IMGUI (no UI assets needed). Replaced by the
    /// proper uGUI HUD and phone app in the MVP.
    /// </summary>
    public class PrototypeHUD : MonoBehaviour
    {
        [Tooltip("Seconds the controls panel stays open at the start.")]
        public float helpAutoHideSeconds = 15f;

        ScooterController scooter;
        DeliveryManager deliveries;
        bool showHelp = true;
        bool paused;
        float helpHideAt;

        GUIStyle panel, label, labelBold, big, small, centered, prompt, toast, timerStyle;
        Texture2D panelTexture;

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            deliveries = DeliveryManager.Instance ? DeliveryManager.Instance : FindFirstObjectByType<DeliveryManager>();
            helpHideAt = Time.unscaledTime + helpAutoHideSeconds;
            // Scenes built before the minimap existed get one automatically.
            if (!FindFirstObjectByType<Minimap>()) gameObject.AddComponent<Minimap>();
        }

        void Update()
        {
            if (GameInput.PausePressed) SetPaused(!paused);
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
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (scooter) scooter.InputEnabled = !paused;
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
            prompt.normal.textColor = new Color(1f, 0.85f, 0.3f);
            toast = new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            timerStyle = new GUIStyle(labelBold) { fontSize = 30, alignment = TextAnchor.UpperRight };
        }

        void OnGUI()
        {
            BuildStyles();
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            const float h = 1080f;

            DrawStats();
            DrawSpeed(w, h);
            DrawOrderCard(w);
            DrawPromptAndToast(w, h);
            if (showHelp) DrawHelp();
            if (paused) DrawPause(w, h);
        }

        void DrawStats()
        {
            if (!deliveries) return;
            GUI.Box(new Rect(20, 20, 300, 120), GUIContent.none, panel);
            GUI.Label(new Rect(36, 28, 280, 34), $"<b>₹ {deliveries.Money}</b>", new GUIStyle(label) { fontSize = 30 });
            GUI.Label(new Rect(36, 66, 280, 30), $"Deliveries: {deliveries.Deliveries}", label);
            string rating = deliveries.Deliveries > 0 ? $"{deliveries.AverageRating:0.0} / 5" : "-";
            GUI.Label(new Rect(36, 98, 280, 30), $"Rating: {rating}", label);
        }

        void DrawSpeed(float w, float h)
        {
            if (!scooter) return;
            GUI.Box(new Rect(w - 260, h - 140, 240, 120), GUIContent.none, panel);
            GUI.Label(new Rect(w - 250, h - 150, 200, 100), $"{scooter.SpeedKmh:0}", big);
            GUI.Label(new Rect(w - 80, h - 78, 60, 30), "km/h", small);
        }

        void DrawOrderCard(float w)
        {
            if (!deliveries) return;
            const float cardW = 560f;
            float x = (w - cardW) / 2f;
            var order = deliveries.CurrentOrder;

            switch (deliveries.CurrentState)
            {
                case DeliveryManager.State.WaitingForOrder:
                    GUI.Box(new Rect(x, 20, cardW, 56), GUIContent.none, panel);
                    GUI.Label(new Rect(x, 20, cardW, 56), "Waiting for orders...", centered);
                    break;

                case DeliveryManager.State.OrderOffered:
                    GUI.Box(new Rect(x, 20, cardW, 190), GUIContent.none, panel);
                    GUI.Label(new Rect(x + 18, 30, cardW, 32), "<color=#ffd34d>NEW ORDER</color>", labelBold);
                    GUI.Label(new Rect(x, 30, cardW - 18, 32), $"{Mathf.CeilToInt(deliveries.OfferTimeLeft)}s", timerStyle);
                    GUI.Label(new Rect(x + 18, 68, cardW - 36, 30), $"Pickup:  {order.restaurant.displayName}", label);
                    GUI.Label(new Rect(x + 18, 100, cardW - 36, 30), $"Drop:  {order.customer.displayName}", label);
                    GUI.Label(new Rect(x + 18, 140, cardW - 36, 30),
                        $"{order.routeMeters / 1000f:0.0} km     Pay ₹{order.pay}     Time {FormatTime(order.timeLimit)}", labelBold);
                    break;

                case DeliveryManager.State.GoingToRestaurant:
                case DeliveryManager.State.GoingToCustomer:
                    bool pickup = deliveries.CurrentState == DeliveryManager.State.GoingToRestaurant;
                    GUI.Box(new Rect(x, 20, cardW, 130), GUIContent.none, panel);
                    string step = pickup ? "<color=#ff9a3c>PICK UP</color>" : "<color=#6fe08a>DELIVER</color>";
                    GUI.Label(new Rect(x + 18, 30, cardW, 32), step, labelBold);
                    float t = deliveries.TimeLeft;
                    string timer = t >= 0f
                        ? (t < 20f ? $"<color=#ff6b6b>{FormatTime(t)}</color>" : FormatTime(t))
                        : $"<color=#ff6b6b>LATE {FormatTime(-t)}</color>";
                    GUI.Label(new Rect(x, 28, cardW - 18, 36), timer, timerStyle);
                    var point = pickup ? order.restaurant : order.customer;
                    GUI.Label(new Rect(x + 18, 68, cardW - 36, 30), point.displayName, label);
                    string crashes = !pickup && deliveries.CrashesThisOrder > 0
                        ? $"     <color=#ff6b6b>Food bumped x{deliveries.CrashesThisOrder}</color>"
                        : "";
                    GUI.Label(new Rect(x + 18, 104, cardW - 36, 30), $"{deliveries.DistanceToTarget:0} m away{crashes}", small);
                    break;
            }
        }

        void DrawPromptAndToast(float w, float h)
        {
            if (!deliveries) return;
            string p = deliveries.Prompt;
            if (!string.IsNullOrEmpty(p) && deliveries.CurrentState != DeliveryManager.State.OrderOffered)
            {
                GUI.Box(new Rect(w / 2f - 300, h - 190, 600, 60), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 300, h - 190, 600, 60), p, prompt);
            }
            else if (deliveries.CurrentState == DeliveryManager.State.OrderOffered)
            {
                GUI.Label(new Rect(w / 2f - 300, 214, 600, 40), p, prompt);
            }

            if (deliveries.HasMessage)
            {
                GUI.Box(new Rect(w / 2f - 380, h - 110, 760, 70), GUIContent.none, panel);
                GUI.Label(new Rect(w / 2f - 370, h - 110, 740, 70), deliveries.Message, toast);
            }
        }

        void DrawHelp()
        {
            GUI.Box(new Rect(20, 160, 360, 330), GUIContent.none, panel);
            GUI.Label(new Rect(36, 170, 330, 30), "Controls", labelBold);
            string[] lines =
            {
                "W / S      Throttle / brake",
                "A / D      Steer",
                "Space     Handbrake",
                "E            Accept / pick up / deliver",
                "Q            Decline order",
                "H            Horn",
                "R            Reset scooter",
                "Esc         Pause",
                "F1          Show / hide this panel"
            };
            for (int i = 0; i < lines.Length; i++)
                GUI.Label(new Rect(36, 206 + i * 30, 340, 30), lines[i], small);
        }

        void DrawPause(float w, float h)
        {
            GUI.Box(new Rect(0, 0, w, h), GUIContent.none, panel);
            GUI.Label(new Rect(0, h / 2f - 160, w, 60), "Paused", new GUIStyle(prompt) { fontSize = 48 });
            var buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 26 };
            if (GUI.Button(new Rect(w / 2f - 150, h / 2f - 70, 300, 56), "Resume", buttonStyle)) SetPaused(false);
            if (GUI.Button(new Rect(w / 2f - 150, h / 2f, 300, 56), "Reset scooter", buttonStyle))
            {
                SetPaused(false);
                if (scooter) scooter.ResetToSpawn();
            }
            if (GUI.Button(new Rect(w / 2f - 150, h / 2f + 70, 300, 56), "Quit", buttonStyle))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
