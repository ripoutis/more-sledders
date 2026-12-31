using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    public enum ButtonKind
    {
        Normal,
        Primary,
        Danger,
        Quiet
    }

    internal enum RowKind
    {
        None,
        Toggle,
        Slider,
        Choice,
        Button,
        Item,
        Keybind,
        PadBind,
        Text,
        Link,
        Hold
    }

    public sealed class Page
    {
        internal float y;
        internal float width;
        internal float x0;
        internal float fullWidth;
        internal float viewHeight;
        internal string pageKey = "";
        internal bool AllowPins = true;
        private int serial;
        private int keyHash;

        internal static Pref<Key> capturing;
        internal static Pref<PadButton> padCapturing;
        internal static float captureStarted;
        internal static float lastCaptureEnd;
        internal static bool captureReady;

        internal static string HoverHint;
        internal static bool HoverWarn;
        internal static RowKind FocusKind;
        internal static bool FocusResettable;
        internal static bool FocusChanged;
        internal static bool FocusPinnable;
        internal static bool FocusPinned;
        internal static string FocusAction;
        internal static string FocusSecond;
        internal static string FocusLabel;
        internal static string FocusBack;

        private const float Body = 18f;
        private const float Small = 16f;
        private static readonly string[] noOptions = new string[0];

        private string filter = "";
        private string tabKey = "";
        private string tabTitle;
        private string sectionTitle;
        private int sectionIndex;
        private bool sectionMatches;
        private bool headingShown;
        private bool started;
        private int matches;

        private string invokeLabel;
        private string invokeSection;
        private int invokeIndex = -1;
        private bool invoked;
        private string[] only;
        private bool skipping;
        internal bool HideBinds;
        internal readonly List<Pref> Shown = new List<Pref>();

        private static int holdId;
        private static float holdStart;
        private static bool holdFired;

        public float Width { get { return width; } }
        public bool Searching { get { return filter.Length > 0; } }
        internal int Matches { get { return matches; } }
        internal bool Invoking { get { return invokeLabel != null; } }
        internal bool Invoked { get { return invoked; } }

        private void Start(string key, float w, float h, float scroll)
        {
            pageKey = key;
            tabKey = key;
            keyHash = key.GetHashCode();
            fullWidth = w;
            width = w;
            x0 = 0f;
            viewHeight = h;
            y = -scroll;
            serial = 0;
            filter = "";
            tabTitle = null;
            sectionTitle = null;
            sectionIndex = 0;
            sectionMatches = false;
            headingShown = false;
            started = false;
            matches = 0;
            AllowPins = true;
            invokeLabel = null;
            invokeSection = null;
            invokeIndex = -1;
            invoked = false;
            only = null;
            skipping = false;
            HideBinds = false;
            Shown.Clear();
        }

        internal void Begin(string key, float w, float h, float scroll, bool single)
        {
            Start(key, w, h, scroll);
            if (Event.current.type == EventType.Repaint) ClearFocus();
            Nav.BeginPage(key, h, scroll);
        }

        internal void BeginSearch(string query, float w, float h, float scroll)
        {
            Begin("search", w, h, scroll, true);
            filter = query.Trim();
        }

        internal void BeginTab(string key, string title)
        {
            tabKey = key;
            keyHash = key.GetHashCode();
            tabTitle = title;
            sectionTitle = null;
            sectionIndex = 0;
            sectionMatches = false;
            headingShown = false;
            serial = 0;
            only = null;
            skipping = false;
        }

        internal void BeginPart(string key, string title, string[] sections)
        {
            BeginTab(key, title);
            only = sections;
            skipping = sections != null && Array.IndexOf(sections, "") < 0;
        }

        internal bool Shows(string section)
        {
            return only == null || Array.IndexOf(only, section) >= 0;
        }

        internal void Owns(Pref pref)
        {
            if (!skipping && !Shown.Contains(pref)) Shown.Add(pref);
        }

        internal void BeginInvoke(string key, float w, string label, string section, int index)
        {
            Start(key, w, 0f, 0f);
            invokeLabel = label ?? "";
            invokeSection = section;
            invokeIndex = index;
        }

        internal float End(float scroll)
        {
            return y + scroll + Draw.S(16);
        }

        private int NextId(string label)
        {
            serial++;
            unchecked
            {
                return (keyHash * 397) ^ ((label ?? "").GetHashCode() * 31) ^ (serial * 7919);
            }
        }

        private bool Visible(Rect r)
        {
            return !Invoking && r.yMax >= 0f && r.y <= viewHeight;
        }

        private bool Hit(Rect r)
        {
            if (Invoking || !Menu.IsOpen) return false;
            var m = Event.current.mousePosition;
            return r.Contains(m) && m.y >= 0f && m.y <= viewHeight && m.x >= 0f && m.x <= fullWidth;
        }

        private bool Has(string text)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool Match(string label, string hint = null)
        {
            if (filter.Length == 0 || sectionMatches) return true;
            return Has(label) || Has(hint);
        }

        private bool Show(string label, string hint = null)
        {
            if (Invoking) return true;
            if (skipping || !Match(label, hint)) return false;
            if (filter.Length > 0)
            {
                matches++;
                if (!headingShown) Heading();
            }
            return true;
        }

        private void Heading()
        {
            headingShown = true;
            Head(string.IsNullOrEmpty(sectionTitle) ? tabTitle : sectionTitle, Menu.Place(tabKey, sectionTitle));
        }

        private void Head(string title, string note)
        {
            if (started) y += Draw.S(20);
            started = true;
            title = title ?? "";
            var r = new Rect(x0, y, width, Draw.S(30));
            Nav.Heading(y);
            if (Visible(r)) Draw.Title(r, title, 24, Theme.Accent);
            y += r.height + Draw.S(6);
            if (string.IsNullOrEmpty(note)) return;
            var at = Mathf.Max(Column, Draw.TitleWidth(title, 24) + Draw.S(20));
            if (Draw.Width(note, Small) <= width - at)
            {
                if (Visible(r)) Draw.Text(new Rect(r.x + at, r.y + Draw.S(2), width - at, r.height), note, Small, Theme.Muted);
                return;
            }
            var nh = Draw.WrappedHeight(note, Small, width);
            var nr = new Rect(x0, y, width, nh);
            if (Visible(nr)) Draw.Wrapped(nr, note, Small, Theme.Muted);
            y += nh + Draw.S(6);
        }

        private bool InvokeHit(string label, int index)
        {
            if (invoked) return false;
            var hit = invokeIndex < 0 ? string.Equals(label, invokeLabel, StringComparison.Ordinal) : index == invokeIndex && string.Equals(sectionTitle ?? "", invokeSection ?? "", StringComparison.Ordinal);
            if (hit) invoked = true;
            return hit;
        }

        private float Column { get { return Draw.S(262); } }

        private float ControlWidth { get { return width - Column; } }

        private float Tall(string label, float room)
        {
            return Draw.Width(label, Body) <= room ? Draw.S(42) : Mathf.Max(Draw.S(42), Draw.WrappedHeight(label, Body, room) + Draw.S(12));
        }

        private Rect Control(Rect row, float height)
        {
            return new Rect(row.x + Column, Mathf.Round(row.center.y - height / 2f), ControlWidth, height);
        }

        private static Color Frame(float lit) { return Color.Lerp(Theme.Edge, Theme.Accent, lit); }

        private static void Box(Rect r, float lit)
        {
            Draw.Round(r, Color.black, 0f);
            Draw.Outline(r, Frame(lit), Draw.S(2), 0f);
        }

        private Rect Row(float height, out int focus, out float lit)
        {
            var r = new Rect(x0, y, width, height);
            y += height;
            started = true;
            focus = Nav.Register(r);
            lit = Visible(r) ? Nav.Lit(r) : 0f;
            return r;
        }

        internal static void ClearFocus()
        {
            FocusKind = RowKind.None;
            HoverHint = null;
            HoverWarn = false;
            FocusResettable = false;
            FocusChanged = false;
            FocusPinnable = false;
            FocusPinned = false;
            FocusAction = null;
            FocusSecond = null;
            FocusLabel = null;
            FocusBack = null;
        }

        private static bool Inform(int focus, RowKind kind, string label, string hint, bool warn)
        {
            if (!Nav.Focused(focus) || !Draw.Repaint) return false;
            ClearFocus();
            FocusKind = kind;
            FocusLabel = label;
            HoverHint = hint;
            HoverWarn = warn;
            return true;
        }

        private static Color Ink(Color normal, float lit)
        {
            return lit <= 0f ? normal : Color.Lerp(normal, Theme.Accent, lit);
        }

        private void Label(Rect r, string text, float lit, bool pinned, float room, Color normal)
        {
            var lr = new Rect(r.x + Draw.S(2), r.y, Mathf.Max(0f, room - Draw.S(2)), r.height);
            var tw = Draw.Width(text, Body);
            if (tw <= lr.width) Draw.Text(lr, text, Body, Ink(normal, lit));
            else
            {
                var h = Draw.WrappedHeight(text, Body, lr.width);
                Draw.Wrapped(new Rect(lr.x, Mathf.Round(r.center.y - h / 2f), lr.width, h), text, Body, Ink(normal, lit));
            }
            if (pinned) Icons.Paint("star", new Vector2(lr.x + Mathf.Min(tw, lr.width - Draw.S(18)) + Draw.S(14), r.center.y), Draw.S(13), Ink(Theme.Muted, lit));
        }

        private float LabelRoom { get { return Column - Draw.S(12); } }

        private void Cap(float right, float middle, string text, float lit)
        {
            var w = Mathf.Max(Draw.S(28), Draw.Width(text, Small) + Draw.S(14));
            var r = new Rect(right - w, Mathf.Round(middle - Draw.S(14)), w, Draw.S(28));
            Draw.Outline(r, Frame(lit), Draw.S(2), 0f);
            Draw.Text(r, text, Small, Ink(Theme.Soft, lit), Anchor.Center);
        }

        private bool Pinnable { get { return AllowPins && !Invoking; } }

        private bool Clicked(Rect r, out bool hover, out bool pressed)
        {
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            hover = Hit(r);
            pressed = GUIUtility.hotControl == id;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (hover && e.button == 0)
                    {
                        GUIUtility.hotControl = id;
                        GUIUtility.keyboardControl = 0;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                        return hover;
                    }
                    break;
            }
            return false;
        }

        private bool RightClicked(Rect r)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 1 || !Hit(r)) return false;
            e.Use();
            return true;
        }

        public void Section(string title, string note = null)
        {
            serial++;
            sectionTitle = title;
            sectionIndex = 0;
            if (Invoking) return;
            skipping = !Shows(title);
            if (filter.Length > 0)
            {
                sectionMatches = Has(title);
                headingShown = false;
                return;
            }
            if (!skipping) Head(title, note);
        }

        public void Note(string text, bool warn = false)
        {
            if (skipping || filter.Length > 0 || Invoking || string.IsNullOrEmpty(text)) return;
            serial++;
            var w = width - Draw.S(2);
            var h = Draw.WrappedHeight(text, Small, w);
            var r = new Rect(x0 + Draw.S(2), y + Draw.S(4), w, h);
            if (Visible(r)) Draw.Wrapped(r, text, Small, warn ? Theme.Danger : Theme.Muted);
            y += h + Draw.S(12);
            started = true;
        }

        internal void Paragraph(string text)
        {
            if (skipping || filter.Length > 0 || Invoking) return;
            serial++;
            var w = width - Draw.S(2);
            var h = Draw.WrappedHeight(text, Body, w);
            var r = new Rect(x0 + Draw.S(2), y + Draw.S(4), w, h);
            if (Visible(r)) Draw.Wrapped(r, text, Body, Theme.Soft);
            y += h + Draw.S(12);
            started = true;
        }

        public void Space(float amount = 12f)
        {
            if (skipping || filter.Length > 0 || Invoking) return;
            y += Draw.S(amount);
        }

        public Rect Custom(float height)
        {
            if (skipping || filter.Length > 0 || Invoking) return new Rect(x0, -100000f, width, Draw.S(height));
            serial++;
            var r = new Rect(x0, y, width, Draw.S(height));
            y += r.height + Draw.S(6);
            started = true;
            return r;
        }

        public bool Toggle(string label, bool value, string hint = null)
        {
            return ToggleRow(label, value, hint, null, null);
        }

        public void Toggle(Pref<bool> pref)
        {
            Toggle(pref, null);
        }

        internal void Toggle(Pref<bool> pref, string key)
        {
            Owns(pref);
            pref.Value = ToggleRow(pref.Label, pref.Value, pref.Hint, pref, key);
        }

        private bool ToggleRow(string label, bool value, string hint, Pref<bool> pref, string key)
        {
            var index = sectionIndex++;
            if (!Show(label, hint)) return value;
            if (Invoking) return InvokeHit(label, index) ? !value : value;
            var id = NextId(label);
            int focus;
            float lit;
            var r = Row(Tall(label, LabelRoom), out focus, out lit);
            var cvar = pref != null ? pref.Cvar : null;
            var pinnable = Pinnable;
            var pinned = pinnable && Wheel.IsPinned(cvar, tabKey, label);
            bool hover, pressed;
            if (Clicked(r, out hover, out pressed) || Nav.Pressed(focus)) value = !value;
            if (pref != null && (Nav.ResetPressed(focus) || RightClicked(r))) value = pref.Default;
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(cvar, tabKey, label, sectionTitle, index);
            if (Inform(focus, RowKind.Toggle, label, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = pref != null && value != pref.Default;
                if (FocusChanged) FocusBack = pref.Default ? "On" : "Off";
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = value ? "Turn off" : "Turn on";
            }
            if (!Visible(r)) return value;
            Label(r, label, lit, pinned, LabelRoom, Theme.Soft);
            var box = Control(r, Draw.S(24));
            box.width = box.height;
            Box(box, lit);
            var on = Anim.Toward(id, value ? 1f : 0f, 24f);
            if (on > 0f) Draw.Check(box, Theme.Fade(Ink(Theme.Soft, lit), on));
            if (Keycap(key)) Cap(r.xMax, r.center.y, key, lit);
            return value;
        }

        private static bool Keycap(string text) { return !string.IsNullOrEmpty(text) && Keys.IsKeyName(text); }

        public float Slider(string label, float value, float min, float max, string format = "0.00", float reset = float.NaN, string hint = null, string suffix = "")
        {
            return SliderRow(label, value, min, max, format, reset, hint, suffix, float.NaN);
        }

        public void Slider(Pref<float> pref, string suffix = "")
        {
            Owns(pref);
            var game = !float.IsNaN(pref.LowestSet);
            pref.Value = SliderRow(pref.Label, pref.Value, game ? pref.LowestSet : pref.Min, pref.Max, pref.Format ?? "0.00", pref.Default, pref.Hint, suffix, game ? pref.Min : float.NaN);
        }

        private float SliderRow(string label, float value, float min, float max, string format, float reset, string hint, string suffix, float unset)
        {
            sectionIndex++;
            if (!Show(label, hint)) return value;
            if (Invoking) return value;
            NextId(label);
            int focus;
            float lit;
            var r = Row(Tall(label, LabelRoom), out focus, out lit);
            var box = Control(r, Draw.S(36));
            var grip = Draw.S(10);
            var bar = new Rect(box.x + Draw.S(2) + grip / 2f, box.y, box.width - Draw.S(4) - grip, box.height);
            var grab = new Rect(box.x - Draw.S(8), r.y, box.width + Draw.S(8), r.height);

            var control = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            switch (e.GetTypeForControl(control))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && Hit(grab))
                    {
                        GUIUtility.hotControl = control;
                        GUIUtility.keyboardControl = 0;
                        value = FromMouse(bar, min, max, e.mousePosition.x, format, unset);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == control)
                    {
                        value = FromMouse(bar, min, max, e.mousePosition.x, format, unset);
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == control)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
            var resettable = !float.IsNaN(reset);
            if (resettable && (Nav.ResetPressed(focus) || RightClicked(r))) value = reset;
            var dir = Nav.Horizontal(focus);
            if (dir != 0) value = Moved(value, dir * Nav.Steps, min, max, format, unset);
            var changed = resettable && Mathf.Abs(value - reset) > 0.0001f;
            if (Inform(focus, RowKind.Slider, label, hint, false))
            {
                FocusResettable = resettable;
                FocusChanged = changed;
                if (changed) FocusBack = Amount(reset, unset, format, suffix);
            }
            if (Visible(r))
            {
                Label(r, label, lit, false, LabelRoom, Theme.Soft);
                Box(box, lit);
                var t = Mathf.InverseLerp(min, max, value);
                if (resettable && reset != unset && reset >= min && reset <= max)
                    Draw.Round(new Rect(Mathf.Round(bar.x + bar.width * Mathf.InverseLerp(min, max, reset) - Draw.S(1)), box.yMax - Draw.S(10), Draw.S(2), Draw.S(8)), Theme.Edge, 0f);
                Draw.Round(new Rect(Mathf.Round(bar.x + bar.width * t - grip / 2f), box.y + Draw.S(2), grip, box.height - Draw.S(4)), Ink(Theme.Soft, lit), 0f);
                Draw.Text(new Rect(box.x + Draw.S(12), box.y, box.width - Draw.S(24), box.height), Amount(value, unset, format, suffix), Body, Theme.Soft, t > 0.6f ? Anchor.Left : Anchor.Right);
            }
            return value;
        }

        private static string Amount(float value, float unset, string format, string suffix)
        {
            return value == unset ? "Game" : value.ToString(format, CultureInfo.InvariantCulture) + suffix;
        }

        private static float Moved(float value, int steps, float min, float max, string format, float unset)
        {
            if (value == unset) return steps > 0 ? min : unset;
            if (steps < 0 && value <= min && !float.IsNaN(unset)) return unset;
            var step = Step(min, max, format);
            var at = value / step;
            var next = steps > 0 ? Mathf.Floor(at + 0.001f) + steps : Mathf.Ceil(at - 0.001f) + steps;
            return Mathf.Clamp(Snap(next * step, format), min, max);
        }

        private static float Step(float min, float max, string format)
        {
            var step = Unit(format);
            var want = (max - min) / 40f;
            while (step * 1.5f < want)
            {
                if (step * 3.5f >= want) return step * 2f;
                if (step * 7.5f >= want) return step * 5f;
                step *= 10f;
            }
            return step;
        }

        private static float Unit(string format)
        {
            return format.Contains(".") ? Mathf.Pow(10f, -(format.Length - format.IndexOf('.') - 1)) : 1f;
        }

        private static float Snap(float v, string format)
        {
            var unit = Unit(format);
            return Mathf.Round(v / unit) * unit;
        }

        private static float FromMouse(Rect track, float min, float max, float x, string format, float unset)
        {
            if (x < track.x && !float.IsNaN(unset)) return unset;
            var t = Mathf.Clamp01((x - track.x) / track.width);
            return Mathf.Clamp(Snap(Mathf.Lerp(min, max, t), format), min, max);
        }

        public bool Button(string label, ButtonKind kind = ButtonKind.Normal, string hint = null)
        {
            return Action(label, kind, hint, true);
        }

        internal bool Action(string label, ButtonKind kind, string value, bool pinnable)
        {
            var index = sectionIndex++;
            if (!Show(label, value)) return false;
            if (Invoking) return pinnable && InvokeHit(label, index);
            NextId(label);
            int focus;
            float lit;
            var key = Keycap(value);
            var none = string.IsNullOrEmpty(value) || value == "no key" || value == "Not set";
            var lw = Draw.Width(label, Body);
            var at = Mathf.Max(Column, lw + Draw.S(34));
            var fits = none || key || Draw.Width(value, Small) <= width - at;
            var r = Row(Draw.S(42), out focus, out lit);
            pinnable = pinnable && Pinnable;
            var pinned = pinnable && Wheel.IsPinned(null, tabKey, label);
            bool hover, pressed;
            var clicked = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(null, tabKey, label, sectionTitle, index);
            if (Inform(focus, RowKind.Button, label, fits ? null : value, false))
            {
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = "Select";
            }
            if (!Visible(r)) return clicked;
            Outlined(r, lit);
            var normal = kind == ButtonKind.Primary ? Theme.Text : kind == ButtonKind.Danger ? Theme.Danger : kind == ButtonKind.Quiet ? Theme.Muted : Theme.Soft;
            Label(Shifted(r, lit), label, lit, pinned, r.width, normal);
            if (key) Cap(r.xMax - Draw.S(10) * lit, r.center.y, value, lit);
            else if (!none && fits) Draw.Text(new Rect(r.x + at, r.y, r.width - at, r.height), value, Small, Theme.Muted);
            return clicked;
        }

        private static void Outlined(Rect r, float lit)
        {
            if (lit > 0f) Draw.Outline(r, Theme.Fade(Theme.Accent, lit), Draw.S(2), 0f);
        }

        private static Rect Shifted(Rect r, float lit)
        {
            r.x += Draw.S(10) * lit;
            return r;
        }

        public int Buttons(params string[] labels)
        {
            return ButtonGrid(labels.Length, labels, null);
        }

        public int ButtonGrid(int columns, string[] labels, string[] hints)
        {
            var first = sectionIndex;
            sectionIndex += labels.Length;
            if (skipping) return -1;
            if (Invoking)
            {
                for (int i = 0; i < labels.Length; i++)
                    if (InvokeHit(labels[i], first + i)) return i;
                return -1;
            }
            var count = 0;
            for (int i = 0; i < labels.Length; i++)
                if (Match(labels[i], HintAt(hints, i))) count++;
            if (count == 0) return -1;
            if (filter.Length > 0)
            {
                matches += count;
                if (!headingShown) Heading();
            }
            var small = hints == null && columns > 2;
            var gap = Draw.S(small ? 10 : 24);
            var most = small ? 5 : 2;
            var cols = Mathf.Clamp(Mathf.Min(columns, count), 1, most);
            var rows = (count + cols - 1) / cols;
            cols = (count + rows - 1) / rows;
            var cw = (width - gap * (cols - 1)) / cols;
            var h = Draw.S(small ? 38 : 42);
            var down = small ? Draw.S(8) : 0f;
            var clicked = -1;
            var n = 0;
            started = true;
            for (int i = 0; i < labels.Length; i++)
            {
                var hint = HintAt(hints, i);
                if (!Match(labels[i], hint)) continue;
                var col = n % cols;
                var row = n / cols;
                n++;
                var r = new Rect(x0 + col * (cw + gap), y + row * (h + down), cw, h);
                if (Cell(r, labels[i], hint, first + i, small)) clicked = i;
            }
            y += rows * (h + down);
            return clicked;
        }

        private static string HintAt(string[] hints, int i)
        {
            return hints != null && i < hints.Length ? hints[i] : null;
        }

        private bool Cell(Rect r, string label, string hint, int index, bool small)
        {
            NextId(label);
            var focus = Nav.Register(r);
            var lit = Visible(r) ? Nav.Lit(r) : 0f;
            var pinnable = Pinnable;
            var pinned = pinnable && Wheel.IsPinned(null, tabKey, label);
            var key = Keycap(hint);
            var none = string.IsNullOrEmpty(hint) || hint == "no key" || hint == "Not set";
            var room = r.width - Draw.Width(label, Body) - Draw.S(34);
            var fits = none || key || Draw.Width(hint, Small) <= room;
            bool hover, pressed;
            var clicked = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(null, tabKey, label, sectionTitle, index);
            if (Inform(focus, RowKind.Button, label, fits ? null : hint, false))
            {
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = "Select";
            }
            if (!Visible(r)) return clicked;
            if (small)
            {
                Draw.Outline(r, Frame(lit), Draw.S(2), 0f);
                Draw.Text(r, label, Body, Ink(Theme.Soft, lit), Anchor.Center);
                if (pinned) Icons.Paint("star", new Vector2(r.xMax - Draw.S(12), r.y + Draw.S(12)), Draw.S(11), Ink(Theme.Muted, lit));
                return clicked;
            }
            Outlined(r, lit);
            Label(Shifted(r, lit), label, lit, pinned, r.width - Draw.S(12), Theme.Soft);
            if (key) Cap(r.xMax - Draw.S(10), r.center.y, hint, lit);
            else if (!none && fits) Draw.Text(new Rect(r.xMax - Draw.S(10) - room, r.y, room, r.height), hint, Small, Theme.Muted, Anchor.Right);
            return clicked;
        }

        public int Item(string title, string subtitle, params string[] actions)
        {
            var index = sectionIndex++;
            if (!Show(title, subtitle)) return -1;
            if (Invoking) return actions.Length > 0 && InvokeHit(title, index) ? 0 : -1;
            NextId(title);
            var h = Draw.S(string.IsNullOrEmpty(subtitle) ? 42 : 62);
            int focus;
            float lit;
            var r = Row(h, out focus, out lit);
            var clicked = -1;
            var gap = Draw.S(6);
            var x = r.xMax - Draw.S(8);
            var visible = Visible(r);
            for (int i = actions.Length - 1; i >= 0; i--)
            {
                var label = actions[i];
                var w = Mathf.Max(Draw.S(56), Draw.Width(label, Small) + Draw.S(20));
                x -= w;
                var br = new Rect(x, Mathf.Round(r.center.y - Draw.S(15)), w, Draw.S(30));
                bool ch, cp;
                if (Clicked(br, out ch, out cp)) clicked = i;
                if (visible) Chip(br, label, ch, lit);
                x -= gap;
            }
            bool hover, pressed;
            if (Clicked(r, out hover, out pressed) && clicked < 0 && actions.Length > 0) clicked = 0;
            if (Nav.Pressed(focus) && actions.Length > 0) clicked = 0;
            if (Nav.SecondaryPressed(focus) && actions.Length > 1) clicked = 1;
            var pinnable = Pinnable && actions.Length > 0;
            var pinned = pinnable && Wheel.IsPinned(null, tabKey, title);
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(null, tabKey, title, sectionTitle, index);
            if (Inform(focus, RowKind.Item, title, null, false))
            {
                FocusAction = actions.Length > 0 ? actions[0] : null;
                FocusSecond = actions.Length > 1 ? actions[1] : null;
                FocusPinnable = pinnable;
                FocusPinned = pinned;
            }
            if (visible)
            {
                Outlined(r, lit);
                var tr = Shifted(r, lit);
                var tw = Mathf.Max(0f, x - r.x - Draw.S(18));
                if (string.IsNullOrEmpty(subtitle)) Label(tr, title, lit, pinned, tw, Theme.Soft);
                else
                {
                    Draw.Text(new Rect(tr.x + Draw.S(2), r.y + Draw.S(8), tw, Draw.S(24)), title, Body, Ink(Theme.Soft, lit));
                    Draw.Text(new Rect(tr.x + Draw.S(2), r.y + Draw.S(32), tw, Draw.S(22)), subtitle, Small, Theme.Muted);
                    if (pinned) Icons.Paint("star", new Vector2(tr.x + Mathf.Min(Draw.Width(title, Body), tw) + Draw.S(14), r.y + Draw.S(20)), Draw.S(13), Ink(Theme.Muted, lit));
                }
            }
            return clicked;
        }

        internal int Tiles(int columns, int count, Func<int, string> name, Func<int, Texture> photo, Func<int, bool> busy)
        {
            if (skipping || Invoking || filter.Length > 0) return -1;
            var gap = Draw.S(6);
            var cw = (width - gap * (columns - 1)) / columns;
            var h = Draw.S(148);
            var clicked = -1;
            started = true;
            for (int i = 0; i < count; i++)
            {
                var r = new Rect(x0 + i % columns * (cw + gap), y + i / columns * (h + gap), cw, h);
                NextId(null);
                var focus = Nav.Register(r);
                bool hover, pressed;
                if (Clicked(r, out hover, out pressed) || Nav.Pressed(focus)) clicked = i;
                if (Inform(focus, RowKind.Button, name(i), null, false)) FocusAction = "Spawn";
                if (!Visible(r)) continue;
                var lit = Nav.Lit(r);
                Draw.Round(r, pressed && hover ? Theme.Light : Theme.Tile, 0f);
                Outlined(r, lit);
                var picture = photo(i);
                var side = Draw.S(92);
                var frame = new Rect(Mathf.Round(r.center.x - side / 2f), r.y + Draw.S(6), side, side);
                if (picture != null) Draw.Picture(frame, picture, busy(i) ? 0.35f : 1f);
                if (busy(i)) Draw.Text(frame, "Loading", Small, Ink(Theme.Text, lit), Anchor.Center);
                Draw.WrappedCenter(new Rect(r.x + Draw.S(6), frame.yMax + Draw.S(4), r.width - Draw.S(12), Draw.S(42)), name(i), Small, Ink(Theme.Soft, lit));
            }
            y += (count + columns - 1) / columns * (h + gap) + Draw.S(4);
            return clicked;
        }

        private void Chip(Rect r, string text, bool hover, float lit)
        {
            Draw.Outline(r, Frame(lit), Draw.S(2), 0f);
            Draw.Text(r, text, Small, hover ? Theme.Text : Ink(Theme.Soft, lit), Anchor.Center);
        }

        public string TextField(string label, string value, string placeholder = "")
        {
            return TextRow(label, value, placeholder, null);
        }

        public void Text(Pref<string> pref, string placeholder = "")
        {
            Owns(pref);
            pref.Value = TextRow(pref.Label, pref.Value, placeholder, pref);
        }

        private string TextRow(string label, string value, string placeholder, Pref<string> pref)
        {
            sectionIndex++;
            var hint = pref != null ? pref.Hint : null;
            if (!Show(label, hint)) return value;
            if (Invoking) return value;
            NextId(label);
            int focus;
            float lit;
            var r = Row(Tall(label, LabelRoom), out focus, out lit);
            var fr = Control(r, Draw.S(36));
            var name = pageKey + "|" + tabKey + "|" + label;
            var focused = GUI.GetNameOfFocusedControl() == name;
            var type = Nav.Pressed(focus);
            if (pref != null && !focused && (Nav.ResetPressed(focus) || RightClicked(r))) value = pref.Default;
            var changed = pref != null && value != pref.Default;
            if (Inform(focus, RowKind.Text, label, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = changed;
                if (changed) FocusBack = pref.Default.Length == 0 ? "empty" : pref.Default;
                FocusAction = "Type";
            }
            if (Visible(r))
            {
                Label(r, label, lit, false, LabelRoom, Theme.Soft);
                Box(fr, focused ? 1f : lit);
            }
            GUI.SetNextControlName(name);
            var next = GUI.TextField(fr, value ?? "", 64, Draw.Field(Body));
            if (type) GUI.FocusControl(name);
            if (string.IsNullOrEmpty(next) && !focused && Visible(r))
                Draw.Text(new Rect(fr.x + Draw.S(8), fr.y, fr.width - Draw.S(12), fr.height), placeholder, Body, Theme.Faint);
            return next;
        }

        public void Keybind(Pref<Key> pref)
        {
            sectionIndex++;
            if (Invoking || HideBinds || !Show(pref.Label, pref.Hint)) return;
            var row = new Rect(x0, y, width, Tall(pref.Label, LabelRoom));
            y += row.height;
            started = true;
            var cell = Control(row, Draw.S(36));
            var lit = KeyCell(cell, pref);
            if (Visible(row)) Label(row, pref.Label, lit, false, LabelRoom, Theme.Soft);
        }

        public void PadBind(Pref<PadButton> pref)
        {
            sectionIndex++;
            if (Invoking || HideBinds || !Show(pref.Label, pref.Hint)) return;
            var row = new Rect(x0, y, width, Tall(pref.Label, LabelRoom));
            y += row.height;
            started = true;
            var cell = Control(row, Draw.S(36));
            var lit = PadCell(cell, pref);
            if (Visible(row)) Label(row, pref.Label, lit, false, LabelRoom, Theme.Soft);
        }

        internal void BindHeader()
        {
            var r = new Rect(x0, y, width, Draw.S(30));
            y += r.height;
            if (!Visible(r)) return;
            var half = ControlWidth / 2f;
            Draw.Text(new Rect(r.x + Column + Draw.S(12), r.y, half, r.height), "Keyboard", Small, Theme.Muted);
            Draw.Text(new Rect(r.x + Column + half + Draw.S(12), r.y, half, r.height), "Controller", Small, Theme.Muted);
        }

        internal void Binds(Pref<Key> key, Pref<PadButton> pad)
        {
            var label = key != null ? key.Label : pad.Label;
            var row = new Rect(x0, y, width, Tall(label, LabelRoom));
            y += row.height;
            started = true;
            var cell = Control(row, Draw.S(36));
            cell.width = Mathf.Floor(cell.width / 2f);
            var lit = 0f;
            if (key != null) lit = KeyCell(cell, key);
            cell.x += cell.width;
            if (pad != null) lit = Mathf.Max(lit, PadCell(cell, pad));
            if (Visible(row)) Label(row, label, lit, false, LabelRoom, Theme.Soft);
        }

        private float KeyCell(Rect r, Pref<Key> pref)
        {
            NextId(pref.Label);
            var focus = Nav.Register(r);
            var lit = Visible(r) ? Nav.Lit(r) : 0f;
            var conflict = GameBinds.Conflict(pref);
            var listening = capturing == pref;
            bool hover, pressed;
            var go = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (go && Time.unscaledTime - lastCaptureEnd > 0.2f)
            {
                capturing = listening ? null : pref;
                padCapturing = null;
                captureStarted = Time.unscaledTime;
                captureReady = false;
            }
            if (!listening)
            {
                if (Nav.PinPressed(focus)) pref.Value = Key.None;
                if (Nav.ResetPressed(focus) || RightClicked(r)) pref.Reset();
            }
            if (Inform(focus, RowKind.Keybind, pref.Label, conflict ?? pref.Hint, conflict != null))
            {
                FocusResettable = true;
                FocusChanged = !pref.IsDefault;
                if (FocusChanged) FocusBack = pref.Default == Key.None ? "none" : Keys.Name(pref.Default);
                FocusAction = "Change";
            }
            var none = pref.Value == Key.None;
            CellFace(r, lit, listening ? "Press a key" : none ? "none" : Keys.Name(pref.Value), PadButton.None, listening, none, conflict != null);
            return lit;
        }

        private float PadCell(Rect r, Pref<PadButton> pref)
        {
            NextId(pref.Label);
            var focus = Nav.Register(r);
            var lit = Visible(r) ? Nav.Lit(r) : 0f;
            var conflict = GameBinds.Conflict(pref);
            var listening = padCapturing == pref;
            bool hover, pressed;
            var go = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (go && !listening && Time.unscaledTime - lastCaptureEnd > 0.2f)
            {
                padCapturing = pref;
                capturing = null;
                captureStarted = Time.unscaledTime;
            }
            if (!listening)
            {
                if (Nav.PinPressed(focus)) pref.Value = PadButton.None;
                if (Nav.ResetPressed(focus) || RightClicked(r)) pref.Reset();
            }
            if (Inform(focus, RowKind.PadBind, pref.Label, conflict ?? pref.Hint, conflict != null))
            {
                FocusResettable = true;
                FocusChanged = !pref.IsDefault;
                if (FocusChanged) FocusBack = pref.Default == PadButton.None ? "none" : Pad.Name(pref.Default);
                FocusAction = "Change";
            }
            var none = pref.Value == PadButton.None;
            CellFace(r, lit, listening ? "Press a button" : none ? "none" : Pad.Name(pref.Value), listening ? PadButton.None : pref.Value, listening, none, conflict != null);
            return lit;
        }

        private void CellFace(Rect r, float lit, string text, PadButton button, bool listening, bool none, bool clash)
        {
            if (!Visible(r)) return;
            Outlined(r, listening ? 1f : lit);
            var ink = listening ? Theme.Accent : clash ? Theme.Warn : none ? Theme.Faint : Ink(Theme.Soft, lit);
            var at = new Rect(r.x + Draw.S(12), r.y, r.width - Draw.S(16), r.height);
            if (button == PadButton.Cross || button == PadButton.Circle || button == PadButton.Square || button == PadButton.Triangle)
                Icons.Glyph(button, new Rect(at.x, r.center.y - Draw.S(11), Draw.S(22), Draw.S(22)), ink);
            else Draw.Text(at, text, Body, ink);
        }

        public string Choice(string label, string value, string[] options, string hint = null)
        {
            return ChoiceRow(label, value, options ?? noOptions, hint, null);
        }

        public void Choice(Pref<string> pref)
        {
            Owns(pref);
            pref.Value = ChoiceRow(pref.Label, pref.Value, pref.Options ?? noOptions, pref.Hint, pref);
        }

        private string ChoiceRow(string label, string value, string[] options, string hint, Pref<string> pref)
        {
            sectionIndex++;
            if (!Show(label, hint)) return value;
            if (Invoking) return value;
            NextId(label);
            int focus;
            float lit;
            var r = Row(Tall(label, LabelRoom), out focus, out lit);
            var box = Control(r, Draw.S(36));
            var step = 0;
            bool hover, pressed;
            if (Clicked(r, out hover, out pressed)) step = Event.current.mousePosition.x < box.x + Draw.S(40) ? -1 : 1;
            if (Nav.Pressed(focus)) step = 1;
            var dir = Nav.Horizontal(focus);
            if (dir != 0) step = dir;
            if (step != 0 && options.Length > 0)
            {
                var index = Array.IndexOf(options, value);
                value = index < 0 ? options[0] : options[((index + step) % options.Length + options.Length) % options.Length];
            }
            if (pref != null && (Nav.ResetPressed(focus) || RightClicked(r))) value = pref.Default;
            var changed = pref != null && value != pref.Default;
            if (Inform(focus, RowKind.Choice, label, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = changed;
                if (changed) FocusBack = pref.Default;
                FocusAction = "Next";
            }
            if (Visible(r))
            {
                Label(r, label, lit, false, LabelRoom, Theme.Soft);
                var arrows = Ink(Theme.Soft, lit);
                Icons.Paint("left", new Vector2(box.x + Draw.S(8), r.center.y), Draw.S(22), arrows);
                Icons.Paint("right", new Vector2(box.xMax - Draw.S(8), r.center.y), Draw.S(22), arrows);
                Draw.Text(new Rect(box.x + Draw.S(24), r.y, box.width - Draw.S(48), r.height), value, Body, Ink(Theme.Soft, lit), Anchor.Center);
            }
            return value;
        }

        public void Stat(string label, string value, bool warn = false)
        {
            if (!Show(label, value) || Invoking) return;
            NextId(label);
            value = value ?? "";
            var h = Mathf.Max(Draw.S(34), Draw.WrappedHeight(value, Body, ControlWidth) + Draw.S(8));
            h = Mathf.Max(h, Tall(label, LabelRoom) - Draw.S(8));
            var r = new Rect(x0, y, width, h);
            y += h;
            started = true;
            if (!Visible(r)) return;
            Label(r, label, 0f, false, LabelRoom, Theme.Muted);
            var vh = Draw.WrappedHeight(value, Body, ControlWidth);
            Draw.Wrapped(new Rect(r.x + Column, Mathf.Round(r.center.y - vh / 2f), ControlWidth, vh), value, Body, warn ? Theme.Warn : Theme.Soft);
        }

        public void Pref(Pref pref)
        {
            switch (pref.Kind)
            {
                case PrefKind.Toggle: Toggle((Pref<bool>)pref); break;
                case PrefKind.Slider: Slider((Pref<float>)pref); break;
                case PrefKind.Keybind: Keybind((Pref<Key>)pref); break;
                case PrefKind.PadBind: PadBind((Pref<PadButton>)pref); break;
                case PrefKind.Text: Text((Pref<string>)pref); break;
                case PrefKind.Choice: Choice((Pref<string>)pref); break;
            }
        }

        internal bool Link(string label, string value, string hint = null)
        {
            sectionIndex++;
            if (!Show(label, hint)) return false;
            if (Invoking) return false;
            NextId(label);
            int focus;
            float lit;
            var r = Row(Draw.S(42), out focus, out lit);
            bool hover, pressed;
            var go = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (Inform(focus, RowKind.Link, label, hint, false)) FocusAction = "Open";
            if (Visible(r))
            {
                Outlined(r, lit);
                Label(Shifted(r, lit), label, lit, false, r.width - Draw.S(30), Theme.Soft);
                if (!string.IsNullOrEmpty(value)) Draw.Text(new Rect(r.x + Column, r.y, ControlWidth - Draw.S(30), r.height), value, Small, Theme.Muted);
                Icons.Paint("right", new Vector2(r.xMax - Draw.S(14), r.center.y), Draw.S(22), Ink(Theme.Soft, lit));
            }
            return go;
        }

        internal bool Hold(string label, string idle, float seconds, string hint)
        {
            sectionIndex++;
            if (!Show(label, hint)) return false;
            if (Invoking) return false;
            var id = NextId(label);
            int focus;
            float lit;
            var r = Row(Tall(label, LabelRoom), out focus, out lit);
            var control = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            switch (e.GetTypeForControl(control))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && Hit(r))
                    {
                        GUIUtility.hotControl = control;
                        GUIUtility.keyboardControl = 0;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == control)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
            var held = (Nav.Focused(focus) && Nav.HoldInput) || (GUIUtility.hotControl == control && Hit(r));
            var now = Time.unscaledTime;
            var fired = false;
            if (held)
            {
                if (holdId != id)
                {
                    holdId = id;
                    holdStart = now;
                    holdFired = false;
                }
                if (!holdFired && now - holdStart >= seconds)
                {
                    holdFired = true;
                    fired = true;
                }
            }
            else if (holdId == id)
            {
                holdId = 0;
                holdFired = false;
            }
            var progress = holdId == id && !holdFired ? Mathf.Clamp01((now - holdStart) / seconds) : 0f;
            if (Inform(focus, RowKind.Hold, label, hint, false)) FocusAction = "Hold";
            if (!Visible(r)) return fired;
            Label(r, label, lit, false, LabelRoom, Theme.Soft);
            var box = Control(r, Draw.S(36));
            Box(box, lit);
            if (progress > 0f) Draw.Round(new Rect(box.x, box.y, box.width * progress, box.height), Theme.Fade(Theme.Accent, 0.35f), 0f);
            Draw.Text(box, idle, Body, Ink(Theme.Soft, lit), Anchor.Center);
            return fired;
        }
    }
}
