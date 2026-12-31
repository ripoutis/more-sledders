using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MoreSledders
{
    public static class Keys
    {
        private static readonly Dictionary<Key, int> slots = new Dictionary<Key, int>();
        private static readonly List<Key> tracked = new List<Key>();
        private static bool[] down = new bool[32];
        private static bool[] wasDown = new bool[32];
        private static int frame = -1;

        private static Type documentType;
        private static Type elementType;
        private static PropertyInfo rootProp;
        private static PropertyInfo panelProp;
        private static PropertyInfo focusProp;
        private static PropertyInfo focusedProp;
        private static PropertyInfo parentProp;
        private static float resolveAt;
        private static UnityEngine.Object[] documents = new UnityEngine.Object[0];
        private static float documentsAt = -100f;
        private static readonly Dictionary<Type, bool> textTypes = new Dictionary<Type, bool>();
        private static int typingFrame = -1;
        private static bool typing;

        public static bool Blocked { get; internal set; }

        public static bool GameTyping
        {
            get
            {
                if (typingFrame == Time.frameCount) return typing;
                typingFrame = Time.frameCount;
                typing = TextFocused();
                return typing;
            }
        }

        public static bool Held(Key key)
        {
            if (key == Key.None || Blocked) return false;
            return Raw(key) && !GameTyping;
        }

        public static bool Pressed(Key key)
        {
            if (key == Key.None) return false;
            Sync();
            int slot;
            if (!slots.TryGetValue(key, out slot)) slot = Track(key);
            if (Blocked) return false;
            if (!(down[slot] && !wasDown[slot]) && !PressedThisFrame(key)) return false;
            return !GameTyping;
        }

        internal static void ForgetDocuments()
        {
            documentsAt = -100f;
        }

        private static bool Raw(Key key)
        {
            if (key <= Key.None || key > Key.OEM5) return false;
            try
            {
                var keyboard = Keyboard.current;
                if (keyboard == null || !keyboard.enabled) return false;
                KeyControl control = keyboard[key];
                return control != null && control.isPressed;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static bool PressedThisFrame(Key key)
        {
            if (key <= Key.None || key > Key.OEM5) return false;
            try
            {
                var keyboard = Keyboard.current;
                return keyboard != null && keyboard.enabled && keyboard[key].wasPressedThisFrame;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static int Track(Key key)
        {
            var slot = tracked.Count;
            tracked.Add(key);
            slots[key] = slot;
            if (slot >= down.Length)
            {
                Array.Resize(ref down, down.Length * 2);
                Array.Resize(ref wasDown, wasDown.Length * 2);
            }
            down[slot] = Raw(key);
            wasDown[slot] = down[slot];
            return slot;
        }

        internal static bool Is(InputControl control, Key key)
        {
            var c = control as KeyControl;
            return c != null && key != Key.None && c.keyCode == key;
        }

        internal static bool RawPressed(Key key)
        {
            return PressedThisFrame(key);
        }

        internal static bool RawHeld(Key key)
        {
            return Raw(key);
        }

        internal static Key AnyPressed()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.anyKey.wasPressedThisFrame) return Key.None;
            foreach (var control in keyboard.allKeys)
                if (control != null && control.keyCode != Key.None && control.wasPressedThisFrame) return control.keyCode;
            return Key.None;
        }

        internal static bool AnyHeld()
        {
            var keyboard = Keyboard.current;
            return keyboard != null && keyboard.anyKey.isPressed;
        }

        internal static void Sync()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            var swap = wasDown;
            wasDown = down;
            down = swap;
            for (int i = 0; i < tracked.Count; i++) down[i] = Raw(tracked[i]);
        }

        private static bool TextFocused()
        {
            try
            {
                var now = Time.realtimeSinceStartup;
                if (documentType == null)
                {
                    if (now < resolveAt) return false;
                    resolveAt = now + 5f;
                    ResolveUi();
                    if (documentType == null) return false;
                }
                if (now - documentsAt > 2f || now < documentsAt)
                {
                    documentsAt = now;
                    documents = UnityEngine.Object.FindObjectsByType(documentType, FindObjectsSortMode.None);
                }
                for (int i = 0; i < documents.Length; i++)
                {
                    var document = documents[i];
                    if (document == null) continue;
                    var root = rootProp.GetValue(document, null);
                    var panel = root != null ? panelProp.GetValue(root, null) : null;
                    var focus = panel != null ? focusProp.GetValue(panel, null) : null;
                    var element = focus != null ? focusedProp.GetValue(focus, null) : null;
                    if (element != null && IsTextInput(element)) return true;
                }
            }
            catch (Exception e)
            {
                Log.Once("Keys", "checking for a focused text box", e);
            }
            return false;
        }

        private static bool IsTextInput(object element)
        {
            for (int depth = 0; depth < 6 && element != null && elementType.IsInstanceOfType(element); depth++)
            {
                var type = element.GetType();
                bool text;
                if (!textTypes.TryGetValue(type, out text))
                {
                    for (var t = type; t != null && !text; t = t.BaseType)
                        text = t.Name.StartsWith("TextInputBase", StringComparison.Ordinal);
                    textTypes[type] = text;
                }
                if (text) return true;
                element = parentProp.GetValue(element, null);
            }
            return false;
        }

        private static void ResolveUi()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "UnityEngine.UIElementsModule") continue;
                var document = assembly.GetType("UnityEngine.UIElements.UIDocument");
                var element = assembly.GetType("UnityEngine.UIElements.VisualElement");
                var panel = assembly.GetType("UnityEngine.UIElements.IPanel");
                var focus = assembly.GetType("UnityEngine.UIElements.FocusController");
                if (document == null || element == null || panel == null || focus == null) return;
                rootProp = document.GetProperty("rootVisualElement");
                panelProp = element.GetProperty("panel");
                parentProp = element.GetProperty("parent");
                focusProp = panel.GetProperty("focusController");
                focusedProp = focus.GetProperty("focusedElement");
                if (rootProp == null || panelProp == null || parentProp == null || focusProp == null || focusedProp == null) return;
                elementType = element;
                documentType = document;
                return;
            }
        }

        public static string Name(Key key)
        {
            switch (key)
            {
                case Key.None: return "Not set";
                case Key.Backquote: return "`";
                case Key.LeftCtrl: return "Left Ctrl";
                case Key.RightCtrl: return "Right Ctrl";
                case Key.LeftShift: return "Left Shift";
                case Key.RightShift: return "Right Shift";
                case Key.LeftAlt: return "Left Alt";
                case Key.RightAlt: return "Right Alt";
                case Key.PageUp: return "Page Up";
                case Key.PageDown: return "Page Down";
            }
            var name = key.ToString();
            if (name.StartsWith("Digit")) return name.Substring(5);
            if (name.StartsWith("Numpad")) return "Num " + name.Substring(6);
            return name;
        }

        private static HashSet<string> names;

        internal static bool IsKeyName(string text)
        {
            if (names == null)
            {
                names = new HashSet<string>();
                foreach (Key key in Enum.GetValues(typeof(Key))) names.Add(Name(key));
                foreach (PadButton button in Enum.GetValues(typeof(PadButton))) names.Add(Pad.Name(button));
                names.Remove(Name(Key.None));
            }
            return names.Contains(text);
        }

        public static string ConName(Key key)
        {
            if (key == Key.None) return "none";
            return Name(key).ToLowerInvariant().Replace(" ", "");
        }

        public static bool TryParse(string text, out Key key)
        {
            key = Key.None;
            if (text == null) return false;
            var t = text.Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "");
            switch (t)
            {
                case "": case "none": case "notset": return true;
                case "`": case "~": case "grave": case "tilde": key = Key.Backquote; return true;
                case "ctrl": key = Key.LeftCtrl; return true;
                case "shift": key = Key.LeftShift; return true;
                case "alt": key = Key.LeftAlt; return true;
                case "rctrl": key = Key.RightCtrl; return true;
                case "rshift": key = Key.RightShift; return true;
                case "ralt": key = Key.RightAlt; return true;
                case "lwin": key = Key.LeftMeta; return true;
                case "rwin": key = Key.RightMeta; return true;
                case "kpenter": key = Key.NumpadEnter; return true;
                case "kpslash": key = Key.NumpadDivide; return true;
                case "kpmultiply": key = Key.NumpadMultiply; return true;
                case "kpminus": key = Key.NumpadMinus; return true;
                case "kpplus": key = Key.NumpadPlus; return true;
                case "kpdel": key = Key.NumpadPeriod; return true;
                case "kpins": key = Key.Numpad0; return true;
                case "kpend": key = Key.Numpad1; return true;
                case "kpdownarrow": key = Key.Numpad2; return true;
                case "kppgdn": key = Key.Numpad3; return true;
                case "kpleftarrow": key = Key.Numpad4; return true;
                case "kprightarrow": key = Key.Numpad6; return true;
                case "kphome": key = Key.Numpad7; return true;
                case "kpuparrow": key = Key.Numpad8; return true;
                case "kppgup": key = Key.Numpad9; return true;
                case "return": key = Key.Enter; return true;
                case "esc": key = Key.Escape; return true;
                case "del": key = Key.Delete; return true;
                case "ins": key = Key.Insert; return true;
                case "pgup": key = Key.PageUp; return true;
                case "pgdn": key = Key.PageDown; return true;
                case "uparrow": key = Key.UpArrow; return true;
                case "downarrow": key = Key.DownArrow; return true;
                case "leftarrow": key = Key.LeftArrow; return true;
                case "rightarrow": key = Key.RightArrow; return true;
                case "-": key = Key.Minus; return true;
                case "=": key = Key.Equals; return true;
                case "[": key = Key.LeftBracket; return true;
                case "]": key = Key.RightBracket; return true;
                case ";": key = Key.Semicolon; return true;
                case "'": key = Key.Quote; return true;
                case ",": key = Key.Comma; return true;
                case ".": key = Key.Period; return true;
                case "/": key = Key.Slash; return true;
                case "\\": key = Key.Backslash; return true;
            }
            if (t.Length == 1 && char.IsDigit(t[0])) t = "digit" + t;
            else if (t.StartsWith("kp") && t.Length > 2 && char.IsDigit(t[2])) t = "numpad" + t.Substring(2);
            else if (t.StartsWith("num") && !t.StartsWith("numpad") && !t.StartsWith("numlock") && t.Length > 3) t = "numpad" + t.Substring(3);
            int number;
            if (int.TryParse(t, out number)) return false;
            return Enum.TryParse(t, true, out key) && (key != Key.None || t == "none");
        }

        public static Key FromKeyCode(KeyCode code)
        {
            switch (code)
            {
                case KeyCode.Return: return Key.Enter;
                case KeyCode.KeypadEnter: return Key.NumpadEnter;
                case KeyCode.LeftControl: return Key.LeftCtrl;
                case KeyCode.RightControl: return Key.RightCtrl;
                case KeyCode.LeftCommand: return Key.LeftMeta;
                case KeyCode.RightCommand: return Key.RightMeta;
                case KeyCode.BackQuote: return Key.Backquote;
                case KeyCode.None: return Key.None;
            }
            var name = code.ToString();
            if (name.StartsWith("Alpha")) name = "Digit" + name.Substring(5);
            else if (name.StartsWith("Keypad")) name = "Numpad" + name.Substring(6);
            Key key;
            return Enum.TryParse(name, true, out key) ? key : Key.None;
        }

        public static bool Matches(Event e, Key key)
        {
            return e != null && e.type == EventType.KeyDown && e.keyCode != KeyCode.None && FromKeyCode(e.keyCode) == key;
        }
    }
}
