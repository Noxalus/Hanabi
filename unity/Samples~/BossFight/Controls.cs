using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BossFight
{
    /// <summary>The keyboard, with Unity's new input system or with the old one.</summary>
    internal static class Controls
    {
#if ENABLE_INPUT_SYSTEM
        public static Vector2 Move => new Vector2(Axis(Key.LeftArrow, Key.RightArrow), Axis(Key.DownArrow, Key.UpArrow));
        public static bool Shoot => IsDown(Key.Space);
        public static bool Slow => IsDown(Key.LeftShift);
        public static bool Restart => IsDown(Key.Enter);

        private static bool IsDown(Key key) => Keyboard.current != null && Keyboard.current[key].isPressed;
        private static int Axis(Key minus, Key plus) => (IsDown(plus) ? 1 : 0) - (IsDown(minus) ? 1 : 0);
#else
        public static Vector2 Move => new Vector2(Axis(KeyCode.LeftArrow, KeyCode.RightArrow), Axis(KeyCode.DownArrow, KeyCode.UpArrow));
        public static bool Shoot => Input.GetKey(KeyCode.Space);
        public static bool Slow => Input.GetKey(KeyCode.LeftShift);
        public static bool Restart => Input.GetKey(KeyCode.Return);

        private static int Axis(KeyCode minus, KeyCode plus) => (Input.GetKey(plus) ? 1 : 0) - (Input.GetKey(minus) ? 1 : 0);
#endif
    }
}
