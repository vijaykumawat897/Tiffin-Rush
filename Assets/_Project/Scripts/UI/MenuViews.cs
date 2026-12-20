using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TiffinRush.Core;

namespace TiffinRush.UI
{
    /// <summary>Shared pieces for full-screen menus.</summary>
    static class MenuParts
    {
        public static UIScreen Overlay(RectTransform parent, string name, Color dim, out RectTransform root)
        {
            root = UIFactory.Rect(parent, name).Stretch();
            if (dim.a > 0f)
            {
                var back = UIFactory.Solid(root, "Dim", dim);
                back.rectTransform.Stretch();
                back.raycastTarget = true; // block clicks to anything behind
            }
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<UIScreen>();
            screen.SetImmediate(false);
            return screen;
        }

        public static RectTransform Card(RectTransform parent, Vector2 size)
        {
            return UIFactory.Panel(parent, "Card", UIPalette.PanelSolid).rectTransform.Place(UIFactory.Center, Vector2.zero, size);
        }

        public static RectTransform ButtonColumn(RectTransform parent, Vector2 anchor, Vector2 position, float width, float spacing = 14f)
        {
            var col = UIFactory.Rect(parent, "Buttons").Place(anchor, position, new Vector2(width, 0f));
            UIFactory.Column(col, spacing);
            var fitter = col.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return col;
        }

        public static Button AddButton(RectTransform column, string label, Action onClick, bool primary = false, float height = 62f)
        {
            var b = UIFactory.Button(column, label, onClick, 26f, primary);
            var le = b.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return b;
        }
    }

    // ==================================================================== Main menu

    public class MainMenuView
    {
        public readonly UIScreen Screen;
        readonly Button continueButton, newGameButton, settingsButton;
        readonly UIOptionButton cityButton;
        readonly TextMeshProUGUI riderInfo, cityValue, cityBlurb;
        readonly Action openSettings;
        bool confirmNewGame;

        public MainMenuView(RectTransform parent, Action onSettings)
        {
            openSettings = onSettings;
            Screen = MenuParts.Overlay(parent, "Main Menu", Color.clear, out var root);

            var side = UIFactory.Solid(root, "Side", new Color(0.03f, 0.03f, 0.05f, 0.78f)).rectTransform;
            side.anchorMin = Vector2.zero;
            side.anchorMax = new Vector2(0f, 1f);
            side.pivot = new Vector2(0f, 0.5f);
            side.offsetMin = Vector2.zero;
            side.offsetMax = new Vector2(680f, 0f);
            var stripe = UIFactory.Solid(side, "Stripe", UIPalette.Brand).rectTransform;
            stripe.anchorMin = new Vector2(1f, 0f);
            stripe.anchorMax = Vector2.one;
            stripe.pivot = new Vector2(1f, 0.5f);
            stripe.offsetMin = new Vector2(-6f, 0f);
            stripe.offsetMax = Vector2.zero;

            string[] words = GameBranding.GameName.ToUpperInvariant().Split(' ');
            string title = words.Length > 1
                ? string.Join(" ", words, 0, words.Length - 1) + "\n" + UIFormat.Colored(words[words.Length - 1], UIPalette.Brand)
                : words[0];
            var titleText = UIFactory.Text(side, "Title", title, 112f, UIPalette.Text, bold: true);
            titleText.textWrappingMode = TextWrappingModes.Normal;
            titleText.lineSpacing = -18f;
            titleText.rectTransform.TopStrip(110f, 240f, 110f, 40f);
            var tagline = UIFactory.Text(side, "Tagline", GameBranding.Tagline, 28f, UIPalette.TextDim);
            tagline.rectTransform.TopStrip(356f, 40f, 114f, 40f);

            riderInfo = UIFactory.Text(side, "Rider", "", 22f, UIPalette.Yellow);
            riderInfo.rectTransform.TopStrip(404f, 32f, 114f, 40f);

            var col = MenuParts.ButtonColumn(side, UIFactory.TopLeft, new Vector2(110f, -470f), 420f);
            cityButton = AddCityRow(col, out cityValue);
            continueButton = MenuParts.AddButton(col, "Continue", () => GameFlow.Instance?.Continue(), true, 68f);
            newGameButton = MenuParts.AddButton(col, "New game", OnNewGame);
            settingsButton = MenuParts.AddButton(col, "Settings", () => openSettings());
            MenuParts.AddButton(col, "Quit to desktop", () => GameFlow.Instance?.QuitGame());

            var version = UIFactory.Text(side, "Version", $"v{GameBranding.Version}", 18f, UIPalette.TextDim);
            version.rectTransform.Place(UIFactory.BottomLeft, new Vector2(114f, 36f), new Vector2(500f, 26f));
            var controls = UIFactory.Text(side, "Controls", "Mouse, keyboard or gamepad", 18f, UIPalette.TextDim);
            controls.rectTransform.Place(UIFactory.BottomLeft, new Vector2(114f, 64f), new Vector2(500f, 26f));
            cityBlurb = UIFactory.Text(side, "City Info", "", 18f, UIPalette.TextDim);
            cityBlurb.textWrappingMode = TextWrappingModes.Normal;
            cityBlurb.rectTransform.Place(UIFactory.BottomLeft, new Vector2(114f, 100f), new Vector2(520f, 52f));
        }

        static UIOptionButton AddCityRow(RectTransform column, out TextMeshProUGUI value)
        {
            var img = UIFactory.Panel(column, "City", Color.white, UIFactory.RoundedSmall);
            img.raycastTarget = true;
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 62f;
            var button = img.gameObject.AddComponent<UIOptionButton>();
            UIFactory.StyleButton(button, false);
            var label = UIFactory.Text(img.transform, "Label", "City", 24f, UIPalette.TextDim);
            label.rectTransform.Stretch(22f, 0f, 260f, 0f);
            value = UIFactory.Text(img.transform, "Value", "", 26f, UIPalette.Yellow, TextAlignmentOptions.Right, true);
            value.rectTransform.Stretch(90f, 0f, 22f, 0f);
            button.Step = step =>
            {
                // Next city whose scene is in the build; switching loads it behind the menu.
                int n = CityCatalog.All.Length;
                int current = Mathf.Max(0, CityCatalog.IndexOfScene(CityCatalog.Current.scene));
                for (int k = 1; k < n; k++)
                {
                    int i = ((current + step * k) % n + n) % n;
                    if (!CityCatalog.IsAvailable(CityCatalog.All[i])) continue;
                    GameFlow.Instance?.SwitchCity(i);
                    return;
                }
            };
            return button;
        }

        static bool HasProgress
        {
            get
            {
                var p = RiderProfile.Instance;
                return p && (p.Deliveries > 0 || p.ShiftNumber > 1 || p.Money != p.startingMoney);
            }
        }

        public void Refresh()
        {
            confirmNewGame = false;
            var city = CityCatalog.Current;
            cityValue.text = $"<color=#A8AFBD>\u2039</color>  {city.name}  <color=#A8AFBD>\u203A</color>";
            cityBlurb.text = city.blurb + (city.id == "jaipur" ? "\nMap data \u00A9 OpenStreetMap contributors" : "");
            bool progress = HasProgress;
            continueButton.Label().text = progress ? "Continue" : "Start riding";
            newGameButton.gameObject.SetActive(progress);
            newGameButton.Label().text = "New game";
            var p = RiderProfile.Instance;
            riderInfo.text = progress && p
                ? $"Level {p.Level}   \u00B7   {UIFormat.Money(p.Money)}   \u00B7   Shift {p.ShiftNumber}   \u00B7   {p.Deliveries} deliveries"
                : "";
        }

        /// <summary>The city row right after switching city (so Left / Right keeps flicking through), else Continue.</summary>
        public Selectable FirstButton => GameFlow.JustSwitchedCity ? cityButton : continueButton;

        void OnNewGame()
        {
            if (!confirmNewGame)
            {
                confirmNewGame = true;
                newGameButton.Label().text = UIFormat.Colored("Wipe progress? Click again", UIPalette.Red);
                return;
            }
            GameFlow.Instance?.NewGame();
        }
    }

    // ==================================================================== Pause

    public class PauseView
    {
        public readonly UIScreen Screen;
        public readonly Selectable FirstButton;

        public PauseView(RectTransform parent, Action onSettings)
        {
            Screen = MenuParts.Overlay(parent, "Pause", UIPalette.Dim, out var root);
            var card = MenuParts.Card(root, new Vector2(480f, 640f));
            var title = UIFactory.Text(card, "Title", "Paused", 52f, UIPalette.Text, TextAlignmentOptions.Center, true);
            title.rectTransform.TopStrip(30f, 64f);

            var col = MenuParts.ButtonColumn(card, UIFactory.TopCenter, new Vector2(0f, -120f), 380f);
            FirstButton = MenuParts.AddButton(col, "Resume", () => GameFlow.Instance?.Resume(), true);
            MenuParts.AddButton(col, "Settings", () => onSettings());
            MenuParts.AddButton(col, "Reset scooter", () =>
            {
                var scooter = UnityEngine.Object.FindFirstObjectByType<Vehicle.ScooterController>();
                if (scooter) scooter.ResetToSpawn();
                GameFlow.Instance?.Resume();
            });
            MenuParts.AddButton(col, "End shift now", () => ShiftManager.Instance?.EndShiftNow());
            MenuParts.AddButton(col, "Main menu", () => GameFlow.Instance?.ToMainMenu());
            MenuParts.AddButton(col, "Save and quit", () => GameFlow.Instance?.QuitGame());
        }
    }

    // ==================================================================== Settings

    public class SettingsView
    {
        public readonly UIScreen Screen;
        readonly List<(UIOptionButton button, TextMeshProUGUI value, Func<string> read)> rows =
            new List<(UIOptionButton, TextMeshProUGUI, Func<string>)>();
        readonly Button backButton;
        Action onClose;

        public bool IsOpen => Screen.Visible;

        public SettingsView(RectTransform parent)
        {
            Screen = MenuParts.Overlay(parent, "Settings", UIPalette.Dim, out var root);
            var card = MenuParts.Card(root, new Vector2(760f, 640f));
            var title = UIFactory.Text(card, "Title", "Settings", 48f, UIPalette.Text, TextAlignmentOptions.Center, true);
            title.rectTransform.TopStrip(28f, 60f);

            var col = MenuParts.ButtonColumn(card, UIFactory.TopCenter, new Vector2(0f, -110f), 660f, 10f);

            AddRow(col, "Master volume", () => $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%", step =>
                GameSettings.MasterVolume = Mathf.Clamp01(Mathf.Round(GameSettings.MasterVolume * 10f + step) / 10f));
            AddRow(col, "Display mode", () => GameSettings.Fullscreen ? "Fullscreen" : "Windowed", step =>
                GameSettings.Fullscreen = !GameSettings.Fullscreen);
            AddRow(col, "Resolution", ResolutionText, step =>
            {
                var sizes = GameSettings.Resolutions;
                int i = CurrentResolutionIndex(sizes);
                GameSettings.ResolutionIndex = (i + step + sizes.Count) % sizes.Count;
            });
            AddRow(col, "Graphics quality", () =>
            {
                var names = QualitySettings.names;
                int i = Mathf.Clamp(GameSettings.QualityIndex, 0, names.Length - 1);
                return names.Length > 0 ? names[i] : "-";
            }, step =>
            {
                int n = QualitySettings.names.Length;
                if (n > 0) GameSettings.QualityIndex = (Mathf.Clamp(GameSettings.QualityIndex, 0, n - 1) + step + n) % n;
            });
            AddRow(col, "V-Sync", () => GameSettings.VSync ? "On" : "Off", step => GameSettings.VSync = !GameSettings.VSync);
            AddRow(col, "Minimap", () => GameSettings.MinimapNorthUp ? "North up" : "Turns with you", step =>
                GameSettings.MinimapNorthUp = !GameSettings.MinimapNorthUp);

            backButton = UIFactory.Button(card, "Back", Close, 26f, true);
            ((RectTransform)backButton.transform).Place(UIFactory.BottomCenter, new Vector2(0f, 30f), new Vector2(300f, 62f));
            var hint = UIFactory.Text(card, "Hint", "Click a row, or use Left / Right to change it", 17f, UIPalette.TextDim, TextAlignmentOptions.Center);
            hint.rectTransform.Place(UIFactory.BottomCenter, new Vector2(0f, 100f), new Vector2(660f, 26f));
        }

        static int CurrentResolutionIndex(List<Vector2Int> sizes)
        {
            if (GameSettings.ResolutionIndex >= 0 && GameSettings.ResolutionIndex < sizes.Count) return GameSettings.ResolutionIndex;
            int i = sizes.IndexOf(new Vector2Int(UnityEngine.Screen.width, UnityEngine.Screen.height));
            return i >= 0 ? i : sizes.Count - 1;
        }

        static string ResolutionText()
        {
            var sizes = GameSettings.Resolutions;
            var s = sizes[CurrentResolutionIndex(sizes)];
            return $"{s.x} x {s.y}";
        }

        void AddRow(RectTransform column, string label, Func<string> read, Action<int> change)
        {
            var img = UIFactory.Panel(column, label, Color.white, UIFactory.RoundedSmall);
            img.raycastTarget = true;
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = 58f;
            var button = img.gameObject.AddComponent<UIOptionButton>();
            UIFactory.StyleButton(button, false);

            var l = UIFactory.Text(img.transform, "Label", label, 24f, UIPalette.Text);
            l.rectTransform.Stretch(22f, 0f, 300f, 0f);
            var v = UIFactory.Text(img.transform, "Value", "", 24f, UIPalette.Yellow, TextAlignmentOptions.Right, true);
            v.rectTransform.Stretch(300f, 0f, 22f, 0f);

            button.Step = step =>
            {
                change(step);
                GameSettings.Apply();
                v.text = Arrows(read());
            };
            rows.Add((button, v, read));
        }

        static string Arrows(string value) => $"<color=#A8AFBD>\u2039</color>  {value}  <color=#A8AFBD>\u203A</color>";

        public void Open(Action closed)
        {
            onClose = closed;
            GameSettings.EnsureLoaded();
            foreach (var r in rows) r.value.text = Arrows(r.read());
            Screen.Show(true);
            UIFactory.Select(rows[0].button);
        }

        public void Close()
        {
            if (!Screen.Visible) return;
            GameSettings.Save();
            Screen.Show(false);
            var callback = onClose;
            onClose = null;
            callback?.Invoke();
        }
    }

    // ==================================================================== Shift summary

    public class SummaryView
    {
        public readonly UIScreen Screen;
        public readonly Selectable FirstButton;
        readonly TextMeshProUGUI title;
        readonly TextMeshProUGUI[] values, labels;
        // Count-up animation: each row slides in after the one before, numbers roll up to their value.
        readonly System.Func<float, string>[] rowText = new System.Func<float, string>[Labels.Length];
        float animTime = -1f;
        const float RowDelay = 0.28f, CountTime = 0.7f;

        /// <summary>True while rows are still rolling in.</summary>
        public bool Animating => animTime >= 0f && animTime < RowDelay * Labels.Length + CountTime;

        static readonly string[] Labels =
            { "Deliveries", "Earned", "Fuel, repairs, fines", "Take-home", "Average rating", "XP gained", "Level", "Wallet" };

        public SummaryView(RectTransform parent)
        {
            Screen = MenuParts.Overlay(parent, "Shift Summary", UIPalette.Dim, out var root);
            var card = MenuParts.Card(root, new Vector2(680f, 660f));
            title = UIFactory.Text(card, "Title", "", 46f, UIPalette.Text, TextAlignmentOptions.Center, true);
            title.rectTransform.TopStrip(30f, 58f);
            var sub = UIFactory.Text(card, "Sub", "Here's how today went.", 20f, UIPalette.TextDim, TextAlignmentOptions.Center);
            sub.rectTransform.TopStrip(88f, 28f);

            values = new TextMeshProUGUI[Labels.Length];
            labels = new TextMeshProUGUI[Labels.Length];
            for (int i = 0; i < Labels.Length; i++)
            {
                float top = 136f + i * 46f;
                if (i % 2 == 0)
                    UIFactory.Panel(card, "Stripe", UIPalette.Card, UIFactory.RoundedSmall).rectTransform.TopStrip(top - 4f, 44f, 40f, 40f);
                var l = labels[i] = UIFactory.Text(card, Labels[i], Labels[i], 23f, UIPalette.TextDim);
                l.rectTransform.TopStrip(top, 36f, 64f, 340f);
                values[i] = UIFactory.Text(card, Labels[i] + " Value", "", 24f, UIPalette.Text, TextAlignmentOptions.Right, true);
                values[i].rectTransform.TopStrip(top, 36f, 300f, 64f);
            }

            var next = UIFactory.Button(card, "Start next shift", () => ShiftManager.Instance?.StartNextShift(), 26f, true);
            ((RectTransform)next.transform).Place(UIFactory.BottomLeft, new Vector2(50f, 36f), new Vector2(300f, 64f));
            var menu = UIFactory.Button(card, "Main menu", () => GameFlow.Instance?.ToMainMenu(), 26f);
            ((RectTransform)menu.transform).Place(UIFactory.BottomRight, new Vector2(-50f, 36f), new Vector2(270f, 64f));
            FirstButton = next;
        }

        public void Refresh()
        {
            var shift = ShiftManager.Instance;
            var profile = RiderProfile.Instance;
            if (!shift) return;
            var s = shift.Stats;
            title.text = $"Shift {(profile ? profile.ShiftNumber : 1)} complete";
            float avg = s.deliveries > 0 ? s.starsTotal / (float)s.deliveries : 0f;
            int takeHome = s.earned - s.fuelSpent, wallet = profile ? profile.Money : 0;
            int Roll(int value, float t) => Mathf.RoundToInt(value * t);
            rowText[0] = t => $"{Roll(s.deliveries, t)}  <size=80%><color=#A8AFBD>({Roll(s.onTime, t)} on time)</color></size>";
            rowText[1] = t => UIFormat.Money(Roll(s.earned, t));
            rowText[2] = t => UIFormat.Colored(UIFormat.Money(-Roll(s.fuelSpent, t)), UIPalette.Red);
            rowText[3] = t => UIFormat.Colored(UIFormat.Money(Roll(takeHome, t)), takeHome >= 0 ? UIPalette.Green : UIPalette.Red);
            rowText[4] = t => s.deliveries > 0 ? $"{avg * t:0.0} / 5" : "-";
            rowText[5] = t => $"+{Roll(s.xpGained, t)} XP";
            rowText[6] = t => !profile ? "-" : profile.Level > s.levelAtStart && t >= 1f
                ? UIFormat.Colored($"{s.levelAtStart} -> {profile.Level}  LEVEL UP!", UIPalette.Yellow)
                : $"{(t >= 1f ? profile.Level : s.levelAtStart)}";
            rowText[7] = t => profile ? UIFormat.Money(wallet - takeHome + Roll(takeHome, t)) : "-";
            animTime = 0f;
            Tick(0f);
        }

        /// <summary>Runs the roll-in animation (unscaled time: the game is paused here).</summary>
        public void Tick(float deltaTime)
        {
            if (animTime < 0f) return;
            animTime += deltaTime;
            for (int i = 0; i < Labels.Length; i++)
            {
                if (rowText[i] == null) continue;
                float local = animTime - i * RowDelay;
                float fade = Mathf.Clamp01(local / 0.2f);
                float count = Mathf.Clamp01(local / CountTime);
                count = 1f - (1f - count) * (1f - count) * (1f - count); // ease out
                labels[i].alpha = fade;
                values[i].alpha = fade;
                values[i].text = rowText[i](count);
            }
        }

        /// <summary>Shows the final numbers at once (a click or key press while rolling).</summary>
        public void Skip()
        {
            if (!Animating || animTime < 0.2f) return; // not the key press that ended the shift
            animTime = RowDelay * Labels.Length + CountTime;
            Tick(0f);
        }
    }
}
