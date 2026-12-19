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
            (Kb != null && Kb.f1Key.wasPressedThisFrame) || (Pad != null && Pad.dpad.down.wasPressedThisFrame);

        /// <summary>City map: M, or d-pad up on a gamepad.</summary>
        public static bool MapPressed =>
            (Kb != null && Kb.mKey.wasPressedThisFrame) || (Pad != null && Pad.dpad.up.wasPressedThisFrame);

        public static bool PhonePressed =>
            (Kb != null && Kb.tabKey.wasPressedThisFrame) || (Pad != null && Pad.selectButton.wasPressedThisFrame);

        /// <summary>0, 1 or 2 when the 1 / 2 / 3 key was pressed this frame (phone tabs), otherwise -1.</summary>
        public static int PhoneTabKey =>
            Kb == null ? -1 :
            Kb.digit1Key.wasPressedThisFrame ? 0 :
            Kb.digit2Key.wasPressedThisFrame ? 1 :
            Kb.digit3Key.wasPressedThisFrame ? 2 : -1;

        /// <summary>Gamepad shoulder buttons: -1 previous phone tab, +1 next, 0 none.</summary>
        public static int PhoneTabCycle =>
            Pad == null ? 0 :
            Pad.rightShoulder.wasPressedThisFrame ? 1 :
            Pad.leftShoulder.wasPressedThisFrame ? -1 : 0;
    }
}
