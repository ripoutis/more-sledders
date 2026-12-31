using UnityEngine;

namespace MoreSledders
{
    public static class Nav
    {
        internal static int Focus;
        internal static int Count;
        internal static bool Up, Down, Left, Right, Activate, Secondary, Reset;
        internal static bool Pin, PageUp, PageDown;
        internal static int Steps = 1;
        internal static bool HoldInput;
        internal static bool MouseLive;
        internal static float Jump = float.NaN;
        internal static bool HorizontalUsed;
        internal static Rect FocusRect;
        internal static bool HasFocusRect;
        internal static Rect PlateView;
        internal static bool PlateShown;
        internal static int Edge;
        internal static bool Moved;

        private static Rect[] rects = new Rect[128];
        private static float viewHeight;
        private static float scroll;
        private static Rect target;
        private static bool hasTarget;
        private static Rect plate;
        private static string plateKey;
        private static int plateFrame = -1;
        private static bool snap;
        private static float[] headings = new float[32];
        private static int headingCount;

        public static bool On { get { return Menu.IsOpen; } }

        internal static void BeginPage()
        {
            Count = 0;
            HasFocusRect = false;
            HorizontalUsed = false;
            headingCount = 0;
        }

        internal static bool HasSections { get { return headingCount > 1; } }

        internal static void Heading(float y)
        {
            if (headingCount >= headings.Length) System.Array.Resize(ref headings, headings.Length * 2);
            headings[headingCount++] = y;
        }

        private static int After(float y)
        {
            for (int i = 0; i < Count; i++)
                if (rects[i].y >= y) return i;
            return -1;
        }

        private static int Section(Rect cur, int dir)
        {
            for (int i = dir > 0 ? 0 : headingCount - 1; i >= 0 && i < headingCount; i += dir)
            {
                var first = After(headings[i]);
                if (first < 0 || (rects[first].y - cur.y) * dir <= 1f) continue;
                Jump = headings[i];
                return first;
            }
            return dir > 0 ? Count - 1 : 0;
        }

        internal static void BeginPage(string key, float height, float scrolled)
        {
            BeginPage();
            viewHeight = height;
            scroll = scrolled;
            DrawPlate(key);
        }

        internal static void Forget()
        {
            hasTarget = false;
            PlateShown = false;
            snap = true;
        }

        private static void DrawPlate(string key)
        {
            PlateShown = false;
            if (plateKey != key)
            {
                plateKey = key;
                snap = true;
            }
            if (snap || !hasTarget || !Menu.IsOpen) return;
            if (Event.current.type == EventType.Repaint && plateFrame != Time.frameCount)
            {
                plateFrame = Time.frameCount;
                var k = 1f - Mathf.Exp(-24f * Mathf.Clamp(Time.unscaledDeltaTime, 1f / 240f, 0.1f));
                plate = new Rect(Mathf.Lerp(plate.x, target.x, k), Mathf.Lerp(plate.y, target.y, k), Mathf.Lerp(plate.width, target.width, k), Mathf.Lerp(plate.height, target.height, k));
                if (Mathf.Abs(plate.y - target.y) < 0.5f && Mathf.Abs(plate.x - target.x) < 0.5f) plate = target;
            }
            PlateView = new Rect(plate.x, plate.y - scroll, plate.width, plate.height);
            PlateShown = true;
        }

        internal static float Lit(Rect r)
        {
            if (!PlateShown || r.height <= 0f) return 0f;
            var top = Mathf.Max(r.y, PlateView.y);
            var bottom = Mathf.Min(r.yMax, PlateView.yMax);
            var left = Mathf.Max(r.x, PlateView.x);
            var right = Mathf.Min(r.xMax, PlateView.xMax);
            if (bottom <= top || right <= left) return 0f;
            var cover = (bottom - top) / r.height * Mathf.Min(1f, (right - left) / r.width);
            return Mathf.Clamp01((cover - 0.35f) / 0.3f);
        }

        internal static int Register(Rect r)
        {
            var index = Count++;
            if (index >= rects.Length) System.Array.Resize(ref rects, rects.Length * 2);
            rects[index] = r;
            if (MouseLive && Menu.IsOpen && Event.current.type != EventType.Used)
            {
                var m = Event.current.mousePosition;
                if (r.Contains(m) && m.y >= 0f && m.y <= viewHeight) Focus = index;
            }
            if (index == Focus)
            {
                FocusRect = r;
                HasFocusRect = true;
            }
            return index;
        }

        internal static bool Focused(int index)
        {
            return index >= 0 && index == Focus && Menu.IsOpen;
        }

        private static bool Consuming { get { return Event.current.type == EventType.Repaint; } }

        internal static bool Pressed(int index)
        {
            return Focused(index) && Activate && Consuming;
        }

        internal static bool SecondaryPressed(int index)
        {
            return Focused(index) && Secondary && Consuming;
        }

        internal static bool ResetPressed(int index)
        {
            return Focused(index) && Reset && Consuming;
        }

        internal static bool PinPressed(int index)
        {
            return Focused(index) && Pin && Consuming;
        }

        internal static int Horizontal(int index)
        {
            if (!Focused(index) || !Consuming) return 0;
            if (!Left && !Right) return 0;
            HorizontalUsed = true;
            return Right ? 1 : -1;
        }

        internal static void EndPage()
        {
            if (Event.current.type != EventType.Repaint) return;
            Edge = 0;
            Moved = false;
            Jump = float.NaN;
            if (Count > 0)
            {
                Focus = Mathf.Clamp(Focus, 0, Count - 1);
                var before = Focus;
                var cur = rects[Focus];
                if (Down) Focus = Vertical(cur, 1);
                else if (Up) Focus = Vertical(cur, -1);
                else if ((Left || Right) && !HorizontalUsed) Focus = Sideways(cur, Right ? 1 : -1);
                if (PageDown) Focus = headingCount > 1 ? Section(cur, 1) : Paged(cur, 1);
                else if (PageUp) Focus = headingCount > 1 ? Section(cur, -1) : Paged(cur, -1);
                Moved = Focus != before;
                if (!Moved) Edge = Bump();
                var r = rects[Focus];
                target = new Rect(r.x, r.y + scroll, r.width, r.height);
                FocusRect = r;
                HasFocusRect = true;
                hasTarget = true;
                if (snap)
                {
                    plate = target;
                    snap = false;
                }
            }
            else
            {
                Focus = 0;
                hasTarget = false;
                Edge = Bump();
            }
            Drop();
        }

        internal static void Drop()
        {
            Up = Down = Left = Right = Activate = Secondary = Reset = Pin = PageUp = PageDown = false;
        }

        private static int Bump()
        {
            if (PageDown) return 2;
            if (PageUp) return -2;
            if (Down) return 1;
            if (Up) return -1;
            return 0;
        }

        private static int Vertical(Rect cur, int dir)
        {
            var best = -1;
            var bestDy = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                var dy = (rects[i].center.y - cur.center.y) * dir;
                if (dy <= 1f || dy >= bestDy) continue;
                bestDy = dy;
                best = i;
            }
            if (best < 0) return Focus;
            var rowY = rects[best].center.y;
            var bestDx = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (Mathf.Abs(rects[i].center.y - rowY) > 2f) continue;
                var dx = Mathf.Abs(rects[i].center.x - cur.center.x);
                if (dx >= bestDx) continue;
                bestDx = dx;
                best = i;
            }
            return best;
        }

        private static int Sideways(Rect cur, int dir)
        {
            var best = Focus;
            var bestDx = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (Mathf.Abs(rects[i].center.y - cur.center.y) > 2f) continue;
                var dx = (rects[i].center.x - cur.center.x) * dir;
                if (dx <= 1f || dx >= bestDx) continue;
                bestDx = dx;
                best = i;
            }
            return best;
        }

        private static int Paged(Rect cur, int dir)
        {
            var jump = Mathf.Max(viewHeight * 0.8f, cur.height);
            if (dir > 0)
            {
                for (int i = 0; i < Count; i++)
                    if (rects[i].y >= cur.y + jump) return i;
                return Count - 1;
            }
            for (int i = Count - 1; i >= 0; i--)
                if (rects[i].y <= cur.y - jump) return i;
            return 0;
        }

        internal static void Outline(Rect r, int index, float radius)
        {
            if (!Focused(index)) return;
            Draw.Outline(new Rect(r.x - Draw.S(2), r.y - Draw.S(2), r.width + Draw.S(4), r.height + Draw.S(4)), Theme.Accent, Draw.One, Draw.S(4));
        }
    }
}
