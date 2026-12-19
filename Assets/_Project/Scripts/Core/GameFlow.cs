using System;
using UnityEngine;
using TiffinRush.CameraSystem;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.Core
{
    public enum GameState
    {
        MainMenu,
        Playing,
        Paused,
        ShiftSummary,
        Garage,
        Map
    }

    /// <summary>
    /// Top-level game state: main menu, riding, paused, end-of-shift summary.
    /// Time only runs while Playing. UI screens listen to StateChanged to show themselves.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public class GameFlow : MonoBehaviour
    {
        public static GameFlow Instance { get; private set; }

        [Tooltip("Open on the main menu. Turn off to jump straight into riding while testing.")]
        public bool startOnMainMenu = true;

        /// <summary>Tests set this to skip (false) or force (true) the main menu.</summary>
        public static bool? StartOnMainMenuOverride;

        public GameState State { get; private set; } = GameState.Playing;
        public event Action<GameState> StateChanged;

        /// <summary>Set by the settings screen while it is open, so Esc closes it first.</summary>
        public Func<bool> TryCloseOverlay { get; set; }

        ScooterController scooter;
        FollowCamera followCamera;
        MenuCameraOrbit menuOrbit;

        void Awake()
        {
            Instance = this;
            GameSettings.EnsureLoaded();
            GameSettings.Apply();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            followCamera = FindFirstObjectByType<FollowCamera>();
            menuOrbit = FindFirstObjectByType<MenuCameraOrbit>();
            Enter((StartOnMainMenuOverride ?? startOnMainMenu) ? GameState.MainMenu : GameState.Playing);
        }

        void Update()
        {
            if (GameInput.MapPressed)
            {
                if (State == GameState.Playing) OpenMap();
                else if (State == GameState.Map) CloseMap();
            }
            if (!GameInput.PausePressed) return;
            if (TryCloseOverlay != null && TryCloseOverlay()) return;
            if (State == GameState.Playing) Pause();
            else if (State == GameState.Paused) Resume();
            else if (State == GameState.Garage) CloseGarage();
            else if (State == GameState.Map) CloseMap();
        }

        public void Enter(GameState state)
        {
            State = state;
            bool playing = state == GameState.Playing;
            Time.timeScale = playing ? 1f : 0f;
            AudioListener.pause = !playing;
            if (scooter) scooter.InputEnabled = playing;

            bool menu = state == GameState.MainMenu;
            if (menuOrbit) menuOrbit.enabled = menu;
            if (followCamera)
            {
                bool wasEnabled = followCamera.enabled;
                followCamera.enabled = !menu;
                if (!menu && !wasEnabled) followCamera.SnapToTarget();
            }
            StateChanged?.Invoke(state);
        }

        public void Pause() { if (State == GameState.Playing) Enter(GameState.Paused); }
        public void Resume() { if (State == GameState.Paused) Enter(GameState.Playing); }

        /// <summary>Opens the full-screen city map (time stops while it is open).</summary>
        public void OpenMap() { if (State == GameState.Playing) Enter(GameState.Map); }
        public void CloseMap() { if (State == GameState.Map) Enter(GameState.Playing); }

        /// <summary>Opens the garage screen (time stops while shopping).</summary>
        public void OpenGarage() { if (State == GameState.Playing) Enter(GameState.Garage); }

        public void CloseGarage()
        {
            if (State != GameState.Garage) return;
            if (RiderProfile.Instance) RiderProfile.Instance.Save();
            Enter(GameState.Playing);
        }

        /// <summary>Main menu: carry on from the save (or the summary, if a shift had just ended).</summary>
        public void Continue()
        {
            var shift = ShiftManager.Instance;
            Enter(shift && shift.SummaryVisible ? GameState.ShiftSummary : GameState.Playing);
        }

        /// <summary>Main menu: wipe progress and start as a new rider.</summary>
        public void NewGame()
        {
            if (RiderProfile.Instance) RiderProfile.Instance.ResetProgress();
            if (scooter)
            {
                scooter.ResetToSpawn();
                var fuel = scooter.GetComponent<ScooterFuel>();
                if (fuel) fuel.RefillAll();
            }
            if (ShiftManager.Instance) ShiftManager.Instance.RestartShift();
            if (DeliveryManager.Instance) DeliveryManager.Instance.Restart();
            Enter(GameState.Playing);
        }

        public void ToMainMenu()
        {
            if (RiderProfile.Instance) RiderProfile.Instance.Save();
            Enter(GameState.MainMenu);
        }

        public void QuitGame()
        {
            if (RiderProfile.Instance) RiderProfile.Instance.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
