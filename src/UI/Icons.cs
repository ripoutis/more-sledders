using System;
using System.Collections.Generic;
using UnityEngine;

namespace MoreSledders
{
    public static class Icons
    {
        private const int Size = 64;
        private static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public static void Paint(string name, Vector2 center, float size, Color color)
        {
            if (!Draw.Repaint || color.a <= 0f) return;
            var tex = Get(name);
            if (tex == null) return;
            var r = new Rect(Mathf.Round(center.x - size / 2f), Mathf.Round(center.y - size / 2f), size, size);
            var g = GUI.color;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0f, new Color(color.r * g.r, color.g * g.g, color.b * g.b, color.a * g.a), 0f, 0f);
        }

        public static string ForTab(string title)
        {
            switch ((title ?? "").ToLowerInvariant())
            {
                case "teleport": return "pin";
                case "sled": return "bolt";
                case "fun": return "star";
                case "world": return "globe";
                case "visuals": return "eye";
                case "camera": return "camera";
                case "performance": return "gauge";
                case "mods": return "grid";
                case "controls": return "pad";
                case "console": return "terminal";
                case "settings": return "gear";
                case "search": return "search";
                default: return "dot";
            }
        }

        internal static float GlyphWidth(PadButton button)
        {
            switch (button)
            {
                case PadButton.Cross:
                case PadButton.Circle:
                case PadButton.Square:
                case PadButton.Triangle:
                    return Draw.S(22);
                case PadButton.DpadLeft:
                case PadButton.DpadRight:
                case PadButton.DpadUp:
                case PadButton.DpadDown:
                    return Draw.S(26);
            }
            return Mathf.Max(Draw.S(30), Draw.Width(Label(button), 15, true) + Draw.S(14));
        }

        internal static void Glyph(PadButton button, Rect r, Color color)
        {
            var c = r.center;
            var t = Mathf.Max(1.5f, Draw.S(2));
            var s = Mathf.Min(r.width, r.height) * 0.5f;
            switch (button)
            {
                case PadButton.Cross:
                    var k = s * 0.62f;
                    Draw.Line(new Vector2(c.x - k, c.y - k), new Vector2(c.x + k, c.y + k), color, t);
                    Draw.Line(new Vector2(c.x + k, c.y - k), new Vector2(c.x - k, c.y + k), color, t);
                    return;
                case PadButton.Circle:
                    Draw.Ring(c, s * 0.72f, t, color);
                    return;
                case PadButton.Square:
                    var q = s * 0.64f;
                    Draw.Outline(new Rect(c.x - q, c.y - q, q * 2f, q * 2f), color, t, Draw.S(1));
                    return;
                case PadButton.Triangle:
                    var top = new Vector2(c.x, c.y - s * 0.72f);
                    var bl = new Vector2(c.x - s * 0.78f, c.y + s * 0.6f);
                    var br = new Vector2(c.x + s * 0.78f, c.y + s * 0.6f);
                    Draw.Line(top, bl, color, t);
                    Draw.Line(bl, br, color, t);
                    Draw.Line(br, top, color, t);
                    Draw.Circle(top, t * 0.5f, color);
                    Draw.Circle(bl, t * 0.5f, color);
                    Draw.Circle(br, t * 0.5f, color);
                    return;
                case PadButton.DpadLeft:
                case PadButton.DpadRight:
                    Draw.Chevron(new Vector2(c.x - s * 0.45f, c.y), s * 0.9f, -1, color);
                    Draw.Chevron(new Vector2(c.x + s * 0.45f, c.y), s * 0.9f, 1, color);
                    return;
                case PadButton.DpadUp:
                case PadButton.DpadDown:
                    var u = s * 0.4f;
                    Draw.Line(new Vector2(c.x - u, c.y - s * 0.2f), new Vector2(c.x, c.y - s * 0.7f), color, t);
                    Draw.Line(new Vector2(c.x, c.y - s * 0.7f), new Vector2(c.x + u, c.y - s * 0.2f), color, t);
                    Draw.Line(new Vector2(c.x - u, c.y + s * 0.2f), new Vector2(c.x, c.y + s * 0.7f), color, t);
                    Draw.Line(new Vector2(c.x, c.y + s * 0.7f), new Vector2(c.x + u, c.y + s * 0.2f), color, t);
                    return;
            }
            Cap(r, Label(button), color);
        }

        internal static void Bare(PadButton button, Rect r, Color color)
        {
            if (Shaped(button)) Glyph(button, r, color);
            else Draw.Text(r, Label(button), 16, color, Anchor.Center);
        }

        private static bool Shaped(PadButton button)
        {
            return button == PadButton.Cross || button == PadButton.Circle || button == PadButton.Square || button == PadButton.Triangle
                || button == PadButton.DpadLeft || button == PadButton.DpadRight || button == PadButton.DpadUp || button == PadButton.DpadDown;
        }

        internal static float CapWidth(string text)
        {
            return Mathf.Max(Draw.S(26), Draw.Width(text, 15, true) + Draw.S(14));
        }

        internal static void Cap(Rect r, string text, Color color)
        {
            Draw.Outline(r, color, Mathf.Max(1f, Draw.S(1.5f)), Draw.S(4));
            Draw.Text(r, text, 15, color, Anchor.Center, true);
        }

        private static string Label(PadButton button)
        {
            switch (button)
            {
                case PadButton.Options: return "Options";
                case PadButton.Share: return "Share";
                case PadButton.Touchpad: return "Touchpad";
                case PadButton.DpadLeft:
                case PadButton.DpadRight:
                case PadButton.DpadUp:
                case PadButton.DpadDown:
                    return "D-pad";
            }
            return button.ToString();
        }

        private static Texture2D Get(string name)
        {
            Texture2D tex;
            if (cache.TryGetValue(name, out tex) && tex != null) return tex;
            var shape = Shape(name);
            if (shape == null) return null;
            tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            tex.name = "moresledders-icon-" + name;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var d = shape(new Vector2(x + 0.5f, y + 0.5f));
                    var a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - d) * 255f);
                    px[(Size - 1 - y) * Size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            cache[name] = tex;
            return tex;
        }

        private static float Circle(Vector2 p, Vector2 c, float r) { return (p - c).magnitude - r; }

        private static float Ring(Vector2 p, Vector2 c, float r, float t) { return Mathf.Abs((p - c).magnitude - r) - t / 2f; }

        private static float Seg(Vector2 p, Vector2 a, Vector2 b, float t)
        {
            var pa = p - a;
            var ba = b - a;
            var h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - t / 2f;
        }

        private static float Box(Vector2 p, Vector2 c, Vector2 half, float radius)
        {
            var q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(radius, radius);
            return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        private static float Ellipse(Vector2 p, Vector2 c, float rx, float ry, float t)
        {
            var q = new Vector2((p.x - c.x) / rx, (p.y - c.y) / ry);
            return Mathf.Abs((q.magnitude - 1f) * Mathf.Min(rx, ry)) - t / 2f;
        }

        private static float Poly(Vector2 p, Vector2[] v)
        {
            var d = (p - v[0]).sqrMagnitude;
            var s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i];
                var w = p - v[i];
                var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, b.sqrMagnitude);
                var c1 = p.y >= v[i].y;
                var c2 = p.y < v[j].y;
                var c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        private static Vector2 V(float x, float y) { return new Vector2(x, y); }

        private static Vector2[] Star(Vector2 c, float outer, float inner)
        {
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                var a = -Mathf.PI / 2f + i * Mathf.PI / 5f;
                var r = i % 2 == 0 ? outer : inner;
                pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            return pts;
        }

        private static Func<Vector2, float> Shape(string name)
        {
            const float t = 5.5f;
            switch (name)
            {
                case "pin":
                    return p => Mathf.Min(Mathf.Min(Ring(p, V(32, 25), 13f, t), Circle(p, V(32, 25), 4f)),
                        Mathf.Min(Seg(p, V(21, 34), V(32, 55), t), Seg(p, V(43, 34), V(32, 55), t)));
                case "bolt":
                    var bolt = new[] { V(37, 5), V(15, 36), V(30, 36), V(25, 59), V(49, 25), V(34, 25), V(41, 5) };
                    return p => Poly(p, bolt);
                case "star":
                    var star = Star(V(32, 34), 27f, 11.5f);
                    return p => Poly(p, star) - 1f;
                case "globe":
                    return p => Mathf.Min(Mathf.Min(Ring(p, V(32, 32), 24f, t), Ellipse(p, V(32, 32), 10f, 24f, t - 0.5f)),
                        Mathf.Max(Seg(p, V(8, 32), V(56, 32), t - 0.5f), Circle(p, V(32, 32), 24f)));
                case "eye":
                    return p => Mathf.Min(Mathf.Abs(Mathf.Max(Circle(p, V(32, 56), 32f), Circle(p, V(32, 8), 32f))) - t / 2f, Circle(p, V(32, 32), 7.5f));
                case "camera":
                    return p => Mathf.Min(Mathf.Min(Mathf.Abs(Box(p, V(32, 37), V(25, 17), 6f)) - t / 2f, Ring(p, V(32, 37), 8.5f, t)),
                        Box(p, V(24, 17), V(8, 4), 2f));
                case "gauge":
                    return p => Mathf.Min(Mathf.Min(Mathf.Max(Ring(p, V(32, 40), 23f, t), p.y - 44f), Seg(p, V(32, 40), V(45, 23), t)), Circle(p, V(32, 40), 5.5f));
                case "grid":
                    return p => Mathf.Min(Mathf.Min(Box(p, V(20, 20), V(9, 9), 3.5f), Box(p, V(44, 20), V(9, 9), 3.5f)),
                        Mathf.Min(Box(p, V(20, 44), V(9, 9), 3.5f), Box(p, V(44, 44), V(9, 9), 3.5f)));
                case "pad":
                    return p => Mathf.Min(Mathf.Min(Mathf.Abs(Box(p, V(32, 34), V(27, 16), 15f)) - t / 2f,
                        Mathf.Min(Seg(p, V(16, 34), V(26, 34), 4.5f), Seg(p, V(21, 29), V(21, 39), 4.5f))),
                        Mathf.Min(Circle(p, V(41, 31), 3.2f), Circle(p, V(47, 38), 3.2f)));
                case "terminal":
                    return p => Mathf.Min(Mathf.Min(Seg(p, V(13, 18), V(28, 32), t), Seg(p, V(28, 32), V(13, 46), t)), Seg(p, V(33, 47), V(51, 47), t));
                case "gear":
                    return p =>
                    {
                        var d = Ring(p, V(32, 32), 14f, 8f);
                        for (int i = 0; i < 8; i++)
                        {
                            var a = i * Mathf.PI / 4f;
                            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                            d = Mathf.Min(d, Seg(p, V(32, 32) + dir * 18f, V(32, 32) + dir * 25f, 8f));
                        }
                        return d;
                    };
                case "search":
                    return p => Mathf.Min(Ring(p, V(27, 27), 15f, 6f), Seg(p, V(38, 38), V(53, 53), 7f));
                case "left":
                    return p => Mathf.Min(Seg(p, V(41, 10), V(22, 32), t), Seg(p, V(22, 32), V(41, 54), t));
                case "right":
                    return p => Mathf.Min(Seg(p, V(23, 10), V(42, 32), t), Seg(p, V(42, 32), V(23, 54), t));
                case "close":
                    return p => Mathf.Min(Seg(p, V(18, 18), V(46, 46), 5f), Seg(p, V(46, 18), V(18, 46), 5f));
                default:
                    return p => Circle(p, V(32, 32), 9f);
            }
        }
    }
}
