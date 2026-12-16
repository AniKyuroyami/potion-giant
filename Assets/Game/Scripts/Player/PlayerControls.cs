using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotionGiant
{
    /// <summary>
    /// The player's input actions, built in code (no dependency on the .inputactions asset).
    /// Keyboard + mouse: WASD / arrows, mouse look, Space, Shift. Gamepad: left stick, right stick, South,
    /// left trigger (hold to sprint) or left stick press (toggle sprint), East to crouch.
    /// The on-screen controls (TouchControls) feed the same properties through TouchInput, so whoever reads this class
    /// does not care which device the player holds.
    /// Reading an action is allocation-free and returns zero / false when no device is connected.
    /// </summary>
    public sealed class PlayerControls : IDisposable
    {
        readonly InputAction move;
        readonly InputAction lookMouse;
        readonly InputAction lookStick;
        readonly InputAction jump;
        readonly InputAction sprintHold;
        readonly InputAction sprintToggle;
        readonly InputAction crouch;
        bool disposed;

        public PlayerControls()
        {
            move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick", processors: "StickDeadzone");

            lookMouse = new InputAction("LookMouse", InputActionType.Value, expectedControlType: "Vector2");
            lookMouse.AddBinding("<Mouse>/delta");

            lookStick = new InputAction("LookStick", InputActionType.Value, expectedControlType: "Vector2");
            lookStick.AddBinding("<Gamepad>/rightStick", processors: "StickDeadzone");

            jump = new InputAction("Jump", InputActionType.Button);
            jump.AddBinding("<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");

            sprintHold = new InputAction("Sprint", InputActionType.Button);
            sprintHold.AddBinding("<Keyboard>/leftShift");
            sprintHold.AddBinding("<Keyboard>/rightShift");
            sprintHold.AddBinding("<Gamepad>/leftTrigger");

            sprintToggle = new InputAction("SprintToggle", InputActionType.Button);
            sprintToggle.AddBinding("<Gamepad>/leftStickPress");

            crouch = new InputAction("Crouch", InputActionType.Button);
            crouch.AddBinding("<Keyboard>/c");
#if !UNITY_WEBGL || UNITY_EDITOR
            crouch.AddBinding("<Keyboard>/leftCtrl");      // not in a browser: Ctrl+W (crouch and walk) would close the tab
#endif
            crouch.AddBinding("<Gamepad>/buttonEast");
        }

        public void Enable()
        {
            if (disposed) return;
            move.Enable();
            lookMouse.Enable();
            lookStick.Enable();
            jump.Enable();
            sprintHold.Enable();
            sprintToggle.Enable();
            crouch.Enable();
        }

        public void Disable()
        {
            if (disposed) return;
            move.Disable();
            lookMouse.Disable();
            lookStick.Disable();
            jump.Disable();
            sprintHold.Disable();
            sprintToggle.Disable();
            crouch.Disable();
        }

        /// <summary>x = strafe (right positive), y = forward. Magnitude 0..1.</summary>
        public Vector2 Move
        {
            get
            {
                Vector2 m = move.ReadValue<Vector2>();
                return TouchInput.Active ? Vector2.ClampMagnitude(m + TouchInput.Move, 1f) : m;
            }
        }
        /// <summary>Mouse movement since the last frame in counts (not scaled by time), or the same amount of finger drag.
        /// While the fingers are in charge the mouse is ignored: Windows moves the pointer along with every touch.</summary>
        public Vector2 MouseDelta { get { return TouchInput.Active ? TouchInput.LookCounts : lookMouse.ReadValue<Vector2>(); } }
        /// <summary>Right stick, -1..1 per axis (scale by time).</summary>
        public Vector2 StickLook { get { return lookStick.ReadValue<Vector2>(); } }
        public bool JumpPressed { get { return jump.WasPressedThisFrame() || TouchInput.JumpPressed; } }
        public bool SprintHeld { get { return sprintHold.IsPressed() || TouchInput.SprintHeld; } }
        /// <summary>Held on keyboard and gamepad; the on-screen button switches it on and off.</summary>
        public bool CrouchHeld { get { return crouch.IsPressed() || TouchInput.CrouchHeld; } }
        public bool SprintTogglePressed { get { return sprintToggle.WasPressedThisFrame(); } }

        public void Dispose()
        {
            if (disposed) return;
            Disable();
            disposed = true;
            move.Dispose();
            lookMouse.Dispose();
            lookStick.Dispose();
            jump.Dispose();
            sprintHold.Dispose();
            sprintToggle.Dispose();
            crouch.Dispose();
        }
    }
}
