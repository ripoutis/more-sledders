using System;
using System.Collections.Generic;
using UnityEngine;

namespace MoreSledders
{
    public static class Theme
    {
        public static Color Backdrop = Hex(0x000000, 0.8f);
        public static Color Window = Hex(0x0c0d0f, 1f);
        public static Color Sidebar = Hex(0x0c0d0f, 0.96f);
        public static Color Panel = Hex(0x141415, 0.98f);
        public static Color Tile = Hex(0x252525, 1f);
        public static Color TileHover = Hex(0x343334, 1f);
        public static Color Line = Hex(0x252525, 1f);
        public static Color Light = Hex(0x373737, 1f);
        public static Color Dark = Hex(0x000000, 1f);
        public static Color Field = Hex(0x252525, 1f);
        public static Color FieldHover = Hex(0x343334, 1f);
        public static Color Control = Hex(0x252525, 1f);
        public static Color ControlHover = Hex(0x373737, 1f);
        public static Color Selected = Hex(0xf2ff2d, 1f);
        public static Color Text = Hex(0xffffff, 1f);
        public static Color Soft = Hex(0xc8c8c8, 1f);
        public static Color Muted = Hex(0x969696, 1f);
        public static Color Faint = Hex(0x6e6e6e, 1f);
        internal static Color Edge = Hex(0x787878, 1f);
        internal static Color Logo = Hex(0x00dac1, 1f);
        public static Color Danger = Hex(0xff7a6b, 1f);
        public static Color Good = Hex(0x9be36b, 1f);
        public static Color Warn = Hex(0xffaa46, 1f);
        public static Color Accent = Hex(0xf2ff2d, 1f);
        public static Color OnAccent = Hex(0x0c0d0f, 1f);

        public static readonly string[] AccentNames = { "Yellow", "Orange", "Sky", "Rose", "White" };
        private static readonly int[] accentValues = { 0xf2ff2d, 0xff9b2d, 0x6fd0ff, 0xff86b4, 0xe8e8e8 };

        public static void SetAccent(string name)
        {
            var index = Array.IndexOf(AccentNames, name);
            if (index < 0) index = 0;
            Accent = Hex(accentValues[index], 1f);
            Selected = Accent;
            OnAccent = Hex(0x0c0d0f, 1f);
        }

        public static Color Hex(int rgb, float alpha)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
        }

        public static Color Fade(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }
    }

    public enum Anchor
    {
        Left,
        Center,
        Right
    }

    public static class Draw
    {
        public static float Scale = 1f;
        public static Font Font;
        public static Font BoldFont;
        public static Font DisplayFont;
        internal static Font LogoFont;
        private static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        private static readonly GUIContent content = new GUIContent();
        private static Font styleFont;
        private static Font boldFont;
        private static Font displayFont;
        private static GUIStyle field;
        private static GUIStyle bigField;
        private static GUIStyle logo;

        public static float S(float v) { return Mathf.Round(v * Scale); }

        private static bool dropFocus;

        internal static void DropFocus()
        {
            dropFocus = true;
            GUIUtility.keyboardControl = 0;
            GUIUtility.hotControl = 0;
        }

        internal static void SettleFocus()
        {
            if (!dropFocus) return;
            dropFocus = false;
            GUIUtility.keyboardControl = 0;
            GUIUtility.hotControl = 0;
        }

        public static bool Repaint { get { return Event.current.type == EventType.Repaint; } }

        public static float One { get { return Mathf.Max(1f, Mathf.Round(Scale)); } }

        private static Color Tint(Color c)
        {
            var g = GUI.color;
            return new Color(c.r * g.r, c.g * g.g, c.b * g.b, c.a * g.a);
        }

        internal static Color Ink(Color c)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return c;
            return new Color(Mathf.LinearToGammaSpace(c.r), Mathf.LinearToGammaSpace(c.g), Mathf.LinearToGammaSpace(c.b), c.a);
        }

        public static void Box(Rect r, Color color, float radius)
        {
            Round(r, color, Mathf.Min(radius, S(4)));
        }

        public static void Box(Rect r, Color color, Vector4 radius)
        {
            if (!Repaint || color.a <= 0f || r.width <= 0f || r.height <= 0f) return;
            var cap = Mathf.Min(S(4), Mathf.Min(r.width, r.height) / 2f);
            var radii = new Vector4(Mathf.Min(radius.x, cap), Mathf.Min(radius.y, cap), Mathf.Min(radius.z, cap), Mathf.Min(radius.w, cap));
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Tint(color), Vector4.zero, radii);
        }

        public static void Round(Rect r, Color color, float radius)
        {
            if (!Repaint || color.a <= 0f || r.width <= 0f || r.height <= 0f) return;
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(r.width, r.height) / 2f);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Tint(color), 0f, radius);
        }

        public static void Outline(Rect r, Color color, float width, float radius)
        {
            if (!Repaint || color.a <= 0f || r.width <= 0f || r.height <= 0f) return;
            radius = Mathf.Clamp(radius, 0f, Mathf.Min(r.width, r.height) / 2f);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Tint(color), width, radius);
        }

        public static void Circle(Vector2 center, float radius, Color color)
        {
            Round(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), color, radius);
        }

        public static void Ring(Vector2 center, float radius, float width, Color color)
        {
            Outline(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), color, width, radius);
        }

        public static void Plate(Rect r, Color color)
        {
            if (!Repaint || color.a <= 0f || r.width <= 0f || r.height <= 0f) return;
            var tex = GameArt.Plate;
            if (tex == null)
            {
                Round(r, color, S(4));
                return;
            }
            var grow = Mathf.Round(r.height * 0.12f);
            var shown = new Rect(r.x - S(2), r.y - grow, r.width + S(4), r.height + grow * 2f);
            GUI.DrawTexture(shown, tex, ScaleMode.StretchToFill, true, 0f, Tint(color), 0f, 0f);
        }

        public static void Bevel(Rect r, Color topLeft, Color bottomRight)
        {
            Outline(r, topLeft, One, S(4));
        }

        public static void Raised(Rect r, Color face)
        {
            Box(r, face, S(4));
        }

        public static void Sunken(Rect r, Color face)
        {
            Box(r, face, S(4));
        }

        public static void Etched(float x, float y, float w)
        {
            Round(new Rect(x, y, w, One), Theme.Line, 0f);
        }

        public static void Line(Vector2 a, Vector2 b, Color color, float width)
        {
            if (!Repaint || color.a <= 0f) return;
            var d = b - a;
            var len = d.magnitude;
            if (len < 0.01f) return;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2f, len, width), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Tint(color), 0f, 0f);
            GUI.matrix = matrix;
        }

        public static void Check(Rect box, Color color)
        {
            var w = box.width;
            var t = Mathf.Max(1.5f, w * 0.14f);
            var a = new Vector2(box.x + w * 0.22f, box.y + w * 0.52f);
            var b = new Vector2(box.x + w * 0.42f, box.y + w * 0.72f);
            var c = new Vector2(box.x + w * 0.80f, box.y + w * 0.28f);
            Line(a, b, color, t);
            Line(b - (c - b).normalized * t * 0.35f, c, color, t);
        }

        public static void Cross(Rect box, Color color)
        {
            var t = Mathf.Max(1.5f, box.width * 0.14f);
            var p = box.width * 0.28f;
            Line(new Vector2(box.x + p, box.y + p), new Vector2(box.xMax - p, box.yMax - p), color, t);
            Line(new Vector2(box.xMax - p, box.y + p), new Vector2(box.x + p, box.yMax - p), color, t);
        }

        public static void Arrow(Rect box, Color color)
        {
            var cx = box.center.x;
            var cy = box.center.y + box.height * 0.08f;
            var s = box.width * 0.22f;
            var t = Mathf.Max(1.5f, box.width * 0.12f);
            Line(new Vector2(cx - s, cy - s * 0.5f), new Vector2(cx + t * 0.3f, cy + s * 0.5f), color, t);
            Line(new Vector2(cx - t * 0.3f, cy + s * 0.5f), new Vector2(cx + s, cy - s * 0.5f), color, t);
        }

        public static void Chevron(Vector2 center, float size, int dir, Color color)
        {
            var t = Mathf.Max(1.5f, S(2));
            var h = size * 0.5f;
            var w = size * 0.28f * dir;
            var tip = new Vector2(center.x + w, center.y);
            Line(new Vector2(center.x - w, center.y - h), tip, color, t);
            Line(tip, new Vector2(center.x - w, center.y + h), color, t);
        }

        public static GUIStyle Style(float size, bool bold, Anchor anchor, bool wrap = false, bool display = false)
        {
            if (!ReferenceEquals(styleFont, Font) || !ReferenceEquals(boldFont, BoldFont) || !ReferenceEquals(displayFont, DisplayFont))
            {
                boldFont = BoldFont;
                displayFont = DisplayFont;
                styles.Clear();
                field = null;
                bigField = null;
                styleFont = Font;
            }
            int px = Mathf.Max(6, Mathf.RoundToInt(size * Scale));
            int key = (px * 16 + (bold ? 8 : 0) + (int)anchor * 2 + (wrap ? 1 : 0)) * 2 + (display ? 1 : 0);
            GUIStyle style;
            if (!styles.TryGetValue(key, out style))
            {
                style = new GUIStyle();
                var chosen = display && DisplayFont ? DisplayFont : bold && BoldFont ? BoldFont : Font;
                style.font = chosen;
                style.fontSize = px;
                style.fontStyle = (bold || display) && chosen == Font && BoldFont != chosen ? FontStyle.Bold : FontStyle.Normal;
                style.alignment = anchor == Anchor.Left ? TextAnchor.MiddleLeft : anchor == Anchor.Center ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight;
                style.wordWrap = wrap;
                style.clipping = TextClipping.Clip;
                style.richText = false;
                style.padding = new RectOffset(0, 0, 0, 0);
                styles[key] = style;
            }
            return style;
        }

        public static void Text(Rect r, string text, float size, Color color, Anchor anchor = Anchor.Left, bool bold = false)
        {
            if (!Repaint || string.IsNullOrEmpty(text) || color.a <= 0f) return;
            var style = Style(size, bold, anchor);
            style.normal.textColor = Ink(color);
            GUI.Label(r, text, style);
        }

        public static void Spaced(Vector2 at, string text, float size, Color color, float spacing, bool display = true)
        {
            if (!Repaint || string.IsNullOrEmpty(text)) return;
            var style = Style(size, true, Anchor.Left, false, display);
            style.normal.textColor = Ink(color);
            var x = at.x;
            foreach (var ch in text)
            {
                content.text = ch.ToString();
                var sz = style.CalcSize(content);
                GUI.Label(new Rect(x, at.y, sz.x + 2f, sz.y), content, style);
                x += sz.x + S(spacing);
            }
        }

        public static float SpacedWidth(string text, float size, float spacing, bool display = true)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var style = Style(size, true, Anchor.Left, false, display);
            var w = 0f;
            foreach (var ch in text)
            {
                content.text = ch.ToString();
                w += style.CalcSize(content).x + S(spacing);
            }
            return w - S(spacing);
        }

        public static void Title(Rect r, string text, float size, Color color, Anchor anchor = Anchor.Left)
        {
            if (!Repaint || string.IsNullOrEmpty(text) || color.a <= 0f) return;
            var style = Style(size, true, anchor, false, true);
            style.normal.textColor = Ink(color);
            GUI.Label(r, text, style);
        }

        internal static void Logo(Rect r, string text, float size, Color color)
        {
            if (!Repaint) return;
            var font = LogoFont ? LogoFont : DisplayFont ? DisplayFont : Font;
            var px = Mathf.RoundToInt(size * Scale);
            if (logo == null || logo.fontSize != px || !ReferenceEquals(logo.font, font))
                logo = new GUIStyle { font = font, fontSize = px, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            logo.normal.textColor = Ink(color);
            GUI.Label(r, text, logo);
        }

        internal static void Piece(Rect r, Texture texture, Rect uv, Color color)
        {
            if (!Repaint || r.width <= 0f || r.height <= 0f) return;
            var old = GUI.color;
            GUI.color = Tint(color);
            GUI.DrawTextureWithTexCoords(r, texture, uv, true);
            GUI.color = old;
        }

        internal static void Tip(Rect r, bool flip)
        {
            var texture = GameArt.Tip;
            if (texture == null)
            {
                Round(r, Color.black, 0f);
                return;
            }
            var xs = new[] { 0f, S(65), r.width - S(60), r.width };
            var ys = new[] { 0f, S(26), r.height - S(28), r.height };
            var us = new[] { 0f, 180f / 1024f, 844f / 1024f, 1f };
            var vs = new[] { 1f, 1f - 72f / 1024f, 80f / 1024f, 0f };
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    var at = new Rect(flip ? r.xMax - xs[i + 1] : r.x + xs[i], r.y + ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]);
                    var uv = Rect.MinMaxRect(flip ? us[i + 1] : us[i], vs[j + 1], flip ? us[i] : us[i + 1], vs[j]);
                    Piece(at, texture, uv, Color.black);
                }
        }

        public static float TitleWidth(string text, float size)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            content.text = text;
            return Style(size, true, Anchor.Left, false, true).CalcSize(content).x;
        }

        internal static float TitleHeight(string text, float size, float width)
        {
            content.text = text;
            return Style(size, true, Anchor.Left, true, true).CalcHeight(content, width);
        }

        internal static void WrappedTitle(Rect r, string text, float size, Color color)
        {
            if (!Repaint) return;
            var style = Style(size, true, Anchor.Left, true, true);
            style.normal.textColor = Ink(color);
            GUI.Label(r, text, style);
        }

        public static void Wrapped(Rect r, string text, float size, Color color)
        {
            if (!Repaint || string.IsNullOrEmpty(text)) return;
            var style = Style(size, false, Anchor.Left, true);
            style.alignment = TextAnchor.UpperLeft;
            style.normal.textColor = Ink(color);
            GUI.Label(r, text, style);
        }

        internal static void WrappedCenter(Rect r, string text, float size, Color color)
        {
            if (!Repaint || string.IsNullOrEmpty(text)) return;
            var style = Style(size, false, Anchor.Center, true);
            style.normal.textColor = Ink(color);
            GUI.Label(r, text, style);
        }

        internal static void Picture(Rect r, Texture picture, float alpha)
        {
            if (!Repaint || picture == null) return;
            GUI.DrawTexture(r, picture, ScaleMode.ScaleToFit, true, 0f, Tint(new Color(1f, 1f, 1f, alpha)), 0f, 0f);
        }

        public static float WrappedHeight(string text, float size, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            content.text = text;
            return Style(size, false, Anchor.Left, true).CalcHeight(content, width);
        }

        private static readonly Dictionary<string, string[]> wrapped = new Dictionary<string, string[]>();
        private static int wrappedFor;

        internal static string[] WrapLines(string text, float size, float width)
        {
            var style = Style(size, false, Anchor.Left);
            var key = Mathf.RoundToInt(width) * 397 ^ style.fontSize ^ (style.font != null ? style.font.GetInstanceID() : 0);
            if (key != wrappedFor || wrapped.Count > 4000)
            {
                wrapped.Clear();
                wrappedFor = key;
            }
            string[] lines;
            if (wrapped.TryGetValue(text, out lines)) return lines;
            var list = new List<string>();
            var start = 0;
            while (start < text.Length)
            {
                var length = Fit(style, text, start, width);
                if (start + length < text.Length)
                {
                    var space = text.LastIndexOf(' ', start + length, length);
                    if (space > start) length = space - start;
                }
                list.Add(text.Substring(start, length));
                start += length;
                while (start < text.Length && text[start] == ' ') start++;
            }
            if (list.Count == 0) list.Add("");
            wrapped[text] = lines = list.ToArray();
            return lines;
        }

        private static int Fit(GUIStyle style, string text, int start, float width)
        {
            int low = 1, high = text.Length - start;
            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                content.text = text.Substring(start, mid);
                if (style.CalcSize(content).x <= width) low = mid;
                else high = mid - 1;
            }
            return low;
        }

        public static float Width(string text, float size, bool bold = false)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            content.text = text;
            return Style(size, bold, Anchor.Left).CalcSize(content).x;
        }

        public static GUIStyle Field(float size)
        {
            if (field == null || field.fontSize != Mathf.RoundToInt(size * Scale) || !ReferenceEquals(field.font, Font))
            {
                field = new GUIStyle();
                field.font = Font;
                field.fontSize = Mathf.RoundToInt(size * Scale);
                field.alignment = TextAnchor.MiddleLeft;
                field.clipping = TextClipping.Clip;
                field.padding = new RectOffset(Mathf.RoundToInt(8 * Scale), Mathf.RoundToInt(8 * Scale), 0, 0);
            }
            Colors(field);
            return field;
        }

        internal static GUIStyle BigField(float size)
        {
            var font = DisplayFont ? DisplayFont : BoldFont ? BoldFont : Font;
            if (bigField == null || bigField.fontSize != Mathf.RoundToInt(size * Scale) || !ReferenceEquals(bigField.font, font))
            {
                bigField = new GUIStyle();
                bigField.font = font;
                bigField.fontSize = Mathf.RoundToInt(size * Scale);
                bigField.fontStyle = font == Font ? FontStyle.Bold : FontStyle.Normal;
                bigField.alignment = TextAnchor.MiddleLeft;
                bigField.clipping = TextClipping.Clip;
                bigField.padding = new RectOffset(0, 0, 0, 0);
            }
            Colors(bigField);
            return bigField;
        }

        private static void Colors(GUIStyle style)
        {
            style.normal.textColor = Ink(Theme.Text);
            style.focused.textColor = Ink(Theme.Text);
            style.hover.textColor = Ink(Theme.Text);
            style.active.textColor = Ink(Theme.Text);
            GUI.skin.settings.cursorColor = Theme.Accent;
            GUI.skin.settings.selectionColor = Theme.Fade(Theme.Accent, 0.35f);
        }
    }

    public static class Anim
    {
        private static readonly Dictionary<int, float> values = new Dictionary<int, float>();
        private static float last;

        public static float Toward(int id, float target, float speed = 14f)
        {
            float value;
            if (!values.TryGetValue(id, out value))
            {
                values[id] = target;
                return target;
            }
            if (Event.current.type == EventType.Repaint)
            {
                var dt = Mathf.Clamp(Time.unscaledTime - last, 0f, 0.1f);
                value = Mathf.Lerp(value, target, 1f - Mathf.Exp(-speed * Mathf.Max(dt, 1f / 240f)));
                if (Mathf.Abs(value - target) < 0.001f) value = target;
                values[id] = value;
            }
            return value;
        }

        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            var u = 1f - t;
            return 1f - u * u * u;
        }

        public static void EndFrame()
        {
            if (Event.current.type == EventType.Repaint) last = Time.unscaledTime;
        }
    }

    public static class Toasts
    {
        public enum Kind
        {
            Info,
            Good,
            Error
        }

        private sealed class Toast
        {
            public string Text;
            public Kind Kind;
            public float Born;
            public float Life;
            public float Y;
        }

        private const int Most = 3;
        private static readonly List<Toast> items = new List<Toast>();
        private static readonly List<Toast> shown = new List<Toast>();
        private static readonly object gate = new object();

        public static bool Muted { get { return RideCheats.PhotoOpen || CameraCheats.HidesPopups; } }

        public static void Show(string text, Kind kind = Kind.Info)
        {
            Show(text, kind, 0f);
        }

        internal static void Show(string text, Kind kind, float least)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (gate)
            {
                foreach (var old in items)
                    if (old.Text == text)
                    {
                        if (old.Born >= 0f) old.Born = float.MinValue;
                        return;
                    }
                items.Add(new Toast { Text = text, Kind = kind, Born = -1f, Life = Mathf.Max(least, Mathf.Min(9f, 3.2f + text.Length * 0.04f)), Y = -1f });
                if (items.Count > Most) items.RemoveAt(0);
            }
        }

        internal static void Paint(Hud hud)
        {
            var now = Time.unscaledTime;
            lock (gate)
            {
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (items[i].Born == float.MinValue) items[i].Born = now - 0.2f;
                    else if (items[i].Born < 0f) items[i].Born = now;
                    if (now - items[i].Born > items[i].Life) items.RemoveAt(i);
                }
                shown.Clear();
                shown.AddRange(items);
            }
            if (shown.Count == 0 || Muted) return;
            var most = Mathf.Min(Draw.S(420), Screen.width * 0.4f);
            var padX = Draw.S(16);
            var old = GUI.color;
            foreach (var toast in shown)
            {
                var textW = Mathf.Min(Draw.Width(toast.Text, 16), most - padX * 2f);
                var textH = Mathf.Max(Draw.S(22), Draw.WrappedHeight(toast.Text, 16, textW + 1f));
                Rect r;
                if (!hud.Fit(HudSpot.TopRight, new Vector2(textW + padX * 2f, textH + Draw.S(20)), out r)) continue;
                var age = now - toast.Born;
                var alpha = Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((toast.Life - age) / 0.3f);
                toast.Y = toast.Y < 0f ? r.y : Mathf.Lerp(toast.Y, r.y, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
                r.y = Mathf.Round(toast.Y);
                r.x += Mathf.Round((1f - Anim.EaseOut(age / 0.2f)) * Draw.S(12));
                GUI.color = new Color(old.r, old.g, old.b, old.a * alpha);
                Draw.Round(r, Theme.Panel, 0f);
                Draw.Wrapped(new Rect(r.x + padX, r.y + Draw.S(10), textW + 1f, textH), toast.Text, 16, toast.Kind == Kind.Error ? Theme.Danger : Theme.Text);
            }
            GUI.color = old;
        }
    }
}
