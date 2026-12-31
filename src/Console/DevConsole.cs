using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal static class DevConsole
    {
        internal static bool Visible;

        private const string InputName = "MoreSleddersConsoleInput";
        private const int HistoryMax = 100;

        private struct Row
        {
            public string Text;
            public Color Color;
            public bool Indent;
        }

        private static Pref<Key> consoleKey;
        private static readonly List<string> history = new List<string>();
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<string> suggestions = new List<string>();
        private static int revision = -1;
        private static int historyIndex = -1;
        private static int selected = -1;
        private static int scroll;
        private static int pageRows = 10;
        private static string input = "";
        private static string suggestedFor;
        private static bool caretToEnd;
        private static bool focusInput;
        private static int lastPanelFrame = -10;
        private static Pref<bool> everything;
        private static float wrappedTo;
        private static int focusedAt;
        private static float drop;
        private static CursorLockMode savedLock;
        private static bool savedVisible;
        private static bool blocking;
        private static string moreText = "";
        private static int moreFor = -1;

        internal static Key ConsoleKey { get { return consoleKey != null ? consoleKey.Value : Key.F10; } }
        internal static Pref<Key> KeyPref { get { return consoleKey; } }
        internal static bool Typing { get; private set; }

        internal static float Bottom { get { return drop <= 0f ? 0f : Mathf.Round(Screen.height * 0.45f * Anim.EaseOut(drop)); } }

        internal static void Init()
        {
            var prefs = new Prefs("Console");
            consoleKey = prefs.Keybind("key", Key.F10, "Console key", "Opens the console");
            everything = prefs.Toggle("game_log", false, "Show the game's own log in the console", "Lots of lines, mostly useful when something is broken");
            everything.Changed += v => revision = -1;
            LoadHistory();
        }

        internal static void Toggle()
        {
            SetVisible(!Visible);
        }

        internal static void SetVisible(bool on)
        {
            if (Visible == on) return;
            Visible = on;
            if (on)
            {
                savedLock = Cursor.lockState;
                savedVisible = Cursor.visible;
                focusInput = true;
                scroll = 0;
            }
            else
            {
                Draw.DropFocus();
                if (!Menu.IsOpen)
                {
                    Cursor.lockState = savedLock;
                    Cursor.visible = savedVisible;
                }
            }
        }

        internal static void Update()
        {
            if (!Menu.IsOpen && Menu.ClosedFrame != Time.frameCount)
            {
                if (Keys.RawPressed(ConsoleKey) && !Keys.GameTyping) Toggle();
                else if (Visible && Keys.RawPressed(Key.Escape)) SetVisible(false);
            }
            var want = Visible && !Menu.IsOpen;
            if (want != blocking) InputBlock.Set("console", want);
            blocking = want;
            if (want)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            Keys.Blocked = want || Typing;
            ConCommands.Tick();
        }

        internal static void OnGUI()
        {
            var e = Event.current;
            var live = Visible && !Menu.IsOpen;
            if (e.type == EventType.Repaint) drop = Mathf.MoveTowards(drop, live ? 1f : 0f, Time.unscaledDeltaTime / 0.2f);
            if (!live)
            {
                if (Time.frameCount - lastPanelFrame > 2) Typing = false;
                if (drop > 0f && !Menu.IsOpen && e.type == EventType.Repaint) DrawDrop(e, false);
                return;
            }
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || Keys.Matches(e, ConsoleKey))) e.Use();
            DrawDrop(e, true);
        }

        private static void DrawDrop(Event e, bool live)
        {
            var h = Mathf.Round(Screen.height * 0.45f);
            var y = Mathf.Round(-h * (1f - Anim.EaseOut(drop)));
            var r = new Rect(0f, y, Screen.width, h);
            Draw.Round(r, Theme.Window, 0f);
            Draw.Round(new Rect(0f, r.yMax - Draw.One, Screen.width, Draw.One), Theme.Line, 0f);
            var inner = new Rect(Draw.S(28), y + Draw.S(18), Screen.width - Draw.S(56), h - Draw.S(34));
            if (live) DrawPanel(inner);
            else
            {
                Rect log, box, field, submit;
                Layout(inner, out log, out box, out field, out submit);
                DrawLog(log, e);
                DrawBox(box, false);
                Draw.Text(new Rect(field.x + Draw.S(8), field.y, field.width - Draw.S(8), field.height), input, 17, Theme.Text);
            }
            if (live && r.Contains(e.mousePosition) && (e.type == EventType.MouseDown || e.type == EventType.ScrollWheel)) e.Use();
        }

        private static void Layout(Rect r, out Rect log, out Rect box, out Rect field, out Rect submit)
        {
            var inputH = Draw.S(42);
            var gap = Draw.S(10);
            log = new Rect(r.x, r.y, r.width, Mathf.Max(Draw.S(40), r.height - inputH - gap));
            box = new Rect(r.x, log.yMax + gap, r.width, inputH);
            var submitW = Draw.Width("Submit", 15, true) + Draw.S(32);
            submit = new Rect(box.xMax - submitW, box.y, submitW, inputH);
            field = new Rect(box.x + Draw.S(26), box.y, box.width - Draw.S(26) - submitW, inputH);
        }

        private static void DrawBox(Rect box, bool focused)
        {
            Draw.Round(box, Theme.Field, Draw.S(4));
            if (focused) Draw.Round(new Rect(box.x, box.yMax - Draw.S(2), box.width, Draw.S(2)), Theme.Accent, 0f);
            Draw.Text(new Rect(box.x + Draw.S(12), box.y, Draw.S(16), box.height), "]", 18, Theme.Accent, Anchor.Left, true);
        }

        internal static void DrawPanel(Rect r)
        {
            var e = Event.current;
            if (Time.frameCount - lastPanelFrame > 2) focusInput = !Menu.IsOpen;
            lastPanelFrame = Time.frameCount;
            Rect logRect, box, inputRect, submitRect;
            Layout(r, out logRect, out box, out inputRect, out submitRect);
            Refresh(logRect.width);

            var focused = GUI.GetNameOfFocusedControl() == InputName;
            Typing = focused;
            if (focused && e.type == EventType.KeyDown) HandleKeys(e);

            if (Menu.IsOpen && e.type == EventType.Repaint)
            {
                if (Nav.PageUp) scroll += Mathf.Max(1, pageRows - 2);
                else if (Nav.PageDown) scroll = Mathf.Max(0, scroll - Mathf.Max(1, pageRows - 2));
                else if (Nav.Up) scroll++;
                else if (Nav.Down) scroll = Mathf.Max(0, scroll - 1);
                if (Nav.Activate && !focused) focusInput = true;
                if (Nav.Secondary) everything.Value = !everything.Value;
            }
            DrawLog(logRect, e);
            DrawBox(box, focused);
            GUI.SetNextControlName(InputName);
            var typed = GUI.TextField(inputRect, input, Draw.Field(17));
            if (typed != input)
            {
                input = typed;
                historyIndex = -1;
                Suggest();
            }
            if (focusInput && e.type == EventType.Repaint)
            {
                GUI.FocusControl(InputName);
                focusInput = false;
                focusedAt = Time.frameCount;
                caretToEnd = true;
            }
            if (caretToEnd && focused && GUIUtility.keyboardControl != 0)
            {
                var editor = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
                if (editor != null)
                {
                    editor.text = input;
                    editor.MoveTextEnd();
                }
                caretToEnd = false;
            }

            var hover = submitRect.Contains(e.mousePosition);
            Draw.Text(submitRect, "Submit", 15, hover ? Theme.Text : Theme.Muted, Anchor.Center, true);
            if (hover && e.type == EventType.MouseDown && e.button == 0)
            {
                Submit();
                focusInput = true;
                e.Use();
            }

            if (focused && suggestions.Count > 0) DrawSuggestions(box, e, Menu.IsOpen ? r.yMax : Screen.height);
        }

        private static void HandleKeys(Event e)
        {
            switch (e.keyCode)
            {
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    if (Time.frameCount - focusedAt > 1) Submit();
                    e.Use();
                    return;
                case KeyCode.Tab:
                    if (suggestions.Count > 0)
                    {
                        selected = (selected + 1) % suggestions.Count;
                        Complete(suggestions[selected]);
                    }
                    e.Use();
                    return;
                case KeyCode.UpArrow:
                    if (suggestions.Count > 0 && historyIndex < 0)
                    {
                        selected = selected <= 0 ? suggestions.Count - 1 : selected - 1;
                        Complete(suggestions[selected]);
                    }
                    else Recall(1);
                    e.Use();
                    return;
                case KeyCode.DownArrow:
                    if (suggestions.Count > 0 && historyIndex < 0)
                    {
                        selected = (selected + 1) % suggestions.Count;
                        Complete(suggestions[selected]);
                    }
                    else Recall(-1);
                    e.Use();
                    return;
                case KeyCode.PageUp:
                    scroll += Mathf.Max(1, pageRows - 2);
                    e.Use();
                    return;
                case KeyCode.PageDown:
                    scroll = Mathf.Max(0, scroll - Mathf.Max(1, pageRows - 2));
                    e.Use();
                    return;
            }
            if (e.character == '\t' || e.character == '\n' || e.character == '\r') e.Use();
            else if (e.keyCode == KeyCode.None && e.character == '`' && ConsoleKey == Key.Backquote) e.Use();
        }

        private static void Complete(string text)
        {
            input = text + " ";
            suggestedFor = input;
            caretToEnd = true;
        }

        private static void Recall(int step)
        {
            if (history.Count == 0) return;
            var next = historyIndex + step;
            if (next < 0)
            {
                historyIndex = -1;
                input = "";
            }
            else
            {
                historyIndex = Mathf.Min(next, history.Count - 1);
                input = history[history.Count - 1 - historyIndex];
            }
            suggestions.Clear();
            selected = -1;
            caretToEnd = true;
        }

        private static void Suggest()
        {
            if (input == suggestedFor) return;
            suggestedFor = null;
            suggestions.Clear();
            selected = -1;
            var text = input.TrimStart();
            if (text.Length == 0 || text.IndexOf(' ') >= 0 || text.IndexOf(';') >= 0) return;
            foreach (var c in ConCommands.All)
                if (c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)) suggestions.Add(c.Name);
            foreach (var a in ConCommands.AliasNames)
                if (a.StartsWith(text, StringComparison.OrdinalIgnoreCase)) suggestions.Add(a);
            foreach (var cvar in Prefs.Cvars())
                if (cvar.Cvar.StartsWith(text, StringComparison.OrdinalIgnoreCase)) suggestions.Add(cvar.Cvar);
            if (suggestions.Count < 4)
                foreach (var cvar in Prefs.Cvars())
                    if (!suggestions.Contains(cvar.Cvar) && cvar.Cvar.IndexOf(text, StringComparison.OrdinalIgnoreCase) > 0) suggestions.Add(cvar.Cvar);
            suggestions.Sort((x, y) => x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y));
            if (suggestions.Count > 40) suggestions.RemoveRange(40, suggestions.Count - 40);
        }

        private static void DrawSuggestions(Rect inputRect, Event e, float bottom)
        {
            var rowH = Draw.S(30);
            var shown = Mathf.Min(suggestions.Count, 8);
            var first = selected >= shown ? selected - shown + 1 : 0;
            var h = rowH * shown + Draw.S(8);
            var y = inputRect.yMax + Draw.S(4);
            if (y + h > bottom) y = inputRect.y - h - Draw.S(4);
            var box = new Rect(inputRect.x, y, Mathf.Min(inputRect.width, Draw.S(560)), h);
            Draw.Round(box, Theme.Panel, Draw.S(4));
            for (int i = 0; i < shown; i++)
            {
                var index = first + i;
                var name = suggestions[index];
                var row = new Rect(box.x + Draw.S(4), box.y + Draw.S(4) + i * rowH, box.width - Draw.S(8), rowH);
                var on = index == selected;
                if (on) Draw.Round(row, Theme.Accent, Draw.S(4));
                Draw.Text(new Rect(row.x + Draw.S(10), row.y, row.width * 0.6f - Draw.S(10), rowH), name, 15, on ? Theme.OnAccent : Theme.Text);
                var cvar = Prefs.FindCvar(name);
                if (cvar != null) Draw.Text(new Rect(row.x + row.width * 0.6f, row.y, row.width * 0.4f - Draw.S(10), rowH), cvar.ValueText, 15, on ? Theme.OnAccent : Theme.Muted, Anchor.Right);
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                {
                    selected = index;
                    Complete(name);
                    focusInput = true;
                    e.Use();
                }
            }
        }

        private static void DrawLog(Rect r, Event e)
        {
            var rowH = Draw.S(22);
            pageRows = Mathf.Max(1, Mathf.FloorToInt(r.height / rowH));
            var maxScroll = Mathf.Max(0, rows.Count - pageRows);
            if (e.type == EventType.ScrollWheel && r.Contains(e.mousePosition))
            {
                scroll -= Mathf.RoundToInt(e.delta.y * 3f / Mathf.Max(1f, Mathf.Abs(e.delta.y)));
                e.Use();
            }
            scroll = Mathf.Clamp(scroll, 0, maxScroll);
            if (e.type != EventType.Repaint) return;
            var end = rows.Count - scroll;
            var start = Mathf.Max(0, end - pageRows);
            var y = r.yMax - (end - start) * rowH;
            for (int i = start; i < end; i++)
            {
                var indent = rows[i].Indent ? Draw.S(20) : 0f;
                Draw.Text(new Rect(r.x + indent, y, r.width - indent, rowH), rows[i].Text, 15, rows[i].Color);
                y += rowH;
            }
            if (scroll > 0)
            {
                var padKeys = Pad.Active && Menu.IsOpen;
                var key = scroll * 2 + (padKeys ? 1 : 0);
                if (moreFor != key)
                {
                    moreFor = key;
                    moreText = scroll + " more below, " + (padKeys ? "R2" : "Page Down");
                }
                var tag = moreText;
                var w = Draw.Width(tag, 15) + Draw.S(20);
                var t = new Rect(r.xMax - w, r.yMax - Draw.S(28), w, Draw.S(28));
                Draw.Round(t, Theme.Panel, Draw.S(4));
                Draw.Text(t, tag, 15, Theme.Muted, Anchor.Center);
            }
        }

        private static void Refresh(float width)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (revision == Log.Revision && Mathf.Abs(width - wrappedTo) < 1f) return;
            var atBottom = scroll == 0;
            var before = rows.Count;
            revision = Log.Revision;
            wrappedTo = width;
            rows.Clear();
            var lines = Log.Snapshot(everything.Value);
            for (int n = 0; n < lines.Count; n++)
            {
                var line = lines[n];
                if (line.Level == LogLevel.Debug && !everything.Value) continue;
                var times = 1;
                while (n + 1 < lines.Count && lines[n + 1].Text == line.Text && lines[n + 1].Source == line.Source)
                {
                    times++;
                    n++;
                }
                var console = line.Source == "Console";
                var color = line.Level == LogLevel.Error ? Theme.Danger
                    : line.Level == LogLevel.Warning ? Theme.Warn
                    : line.Level == LogLevel.Debug ? Theme.Muted
                    : console && line.Text.StartsWith("] ") ? Theme.Muted : Theme.Text;
                var text = (console ? "" : line.Source + ": ") + line.Text + (times > 1 ? "  (" + times + " times)" : "");
                var first = true;
                foreach (var part in text.Split('\n'))
                    foreach (var piece in Draw.WrapLines(part.TrimEnd('\r'), 15, width - (first ? 0f : Draw.S(20))))
                    {
                        rows.Add(new Row { Text = piece, Color = color, Indent = !first });
                        first = false;
                    }
            }
            if (!atBottom) scroll = Mathf.Max(0, scroll + rows.Count - before);
        }

        private static void Submit()
        {
            var line = input.Trim();
            input = "";
            suggestions.Clear();
            selected = -1;
            historyIndex = -1;
            scroll = 0;
            caretToEnd = true;
            if (line.Length == 0) return;
            Log.Write(LogLevel.Info, "Console", "] " + line);
            history.Remove(line);
            history.Add(line);
            if (history.Count > HistoryMax) history.RemoveRange(0, history.Count - HistoryMax);
            SaveHistory();
            ConCommands.Run(line);
        }

        private static string HistoryPath { get { return ConCommands.ConfigPath("console_history.txt"); } }

        private static void LoadHistory()
        {
            try
            {
                if (!File.Exists(HistoryPath)) return;
                foreach (var raw in File.ReadAllLines(HistoryPath))
                {
                    var line = raw.Trim();
                    if (line.Length > 0) history.Add(line);
                }
                if (history.Count > HistoryMax) history.RemoveRange(0, history.Count - HistoryMax);
            }
            catch (Exception e)
            {
                Log.Warn("Console", "Could not read console history: " + e.Message);
            }
        }

        private static void SaveHistory()
        {
            try
            {
                File.WriteAllLines(HistoryPath, history.ToArray());
            }
            catch (Exception e)
            {
                Log.Warn("Console", "Could not save console history: " + e.Message);
            }
        }
    }
}
