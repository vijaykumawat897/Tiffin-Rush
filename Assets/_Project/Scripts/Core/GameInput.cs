using UnityEngine;
using UnityEngine.InputSystem;

namespace TiffinRush.Core
{
    /// <summary>
    /// One place that reads keyboard and gamepad, so gameplay code never talks to devices directly.
    /// Later this can be swapped for an Input Actions asset with key remapping.
    /// </summary>
    public static class GameInput
    {
        static Keyboard Kb => Keyboard.current;
        static Gamepad Pad => Gamepad.current;

        public static float Throttle
        {
            get
            {
                float v = 0f;
                if (Kb != null && (Kb.wKey.isPressed || Kb.upArrowKey.isPressed)) v = 1f;
                if (Pad != null) v = Mathf.Max(v, Pad.rightTrigger.ReadValue());
                return v;
            }
        }

        public static float Brake
        {
            get
            {
                float v = 0f;
                if (Kb != null && (Kb.sKey.isPressed || Kb.downArrowKey.isPressed)) v = 1f;
                if (Pad != null) v = Mathf.Max(v, Pad.leftTrigger.ReadValue());
                return v;
            }
        }

        public static float Steer
        {
            get
            {
                float v = 0f;
                if (Kb != null)
                {
                    if (Kb.aKey.isPressed || Kb.leftArrowKey.isPressed) v -= 1f;
                    if (Kb.dKey.isPressed || Kb.rightArrowKey.isPressed) v += 1f;
                }
                if (Pad != null)
                {
                    float stick = Pad.leftStick.ReadValue().x;
                    if (Mathf.Abs(stick) > Mathf.Abs(v)) v = stick;
                }
                return Mathf.Clamp(v, -1f, 1f);
            }
        }

        public static bool Handbrake =>
            (Kb != null && Kb.spaceKey.isPressed) || (Pad != null && Pad.buttonEast.isPressed);

        public static bool HornPressed =>
            (Kb != null && Kb.hKey.wasPressedThisFrame) || (Pad != null && Pad.leftStickButton.wasPressedThisFrame);

        public static bool InteractPressed =>
            (Kb != null && Kb.eKey.wasPressedThisFrame) || (Pad != null && Pad.buttonSouth.wasPressedThisFrame);

        public static bool DeclinePressed =>
            (Kb != null && Kb.qKey.wasPressedThisFrame) || (Pad != null && Pad.buttonWest.wasPressedThisFrame);

        public static bool ResetPressed =>
            (Kb != null && Kb.rKey.wasPressedThisFrame) || (Pad != null && Pad.dpad.up.wasPressedThisFrame);

        public static bool PausePressed =>
            (Kb != null && Kb.escapeKey.wasPressedThisFrame) || (Pad != null && Pad.startButton.wasPressedThisFrame);

        public static bool HelpPressed =>
            (Kb != null && Kb.f1Key.wasPressedThisFrame) || (Pad != null && Pad.selectButton.wasPressedThisFrame);
    }
}
