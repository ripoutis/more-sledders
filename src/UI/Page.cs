using System;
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

        private const float Body = 17f;
        private const float Small = 15f;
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
        }

        internal void Begin(string key, float w, float h, float scroll, bool single)
        {
            Start(key, w, h, scroll);
            if (Event.current.type == EventType.Repaint) ClearFocus();
            Nav.BeginPage(key, h, scroll);
            if (Event.current.type == EventType.Repaint) Nav.HidePlate = false;
            y += Draw.S(6);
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
            if (!Match(label, hint)) return false;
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
            y += started ? Draw.S(20) : Draw.S(2);
            started = true;
            var r = new Rect(x0, y, width, Draw.S(30));
            if (Visible(r))
            {
                var label = tabTitle ?? "";
                Draw.Text(new Rect(r.x + Draw.S(20), r.y, r.width - Draw.S(36), r.height), label, Small, Theme.Soft, Anchor.Left, true);
                if (!string.IsNullOrEmpty(sectionTitle))
                {
                    var tw = Draw.Width(label, Small, true);
                    Draw.Text(new Rect(r.x + Draw.S(20) + tw + Draw.S(12), r.y, r.width - tw - Draw.S(48), r.height), sectionTitle, Small, Theme.Muted);
                }
            }
            y += r.height + Draw.S(4);
        }

        private bool InvokeHit(string label, int index)
        {
            if (invoked) return false;
            var hit = invokeIndex < 0 ? string.Equals(label, invokeLabel, StringComparison.Ordinal) : index == invokeIndex && string.Equals(sectionTitle ?? "", invokeSection ?? "", StringComparison.Ordinal);
            if (hit) invoked = true;
            return hit;
        }

        private Rect Row(float height, out int focus, out float lit)
        {
            var r = new Rect(x0, y, width, height);
            y += height + Draw.S(4);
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
        }

        private static bool Inform(int focus, RowKind kind, string hint, bool warn)
        {
            if (!Nav.Focused(focus) || !Draw.Repaint) return false;
            ClearFocus();
            FocusKind = kind;
            HoverHint = hint;
            HoverWarn = warn;
            return true;
        }

        private static Color Ink(Color normal, float lit)
        {
            return lit <= 0f ? normal : Color.Lerp(normal, Theme.OnAccent, lit);
        }

        private float Inset { get { return Draw.S(20); } }

        private float Edge { get { return Draw.S(16); } }

        private void Label(Rect r, string text, float lit, bool changed, bool pinned, float reserve, Color normal)
        {
            if (changed) Draw.Circle(new Vector2(r.x + Draw.S(9), r.center.y), Draw.S(3), Ink(Theme.Accent, lit));
            var lr = new Rect(r.x + Inset, r.y, Mathf.Max(0f, r.width - Inset - Edge - reserve - Draw.S(12)), r.height);
            Draw.Text(lr, text, Body, Ink(normal, lit));
            if (!pinned) return;
            var tw = Mathf.Min(Draw.Width(text, Body), lr.width);
            Icons.Paint("star", new Vector2(lr.x + tw + Draw.S(14), r.center.y), Draw.S(13), Ink(Theme.Muted, lit));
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
            if (filter.Length > 0)
            {
                sectionMatches = Has(title);
                headingShown = false;
                return;
            }
            y += started ? Draw.S(22) : Draw.S(2);
            started = true;
            var r = new Rect(x0, y, width, Draw.S(30));
            var text = title ?? "";
            if (Visible(r)) Draw.Text(new Rect(r.x + Inset, r.y, r.width - Inset - Edge, r.height), text, Small, Theme.Muted, Anchor.Left, true);
            y += r.height + Draw.S(4);
            if (string.IsNullOrEmpty(note)) return;
            var tw = Draw.Width(text, Small, true);
            var room = r.width - Inset - Edge - tw - Draw.S(16);
            if (Draw.Width(note, Small) <= room)
            {
                if (Visible(r)) Draw.Text(new Rect(r.xMax - Edge - room, r.y, room, r.height), note, Small, Theme.Faint, Anchor.Right);
                return;
            }
            var nw = r.width - Inset - Edge;
            var nh = Draw.WrappedHeight(note, Small, nw);
            var nr = new Rect(r.x + Inset, y - Draw.S(4), nw, nh);
            if (Visible(nr)) Draw.Wrapped(nr, note, Small, Theme.Faint);
            y += nh + Draw.S(4);
        }

        public void Note(string text, bool warn = false)
        {
            if (filter.Length > 0 || Invoking || string.IsNullOrEmpty(text)) return;
            serial++;
            var w = width - Inset - Edge;
            var h = Draw.WrappedHeight(text, Small, w);
            var r = new Rect(x0 + Inset, y + Draw.S(2), w, h);
            if (Visible(r)) Draw.Wrapped(r, text, Small, warn ? Theme.Danger : Theme.Muted);
            y += h + Draw.S(12);
            started = true;
        }

        internal void Paragraph(string text)
        {
            if (filter.Length > 0 || Invoking) return;
            serial++;
            var w = width - Inset - Edge;
            var h = Draw.WrappedHeight(text, Body, w);
            var r = new Rect(x0 + Inset, y + Draw.S(2), w, h);
            if (Visible(r)) Draw.Wrapped(r, text, Body, Theme.Text);
            y += h + Draw.S(12);
            started = true;
        }

        public void Space(float amount = 12f)
        {
            if (filter.Length > 0 || Invoking) return;
            y += Draw.S(amount);
        }

        public Rect Custom(float height)
        {
            if (filter.Length > 0 || Invoking) return new Rect(x0, -100000f, width, Draw.S(height));
            serial++;
            var r = new Rect(x0, y, width, Draw.S(height));
            y += r.height + Draw.S(6);
            started = true;
            return r;
        }

        public bool Toggle(string label, bool value, string hint = null)
        {
            return ToggleRow(label, value, hint, null);
        }

        public void Toggle(Pref<bool> pref)
        {
            pref.Value = ToggleRow(pref.Label, pref.Value, pref.Hint, pref);
        }

        private bool ToggleRow(string label, bool value, string hint, Pref<bool> pref)
        {
            var index = sectionIndex++;
            if (!Show(label, hint)) return value;
            if (Invoking) return InvokeHit(label, index) ? !value : value;
            var id = NextId(label);
            int focus;
            float lit;
            var r = Row(Draw.S(52), out focus, out lit);
            var cvar = pref != null ? pref.Cvar : null;
            var pinnable = Pinnable;
            var pinned = pinnable && Wheel.IsPinned(cvar, tabKey, label);
            bool hover, pressed;
            if (Clicked(r, out hover, out pressed) || Nav.Pressed(focus)) value = !value;
            if (pref != null && (Nav.ResetPressed(focus) || RightClicked(r))) value = pref.Default;
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(cvar, tabKey, label, sectionTitle, index);
            var changed = pref != null && value != pref.Default;
            if (Inform(focus, RowKind.Toggle, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = changed;
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = value ? "Turn off" : "Turn on";
            }
            if (Visible(r))
            {
                var sw = new Rect(r.xMax - Edge - Draw.S(42), Mathf.Round(r.center.y - Draw.S(11)), Draw.S(42), Draw.S(22));
                Label(r, label, lit, changed, pinned, sw.width, Theme.Text);
                Switch(sw, Anim.Toward(id, value ? 1f : 0f, 18f), lit);
            }
            return value;
        }

        private void Switch(Rect r, float t, float lit)
        {
            var track = Color.Lerp(Theme.Light, Theme.Accent, t);
            var knob = Color.Lerp(Theme.Muted, Theme.OnAccent, t);
            if (lit > 0f)
            {
                track = Color.Lerp(track, Color.Lerp(Theme.Fade(Theme.OnAccent, 0.22f), Theme.OnAccent, t), lit);
                knob = Color.Lerp(knob, Color.Lerp(Theme.OnAccent, Theme.Accent, t), lit);
            }
            Draw.Round(r, track, r.height / 2f);
            var k = r.height - Draw.S(6);
            var kx = Mathf.Lerp(r.x + Draw.S(3), r.xMax - Draw.S(3) - k, t);
            Draw.Circle(new Vector2(kx + k / 2f, r.center.y), k / 2f, knob);
        }

        public float Slider(string label, float value, float min, float max, string format = "0.00", float reset = float.NaN, string hint = null, string suffix = "")
        {
            return SliderRow(label, value, min, max, format, reset, hint, suffix, float.NaN);
        }

        public void Slider(Pref<float> pref, string suffix = "")
        {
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
            var r = Row(Draw.S(52), out focus, out lit);
            var valueW = Draw.S(84);
            var barW = Mathf.Min(Draw.S(200), r.width * 0.34f);
            var bar = new Rect(r.xMax - Edge - valueW - Draw.S(12) - barW, Mathf.Round(r.center.y - Draw.S(8)), barW, Draw.S(16));
            var grab = new Rect(bar.x - Draw.S(8), r.y, bar.width + Draw.S(16), r.height);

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
            if (Inform(focus, RowKind.Slider, hint, false))
            {
                FocusResettable = resettable;
                FocusChanged = changed;
            }
            if (Visible(r))
            {
                Label(r, label, lit, changed, false, valueW + barW + Draw.S(12), Theme.Text);
                var t = Mathf.InverseLerp(min, max, value);
                Draw.Round(bar, Color.Lerp(Theme.Light, Theme.Fade(Theme.OnAccent, 0.22f), lit), Draw.S(8));
                if (t > 0f) Draw.Round(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * t), bar.height), Ink(Theme.Accent, lit), Draw.S(8));
                if (resettable && reset != unset && reset >= min && reset <= max)
                {
                    var at = Mathf.Clamp(bar.x + bar.width * Mathf.InverseLerp(min, max, reset), bar.x + Draw.S(3), bar.xMax - Draw.S(3));
                    Draw.Round(new Rect(Mathf.Round(at - Draw.S(1)), bar.yMax + Draw.S(3), Draw.S(2), Draw.S(6)), Ink(Theme.Soft, lit), 0f);
                }
                Draw.Text(new Rect(bar.xMax + Draw.S(8), r.y, valueW + Draw.S(4), r.height), value == unset ? "Game" : value.ToString(format, CultureInfo.InvariantCulture) + suffix, Body, Ink(Theme.Text, lit), Anchor.Right);
            }
            return value;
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
            var r = Row(Draw.S(52), out focus, out lit);
            pinnable = pinnable && Pinnable;
            var pinned = pinnable && Wheel.IsPinned(null, tabKey, label);
            bool hover, pressed;
            var clicked = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(null, tabKey, label, sectionTitle, index);
            if (Inform(focus, RowKind.Button, null, false))
            {
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = "Select";
            }
            if (Visible(r))
            {
                var normal = kind == ButtonKind.Primary ? Theme.Accent : kind == ButtonKind.Danger ? Theme.Danger : kind == ButtonKind.Quiet ? Theme.Muted : Theme.Text;
                var vw = string.IsNullOrEmpty(value) ? 0f : Mathf.Min(Draw.Width(value, Small), r.width * 0.45f);
                Label(r, label, lit, false, pinned, vw, normal);
                if (vw > 0f) Draw.Text(new Rect(r.xMax - Edge - vw, r.y, vw, r.height), value, Small, Ink(Theme.Muted, lit), Anchor.Right);
            }
            return clicked;
        }

        public int Buttons(params string[] labels)
        {
            return ButtonGrid(labels.Length, labels, null);
        }

        public int ButtonGrid(int columns, string[] labels, string[] hints)
        {
            var first = sectionIndex;
            sectionIndex += labels.Length;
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
            var gap = Draw.S(6);
            var most = Mathf.Max(1, Mathf.FloorToInt((width + gap) / (Draw.S(120) + gap)));
            var cols = Mathf.Clamp(Mathf.Min(columns, count), 1, most);
            var rows = (count + cols - 1) / cols;
            cols = (count + rows - 1) / rows;
            var cw = (width - gap * (cols - 1)) / cols;
            var h = Draw.S(hints == null ? 48 : 62);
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
                var r = new Rect(x0 + col * (cw + gap), y + row * (h + gap), cw, h);
                if (Cell(r, labels[i], hint, first + i)) clicked = i;
            }
            y += rows * (h + gap) + Draw.S(4);
            return clicked;
        }

        private static string HintAt(string[] hints, int i)
        {
            return hints != null && i < hints.Length ? hints[i] : null;
        }

        private bool Cell(Rect r, string label, string hint, int index)
        {
            NextId(label);
            var focus = Nav.Register(r);
            var lit = Visible(r) ? Nav.Lit(r) : 0f;
            var pinnable = Pinnable;
            var pinned = pinnable && Wheel.IsPinned(null, tabKey, label);
            bool hover, pressed;
            var clicked = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (pinnable && Nav.PinPressed(focus)) Wheel.TogglePin(null, tabKey, label, sectionTitle, index);
            if (Inform(focus, RowKind.Button, null, false))
            {
                FocusPinnable = pinnable;
                FocusPinned = pinned;
                FocusAction = "Select";
            }
            if (!Visible(r)) return clicked;
            Draw.Round(r, Theme.Fade(pressed && hover ? Theme.ControlHover : Theme.Control, 1f - lit), Draw.S(4));
            var ink = Ink(Theme.Text, lit);
            var inner = new Rect(r.x + Draw.S(8), r.y, r.width - Draw.S(16), r.height);
            if (string.IsNullOrEmpty(hint)) Draw.Text(inner, label, 16, ink, Anchor.Center);
            else
            {
                Draw.Text(new Rect(inner.x, r.y + Draw.S(8), inner.width, Draw.S(24)), label, 16, ink, Anchor.Center);
                Draw.Text(new Rect(inner.x, r.y + Draw.S(32), inner.width, Draw.S(22)), hint, Small, Ink(Theme.Muted, lit), Anchor.Center);
            }
            if (pinned) Icons.Paint("star", new Vector2(r.xMax - Draw.S(12), r.y + Draw.S(12)), Draw.S(11), Ink(Theme.Muted, lit));
            return clicked;
        }

        public int Item(string title, string subtitle, params string[] actions)
        {
            var index = sectionIndex++;
            if (!Show(title, subtitle)) return -1;
            if (Invoking) return actions.Length > 0 && InvokeHit(title, index) ? 0 : -1;
            NextId(title);
            var h = Draw.S(string.IsNullOrEmpty(subtitle) ? 52 : 64);
            int focus;
            float lit;
            var r = Row(h, out focus, out lit);
            var clicked = -1;
            var gap = Draw.S(6);
            var x = r.xMax - Draw.S(12);
            var visible = Visible(r);
            for (int i = actions.Length - 1; i >= 0; i--)
            {
                var label = actions[i];
                var w = Mathf.Max(Draw.S(56), Draw.Width(label, Small, true) + Draw.S(24));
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
            if (Inform(focus, RowKind.Item, null, false))
            {
                FocusAction = actions.Length > 0 ? actions[0] : null;
                FocusSecond = actions.Length > 1 ? actions[1] : null;
                FocusPinnable = pinnable;
                FocusPinned = pinned;
            }
            if (visible)
            {
                var reserve = r.xMax - x - Edge;
                if (string.IsNullOrEmpty(subtitle)) Label(r, title, lit, false, pinned, reserve, Theme.Text);
                else
                {
                    var tw = Mathf.Max(0f, r.width - Inset - reserve - Draw.S(28));
                    Draw.Text(new Rect(r.x + Inset, r.y + Draw.S(9), tw, Draw.S(24)), title, Body, Ink(Theme.Text, lit));
                    Draw.Text(new Rect(r.x + Inset, r.y + Draw.S(34), tw, Draw.S(22)), subtitle, Small, Ink(Theme.Muted, lit));
                    if (pinned) Icons.Paint("star", new Vector2(r.x + Inset + Mathf.Min(Draw.Width(title, Body), tw) + Draw.S(14), r.y + Draw.S(21)), Draw.S(13), Ink(Theme.Muted, lit));
                }
            }
            return clicked;
        }

        internal int Tiles(int columns, int count, Func<int, string> name, Func<int, Texture> photo, Func<int, bool> busy)
        {
            if (Invoking || filter.Length > 0) return -1;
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
                if (Inform(focus, RowKind.Button, null, false)) FocusAction = "Spawn";
                if (!Visible(r)) continue;
                var lit = Nav.Lit(r);
                Draw.Round(r, Theme.Fade(pressed && hover ? Theme.ControlHover : Theme.Control, 1f - lit), 0f);
                var picture = photo(i);
                var side = Draw.S(92);
                var frame = new Rect(Mathf.Round(r.center.x - side / 2f), r.y + Draw.S(6), side, side);
                if (picture != null) Draw.Picture(frame, picture, busy(i) ? 0.35f : 1f);
                if (busy(i)) Draw.Text(frame, "Loading", Small, Ink(Theme.Text, lit), Anchor.Center);
                Draw.WrappedCenter(new Rect(r.x + Draw.S(6), frame.yMax + Draw.S(4), r.width - Draw.S(12), Draw.S(42)), name(i), Small, Ink(Theme.Text, lit));
            }
            y += (count + columns - 1) / columns * (h + gap) + Draw.S(4);
            return clicked;
        }

        private void Chip(Rect r, string text, bool hover, float lit)
        {
            var fill = hover ? Theme.ControlHover : Theme.Control;
            var ink = Theme.Text;
            if (lit > 0f)
            {
                fill = Color.Lerp(fill, Theme.OnAccent, lit);
                ink = Color.Lerp(ink, Theme.Accent, lit);
            }
            Draw.Round(r, fill, Draw.S(4));
            Draw.Text(r, text, Small, ink, Anchor.Center, true);
        }

        public string TextField(string label, string value, string placeholder = "")
        {
            return TextRow(label, value, placeholder, null);
        }

        public void Text(Pref<string> pref, string placeholder = "")
        {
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
            var r = Row(Draw.S(52), out focus, out lit);
            var fieldW = Mathf.Min(Draw.S(260), r.width * 0.55f);
            var fr = new Rect(r.xMax - Edge - fieldW, Mathf.Round(r.center.y - Draw.S(17)), fieldW, Draw.S(34));
            var name = pageKey + "|" + tabKey + "|" + label;
            var focused = GUI.GetNameOfFocusedControl() == name;
            var type = Nav.Pressed(focus);
            if (pref != null && !focused && (Nav.ResetPressed(focus) || RightClicked(r))) value = pref.Default;
            var changed = pref != null && value != pref.Default;
            if (Inform(focus, RowKind.Text, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = changed;
                FocusAction = "Type";
            }
            if (Visible(r))
            {
                Label(r, label, lit, changed, false, fieldW, Theme.Text);
                Draw.Round(fr, Color.Lerp(focused ? Theme.FieldHover : Theme.Field, Theme.OnAccent, lit), Draw.S(4));
                if (focused) Draw.Round(new Rect(fr.x, fr.yMax - Draw.S(2), fr.width, Draw.S(2)), Theme.Accent, 0f);
            }
            GUI.SetNextControlName(name);
            var next = GUI.TextField(fr, value ?? "", 64, Draw.Field(Body));
            if (type) GUI.FocusControl(name);
            if (string.IsNullOrEmpty(next) && !focused && Visible(r))
                Draw.Text(new Rect(fr.x + Draw.S(8), fr.y, fr.width - Draw.S(12), fr.height), placeholder, Body, Theme.Faint);
            return next;
        }

        private void Cap(Rect cap, string text, bool active, float lit)
        {
            var fill = active ? Theme.Accent : Theme.Field;
            var ink = active ? Theme.OnAccent : Theme.Text;
            if (lit > 0f)
            {
                fill = Color.Lerp(fill, Theme.OnAccent, lit);
                ink = Color.Lerp(ink, Theme.Accent, lit);
            }
            Draw.Round(cap, fill, Draw.S(4));
            if (text != null) Draw.Text(cap, text, 16, ink, Anchor.Center, true);
        }

        public void Keybind(Pref<Key> pref)
        {
            sectionIndex++;
            var conflict = GameBinds.Conflict(pref);
            if (!Show(pref.Label, pref.Hint)) return;
            if (Invoking) return;
            NextId(pref.Label);
            int focus;
            float lit;
            var r = Row(Draw.S(52), out focus, out lit);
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
            if (Inform(focus, RowKind.Keybind, conflict ?? pref.Hint, conflict != null))
            {
                FocusResettable = true;
                FocusChanged = !pref.IsDefault;
                FocusAction = "Change";
            }
            if (!Visible(r)) return;
            var text = listening ? "Press a key" : pref.Value == Key.None ? "None" : Keys.Name(pref.Value);
            var cw = Mathf.Max(Draw.S(52), Draw.Width(text, 16, true) + Draw.S(24));
            var cap = new Rect(r.xMax - Edge - cw, Mathf.Round(r.center.y - Draw.S(15)), cw, Draw.S(30));
            Label(r, pref.Label, lit, !pref.IsDefault, false, cw, conflict != null ? Theme.Warn : Theme.Text);
            Cap(cap, text, listening, lit);
        }

        public void PadBind(Pref<PadButton> pref)
        {
            sectionIndex++;
            var conflict = GameBinds.Conflict(pref);
            if (!Show(pref.Label, pref.Hint)) return;
            if (Invoking) return;
            NextId(pref.Label);
            int focus;
            float lit;
            var r = Row(Draw.S(52), out focus, out lit);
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
            if (Inform(focus, RowKind.PadBind, conflict ?? pref.Hint, conflict != null))
            {
                FocusResettable = true;
                FocusChanged = !pref.IsDefault;
                FocusAction = "Change";
            }
            if (!Visible(r)) return;
            var face = !listening && (pref.Value == PadButton.Cross || pref.Value == PadButton.Circle || pref.Value == PadButton.Square || pref.Value == PadButton.Triangle);
            var text = listening ? "Press a button" : pref.Value == PadButton.None ? "None" : Pad.Name(pref.Value);
            var cw = face ? Draw.S(52) : Mathf.Max(Draw.S(52), Draw.Width(text, 16, true) + Draw.S(24));
            var cap = new Rect(r.xMax - Edge - cw, Mathf.Round(r.center.y - Draw.S(15)), cw, Draw.S(30));
            Label(r, pref.Label, lit, !pref.IsDefault, false, cw, conflict != null ? Theme.Warn : Theme.Text);
            Cap(cap, face ? null : text, listening, lit);
            if (face)
            {
                var gs = Draw.S(20);
                Icons.Glyph(pref.Value, new Rect(cap.center.x - gs / 2f, cap.center.y - gs / 2f, gs, gs), Color.Lerp(Theme.Text, Theme.Accent, lit));
            }
        }

        public string Choice(string label, string value, string[] options, string hint = null)
        {
            return ChoiceRow(label, value, options ?? noOptions, hint, null);
        }

        public void Choice(Pref<string> pref)
        {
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
            var r = Row(Draw.S(52), out focus, out lit);
            var widest = Draw.S(60);
            foreach (var o in options) widest = Mathf.Max(widest, Draw.Width(o, Body));
            var boxW = Mathf.Min(r.width * 0.5f, widest + Draw.S(64));
            var box = new Rect(r.xMax - Edge - boxW, r.y, boxW, r.height);
            var step = 0;
            bool hover, pressed;
            if (Clicked(r, out hover, out pressed)) step = Event.current.mousePosition.x < box.x + Draw.S(36) ? -1 : 1;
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
            if (Inform(focus, RowKind.Choice, hint, false))
            {
                FocusResettable = pref != null;
                FocusChanged = changed;
                FocusAction = "Next";
            }
            if (Visible(r))
            {
                Label(r, label, lit, changed, false, boxW, Theme.Text);
                var arrows = Ink(Theme.Muted, lit);
                Draw.Chevron(new Vector2(box.x + Draw.S(10), r.center.y), Draw.S(14), -1, arrows);
                Draw.Chevron(new Vector2(box.xMax - Draw.S(4), r.center.y), Draw.S(14), 1, arrows);
                Draw.Text(new Rect(box.x + Draw.S(22), r.y, box.width - Draw.S(40), r.height), value, Body, Ink(Theme.Text, lit), Anchor.Center);
            }
            return value;
        }

        public void Stat(string label, string value, bool warn = false)
        {
            if (!Show(label, value) || Invoking) return;
            NextId(label);
            var r = new Rect(x0, y, width, Draw.S(40));
            y += r.height + Draw.S(2);
            started = true;
            if (!Visible(r)) return;
            var lit = Nav.Lit(r);
            var lw = Mathf.Min(Draw.Width(label, 16), r.width * 0.6f - Inset);
            var vx = r.x + Inset + lw + Draw.S(16);
            Draw.Text(new Rect(r.x + Inset, r.y, lw + Draw.S(2), r.height), label, 16, Ink(Theme.Muted, lit));
            Draw.Text(new Rect(vx, r.y, Mathf.Max(0f, r.xMax - Edge - vx), r.height), value, 16, Ink(warn ? Theme.Warn : Theme.Text, lit), Anchor.Right);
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
            var r = Row(Draw.S(52), out focus, out lit);
            bool hover, pressed;
            var go = Clicked(r, out hover, out pressed) || Nav.Pressed(focus);
            if (Inform(focus, RowKind.Link, hint, false)) FocusAction = "Open";
            if (Visible(r))
            {
                var arrow = Draw.S(18);
                var vw = string.IsNullOrEmpty(value) ? 0f : Mathf.Min(Draw.Width(value, Small), r.width * 0.45f);
                Label(r, label, lit, false, false, vw + arrow, Theme.Text);
                if (vw > 0f) Draw.Text(new Rect(r.xMax - Edge - arrow - vw, r.y, vw, r.height), value, Small, Ink(Theme.Muted, lit), Anchor.Right);
                Draw.Chevron(new Vector2(r.xMax - Edge - Draw.S(4), r.center.y), Draw.S(14), 1, Ink(Theme.Text, lit));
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
            var r = Row(Draw.S(52), out focus, out lit);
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
            if (Draw.Repaint && Nav.Focused(focus)) Nav.HidePlate = progress > 0f;
            if (Inform(focus, RowKind.Hold, hint, false)) FocusAction = "Hold";
            if (!Visible(r)) return fired;
            var iw = Mathf.Min(Draw.Width(idle, Small), r.width * 0.45f);
            var idleRect = new Rect(r.xMax - Edge - iw, r.y, iw, r.height);
            if (progress <= 0f)
            {
                Label(r, label, lit, false, false, iw, Theme.Text);
                Draw.Text(idleRect, idle, Small, Ink(Theme.Muted, lit), Anchor.Right);
                return fired;
            }
            Draw.Round(r, Theme.Field, Draw.S(4));
            var fill = new Rect(r.x, r.y, Mathf.Max(Draw.S(8), r.width * progress), r.height);
            Draw.Plate(fill, Theme.Accent);
            Label(r, label, 0f, false, false, iw, Theme.Text);
            Draw.Text(idleRect, idle, Small, Theme.Muted, Anchor.Right);
            GUI.BeginGroup(fill);
            var local = new Rect(0f, 0f, r.width, r.height);
            Label(local, label, 1f, false, false, iw, Theme.Text);
            Draw.Text(new Rect(idleRect.x - r.x, 0f, iw, r.height), idle, Small, Theme.OnAccent, Anchor.Right);
            GUI.EndGroup();
            return fired;
        }
    }
}
