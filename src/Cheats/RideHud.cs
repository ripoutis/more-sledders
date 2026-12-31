using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MoreSledders
{
    internal static class RideHud
    {
        private static Font display;
        private static float nextLook;
        private static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
        private static readonly NumberFormatInfo grouped = new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = new[] { 3 } };

        private static Font Display
        {
            get
            {
                if (display != null) return display;
                if (Time.unscaledTime < nextLook) return null;
                nextLook = Time.unscaledTime + 15f;
                foreach (var f in Resources.FindObjectsOfTypeAll<Font>())
                {
                    if (f == null || f.name != "FiraSansCondensed-Black") continue;
                    display = f;
                    styles.Clear();
                    break;
                }
                return display;
            }
        }

        private static GUIStyle Style(float size, Anchor anchor)
        {
            var font = Display ?? Draw.DisplayFont ?? Draw.BoldFont ?? Draw.Font;
            var px = Mathf.Max(8, Mathf.RoundToInt(size * Draw.Scale));
            var key = px * 4 + (int)anchor;
            GUIStyle s;
            if (styles.TryGetValue(key, out s) && s.font == font) return s;
            s = new GUIStyle();
            s.font = font;
            s.fontSize = px;
            s.fontStyle = font == Draw.Font && Draw.BoldFont == null && display == null ? FontStyle.Bold : FontStyle.Normal;
            s.alignment = anchor == Anchor.Left ? TextAnchor.MiddleLeft : anchor == Anchor.Center ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight;
            s.clipping = TextClipping.Overflow;
            s.wordWrap = false;
            s.richText = false;
            s.padding = new RectOffset(0, 0, 0, 0);
            styles[key] = s;
            return s;
        }

        public static void Big(Rect r, string text, float size, Color color, Anchor anchor = Anchor.Right)
        {
            if (!Draw.Repaint || string.IsNullOrEmpty(text) || color.a <= 0.004f) return;
            var s = Style(size, anchor);
            var o = Mathf.Max(1f, Draw.S(2f));
            s.normal.textColor = new Color(0f, 0f, 0f, color.a * 0.5f);
            GUI.Label(new Rect(r.x + o, r.y + o, r.width, r.height), text, s);
            s.normal.textColor = Draw.Ink(color);
            GUI.Label(r, text, s);
        }

        public static void Line(Rect r, string text, float size, Color color, Anchor anchor = Anchor.Right, bool bold = true)
        {
            if (!Draw.Repaint || string.IsNullOrEmpty(text) || color.a <= 0.004f) return;
            var o = Mathf.Max(1f, Draw.S(1.5f));
            Draw.Text(new Rect(r.x + o, r.y + o, r.width, r.height), text, size, new Color(0f, 0f, 0f, color.a * 0.55f), anchor, bold);
            Draw.Text(r, text, size, color, anchor, bold);
        }

        public static string Clock(float seconds, bool hundredths)
        {
            if (seconds < 0f) seconds = 0f;
            if (hundredths)
            {
                var cs = Mathf.RoundToInt(seconds * 100f);
                return (cs / 6000) + ":" + (cs % 6000 / 100).ToString("00", CultureInfo.InvariantCulture) + "." + (cs % 100).ToString("00", CultureInfo.InvariantCulture);
            }
            var ds = Mathf.FloorToInt(seconds * 10f);
            return (ds / 600) + ":" + (ds % 600 / 10).ToString("00", CultureInfo.InvariantCulture) + "." + (ds % 10).ToString(CultureInfo.InvariantCulture);
        }

        public static string Delta(float seconds)
        {
            var cs = Mathf.RoundToInt(Mathf.Abs(seconds) * 100f);
            return (seconds < 0f && cs > 0 ? "-" : "+") + (cs / 100).ToString(CultureInfo.InvariantCulture) + "." + (cs % 100).ToString("00", CultureInfo.InvariantCulture);
        }

        public static string Points(int n)
        {
            return n.ToString("#,0", grouped);
        }
    }
}
