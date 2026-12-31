using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MoreSledders
{
    internal static class InputBlock
    {
        private static readonly HashSet<string> driving = new HashSet<string>
        {
            "Throttle", "Brake", "Lean", "Steer", "WrongFootForward", "SnowReset", "ReverseToggle", "DrivingStanceSwitch", "EngineToggle",
            "CameraSwitch", "CameraMoveHold", "CameraSprint", "CameraMoveMouse", "CameraMove", "CameraUpDown", "Drone", "DroneZoom"
        };
        private static readonly HashSet<string> owners = new HashSet<string>();
        private static readonly HashSet<string> drivers = new HashSet<string>();
        private static readonly HashSet<string> menus = new HashSet<string>();
        private static readonly List<InputAction> paused = new List<InputAction>();
        private static readonly HashSet<InputAction> whole = new HashSet<InputAction>();
        private static readonly List<InputAction> enabled = new List<InputAction>();
        private static readonly List<ButtonControl> held = new List<ButtonControl>();
        private static int drainUntil = -1;
        private static bool draining;
        private static bool warned;

        public static bool Swallowing { get { return owners.Count > 0 || menus.Count > 0 || draining; } }

        public static void Set(string owner, bool on)
        {
            if (on)
            {
                if (owners.Add(owner)) draining = false;
            }
            else if (owners.Remove(owner) && owners.Count == 0) Drain();
            Tick();
        }

        public static void SetAllButDriving(string owner, bool on)
        {
            if (on)
            {
                if (menus.Add(owner)) draining = false;
            }
            else if (menus.Remove(owner) && owners.Count == 0) Drain();
            Tick();
        }

        public static void SetDriving(string owner, bool on)
        {
            if (on ? drivers.Add(owner) : drivers.Remove(owner)) Tick();
        }

        private static void Drain()
        {
            draining = true;
            drainUntil = Time.frameCount + 2;
            held.Clear();
            var kb = Keyboard.current;
            if (kb != null)
            {
                Hold(kb.escapeKey);
                Hold(kb.enterKey);
                Hold(kb.numpadEnterKey);
                Hold(Control(kb, Menu.MenuKey));
                Hold(Control(kb, DevConsole.ConsoleKey));
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Hold(mouse.leftButton);
                Hold(mouse.rightButton);
            }
            if (!Pad.Connected) return;
            foreach (var button in new[] { PadButton.Cross, PadButton.Circle, PadButton.Square, PadButton.Triangle, PadButton.L1, PadButton.R1, PadButton.L3, PadButton.R3, PadButton.Share, PadButton.Options, PadButton.Touchpad })
                Hold(Pad.Control(button));
        }

        private static ButtonControl Control(Keyboard kb, Key key)
        {
            return key <= Key.None || key > Key.OEM5 ? null : kb[key];
        }

        private static void Hold(ButtonControl control)
        {
            if (control != null && control.isPressed) held.Add(control);
        }

        private static bool Wanted(InputAction action)
        {
            if (owners.Count > 0) return true;
            if (!driving.Contains(action.name)) return menus.Count > 0 || draining;
            return drivers.Count > 0 || (draining && UsesHeld(action));
        }

        private static bool UsesHeld(InputAction action)
        {
            var controls = action.controls;
            for (int i = 0; i < controls.Count; i++)
                if (held.Contains(controls[i] as ButtonControl)) return true;
            return false;
        }

        public static void Tick()
        {
            if (draining && Time.frameCount > drainUntil)
            {
                held.RemoveAll(c => c.device == null || !c.device.added || !c.isPressed);
                if (held.Count == 0) draining = false;
            }
            if (!Swallowing && drivers.Count == 0 && paused.Count == 0) return;
            try
            {
                for (int i = paused.Count - 1; i >= 0; i--)
                {
                    var action = paused[i];
                    if (Wanted(action)) continue;
                    paused.RemoveAt(i);
                    var gameOff = !whole.Remove(action) && action.actionMap != null && !action.actionMap.enabled;
                    if (!action.enabled && !gameOff) action.Enable();
                }
                enabled.Clear();
                InputSystem.ListEnabledActions(enabled);
                for (int i = 0; i < enabled.Count; i++)
                {
                    var action = enabled[i];
                    if (!action.enabled || !Wanted(action)) continue;
                    action.Disable();
                    if (!paused.Contains(action)) paused.Add(action);
                }
                enabled.Clear();
                if (Swallowing) whole.UnionWith(paused);
            }
            catch (Exception e)
            {
                if (warned) return;
                warned = true;
                Log.Warn("Input", "Could not pause the game's controls: " + e);
            }
        }

        public static void Release()
        {
            owners.Clear();
            menus.Clear();
            drivers.Clear();
            draining = false;
            Tick();
        }
    }
}
