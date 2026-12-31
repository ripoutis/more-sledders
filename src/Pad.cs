using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace MoreSledders
{
    public enum PadButton
    {
        None,
        Cross,
        Circle,
        Square,
        Triangle,
        L1,
        R1,
        L2,
        R2,
        L3,
        R3,
        Share,
        Options,
        Touchpad,
        DpadUp,
        DpadDown,
        DpadLeft,
        DpadRight
    }

    public static class Pad
    {
        public static bool Active { get; internal set; }
        private static Vector2 lastMouse;
        private static readonly PadButton[] all = (PadButton[])Enum.GetValues(typeof(PadButton));

        public static Gamepad Current { get { return Gamepad.current; } }

        public static bool Connected { get { return Current != null; } }

        public static bool HasTouchpad { get { return Current is DualShockGamepad; } }

        public static ButtonControl Control(PadButton button)
        {
            var pad = Current;
            if (pad == null) return null;
            switch (button)
            {
                case PadButton.Cross: return pad.buttonSouth;
                case PadButton.Circle: return pad.buttonEast;
                case PadButton.Square: return pad.buttonWest;
                case PadButton.Triangle: return pad.buttonNorth;
                case PadButton.L1: return pad.leftShoulder;
                case PadButton.R1: return pad.rightShoulder;
                case PadButton.L2: return pad.leftTrigger;
                case PadButton.R2: return pad.rightTrigger;
                case PadButton.L3: return pad.leftStickButton;
                case PadButton.R3: return pad.rightStickButton;
                case PadButton.Share: return pad.selectButton;
                case PadButton.Options: return pad.startButton;
                case PadButton.DpadUp: return pad.dpad.up;
                case PadButton.DpadDown: return pad.dpad.down;
                case PadButton.DpadLeft: return pad.dpad.left;
                case PadButton.DpadRight: return pad.dpad.right;
                case PadButton.Touchpad:
                    var ds = pad as DualShockGamepad;
                    return ds != null ? ds.touchpadButton : null;
            }
            return null;
        }

        public static bool Held(PadButton button)
        {
            try
            {
                var c = Control(button);
                return c != null && c.isPressed;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        public static bool Pressed(PadButton button)
        {
            try
            {
                var c = Control(button);
                return c != null && c.wasPressedThisFrame;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        public static bool Combo(PadButton a, PadButton b)
        {
            return (Held(a) && Pressed(b)) || (Held(b) && Pressed(a)) || (Pressed(a) && Pressed(b));
        }

        internal static bool Is(InputControl control, PadButton button)
        {
            return control != null && button != PadButton.None && ReferenceEquals(Control(button), control);
        }

        public static Vector2 LeftStick
        {
            get
            {
                var pad = Current;
                try { return pad == null ? Vector2.zero : pad.leftStick.ReadValue(); }
                catch (InvalidOperationException) { return Vector2.zero; }
            }
        }

        public static Vector2 RightStick
        {
            get
            {
                var pad = Current;
                try { return pad == null ? Vector2.zero : pad.rightStick.ReadValue(); }
                catch (InvalidOperationException) { return Vector2.zero; }
            }
        }

        internal static bool MouseMoved { get; private set; }

        public static PadButton AnyPressed()
        {
            foreach (var b in all)
                if (b != PadButton.None && Pressed(b)) return b;
            return PadButton.None;
        }

        internal static void Track()
        {
            MouseMoved = false;
            var pad = Current;
            if (pad == null) Active = false;
            else
            {
                try
                {
                    if (pad.wasUpdatedThisFrame && (AnyPressed() != PadButton.None || pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.rightStick.ReadValue().sqrMagnitude > 0.25f))
                        Active = true;
                }
                catch (InvalidOperationException)
                {
                }
            }
            try
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    var pos = mouse.position.ReadValue();
                    if ((pos - lastMouse).sqrMagnitude > 9f || mouse.leftButton.wasPressedThisFrame || mouse.scroll.ReadValue().sqrMagnitude > 0.01f)
                    {
                        Active = false;
                        MouseMoved = true;
                    }
                    lastMouse = pos;
                }
                var kb = Keyboard.current;
                if (kb != null && kb.anyKey.wasPressedThisFrame) Active = false;
            }
            catch (InvalidOperationException)
            {
            }
        }

        public static string Name(PadButton button)
        {
            switch (button)
            {
                case PadButton.None: return "Not set";
                case PadButton.Cross: return "Cross";
                case PadButton.Circle: return "Circle";
                case PadButton.Square: return "Square";
                case PadButton.Triangle: return "Triangle";
                case PadButton.DpadUp: return "D-pad up";
                case PadButton.DpadDown: return "D-pad down";
                case PadButton.DpadLeft: return "D-pad left";
                case PadButton.DpadRight: return "D-pad right";
            }
            return button.ToString();
        }

        public static string Short(PadButton button)
        {
            switch (button)
            {
                case PadButton.Cross: return "Cross";
                case PadButton.Circle: return "Circle";
                case PadButton.Square: return "Square";
                case PadButton.Triangle: return "Triangle";
                case PadButton.DpadUp: return "Up";
                case PadButton.DpadDown: return "Down";
                case PadButton.DpadLeft: return "Left";
                case PadButton.DpadRight: return "Right";
                case PadButton.None: return "";
            }
            return button.ToString();
        }

        public static string BindingPath(PadButton button)
        {
            switch (button)
            {
                case PadButton.Cross: return "<gamepad>/buttonsouth";
                case PadButton.Circle: return "<gamepad>/buttoneast";
                case PadButton.Square: return "<gamepad>/buttonwest";
                case PadButton.Triangle: return "<gamepad>/buttonnorth";
                case PadButton.L1: return "<gamepad>/leftshoulder";
                case PadButton.R1: return "<gamepad>/rightshoulder";
                case PadButton.L2: return "<gamepad>/lefttrigger";
                case PadButton.R2: return "<gamepad>/righttrigger";
                case PadButton.L3: return "<gamepad>/leftstickpress";
                case PadButton.R3: return "<gamepad>/rightstickpress";
                case PadButton.Share: return "<gamepad>/select";
                case PadButton.Options: return "<gamepad>/start";
                case PadButton.Touchpad: return "<dualshockgamepad>/touchpadbutton";
                case PadButton.DpadUp: return "<gamepad>/dpad/up";
                case PadButton.DpadDown: return "<gamepad>/dpad/down";
                case PadButton.DpadLeft: return "<gamepad>/dpad/left";
                case PadButton.DpadRight: return "<gamepad>/dpad/right";
            }
            return "";
        }
    }
}
