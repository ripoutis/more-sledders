using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoreSledders
{
    public enum HudSpot
    {
        TopLeft,
        Top,
        TopRight,
        BottomLeft,
        BottomRight
    }

    public sealed class Hud
    {
        private struct Mode
        {
            public string Title;
            public string Detail;
        }

        private struct Row
        {
            public string Key;
            public string Label;
            public string Value;
            public bool Lit;
        }

        private struct Block
        {
            public HudSpot Spot;
            public Vector2 Size;
            public Action<Rect> Paint;
        }

        internal static readonly string[] SpotNames = { "Bottom left", "Top left", "Top right" };

        private static readonly HudSpot[][] fallbacks =
        {
            new[] { HudSpot.TopLeft, HudSpot.BottomLeft, HudSpot.TopRight, HudSpot.BottomRight },
            new[] { HudSpot.Top },
            new[] { HudSpot.TopRight, HudSpot.BottomRight, HudSpot.TopLeft, HudSpot.BottomLeft },
            new[] { HudSpot.BottomLeft, HudSpot.TopLeft, HudSpot.TopRight, HudSpot.BottomRight },
            new[] { HudSpot.BottomRight, HudSpot.TopRight, HudSpot.BottomLeft, HudSpot.TopLeft }
        };

        private readonly List<Mode> modes = new List<Mode>();
        private readonly List<Row> rows = new List<Row>();
        private Action<Rect> graph;
        private readonly List<Block> blocks = new List<Block>();
        private readonly List<Rect> taken = new List<Rect>();
        private Rect area;

        internal static readonly Hud Shared = new Hud();

        public void Status(string title, string detail)
        {
            if (!string.IsNullOrEmpty(title)) modes.Add(new Mode { Title = title, Detail = detail ?? "" });
        }

        public void Readout(string key, string label, string value, bool lit = false)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Key == key) return;
            rows.Add(new Row { Key = key, Label = label, Value = value ?? "", Lit = lit });
        }

        internal void Graph(Action<Rect> paint)
        {
            graph = paint;
        }

        public void Panel(HudSpot spot, float width, float height, Action<Rect> paint)
        {
            if (paint != null) blocks.Add(new Block { Spot = spot, Size = new Vector2(width, height), Paint = paint });
        }

        internal static bool Showing
        {
            get { return GameScreen.Riding && !HideHud.On && !RideCheats.PhotoOpen && (Menu.IsOpen || !DevConsole.Visible); }
        }

        internal static Rect Area
        {
            get
            {
                var r = new Rect(0f, 0f, Screen.width, Screen.height);
                var drawer = Menu.Drawer;
                if (drawer.width > 1f)
                {
                    if (Menu.DrawerOnRight) r.xMax = Mathf.Min(r.xMax, drawer.x);
                    else r.xMin = Mathf.Max(r.xMin, drawer.xMax);
                }
                if (DevConsole.Visible && !Menu.IsOpen) r.yMin = Mathf.Min(DevConsole.Bottom, Screen.height * 0.8f);
                return r;
            }
        }

        internal void Paint()
        {
            if (!Draw.Repaint) return;
            modes.Clear();
            rows.Clear();
            blocks.Clear();
            graph = null;
            taken.Clear();
            area = Area;
            HudMap.Fill(taken);
            if (Showing)
            {
                ModLoader.EachHud(this);
                PaintModes();
                PaintRows();
                for (int i = 0; i < blocks.Count; i++)
                {
                    Rect r;
                    if (Fit(blocks[i].Spot, blocks[i].Size, out r)) blocks[i].Paint(r);
                }
            }
            Toasts.Paint(this);
        }

        internal bool Fit(HudSpot spot, Vector2 size, out Rect found)
        {
            foreach (var candidate in fallbacks[(int)spot])
                if (Slide(candidate, size, out found))
                {
                    taken.Add(found);
                    return true;
                }
            found = default(Rect);
            return false;
        }

        private bool Slide(HudSpot spot, Vector2 size, out Rect r)
        {
            var margin = Draw.S(12);
            var gap = Draw.S(8);
            var down = spot == HudSpot.TopLeft || spot == HudSpot.Top || spot == HudSpot.TopRight;
            var x = spot == HudSpot.TopLeft || spot == HudSpot.BottomLeft ? area.x + margin
                : spot == HudSpot.Top ? area.center.x - size.x / 2f : area.xMax - margin - size.x;
            var y = down ? area.y + margin : area.yMax - margin - size.y;
            r = new Rect(Mathf.Round(x), Mathf.Round(y), size.x, size.y);
            for (int pass = 0; pass < 24; pass++)
            {
                var blocked = false;
                for (int i = 0; i < taken.Count; i++)
                {
                    var other = taken[i];
                    if (r.xMax <= other.x || r.x >= other.xMax || r.yMax + gap <= other.y || r.y >= other.yMax + gap) continue;
                    r.y = Mathf.Round(down ? other.yMax + gap : other.y - gap - size.y);
                    blocked = true;
                }
                if (!blocked) break;
            }
            return r.y >= area.y + margin - 0.5f && r.yMax <= area.yMax - margin + 0.5f;
        }

        private void PaintModes()
        {
            if (modes.Count == 0 || Wheel.Drawing) return;
            var pad = Draw.S(16);
            var between = Draw.S(28);
            var inner = Draw.S(10);
            var width = pad * 2f + between * (modes.Count - 1);
            for (int i = 0; i < modes.Count; i++)
            {
                width += Draw.TitleWidth(modes[i].Title, 19);
                if (modes[i].Detail.Length > 0) width += inner + Draw.Width(modes[i].Detail, 16);
            }
            Rect r;
            if (!Fit(HudSpot.Top, new Vector2(width, Draw.S(38)), out r)) return;
            Draw.Round(r, Theme.Fade(Theme.Window, 0.85f), 0f);
            var x = r.x + pad;
            for (int i = 0; i < modes.Count; i++)
            {
                if (i > 0) Draw.Round(new Rect(x - between / 2f, r.y + Draw.S(10), Draw.One, r.height - Draw.S(20)), Theme.Light, 0f);
                var tw = Draw.TitleWidth(modes[i].Title, 19);
                Draw.Title(new Rect(x, r.y, tw + 4f, r.height), modes[i].Title, 19, Theme.Accent, Anchor.Left);
                x += tw;
                if (modes[i].Detail.Length > 0)
                {
                    x += inner;
                    var dw = Draw.Width(modes[i].Detail, 16);
                    Draw.Text(new Rect(x, r.y, dw + 4f, r.height), modes[i].Detail, 16, Theme.Text);
                    x += dw;
                }
                x += between;
            }
        }

        private void PaintRows()
        {
            if (rows.Count == 0) return;
            var strip = graph == null ? 0f : Draw.S(44);
            var labels = 0f;
            var values = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                labels = Mathf.Max(labels, Draw.Width(rows[i].Label, 15));
                values = Mathf.Max(values, Draw.Width(rows[i].Value, 16, true));
            }
            var pad = Draw.S(12);
            var line = Draw.S(24);
            var split = labels + Draw.S(16);
            Rect r;
            if (!Fit(Menu.ReadoutSpot, new Vector2(pad * 2f + split + Mathf.Max(values, Draw.S(120)), line * rows.Count + pad + strip), out r)) return;
            Draw.Round(r, Theme.Fade(Theme.Window, 0.75f), 0f);
            var y = r.y + pad / 2f;
            for (int i = 0; i < rows.Count; i++)
            {
                Draw.Text(new Rect(r.x + pad, y, split, line), rows[i].Label, 15, Theme.Soft);
                Draw.Text(new Rect(r.x + pad + split, y, r.width, line), rows[i].Value, 16, rows[i].Lit ? Theme.Accent : Theme.Text, Anchor.Left, true);
                y += line;
            }
            if (graph != null) graph(new Rect(r.x + pad, y, r.width - pad * 2f, strip - Draw.S(4)));
        }
    }

    internal static class HudMap
    {
        private static readonly List<Rect> found = new List<Rect>();
        private static readonly HashSet<string> open = new HashSet<string> { "Root", "PopUpsContainer", "DefaultContainer" };
        private static readonly HashSet<string> screens = new HashSet<string> { "PauseUI", "Loading Screen" };
        private static readonly List<Canvas> canvases = new List<Canvas>();
        private static readonly Vector3[] corners = new Vector3[4];
        private static float readAt = -10f;
        private static float canvasAt = -10f;

        internal static void Forget()
        {
            readAt = -10f;
            canvasAt = -10f;
            found.Clear();
            canvases.Clear();
        }

        internal static void Fill(List<Rect> into)
        {
            if (Time.unscaledTime - readAt > 0.15f || Time.unscaledTime < readAt) Read();
            into.AddRange(found);
        }

        internal static IList<Rect> Found { get { return found; } }

        private static void Read()
        {
            readAt = Time.unscaledTime;
            found.Clear();
            if (HideHud.On) return;
            foreach (var document in GameScreen.Documents)
            {
                if (screens.Contains(document.name) || !document.isActiveAndEnabled) continue;
                var root = document.rootVisualElement;
                if (root == null || root.panel == null) continue;
                var panel = root.panel.visualTree.worldBound;
                if (panel.width < 1f || panel.height < 1f) continue;
                var scale = new Vector2(Screen.width / panel.width, Screen.height / panel.height);
                for (int i = 0; i < root.childCount; i++) Collect(root[i], scale, 0);
            }
            ReadCanvases();
        }

        private static void Collect(VisualElement element, Vector2 scale, int depth)
        {
            var style = element.resolvedStyle;
            if (style.display == DisplayStyle.None || style.opacity < 0.02f) return;
            var bound = element.worldBound;
            var r = new Rect(bound.x * scale.x, bound.y * scale.y, bound.width * scale.x, bound.height * scale.y);
            var empty = float.IsNaN(r.width) || r.width < 4f || r.height < 4f;
            var wide = r.width > Screen.width * 0.6f;
            if (empty || wide || open.Contains(element.name ?? ""))
            {
                if (depth > 6) return;
                for (int i = 0; i < element.childCount; i++) Collect(element[i], scale, depth + 1);
                return;
            }
            if (Draws(element)) found.Add(r);
        }

        private static bool Draws(VisualElement element)
        {
            var style = element.resolvedStyle;
            if (style.display == DisplayStyle.None || style.opacity < 0.02f) return false;
            if (style.visibility == Visibility.Visible && element.worldBound.width > 1f)
            {
                var words = element as TextElement;
                if (words != null ? !string.IsNullOrEmpty(words.text) : element.generateVisualContent != null) return true;
                var picture = style.backgroundImage;
                if (style.backgroundColor.a > 0.02f || picture.texture != null || picture.sprite != null || picture.renderTexture != null || picture.vectorImage != null) return true;
            }
            for (int i = 0; i < element.childCount; i++)
                if (Draws(element[i])) return true;
            return false;
        }

        private static void ReadCanvases()
        {
            if (Time.unscaledTime - canvasAt > 1f || Time.unscaledTime < canvasAt)
            {
                canvasAt = Time.unscaledTime;
                canvases.Clear();
                foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace) canvases.Add(canvas);
            }
            for (int i = 0; i < canvases.Count; i++)
            {
                var canvas = canvases[i];
                if (canvas == null || !canvas.isActiveAndEnabled) continue;
                var any = false;
                var min = Vector2.zero;
                var max = Vector2.zero;
                foreach (var piece in canvas.GetComponentsInChildren<CanvasRenderer>(false))
                {
                    if (piece.cull || piece.GetInheritedAlpha() < 0.02f || piece.materialCount == 0) continue;
                    var rect = piece.transform as RectTransform;
                    if (rect == null) continue;
                    rect.GetWorldCorners(corners);
                    Vector2 a = corners[0], b = corners[2];
                    if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera != null)
                    {
                        a = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, corners[0]);
                        b = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, corners[2]);
                    }
                    var low = Vector2.Min(a, b);
                    var high = Vector2.Max(a, b);
                    if (high.x - low.x < 2f || high.y - low.y < 2f || high.x - low.x > Screen.width * 0.6f) continue;
                    min = any ? Vector2.Min(min, low) : low;
                    max = any ? Vector2.Max(max, high) : high;
                    any = true;
                }
                if (any) found.Add(Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y));
            }
        }
    }

    internal static class HideHud
    {
        private static readonly HashSet<string> owners = new HashSet<string>();
        private static readonly HashSet<string> keep = new HashSet<string> { "PauseUI", "Loading Screen", "RouteEditorUI" };
        private static readonly List<VisualElement> hidden = new List<VisualElement>();
        private static readonly object token = new object();
        private static object controller;
        private static float checkAt;

        internal static bool On { get { return owners.Count > 0; } }

        internal static bool Has(string owner)
        {
            return owners.Contains(owner);
        }

        internal static void Set(string owner, bool on)
        {
            if (on ? !owners.Add(owner) : !owners.Remove(owner)) return;
            if (On) Hide();
            else Show();
            HudMap.Forget();
        }

        internal static void Tick()
        {
            if (!On || Time.unscaledTime < checkAt) return;
            Hide();
        }

        private static void Hide()
        {
            checkAt = Time.unscaledTime + 0.5f;
            var type = R.T("HudVisibilityController");
            var request = type == null ? null : R.Method(type, "RequestHideHud", typeof(object));
            if (Compat.Need(request != null, "Hide HUD", "HudVisibilityController.RequestHideHud", "the minimap and gauges stay on screen"))
            {
                var current = UnityEngine.Object.FindFirstObjectByType(type, FindObjectsInactive.Include);
                if (current != null)
                {
                    controller = current;
                    request.Invoke(controller, new[] { token });
                }
            }
            foreach (var document in GameScreen.Documents)
            {
                if (keep.Contains(document.name) || !document.isActiveAndEnabled) continue;
                var root = document.rootVisualElement;
                if (root == null || !root.visible) continue;
                root.visible = false;
                hidden.Add(root);
            }
        }

        private static void Show()
        {
            foreach (var root in hidden) root.visible = true;
            hidden.Clear();
            if (!R.Alive(controller)) return;
            var release = R.Method(controller.GetType(), "ReleaseHideRequest", typeof(object));
            if (release != null) release.Invoke(controller, new[] { token });
            controller = null;
        }
    }
}
