using SpaceGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceGame.Unity
{
    /// <summary>Relative one-finger steering with automatic fire; keyboard controls also supported.</summary>
    public sealed class PlayerInput
    {
        private int activeTouch = -1;
        private Vector2 lastPosition;
        public bool HasTouchScreen => Touchscreen.current != null;

        public void Reset() { activeTouch = -1; }

        public GameInput Read(float worldHeight, float shipSpeed)
        {
            var move = Vector2.zero;
            bool fire = false;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) move.x -= 1f;
                if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) move.x += 1f;
                if (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed) move.y -= 1f;
                if (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed) move.y += 1f;
                fire = keyboard.spaceKey.isPressed;
            }
            if (Mouse.current != null) fire |= Mouse.current.leftButton.isPressed;
            var touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var touches = touchscreen.touches;
                if (activeTouch >= touches.Count || (activeTouch >= 0 && !touches[activeTouch].press.isPressed))
                    activeTouch = -1;
                if (activeTouch < 0)
                    for (int i = 0; i < touches.Count; i++)
                        if (touches[i].press.isPressed)
                        {
                            activeTouch = i;
                            lastPosition = touches[i].position.ReadValue();
                            break;
                        }
                if (activeTouch >= 0)
                {
                    var position = touches[activeTouch].position.ReadValue();
                    // Relative movement avoids snapping the ship underneath the finger.
                    // Discard excess movement at the speed limit, so there is no trailing drift.
                    float dt = Mathf.Min(Time.deltaTime, .1f);
                    if (dt > 0)
                        move += (position - lastPosition) * (worldHeight / Screen.height / (shipSpeed * dt));
                    lastPosition = position;
                    fire = true;
                }
            }
            move = Vector2.ClampMagnitude(move, 1f);
            return new GameInput(new Vec2(move.x, move.y), fire);
        }

        /// <summary>R or Enter starts a new game after game over.</summary>
        public bool RestartPressed()
        {
            var keyboard = Keyboard.current;
            return keyboard != null && (keyboard.rKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame);
        }
    }
}
