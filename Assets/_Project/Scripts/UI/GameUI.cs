using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;

namespace TiffinRush.UI
{
    /// <summary>
    /// Builds and runs all game UI: riding HUD, phone app, main menu, pause, settings and the
    /// end-of-shift summary. Everything is created in code when the scene starts and shown or
    /// hidden as GameFlow changes state.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        [Tooltip("Seconds the controls panel stays open after riding starts.")]
        public float helpAutoHideSeconds = 15f;

        public Canvas Canvas { get; private set; }
        public HudView Hud { get; private set; }
        public PhoneView Phone { get; private set; }
        public MainMenuView MainMenu { get; private set; }
        public PauseView Pause { get; private set; }
        public SettingsView Settings { get; private set; }
        public SummaryView Summary { get; private set; }
        public GarageView Garage { get; private set; }
        public CityMapView CityMap { get; private set; }

        AudioSource audioSource;
        AudioClip notifyClip;
        GameState state = GameState.Playing;

        void Awake()
        {
            Instance = this;
            EnsureEventSystem();

            var canvasGo = new GameObject("UI Canvas", typeof(RectTransform)) { layer = 5 };
            canvasGo.transform.SetParent(transform, false);
            Canvas = canvasGo.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // size by height, so wide screens get more room at the sides
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasGo.transform;

            var minimap = GetComponent<Minimap>() ? GetComponent<Minimap>() : FindFirstObjectByType<Minimap>();
            if (!minimap) minimap = gameObject.AddComponent<Minimap>();

            Hud = new HudView(root, minimap, helpAutoHideSeconds);
            Phone = new PhoneView(root, PlayNotify);
            Hud.PhoneOpen = () => Phone.IsOpen;
            Summary = new SummaryView(root);
            Garage = new GarageView(root);
            CityMap = new CityMapView(root);
            Pause = new PauseView(root, () => OpenSettings(Pause.Screen, Pause.FirstButton));
            MainMenu = new MainMenuView(root, () => OpenSettings(MainMenu.Screen, MainMenu.FirstButton));
            Settings = new SettingsView(root);

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            notifyClip = MakeNotifyClip();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (GameFlow.Instance) GameFlow.Instance.StateChanged -= OnStateChanged;
            if (RiderProfile.Instance) RiderProfile.Instance.LeveledUp -= OnLeveledUp;
            if (notifyClip) Destroy(notifyClip);
            CityMap?.Dispose();
        }

        void Start()
        {
            var flow = GameFlow.Instance;
            if (flow)
            {
                flow.StateChanged += OnStateChanged;
                flow.TryCloseOverlay = TryCloseOverlay;
            }
            if (RiderProfile.Instance) RiderProfile.Instance.LeveledUp += OnLeveledUp;
            OnStateChanged(flow ? flow.State : GameState.Playing);
        }

        void OnStateChanged(GameState newState)
        {
            state = newState;
            if (Settings.IsOpen) Settings.Close();

            Hud.Screen.Show(newState != GameState.MainMenu);
            MainMenu.Screen.Show(newState == GameState.MainMenu);
            Pause.Screen.Show(newState == GameState.Paused);
            Summary.Screen.Show(newState == GameState.ShiftSummary);
            Garage.Screen.Show(newState == GameState.Garage);
            CityMap.Screen.Show(newState == GameState.Map);
            if (newState == GameState.Map) CityMap.Open();
            else CityMap.Close();

            switch (newState)
            {
                case GameState.MainMenu:
                    MainMenu.Refresh();
                    UIFactory.Select(MainMenu.FirstButton);
                    break;
                case GameState.Paused:
                    UIFactory.Select(Pause.FirstButton);
                    break;
                case GameState.ShiftSummary:
                    Phone.SetOpen(false);
                    Summary.Refresh();
                    UIFactory.Select(Summary.FirstButton);
                    break;
                case GameState.Map:
                    // The phone only tucks away while the map is up; it comes back if it was open.
                    UIFactory.Select(CityMap.FirstButton);
                    break;
                case GameState.Garage:
                    Garage.Open();
                    UIFactory.Select(Garage.FirstButton);
                    break;
                default:
                    UIFactory.Deselect(); // so steering never moves a menu selection
                    break;
            }
        }

        void Update()
        {
            bool playing = state == GameState.Playing;
            if (Hud.Screen.Visible) Hud.Tick();
            Phone.Tick(playing);
            // E / Q answer offers only while the phone is out.
            if (DeliveryManager.Instance) DeliveryManager.Instance.PhoneOpen = playing && Phone.IsOpen;
            if (state == GameState.Garage) Garage.Tick();
            if (state == GameState.Map) CityMap.Tick();
            if (state == GameState.ShiftSummary)
            {
                Summary.Tick(Time.unscaledDeltaTime);
                if (Summary.Animating && GameInput.InteractPressed) Summary.Skip();
            }

            // Keep a selection in menus for keyboard and gamepad users (mouse clicks on empty space clear it).
            if (!playing && EventSystem.current && !EventSystem.current.currentSelectedGameObject && AnyNavigationInput())
            {
                if (Settings.IsOpen) return;
                if (state == GameState.MainMenu) UIFactory.Select(MainMenu.FirstButton);
                else if (state == GameState.Paused) UIFactory.Select(Pause.FirstButton);
                else if (state == GameState.ShiftSummary) UIFactory.Select(Summary.FirstButton);
                else if (state == GameState.Garage) UIFactory.Select(Garage.FirstButton);
                else if (state == GameState.Map) UIFactory.Select(CityMap.FirstButton);
            }
        }

        static bool AnyNavigationInput()
        {
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return (pad != null && (pad.dpad.ReadValue().sqrMagnitude > 0.1f || pad.leftStick.ReadValue().sqrMagnitude > 0.25f)) ||
                   (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
                                   kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame));
        }

        /// <summary>Opens Settings on top of a menu, hiding that menu until Settings closes.</summary>
        public void OpenSettings(UIScreen from, Selectable returnTo)
        {
            var openedIn = state;
            from.Show(false);
            Settings.Open(() =>
            {
                if (state != openedIn) return;
                from.Show(true);
                UIFactory.Select(returnTo);
            });
        }

        bool TryCloseOverlay()
        {
            if (!Settings.IsOpen) return false;
            Settings.Close();
            return true;
        }

        void OnLeveledUp(int level)
        {
            if (DeliveryManager.Instance) DeliveryManager.Instance.ShowMessage($"LEVEL UP!  You are now level {level}.", 4f);
        }

        void PlayNotify()
        {
            if (audioSource && notifyClip) audioSource.PlayOneShot(notifyClip, 0.5f);
        }

        static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>()) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        /// <summary>Two quick rising beeps, generated so no sound file is needed yet.</summary>
        static AudioClip MakeNotifyClip()
        {
            const int rate = 44100;
            const float length = 0.32f;
            int samples = (int)(rate * length);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                bool second = t >= 0.15f;
                float local = second ? t - 0.15f : t;
                float freq = second ? 1320f : 880f;
                float env = Mathf.Clamp01(local / 0.01f) * Mathf.Clamp01((0.13f - local) / 0.06f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.6f;
            }
            var clip = AudioClip.Create("Order Ping", samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
