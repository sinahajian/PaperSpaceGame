// Only the members SpaceGame uses, with the same names and shapes as the real Input System package.
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.InputSystem.Controls
{
    public class ButtonControl { public bool isPressed => false; public bool wasPressedThisFrame => false; }
    public class KeyControl : ButtonControl { }
    public class Vector2Control { public Vector2 ReadValue() => default; }
    public class TouchControl { public ButtonControl press => null; public Vector2Control position => null; public Vector2Control startPosition => null; }
}

namespace UnityEngine.InputSystem
{
    using UnityEngine.InputSystem.Controls;
    public class Keyboard
    {
        public static Keyboard current => null;
        public KeyControl aKey, dKey, wKey, sKey, rKey, spaceKey, enterKey, leftArrowKey, rightArrowKey, upArrowKey, downArrowKey;
    }
    public class Mouse
    {
        public static Mouse current => null;
        public ButtonControl leftButton => null;
    }
    public class Touchscreen
    {
        public static Touchscreen current => null;
        public IReadOnlyList<TouchControl> touches => null;
    }
}
