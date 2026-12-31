using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal static class Wheel
    {
        internal sealed class Pin
        {
            public string Cvar;
            public string Tab;
            public string Label;
            public string Section;
            public int Index = -1;
        }

        internal const int Max = 8;
        internal static readonly List<Pin> Pins = new List<Pin>();
        private static readonly Pref<bool>[] toggles = new Pref<bool>[Max];
        private static readonly string[] counts = new string[Max + 1];
        private static Pref<string> saved;
        private static float shownAt;
        private static float hiddenAt = -10f;
        private static Vector2 aim;
        private static int selected = -1;

        internal static bool Showing { get; private set; }

        internal static bool Drawing { get { return Showing || Time.unscaledTime - hiddenAt < 0.12f; } }

        internal static string Count { get { return counts[Mathf.Clamp(Pins.Count, 0, Max)]; } }

        internal static void Init()
        {
            for (int i = 0; i <= Max; i++) counts[i] = i + " of " + Max;
            var prefs = new Prefs("Wheel");
            saved = prefs.Hidden("pins", "");
            Load();
        }

        private static void Load()
        {
            Pins.Clear();
            if (string.IsNullOrEmpty(saved.Value)) return;
            foreach (var part in saved.Value.Split(','))
            {
                var f = part.Split(':');
                if (f.Length < 3) continue;
                if (f[0] == "c") Pins.Add(new Pin { Cvar = Uri.UnescapeDataString(f[1]), Label = Uri.UnescapeDataString(f[2]) });
                else if (f[0] == "r")
                {
                    var pin = new Pin { Tab = Uri.UnescapeDataString(f[1]), Label = Uri.UnescapeDataString(f[2]) };
                    if (f.Length >= 5)
                    {
                        pin.Section = f[3].Length == 0 ? null : Uri.UnescapeDataString(f[3]);
                        int.TryParse(f[4], out pin.Index);
                    }
                    Pins.Add(pin);
                }
                if (Pins.Count >= Max) break;
            }
        }

        private static void Save()
        {
            var parts = new string[Pins.Count];
            for (int i = 0; i < Pins.Count; i++)
            {
                var p = Pins[i];
                parts[i] = p.Cvar != null
                    ? "c:" + Uri.EscapeDataString(p.Cvar) + ":" + Uri.EscapeDataString(p.Label ?? "")
                    : "r:" + Uri.EscapeDataString(p.Tab ?? "") + ":" + Uri.EscapeDataString(p.Label ?? "") + ":" + Uri.EscapeDataString(p.Section ?? "") + ":" + p.Index;
            }
            saved.Value = string.Join(",", parts);
        }

        private static bool Same(Pin p, string cvar, string tab, string label)
        {
            if (cvar != null) return p.Cvar == cvar;
            return p.Cvar == null && p.Label == label && p.Tab == tab;
        }

        internal static bool IsPinned(string cvar, string tab, string label)
        {
            for (int i = 0; i < Pins.Count; i++)
                if (Same(Pins[i], cvar, tab, label)) return true;
            return false;
        }

        internal static void TogglePin(string cvar, string tab, string label, string section, int index)
        {
            for (int i = 0; i < Pins.Count; i++)
            {
                if (!Same(Pins[i], cvar, tab, label)) continue;
                Pins.RemoveAt(i);
                Save();
                Toasts.Show("Unpinned " + label);
                return;
            }
            if (Pins.Count >= Max)
            {
                Toasts.Show("The wheel holds 8. Unpin one first, in Setup or on its row.", Toasts.Kind.Error);
                return;
            }
            Pins.Add(new Pin { Cvar = cvar, Tab = cvar == null ? tab : null, Label = label, Section = section, Index = index });
            Save();
            Toasts.Show("Pinned " + label + ". Hold " + Menu.OpenHint + " to use it.");
        }

        internal static void Remove(int index)
        {
            if (index < 0 || index >= Pins.Count) return;
            Pins.RemoveAt(index);
            Save();
        }

        internal static void MoveUp(int index)
        {
            if (index <= 0 || index >= Pins.Count) return;
            var p = Pins[index];
            Pins[index] = Pins[index - 1];
            Pins[index - 1] = p;
            Save();
        }

        internal static string Describe(Pin pin)
        {
            if (pin.Cvar != null) return "Toggle, " + pin.Cvar;
            return "Action in " + Menu.Place(pin.Tab, pin.Section);
        }

        internal static void Show()
        {
            Showing = true;
            shownAt = Time.unscaledTime;
            aim = Vector2.zero;
            selected = -1;
            for (int i = 0; i < Max; i++)
                toggles[i] = i < Pins.Count && Pins[i].Cvar != null ? Prefs.FindCvar(Pins[i].Cvar) as Pref<bool> : null;
            InputBlock.Set("wheel", true);
        }

        internal static void Cancel()
        {
            if (!Showing) return;
            Showing = false;
            hiddenAt = Time.unscaledTime;
            InputBlock.Set("wheel", false);
        }

        internal static void Release()
        {
            var pin = selected >= 0 && selected < Pins.Count ? Pins[selected] : null;
            var toggle = selected >= 0 && selected < Max ? toggles[selected] : null;
            Cancel();
            if (pin == null) return;
            if (pin.Cvar == null)
            {
                Menu.Invoke(pin);
                return;
            }
            if (toggle == null)
            {
                Toasts.Show(pin.Label + " is not loaded right now", Toasts.Kind.Error);
                return;
            }
            toggle.Value = !toggle.Value;
            Toasts.Show(pin.Label + (toggle.Value ? " on" : " off"));
        }

        internal static void Update()
        {
            var stick = Pad.RightStick;
            var left = Pad.LeftStick;
            if (left.sqrMagnitude > stick.sqrMagnitude) stick = left;
            if (stick.sqrMagnitude > 0.16f) aim = new Vector2(stick.x, -stick.y);
            try
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    var d = mouse.delta.ReadValue();
                    if (d.sqrMagnitude > 0.01f)
                    {
                        aim += new Vector2(d.x, -d.y) / Mathf.Max(1f, Draw.S(90));
                        if (aim.sqrMagnitude > 1f) aim.Normalize();
                    }
                }
            }
            catch (InvalidOperationException)
            {
            }
            if (Pins.Count > 0 && aim.sqrMagnitude > 0.25f) selected = Slot(aim, Pins.Count);
        }

        private static int Slot(Vector2 dir, int n)
        {
            var a = Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
            if (a < 0f) a += 360f;
            return Mathf.RoundToInt(a / (360f / n)) % n;
        }

        private static string State(int i)
        {
            var pin = Pins[i];
            if (pin.Cvar == null) return Menu.Place(pin.Tab, pin.Section);
            var t = toggles[i];
            return t == null ? "Not loaded" : t.Value ? "On" : "Off";
        }

        internal static void OnGUI()
        {
            if (!Draw.Repaint) return;
            var now = Time.unscaledTime;
            var t = Showing ? Anim.EaseOut((now - shownAt) / 0.15f) : 1f - Mathf.Clamp01((now - hiddenAt) / 0.12f);
            if (t <= 0f) return;
            var old = GUI.color;
            GUI.color = new Color(old.r, old.g, old.b, old.a * t);
            Draw.Round(new Rect(0f, 0f, Screen.width, Screen.height), Theme.Fade(Color.black, 0.35f), 0f);
            var c = new Vector2(Mathf.Round(Screen.width / 2f), Mathf.Round(Screen.height / 2f));
            var n = Pins.Count;
            if (n == 0)
            {
                Draw.Title(new Rect(c.x - Draw.S(320), c.y - Draw.S(44), Draw.S(640), Draw.S(46)), "Nothing pinned yet", 34, Theme.Text, Anchor.Center);
                Draw.Text(new Rect(c.x - Draw.S(320), c.y + Draw.S(6), Draw.S(640), Draw.S(26)), Pad.Active ? "Open the menu and press Triangle on a toggle or action" : "Open the menu and press P on a toggle or action", 17, Theme.Muted, Anchor.Center);
                GUI.color = old;
                return;
            }
            var radius = Draw.S(230) * (0.9f + 0.1f * t);
            var h = Draw.S(62);
            for (int i = 0; i < n; i++)
            {
                var angle = i * Mathf.PI * 2f / n;
                var p = c + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * radius;
                var label = Pins[i].Label;
                var state = State(i);
                var w = Mathf.Clamp(Mathf.Max(Draw.Width(label, 17, true), Draw.Width(state, 15)) + Draw.S(40), Draw.S(150), Draw.S(240));
                var r = new Rect(Mathf.Round(p.x - w / 2f), Mathf.Round(p.y - h / 2f), w, h);
                var sel = i == selected;
                if (sel) Draw.Plate(r, Theme.Accent);
                else Draw.Box(r, Theme.Panel, Draw.S(4));
                Draw.Text(new Rect(r.x + Draw.S(12), r.y + Draw.S(8), r.width - Draw.S(24), Draw.S(26)), label, 17, sel ? Theme.OnAccent : Theme.Text, Anchor.Center, true);
                Draw.Text(new Rect(r.x + Draw.S(12), r.y + Draw.S(33), r.width - Draw.S(24), Draw.S(22)), state, 15, sel ? Theme.Fade(Theme.OnAccent, 0.7f) : Theme.Muted, Anchor.Center);
            }
            Draw.Circle(c, Draw.S(4), Theme.Fade(Theme.Text, 0.7f));
            if (aim.sqrMagnitude > 0.0025f)
            {
                var dir = aim.normalized;
                var len = Draw.S(56) * Mathf.Min(1f, aim.magnitude);
                Draw.Line(c + dir * Draw.S(12), c + dir * (Draw.S(12) + len), Theme.Accent, Draw.S(3));
            }
            var tip = selected >= 0 ? "Let go to use it" : Pad.Active ? "Tilt a stick" : "Move the mouse";
            Draw.Text(new Rect(c.x - Draw.S(120), c.y + Draw.S(16), Draw.S(240), Draw.S(24)), tip, 15, Theme.Muted, Anchor.Center);
            GUI.color = old;
        }
    }
}
