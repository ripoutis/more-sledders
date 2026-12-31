using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    public static class Menu
    {
        private sealed class Tab
        {
            public string Key;
            public string Title;
            public string Subtitle;
            public int Order;
            public ModEntry Entry;
            public Action<Page> Draw;
            public float Scroll;
            public float ScrollTarget;
            public float Content;
            public int Focus;
            public bool Wide;
            public bool Searchable = true;
            public Action<Rect> Raw;
            public Prefs Prefs;
            public bool Free;
        }

        public static bool IsOpen { get; private set; }

        internal static int ClosedFrame { get; private set; }

        public static bool InputTaken { get { return IsOpen || Wheel.Showing || DevConsole.Visible || RideCheats.PhotoOpen; } }

        private const string SearchControl = "moresledders-search";
        private const string SubControls = "controls";
        private const string SubPins = "pins";
        private const string SubNews = "news";
        private static readonly string[] groups = { "RIDE", "WORLD", "MODS", "LOADER" };
        private static readonly string[] sides = { "Left", "Right" };
        private static readonly string[] views = { "Controller", "Keyboard", "Free keys" };
        private static readonly List<Tab> tabs = new List<Tab>();
        private static readonly List<Tab> ordered = new List<Tab>();
        private static readonly Page page = new Page();
        private static readonly Tab searchTab = new Tab { Key = "sys:search", Title = "Search" };
        private static readonly Tab subTab = new Tab { Key = "sys:sub" };
        private static readonly Dictionary<int, string> numbers = new Dictionary<int, string>();
        private static bool orderDirty = true;
        private static Prefs prefs;
        private static Pref<Key> menuKey;
        private static Pref<PadButton> menuPad;
        private static Pref<bool> stickCombo;
        private static Pref<bool> wheelHold;
        private static Pref<string> side;
        private static Pref<float> uiScale;
        private static Pref<string> accent;
        private static Pref<string> fontName;
        private static Pref<string> readouts;
        private static Pref<bool> blockInput;
        private static Pref<string> lastTab;
        private static string activeKey;
        private static float slide;
        private static CursorLockMode savedLock;
        private static bool savedVisible;
        private static bool scrollDrag;
        private static string controlsView = "Controller";
        private static string search = "";
        private static bool searchMode;
        private static bool focusSearch;
        private static bool caretToEnd;
        private static int lastMatches;
        private static string sub;
        private static int subReturnFocus;
        private static float repeatAt;
        private static float repeatStart;
        private static int repeatDir;
        private static bool repeatVertical;
        private static bool menuWasDown;
        private static bool holding;
        private static float holdStart;
        private static Wheel.Pin pendingInvoke;
        private static string resetArmed;
        private static float resetArmedAt;
        private static string changedKey;
        private static float changedAt;
        private static int changedCount;
        private static int resettableCount;
        private static float switchedAt = -10f;
        private static int switchDir;
        private static string tabHint;
        private static bool searchTyping;
        private static float shownScale = 1f;
        private static string changedText = "";
        private static int changedTextFor = -1;
        private static string matchText = "";
        private static int matchTextFor = -1;
        private static readonly List<ModEntry> externalMods = new List<ModEntry>();
        private static readonly List<ModEntry> builtinMods = new List<ModEntry>();
        private static readonly string[] modButtons = { "Open Mods folder", "Reload all" };
        private static readonly List<KeyValuePair<string, string>> controlRows = new List<KeyValuePair<string, string>>();
        private static string controlRowsView;
        private static string controlNote;
        private static float controlRowsAt = -10f;

        internal static void Init()
        {
            prefs = new Prefs("Menu");
            menuKey = prefs.Keybind("menu_key", Key.Insert, "Menu key", "Opens and closes this menu. Hold it for the favourites wheel.");
            menuPad = prefs.PadBind("menu_pad", PadButton.Touchpad, "Menu button", "Touchpad click on a PS4 pad. Hold it for the favourites wheel.");
            stickCombo = prefs.Toggle("stick_combo", true, "L3 + R3 also opens the menu", "Works on any controller, even through Steam Input");
            wheelHold = prefs.Toggle("wheel", true, "Hold for the favourites wheel", "Hold the menu button or key for a moment to use a pinned toggle or action without opening the menu. Off opens the menu as soon as you press it.");
            side = prefs.Choice("side", "Left", sides, "Menu side", "The edge the menu slides in from");
            uiScale = prefs.Slider("scale", 1f, 0.7f, 1.6f, "Menu size", "0.00");
            accent = prefs.Choice("accent_color", "Yellow", Theme.AccentNames, "Accent", "Yellow is the game's own");
            fontName = prefs.OpenChoice("font", "Auto", Fonts.Names(), "Font", "Auto uses the game's own Jura and Fira Sans");
            readouts = prefs.Choice("readouts", "Bottom left", Hud.SpotNames, "Where the readouts sit", "Speed, frame rate and position. They move out of the way of the game's own minimap, gauges and prompts.");
            blockInput = prefs.Toggle("block_input", true, "Pause game controls in the menu", "Your sled ignores keys, mouse and pad while the menu is open");
            lastTab = prefs.Hidden("tab", "");
            Updater.Init(prefs, lastTab.Value.Length > 0);
            Theme.SetAccent(accent.Value);
            accent.Changed += v => Theme.SetAccent(v);
            activeKey = lastTab.Value;
            Wheel.Init();
            GameArt.Load();
        }

        public static Key MenuKey { get { return menuKey.Value; } }

        internal static Rect Drawer { get; private set; }

        internal static HudSpot ReadoutSpot
        {
            get
            {
                if (readouts.Value == "Top left") return HudSpot.TopLeft;
                return readouts.Value == "Top right" ? HudSpot.TopRight : HudSpot.BottomLeft;
            }
        }

        internal static bool DrawerOnRight { get { return side != null && side.Value == "Right"; } }

        public static string OpenHint
        {
            get
            {
                if (!Pad.Active) return Keys.Name(menuKey.Value);
                var parts = new List<string>();
                if (menuPad.Value != PadButton.None && (menuPad.Value != PadButton.Touchpad || Pad.HasTouchpad)) parts.Add(Pad.Name(menuPad.Value));
                if (stickCombo.Value) parts.Add("L3 + R3");
                return parts.Count == 0 ? Keys.Name(menuKey.Value) : string.Join(" or ", parts.ToArray());
            }
        }

        internal static void AddModTab(ModEntry entry)
        {
            var title = entry.Mod.MenuTitle;
            if (string.IsNullOrEmpty(title)) return;
            var key = "mod:" + entry.Mod.Name;
            var old = FindTab(key);
            tabs.RemoveAll(t => t.Key == key);
            tabs.Add(new Tab
            {
                Key = key,
                Title = title,
                Subtitle = entry.Mod.Description,
                Order = entry.Mod.MenuOrder,
                Entry = entry,
                Draw = p => entry.Mod.OnMenu(p),
                Scroll = old != null ? old.Scroll : 0f,
                ScrollTarget = old != null ? old.ScrollTarget : 0f,
                Focus = old != null ? old.Focus : 0,
                Prefs = entry.Mod.Prefs
            });
            Sort();
        }

        internal static void AddPage(string key, string title, string subtitle, int order, Action<Page> draw, bool wide = false, bool searchable = true)
        {
            tabs.RemoveAll(t => t.Key == key);
            tabs.Add(new Tab { Key = key, Title = title, Subtitle = subtitle, Order = order, Draw = draw, Wide = wide, Searchable = searchable });
            Sort();
        }

        internal static void Forget(ModEntry entry)
        {
            tabs.RemoveAll(t => t.Entry == entry);
            orderDirty = true;
        }

        private static void Sort()
        {
            tabs.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Title, b.Title));
            orderDirty = true;
        }

        internal static void BuildSystemPages()
        {
            AddPage("sys:mods", "Mods", "everything in the Mods folder, changed files reload on their own", 900, DrawMods, true);
            AddPage("sys:console", "Console", "loader, mod and game log", 910, p => { }, true, false);
            FindTab("sys:console").Raw = DevConsole.DrawPanel;
            AddPage("sys:settings", "Settings", "how the menu looks and behaves", 920, DrawSettings);
            FindTab("sys:settings").Prefs = prefs;
        }

        private static Tab FindTab(string key)
        {
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Key == key) return tabs[i];
            return null;
        }

        internal static string TabTitle(string key)
        {
            var t = FindTab(key);
            return t != null ? t.Title : key ?? "";
        }

        private static string Group(Tab tab)
        {
            if (tab.Key.StartsWith("sys:")) return "LOADER";
            if (tab.Entry != null && !tab.Entry.Builtin) return "MODS";
            return tab.Order < 20 ? "RIDE" : "WORLD";
        }

        private static List<Tab> Ordered()
        {
            if (!orderDirty) return ordered;
            orderDirty = false;
            ordered.Clear();
            foreach (var g in groups)
                foreach (var t in tabs)
                    if (Group(t) == g) ordered.Add(t);
            return ordered;
        }

        private static string Number(int n)
        {
            string s;
            if (!numbers.TryGetValue(n, out s))
            {
                s = n.ToString();
                numbers[n] = s;
            }
            return s;
        }

        public static void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            if (open)
            {
                Wheel.Cancel();
                holding = false;
                savedLock = Cursor.lockState;
                savedVisible = Cursor.visible;
                Rumble.Stop();
                Nav.MouseLive = false;
                PauseGame();
            }
            else
            {
                ClosedFrame = Time.frameCount;
                Page.capturing = null;
                Page.padCapturing = null;
                Draw.DropFocus();
                scrollDrag = false;
                search = "";
                searchMode = false;
                sub = null;
                resetArmed = null;
                ResumeGame();
                Cursor.lockState = savedLock;
                Cursor.visible = savedVisible;
                prefs.Save();
            }
        }

        private static void PauseGame()
        {
            InputBlock.Set("menu", blockInput.Value);
            InputBlock.SetAllButDriving("menu", !blockInput.Value);
        }

        private static void ResumeGame()
        {
            InputBlock.Set("menu", false);
            InputBlock.SetAllButDriving("menu", false);
        }

        internal static void Invoke(Wheel.Pin pin)
        {
            pendingInvoke = pin;
        }

        internal static bool MenuDown()
        {
            var typed = GUIUtility.keyboardControl != 0 && TypesText(menuKey.Value);
            if (!typed && Keys.RawHeld(menuKey.Value) && !Keys.GameTyping) return true;
            if (menuPad.Value != PadButton.None && Pad.Held(menuPad.Value)) return true;
            return stickCombo.Value && Pad.Held(PadButton.L3) && Pad.Held(PadButton.R3);
        }

        internal static bool Opens(InputControl control)
        {
            return Keys.Is(control, menuKey.Value) || Keys.Is(control, DevConsole.ConsoleKey) || Pad.Is(control, menuPad.Value);
        }

        private static bool TypesText(Key key)
        {
            return (key >= Key.Space && key <= Key.Digit0 && key != Key.Enter && key != Key.Tab) || (key >= Key.NumpadDivide && key <= Key.Numpad9);
        }

        private static void KeepAWayIn()
        {
            if (menuKey.Value != Key.None || stickCombo.Value || menuPad.Value != PadButton.None) return;
            menuKey.Reset();
            Toasts.Show("The menu needs a way to open, so its key is back on " + Keys.Name(menuKey.Value), Toasts.Kind.Error);
        }

        internal static void Update()
        {
            Keys.Sync();
            Pad.Track();
            TitleGuard.Tick();
            InputBlock.Tick();
            GameArt.Tick();
            KeepAWayIn();
            if (Pad.MouseMoved) Nav.MouseLive = true;
            if (IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                PauseGame();
                if (Capture()) return;
            }
            var down = MenuDown();
            var press = down && !menuWasDown;
            menuWasDown = down;
            if (Wheel.Showing)
            {
                if (down) Wheel.Update();
                else Wheel.Release();
                return;
            }
            if (press)
            {
                var wheel = !IsOpen && wheelHold.Value && Wheel.Pins.Count > 0;
                SetOpen(!IsOpen);
                holding = wheel;
                holdStart = Time.unscaledTime;
            }
            if (!IsOpen) return;
            if (holding)
            {
                if (!down) holding = false;
                else if (Time.unscaledTime - holdStart >= 0.3f)
                {
                    Wheel.Show();
                    SetOpen(false);
                    return;
                }
            }
            Nav.HoldInput = false;
            if (Pad.Connected) PadInput();
            KeyboardInput();
            Movement();
        }

        private static bool Capture()
        {
            if (Page.padCapturing == null && Page.capturing == null) return false;
            menuWasDown = true;
            if (Page.padCapturing != null)
            {
                if (Keys.RawPressed(Key.Escape))
                {
                    EndCapture();
                    return true;
                }
                if (Time.unscaledTime - Page.captureStarted <= 0.3f) return true;
                var button = Pad.AnyPressed();
                if (button == PadButton.None) return true;
                Page.padCapturing.Value = button;
                WarnShared(Pad.Name(button), GameBinds.Shared(Page.padCapturing));
                EndCapture();
                return true;
            }
            if (Pad.Pressed(PadButton.Circle)) EndCapture();
            else if (!Page.captureReady) Page.captureReady = !Keys.AnyHeld();
            else
            {
                var key = Keys.AnyPressed();
                if (key == Key.None) return true;
                Page.capturing.Value = key == Key.Escape ? Key.None : key;
                WarnShared(Keys.Name(key), GameBinds.Shared(Page.capturing));
                EndCapture();
            }
            return true;
        }

        private static void WarnShared(string key, string others)
        {
            if (others != null) Toasts.Show(key + " is also set for " + others + ", so both happen when you press it", Toasts.Kind.Info);
        }

        private static void EndCapture()
        {
            Page.capturing = null;
            Page.padCapturing = null;
            Page.lastCaptureEnd = Time.unscaledTime;
        }

        private static void Took()
        {
            Nav.MouseLive = false;
        }

        private static void PadInput()
        {
            if (Pad.Pressed(PadButton.Circle))
            {
                if (GUIUtility.keyboardControl != 0 && !searchMode) LetGo();
                else Back();
                return;
            }
            if (Pad.Pressed(PadButton.R1)) SwitchTab(1);
            if (Pad.Pressed(PadButton.L1)) SwitchTab(-1);
            if (Pad.Pressed(PadButton.Options)) OpenSearch();
            if (Pad.Pressed(PadButton.Share)) PressBar();
            if (Pad.Pressed(PadButton.Cross))
            {
                Nav.Activate = true;
                Took();
            }
            if (Pad.Pressed(PadButton.Square))
            {
                Nav.Reset = true;
                Nav.Secondary = true;
                Took();
            }
            if (Pad.Pressed(PadButton.Triangle))
            {
                Nav.Pin = true;
                Took();
            }
            if (Pad.Pressed(PadButton.R2))
            {
                Nav.PageDown = true;
                Took();
            }
            if (Pad.Pressed(PadButton.L2))
            {
                Nav.PageUp = true;
                Took();
            }
            if (Pad.Held(PadButton.Cross)) Nav.HoldInput = true;
        }

        private static bool SearchTyping { get { return searchMode && searchTyping && GUIUtility.keyboardControl != 0; } }

        private static void KeyboardInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            var field = GUIUtility.keyboardControl != 0;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (field && !searchMode) LetGo();
                else Back();
                return;
            }
            if (field && !SearchTyping) return;
            if (kb.ctrlKey.isPressed)
            {
                if (kb.fKey.wasPressedThisFrame) OpenSearch();
                return;
            }
            try
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                {
                    Nav.Activate = true;
                    Took();
                }
                if (!field)
                {
                    if (kb.rKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
                    {
                        Nav.Reset = true;
                        Nav.Secondary = true;
                        Took();
                    }
                    if (kb.pKey.wasPressedThisFrame)
                    {
                        Nav.Pin = true;
                        Took();
                    }
                    if (kb.qKey.wasPressedThisFrame) SwitchTab(-1);
                    if (kb.eKey.wasPressedThisFrame) SwitchTab(1);
                    if (kb.uKey.wasPressedThisFrame) PressBar();
                }
                if (kb.pageDownKey.wasPressedThisFrame)
                {
                    Nav.PageDown = true;
                    Took();
                }
                if (kb.pageUpKey.wasPressedThisFrame)
                {
                    Nav.PageUp = true;
                    Took();
                }
                if (kb.enterKey.isPressed || kb.numpadEnterKey.isPressed) Nav.HoldInput = true;
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static void Movement()
        {
            int v = 0, h = 0;
            if (Pad.Connected)
            {
                var stick = Pad.LeftStick;
                if (Pad.Held(PadButton.DpadUp) || stick.y > 0.55f) v = -1;
                else if (Pad.Held(PadButton.DpadDown) || stick.y < -0.55f) v = 1;
                if (Pad.Held(PadButton.DpadLeft) || stick.x < -0.55f) h = -1;
                else if (Pad.Held(PadButton.DpadRight) || stick.x > 0.55f) h = 1;
            }
            var kb = Keyboard.current;
            var field = GUIUtility.keyboardControl != 0;
            if (kb != null && (!field || SearchTyping))
            {
                try
                {
                    if (kb.upArrowKey.isPressed || (!field && kb.wKey.isPressed)) v = -1;
                    else if (kb.downArrowKey.isPressed || (!field && kb.sKey.isPressed)) v = 1;
                    if (!field)
                    {
                        if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) h = -1;
                        else if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) h = 1;
                    }
                }
                catch (InvalidOperationException)
                {
                }
            }
            var vertical = v != 0;
            var dir = vertical ? v : h;
            var now = Time.unscaledTime;
            if (dir == 0)
            {
                repeatDir = 0;
                Nav.Steps = 1;
                return;
            }
            var fire = false;
            if (dir != repeatDir || vertical != repeatVertical)
            {
                repeatDir = dir;
                repeatVertical = vertical;
                repeatStart = now;
                repeatAt = now + 0.32f;
                fire = true;
            }
            else if (now >= repeatAt)
            {
                var held = Mathf.Clamp01((now - repeatStart - 0.32f) / 1.2f);
                repeatAt = now + (vertical ? Mathf.Lerp(0.1f, 0.035f, held) : Mathf.Lerp(0.08f, 0.03f, held));
                fire = true;
            }
            if (!fire) return;
            var time = now - repeatStart;
            Nav.Steps = vertical ? 1 : time > 1.6f ? 5 : time > 0.8f ? 2 : 1;
            Took();
            if (vertical)
            {
                if (dir < 0) Nav.Up = true;
                else Nav.Down = true;
            }
            else
            {
                if (dir < 0) Nav.Left = true;
                else Nav.Right = true;
            }
        }

        private static void SwitchTab(int delta)
        {
            var list = Ordered();
            if (list.Count == 0) return;
            var index = IndexOf(list, activeKey);
            Jump(list[((Mathf.Max(index, 0) + delta) % list.Count + list.Count) % list.Count], delta);
        }

        private static int IndexOf(List<Tab> list, string key)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].Key == key) return i;
            return -1;
        }

        private static void Jump(Tab tab, int dir)
        {
            var current = FindTab(activeKey);
            if (current != null && !searchMode && sub == null) current.Focus = Nav.Focus;
            if (searchMode) CloseSearch();
            sub = null;
            resetArmed = null;
            LetGo();
            activeKey = tab.Key;
            lastTab.Value = tab.Key;
            Nav.Focus = tab.Focus;
            switchedAt = Time.unscaledTime;
            switchDir = dir;
        }

        private static void LetGo()
        {
            Draw.DropFocus();
            scrollDrag = false;
        }

        private static void OpenSearch()
        {
            if (!searchMode)
            {
                var current = FindTab(activeKey);
                if (current != null && sub == null) current.Focus = Nav.Focus;
                searchMode = true;
                searchTab.Scroll = searchTab.ScrollTarget = 0f;
                searchTab.Free = false;
                Nav.Focus = 0;
            }
            focusSearch = true;
        }

        private static void CloseSearch()
        {
            searchMode = false;
            search = "";
            Draw.DropFocus();
            var current = FindTab(activeKey);
            Nav.Focus = current != null ? current.Focus : 0;
        }

        private static void OpenSub(string name)
        {
            subReturnFocus = Nav.Focus;
            sub = name;
            subTab.Scroll = subTab.ScrollTarget = 0f;
            subTab.Free = false;
            LetGo();
            Nav.Focus = 0;
            switchedAt = Time.unscaledTime;
            switchDir = 1;
        }

        private static void Back()
        {
            if (searchMode)
            {
                CloseSearch();
                return;
            }
            if (sub != null)
            {
                sub = null;
                LetGo();
                Nav.Focus = subReturnFocus;
                switchedAt = Time.unscaledTime;
                switchDir = -1;
                return;
            }
            SetOpen(false);
        }

        private static bool RawActive
        {
            get
            {
                var t = FindTab(activeKey);
                return t != null && t.Raw != null && !searchMode && sub == null;
            }
        }

        private static bool NavLetter(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case 'w':
                case 'a':
                case 's':
                case 'd':
                case 'q':
                case 'e':
                case 'r':
                case 'p':
                    return true;
                case 'u':
                    return Updater.BarText != null;
            }
            return false;
        }

        internal static void SetLook()
        {
            if (GUIUtility.hotControl == 0) shownScale = uiScale.Value;
            Draw.Scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 3f) * shownScale;
            fontName.Options = Fonts.Names();
            Fonts.Apply(fontName.Value);
        }

        internal static void OnGUI()
        {
            var e = Event.current;
            SetLook();
            if (pendingInvoke != null) RunInvoke();
            if (Wheel.Drawing && !IsOpen) Wheel.OnGUI();
            HandleKeys(e);

            if (e.type == EventType.Repaint) slide = Mathf.MoveTowards(slide, IsOpen ? 1f : 0f, Time.unscaledDeltaTime / 0.2f);
            if (slide <= 0f)
            {
                Drawer = default(Rect);
                return;
            }
            if (IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            var w = Mathf.Min(Draw.S(600), Screen.width - Draw.S(40));
            var shown = Anim.EaseOut(slide);
            var x = DrawerOnRight ? Screen.width - w * shown : -w * (1f - shown);
            var d = new Rect(Mathf.Round(x), 0f, w, Screen.height);
            Drawer = d;
            DrawDrawer(d);
            if (IsOpen && d.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.ScrollWheel || e.type == EventType.MouseDrag) e.Use();
            }
            Anim.EndFrame();
        }

        private static void HandleKeys(Event e)
        {
            if (e.type != EventType.KeyDown || !IsOpen) return;
            var typing = GUIUtility.keyboardControl != 0;
            if (Page.capturing != null || Page.padCapturing != null || Time.unscaledTime - Page.lastCaptureEnd < 0.1f
                || e.keyCode == KeyCode.Escape || (Keys.Matches(e, menuKey.Value) && !(typing && TypesText(menuKey.Value))))
            {
                e.Use();
                return;
            }
            if (typing || e.control || e.alt || e.command || RawActive) return;
            if (e.character != '/' && (!char.IsLetterOrDigit(e.character) || NavLetter(e.character))) return;
            OpenSearch();
            if (e.character != '/') search += e.character;
            caretToEnd = true;
            e.Use();
        }

        private static void RunInvoke()
        {
            var pin = pendingInvoke;
            pendingInvoke = null;
            var tab = FindTab(pin.Tab);
            if (tab == null || tab.Draw == null || tab.Raw != null)
            {
                Toasts.Show(pin.Label + " is not available right now", Toasts.Kind.Error);
                return;
            }
            if (tab.Entry != null && !tab.Entry.Enabled)
            {
                Toasts.Show("Turn on " + tab.Title + " in Mods first", Toasts.Kind.Error);
                return;
            }
            var w = Mathf.Min(Draw.S(576), Screen.width);
            page.BeginInvoke(tab.Key, w, pin.Label, null, -1);
            Invoke(tab);
            if (!page.Invoked && pin.Index >= 0)
            {
                page.BeginInvoke(tab.Key, w, pin.Label, pin.Section, pin.Index);
                Invoke(tab);
            }
            if (!page.Invoked) Toasts.Show("Could not find " + pin.Label + " in " + tab.Title + " right now", Toasts.Kind.Error);
        }

        private static void Invoke(Tab tab)
        {
            try
            {
                tab.Draw(page);
            }
            catch (Exception ex)
            {
                Log.Error("Menu", tab.Title + " failed from the wheel: " + ex);
            }
        }

        private static float TabShift()
        {
            var t = (Time.unscaledTime - switchedAt) / 0.2f;
            if (t >= 1f) return 0f;
            return (1f - Anim.EaseOut(t)) * Draw.S(36) * switchDir;
        }

        private static void DrawDrawer(Rect d)
        {
            Draw.Round(d, Theme.Window, 0f);
            Draw.Round(new Rect(DrawerOnRight ? d.x : d.xMax - Draw.One, d.y, Draw.One, d.height), Theme.Line, 0f);
            var list = Ordered();
            if (list.Count == 0)
            {
                if (Draw.Repaint) Nav.Drop();
                return;
            }
            var active = FindTab(activeKey);
            if (active == null || IndexOf(list, active.Key) < 0) active = list[0];
            activeKey = active.Key;
            var pad = Draw.S(28);
            var top = d.y + Draw.S(28);
            if (Draw.Repaint) tabHint = null;
            float bodyTop;
            if (searchMode) bodyTop = SearchHeader(d, top, pad);
            else if (sub != null) bodyTop = SubHeader(d, top, pad, active);
            else bodyTop = TabHeader(d, top, pad, list, active);

            var strip = new Rect(d.x, d.yMax - Draw.S(56), d.width, Draw.S(56));
            var bar = UpdateBar(d, strip.y, pad);
            var hint = new Rect(d.x + pad, bar - Draw.S(54), d.width - pad * 2f, Draw.S(46));
            var body = new Rect(d.x + Draw.S(12), bodyTop, d.width - Draw.S(28), hint.y - Draw.S(10) - bodyTop);

            if (!searchMode && sub == null && active.Raw != null)
            {
                Nav.BeginPage();
                Nav.Forget();
                if (Draw.Repaint) Page.ClearFocus();
                try
                {
                    active.Raw(new Rect(body.x + Draw.S(8), body.y, body.width - Draw.S(8), body.height));
                }
                catch (Exception ex)
                {
                    if (Draw.Repaint) Log.Error("Menu", active.Title + " panel failed: " + ex);
                }
                if (Draw.Repaint) Nav.Drop();
            }
            else DrawList(d, body, searchMode ? searchTab : sub != null ? subTab : active);

            DrawHint(d, hint);
            DrawStrip(strip, pad);
        }

        private static float TabHeader(Rect d, float top, float pad, List<Tab> list, Tab active)
        {
            var e = Event.current;
            var row = new Rect(d.x + pad, top, d.width - pad * 2f, Draw.S(52));
            var n = list.Count;
            var index = IndexOf(list, active.Key);
            var faulted = active.Entry != null && active.Entry.Faulted;
            var tw = Mathf.Min(Draw.TitleWidth(active.Title, 40), row.width * 0.6f);
            Draw.Title(row, active.Title, 40, faulted ? Theme.Danger : Theme.Text, Anchor.Center);
            if (n > 1)
            {
                var prev = list[(index - 1 + n) % n];
                var next = list[(index + 1) % n];
                var room = (row.width - tw) / 2f - Draw.S(14);
                var leftZone = new Rect(row.x, row.y, room, row.height);
                var rightZone = new Rect(row.xMax - room, row.y, room, row.height);
                var mouse = e.mousePosition;
                var leftHot = IsOpen && leftZone.Contains(mouse);
                var rightHot = IsOpen && rightZone.Contains(mouse);
                var lw = Pad.Active ? Icons.GlyphWidth(PadButton.L1) : Icons.CapWidth("Q");
                var rw = Pad.Active ? Icons.GlyphWidth(PadButton.R1) : Icons.CapWidth("E");
                var gh = Draw.S(26);
                var lg = new Rect(row.x, Mathf.Round(row.center.y - gh / 2f), lw, gh);
                var rg = new Rect(row.xMax - rw, lg.y, rw, gh);
                if (Pad.Active)
                {
                    Icons.Glyph(PadButton.L1, lg, leftHot ? Theme.Text : Theme.Muted);
                    Icons.Glyph(PadButton.R1, rg, rightHot ? Theme.Text : Theme.Muted);
                }
                else
                {
                    Icons.Cap(lg, "Q", leftHot ? Theme.Text : Theme.Muted);
                    Icons.Cap(rg, "E", rightHot ? Theme.Text : Theme.Muted);
                }
                var nameW = room - lw - Draw.S(10);
                if (Draw.TitleWidth(prev.Title, 20) <= nameW)
                    Draw.Title(new Rect(lg.xMax + Draw.S(10), row.y, nameW, row.height), prev.Title, 20, leftHot ? Theme.Soft : Theme.Muted, Anchor.Left);
                if (Draw.TitleWidth(next.Title, 20) <= nameW)
                    Draw.Title(new Rect(rg.x - Draw.S(10) - nameW, row.y, nameW, row.height), next.Title, 20, rightHot ? Theme.Soft : Theme.Muted, Anchor.Right);
                if (IsOpen && e.type == EventType.MouseDown && e.button == 0)
                {
                    if (leftHot)
                    {
                        SwitchTab(-1);
                        e.Use();
                    }
                    else if (rightHot)
                    {
                        SwitchTab(1);
                        e.Use();
                    }
                }
            }
            var gap = Draw.S(4);
            var mw = Mathf.Clamp((row.width - gap * (n - 1)) / n, Draw.S(6), Draw.S(24));
            var mh = Draw.S(4);
            var total = mw * n + gap * (n - 1);
            var mx = Mathf.Round(d.center.x - total / 2f);
            var my = row.yMax + Draw.S(10);
            for (int i = 0; i < n; i++)
            {
                var t = list[i];
                var r = new Rect(mx + i * (mw + gap), my, mw, mh);
                var hit = new Rect(r.x - gap / 2f, r.y - Draw.S(8), mw + gap, Draw.S(20));
                var hot = IsOpen && hit.Contains(e.mousePosition);
                var color = i == index ? Theme.Accent
                    : t.Entry != null && t.Entry.Faulted ? Theme.Danger
                    : t.Entry != null && !t.Entry.Enabled ? Theme.Line
                    : hot ? Theme.Soft : Theme.Light;
                Draw.Round(r, color, Draw.S(2));
                if (!hot) continue;
                if (Draw.Repaint) tabHint = t.Title;
                if (e.type == EventType.MouseDown && e.button == 0 && i != index)
                {
                    Jump(t, i > index ? 1 : -1);
                    e.Use();
                }
            }
            return my + mh + Draw.S(22);
        }

        private static float UpdateBar(Rect d, float bottom, float pad)
        {
            var text = Updater.BarText;
            if (text == null || searchMode || sub == SubNews) return bottom;
            var e = Event.current;
            var action = Updater.BarAction;
            var r = new Rect(DrawerOnRight ? d.x + Draw.One : d.x, bottom - Draw.S(52), d.width - Draw.One, Draw.S(52));
            var hot = IsOpen && action != null && r.Contains(e.mousePosition);
            Draw.Round(r, hot ? Theme.TileHover : Theme.Tile, 0f);
            var right = d.xMax - pad;
            if (action != null)
            {
                var gw = Pad.Active ? Icons.GlyphWidth(PadButton.Share) : Icons.CapWidth("U");
                var aw = Draw.Width(action, 17, true);
                var ar = new Rect(right - aw - Draw.One, r.y, aw + Draw.S(2), r.height);
                var g = new Rect(ar.x - Draw.S(10) - gw, Mathf.Round(r.center.y - Draw.S(13)), gw, Draw.S(26));
                if (Pad.Active) Icons.Glyph(PadButton.Share, g, Theme.Accent);
                else Icons.Cap(g, "U", Theme.Accent);
                Draw.Text(ar, action, 17, Theme.Accent, Anchor.Left, true);
                right = g.x - Draw.S(12);
            }
            Draw.Text(new Rect(d.x + pad, r.y, right - d.x - pad, r.height), text, 17, Theme.Text);
            if (hot && e.type == EventType.MouseDown && e.button == 0)
            {
                PressBar();
                e.Use();
            }
            return r.y;
        }

        private static void PressBar()
        {
            if (Updater.BarText == null || searchMode || sub == SubNews) return;
            if (Updater.Now == Updater.State.Offered || Updater.Now == Updater.State.Failed) Updater.Press();
            else if (Updater.BarAction != null) OpenSub(SubNews);
        }

        private static float SubHeader(Rect d, float top, float pad, Tab parent)
        {
            var e = Event.current;
            var row = new Rect(d.x + pad, top, d.width - pad * 2f, Draw.S(52));
            var title = sub == SubControls ? "Controls" : sub == SubNews ? "What's new" : "Favourites";
            Draw.Title(row, title, 40, Theme.Text, Anchor.Center);
            var tw = Mathf.Min(Draw.TitleWidth(title, 40), row.width * 0.6f);
            var room = (row.width - tw) / 2f - Draw.S(14);
            var zone = new Rect(row.x, row.y, room, row.height);
            var hot = IsOpen && zone.Contains(e.mousePosition);
            var gw = Pad.Active ? Icons.GlyphWidth(PadButton.Circle) : Icons.CapWidth("Esc");
            var gh = Draw.S(26);
            var g = new Rect(row.x, Mathf.Round(row.center.y - gh / 2f), gw, gh);
            if (Pad.Active) Icons.Glyph(PadButton.Circle, g, hot ? Theme.Text : Theme.Muted);
            else Icons.Cap(g, "Esc", hot ? Theme.Text : Theme.Muted);
            Draw.Title(new Rect(g.xMax + Draw.S(10), row.y, room - gw - Draw.S(10), row.height), parent.Title, 20, hot ? Theme.Soft : Theme.Muted, Anchor.Left);
            if (hot && e.type == EventType.MouseDown && e.button == 0)
            {
                Back();
                e.Use();
            }
            return row.yMax + Draw.S(36);
        }

        private static float SearchHeader(Rect d, float top, float pad)
        {
            var e = Event.current;
            var row = new Rect(d.x + pad, top, d.width - pad * 2f, Draw.S(52));
            var gw = Pad.Active ? Icons.GlyphWidth(PadButton.Circle) : Icons.CapWidth("Esc");
            var gh = Draw.S(26);
            var g = new Rect(row.xMax - gw, Mathf.Round(row.center.y - gh / 2f), gw, gh);
            var close = new Rect(g.x - Draw.S(8), row.y, gw + Draw.S(8), row.height);
            var hot = IsOpen && close.Contains(e.mousePosition);
            if (Pad.Active) Icons.Glyph(PadButton.Circle, g, hot ? Theme.Text : Theme.Muted);
            else Icons.Cap(g, "Esc", hot ? Theme.Text : Theme.Muted);
            if (hot && e.type == EventType.MouseDown && e.button == 0)
            {
                CloseSearch();
                e.Use();
                return row.yMax + Draw.S(36);
            }
            var field = new Rect(row.x, row.y, row.width - gw - Draw.S(16), row.height);
            var focused = GUI.GetNameOfFocusedControl() == SearchControl;
            if (e.type == EventType.Repaint) searchTyping = focused;
            GUI.SetNextControlName(SearchControl);
            var typed = GUI.TextField(field, search, 48, Draw.BigField(34));
            if (focusSearch && e.type == EventType.Repaint)
            {
                GUI.FocusControl(SearchControl);
                focusSearch = false;
                caretToEnd = true;
            }
            if (caretToEnd && focused && GUIUtility.keyboardControl != 0)
            {
                caretToEnd = false;
                var editor = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
                if (editor != null)
                {
                    editor.text = typed;
                    editor.MoveTextEnd();
                }
            }
            if (typed != search)
            {
                search = typed;
                searchTab.ScrollTarget = 0f;
                searchTab.Scroll = 0f;
                searchTab.Free = false;
                Nav.Focus = 0;
            }
            if (search.Length == 0) Draw.Title(field, "Search every tab", 34, Theme.Faint, Anchor.Left);
            var countRow = new Rect(row.x, row.yMax + Draw.S(4), row.width, Draw.S(22));
            if (search.Trim().Length > 0)
            {
                if (matchTextFor != lastMatches)
                {
                    matchTextFor = lastMatches;
                    matchText = lastMatches == 0 ? "No matches" : lastMatches == 1 ? "1 match" : Number(lastMatches) + " matches";
                }
                Draw.Text(countRow, matchText, 15, Theme.Muted);
            }
            else Draw.Text(countRow, Pad.Active ? "Type on the keyboard. Circle closes search." : "Type a word. Up and Down pick a result, Esc closes search.", 15, Theme.Muted);
            return row.yMax + Draw.S(36);
        }

        private static void DrawList(Rect d, Rect body, Tab tab)
        {
            var e = Event.current;
            if (IsOpen && e.type == EventType.ScrollWheel && body.Contains(e.mousePosition))
            {
                tab.ScrollTarget += e.delta.y * Draw.S(40);
                Nav.MouseLive = true;
                e.Use();
            }
            var shift = TabShift();
            var old = GUI.color;
            if (shift != 0f) GUI.color = new Color(old.r, old.g, old.b, old.a * (1f - Mathf.Abs(shift) / Draw.S(48)));
            GUI.BeginGroup(new Rect(body.x + shift, body.y, body.width, body.height));
            var w = body.width;
            var h = body.height;
            if (searchMode) DrawSearch(w, h, tab);
            else if (sub != null) DrawSub(w, h, tab);
            else DrawTab(w, h, tab);
            Nav.EndPage();
            if (e.type == EventType.Repaint && !Nav.MouseLive)
            {
                if (Nav.Edge != 0)
                {
                    var step = Mathf.Abs(Nav.Edge) > 1 ? h * 0.8f : Mathf.Max(Draw.S(96), h * 0.25f);
                    tab.ScrollTarget += Mathf.Sign(Nav.Edge) * step;
                    tab.Free = true;
                }
                else if (Nav.Moved) tab.Free = false;
                if (!tab.Free && Nav.HasFocusRect)
                {
                    var fr = Nav.FocusRect;
                    var margin = Draw.S(64);
                    if (Nav.Focus == 0) tab.ScrollTarget = 0f;
                    else if (fr.y < margin) tab.ScrollTarget += fr.y - margin;
                    else if (fr.yMax > h - margin) tab.ScrollTarget += fr.yMax - h + margin;
                }
            }
            GUI.EndGroup();
            GUI.color = old;

            var maxScroll = Mathf.Max(0f, tab.Content - h);
            if (maxScroll > 0f)
            {
                var track = new Rect(DrawerOnRight ? d.x + Draw.S(4) : d.xMax - Draw.S(10), body.y, Draw.S(4), h);
                var hitTrack = new Rect(track.x - Draw.S(6), track.y, track.width + Draw.S(12), track.height);
                var thumbH = Mathf.Max(Draw.S(36), track.height * h / tab.Content);
                if (IsOpen && e.type == EventType.MouseDown && e.button == 0 && hitTrack.Contains(e.mousePosition)) scrollDrag = true;
                if (scrollDrag && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
                {
                    var t = Mathf.InverseLerp(track.y + thumbH / 2f, track.yMax - thumbH / 2f, e.mousePosition.y);
                    tab.ScrollTarget = t * maxScroll;
                    tab.Scroll = tab.ScrollTarget;
                    Nav.MouseLive = true;
                    e.Use();
                }
                var thumb = new Rect(track.x, track.y + (track.height - thumbH) * Mathf.Clamp01(tab.Scroll / maxScroll), track.width, thumbH);
                Draw.Round(thumb, scrollDrag || hitTrack.Contains(e.mousePosition) ? Theme.Muted : Theme.Light, Draw.S(2));
            }
            if (e.rawType == EventType.MouseUp) scrollDrag = false;
            tab.ScrollTarget = Mathf.Clamp(tab.ScrollTarget, 0f, maxScroll);
            if (e.type == EventType.Repaint) tab.Scroll = Mathf.Lerp(tab.Scroll, tab.ScrollTarget, 1f - Mathf.Exp(-20f * Mathf.Max(Time.unscaledDeltaTime, 0.004f)));
            if (Mathf.Abs(tab.Scroll - tab.ScrollTarget) < 0.5f) tab.Scroll = tab.ScrollTarget;
        }

        private static void DrawTab(float w, float h, Tab tab)
        {
            var e = Event.current;
            page.Begin(tab.Key, w, h, tab.Scroll, tab.Wide);
            if (tab.Entry != null && !tab.Entry.Enabled)
            {
                page.Note(tab.Entry.Faulted ? "This mod stopped after an error: " + tab.Entry.LastError : "This mod is turned off. Turn it on in Mods.", tab.Entry.Faulted);
                if (page.Button("Turn on", ButtonKind.Primary)) ModLoader.SetEnabled(tab.Entry, true);
            }
            else
            {
                try
                {
                    tab.Draw(page);
                }
                catch (Exception ex)
                {
                    if (e.type == EventType.Repaint) Log.Error("Menu", tab.Title + " page failed: " + ex);
                    if (tab.Entry != null) ModLoader.Guard(tab.Entry, "OnMenu", () => { throw ex; });
                }
                ResetRow(tab);
            }
            tab.Content = page.End(tab.Scroll);
        }

        private static void Count(Tab tab)
        {
            if (changedKey == tab.Key && Time.unscaledTime - changedAt < 0.25f) return;
            changedKey = tab.Key;
            changedAt = Time.unscaledTime;
            changedCount = 0;
            resettableCount = 0;
            if (tab.Prefs != null)
            {
                var items = tab.Prefs.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    var pref = items[i];
                    if (pref.Kind == PrefKind.Hidden || Prefs.KeptOnReset(pref)) continue;
                    resettableCount++;
                    if (!pref.IsDefault) changedCount++;
                }
            }
            if (tab.Key == "sys:settings" && Rumble.Allow != null)
            {
                resettableCount++;
                if (!Rumble.Allow.IsDefault) changedCount++;
            }
        }

        private static void ResetRow(Tab tab)
        {
            if (tab.Prefs == null) return;
            Count(tab);
            if (resettableCount == 0) return;
            var armed = resetArmed == tab.Key && Time.unscaledTime - resetArmedAt < 3f;
            if (changedTextFor != changedCount)
            {
                changedTextFor = changedCount;
                changedText = changedCount == 0 ? "All default" : changedCount == 1 ? "1 changed" : Number(changedCount) + " changed";
            }
            page.Space(18f);
            if (!page.Action(armed ? "Press again to reset" : "Reset this tab", armed ? ButtonKind.Danger : ButtonKind.Normal, changedText, false)) return;
            if (changedCount == 0)
            {
                Toasts.Show("Everything in " + tab.Title + " is already default");
                return;
            }
            if (!armed)
            {
                resetArmed = tab.Key;
                resetArmedAt = Time.unscaledTime;
                return;
            }
            resetArmed = null;
            var n = tab.Prefs.ResetAll();
            if (n < 0)
            {
                Toasts.Show("Could not save a backup, so nothing was reset. The console has the reason.", Toasts.Kind.Error);
                return;
            }
            if (tab.Key == "sys:settings" && Rumble.Allow != null && !Rumble.Allow.IsDefault)
            {
                Rumble.Allow.Reset();
                n++;
            }
            changedKey = null;
            Toasts.Show(tab.Title + ": " + (n == 1 ? "1 setting" : n + " settings") + " back to default. Settings has an undo", Toasts.Kind.Good);
        }

        private static void DrawSearch(float w, float h, Tab holder)
        {
            var e = Event.current;
            page.BeginSearch(search, w, h, holder.Scroll);
            var query = search.Trim();
            if (query.Length > 0)
            {
                var list = Ordered();
                for (int i = 0; i < list.Count; i++)
                {
                    var tab = list[i];
                    if (!tab.Searchable || tab.Draw == null || tab.Raw != null) continue;
                    if (tab.Entry != null && !tab.Entry.Enabled) continue;
                    page.BeginTab(tab.Key, tab.Title);
                    try
                    {
                        tab.Draw(page);
                    }
                    catch (Exception ex)
                    {
                        if (e.type == EventType.Repaint) Log.Error("Menu", tab.Title + " search failed: " + ex);
                    }
                }
            }
            holder.Content = page.End(holder.Scroll);
            if (e.type == EventType.Repaint) lastMatches = page.Matches;
            if (query.Length == 0 || page.Matches > 0) return;
            var r = new Rect(0f, Draw.S(40), w, Draw.S(26));
            Draw.Text(r, "Nothing matches \"" + query + "\"", 17, Theme.Soft, Anchor.Center);
            Draw.Text(new Rect(r.x, r.yMax + Draw.S(4), r.width, Draw.S(22)), "Try a shorter word, like fly, sky or key", 15, Theme.Muted, Anchor.Center);
        }

        private static void DrawSub(float w, float h, Tab holder)
        {
            page.Begin("sys:sub:" + sub, w, h, holder.Scroll, true);
            page.AllowPins = false;
            if (sub == SubControls) DrawControls(page);
            else if (sub == SubNews) DrawNews(page);
            else DrawPins(page);
            holder.Content = page.End(holder.Scroll);
        }

        private static void DrawHint(Rect d, Rect r)
        {
            string text;
            var warn = false;
            if (Page.capturing != null) text = Pad.Active ? "Press the key you want on the keyboard. Circle cancels." : "Press the key you want. Esc clears it.";
            else if (Page.padCapturing != null) text = "Press the button you want on the pad. Esc on the keyboard cancels.";
            else if (tabHint != null) text = tabHint;
            else
            {
                text = Page.HoverHint;
                warn = Page.HoverWarn;
            }
            if (string.IsNullOrEmpty(text) || !Draw.Repaint) return;
            var h = Draw.WrappedHeight(text, 15, r.width);
            if (h > r.height)
            {
                r = new Rect(r.x, r.yMax - h, r.width, h);
                var back = Theme.Window;
                back.a = 1f;
                Draw.Round(new Rect(DrawerOnRight ? d.x + Draw.One : d.x, r.y - Draw.S(10), d.width - Draw.One, h + Draw.S(10)), back, 0f);
            }
            Draw.Wrapped(r, text, 15, warn ? Theme.Warn : Theme.Muted);
        }

        private static float Hint(float x, float cy, PadButton glyph, string key, string label, float limit)
        {
            var usePad = glyph != PadButton.None && (Pad.Active || key == null);
            var gw = usePad ? Icons.GlyphWidth(glyph) : Icons.CapWidth(key);
            var lw = Draw.Width(label, 15);
            if (x + gw + Draw.S(8) + lw > limit) return limit;
            var g = new Rect(x, Mathf.Round(cy - Draw.S(12)), gw, Draw.S(24));
            if (usePad) Icons.Glyph(glyph, g, Theme.Text);
            else Icons.Cap(g, key, Theme.Soft);
            x = g.xMax + Draw.S(8);
            Draw.Text(new Rect(x, g.y, lw + Draw.S(2), g.height), label, 15, Theme.Muted);
            return x + lw + Draw.S(20);
        }

        private static float HintWidth(PadButton glyph, string key, string label)
        {
            var usePad = glyph != PadButton.None && (Pad.Active || key == null);
            return (usePad ? Icons.GlyphWidth(glyph) : Icons.CapWidth(key)) + Draw.S(8) + Draw.Width(label, 15);
        }

        private static void DrawStrip(Rect strip, float pad)
        {
            if (!Draw.Repaint) return;
            Draw.Round(new Rect(strip.x, strip.y, strip.width, Draw.One), Theme.Line, 0f);
            var cy = strip.center.y;
            var backGlyph = PadButton.Circle;
            string backLabel;
            if (Page.capturing != null) backLabel = Pad.Active ? "Cancel" : "Clear";
            else if (Page.padCapturing != null)
            {
                backGlyph = PadButton.None;
                backLabel = "Cancel";
            }
            else backLabel = searchMode || sub != null ? "Back" : "Close";
            var bw = HintWidth(backGlyph, "Esc", backLabel);
            var backX = strip.xMax - pad - bw;
            Hint(backX, cy, backGlyph, "Esc", backLabel, strip.xMax);
            if (Page.capturing != null || Page.padCapturing != null) return;
            var x = strip.x + pad;
            var limit = backX - Draw.S(16);
            switch (Page.FocusKind)
            {
                case RowKind.Toggle:
                case RowKind.Button:
                case RowKind.Choice:
                case RowKind.Text:
                case RowKind.Link:
                case RowKind.Hold:
                case RowKind.Keybind:
                case RowKind.PadBind:
                    if (Page.FocusAction != null) x = Hint(x, cy, PadButton.Cross, "Enter", Page.FocusAction, limit);
                    break;
                case RowKind.Item:
                    if (Page.FocusAction != null) x = Hint(x, cy, PadButton.Cross, "Enter", Page.FocusAction, limit);
                    if (Page.FocusSecond != null) x = Hint(x, cy, PadButton.Square, "R", Page.FocusSecond, limit);
                    break;
                case RowKind.Slider:
                    x = Hint(x, cy, PadButton.DpadLeft, "Arrows", "Adjust", limit);
                    break;
            }
            if (Page.FocusResettable && Page.FocusChanged) x = Hint(x, cy, PadButton.Square, "R", "Reset", limit);
            if (Page.FocusKind == RowKind.Keybind || Page.FocusKind == RowKind.PadBind) Hint(x, cy, PadButton.Triangle, "P", "Clear", limit);
            else if (Page.FocusPinnable) Hint(x, cy, PadButton.Triangle, "P", Page.FocusPinned ? "Unpin" : "Pin", limit);
        }

        private static void DrawMods(Page p)
        {
            var external = externalMods;
            var builtin = builtinMods;
            external.Clear();
            builtin.Clear();
            foreach (var m in ModLoader.Entries)
                if (m.Builtin) builtin.Add(m);
                else external.Add(m);
            var choice = p.ButtonGrid(modButtons.Length, modButtons, null);
            if (choice == 0) Host.OpenFolder(Boot.ModsDir);
            if (choice == 1) foreach (var m in external) ModLoader.Reload(m);
            p.Toggle(ModLoader.HotReload);

            p.Section("Installed", external.Count == 0 ? "none yet" : Number(external.Count));
            if (external.Count == 0) p.Note("Drop a mod .dll into MoreSledders/Mods. It loads without restarting the game. See ExampleMod in the MoreSledders folder for a template.");
            foreach (var entry in external) DrawModEntry(p, entry);

            p.Section("Built in");
            foreach (var entry in builtin) DrawModEntry(p, entry);
        }

        private static void DrawModEntry(Page p, ModEntry entry)
        {
            var mod = entry.Mod;
            var sub = "v" + mod.Version + (string.IsNullOrEmpty(mod.Author) ? "" : " by " + mod.Author);
            if (!string.IsNullOrEmpty(mod.Description)) sub += ". " + mod.Description;
            if (entry.Faulted) sub = "Stopped: " + entry.LastError;
            var on = p.Toggle(mod.Name, entry.Enabled, sub);
            if (on != entry.Enabled) ModLoader.SetEnabled(entry, on);
            if (!entry.Builtin && entry.Enabled && string.IsNullOrEmpty(mod.MenuTitle))
                foreach (var pref in mod.Prefs.Items) p.Pref(pref);
            if (!entry.Builtin && p.Item(System.IO.Path.GetFileName(entry.File), null, "Reload") == 0) ModLoader.Reload(entry);
        }

        private static void DrawControls(Page p)
        {
            controlsView = p.Choice("Show", controlsView, views);
            if (GameBinds.Assets == 0)
            {
                p.Note("The game's controls have not loaded yet. Open this again once you are past the title screen.");
                return;
            }
            if (controlRowsView != controlsView || Time.unscaledTime - controlRowsAt > 2f) BuildControls();
            p.Note(controlNote);
            var free = controlsView == "Free keys";
            var pad = controlsView == "Controller";
            for (int i = 0; i < controlRows.Count; i++)
            {
                var row = controlRows[i];
                if (free)
                {
                    p.Section(row.Key);
                    p.Note(row.Value);
                }
                else p.Stat(row.Key, pad && row.Value.Length == 0 ? "free" : row.Value, pad && row.Value.Length == 0);
            }
        }

        private static void BuildControls()
        {
            controlRowsView = controlsView;
            controlRowsAt = Time.unscaledTime;
            controlRows.Clear();
            controlNote = null;
            if (controlsView == "Controller")
            {
                var current = Pad.Current;
                controlNote = current != null ? "Connected: " + current.displayName + (Pad.HasTouchpad ? "" : ". The touchpad button is hidden when Steam Input presents the pad as an Xbox controller, so use L3 + R3 for the menu.") : "No controller connected.";
                controlRows.AddRange(GameBinds.Table(true));
                return;
            }
            if (controlsView == "Keyboard")
            {
                foreach (var row in GameBinds.Table(false)) controlRows.Add(new KeyValuePair<string, string>(KeyLabel(row.Key), row.Value));
                return;
            }
            controlNote = "These keys do nothing in Sledders, so binding them never clashes with the game.";
            var keys = GameBinds.FreeKeys();
            var named = new[] { "Letters", "Number row", "Function keys", "Numpad", "Other" };
            var groupsOf = new List<string>[named.Length];
            for (int g = 0; g < named.Length; g++) groupsOf[g] = new List<string>();
            foreach (var k in keys)
            {
                var g = k >= Key.A && k <= Key.Z ? 0
                    : k >= Key.Digit1 && k <= Key.Digit0 ? 1
                    : k >= Key.F1 && k <= Key.F12 ? 2
                    : k >= Key.NumpadEnter && k <= Key.Numpad9 ? 3 : 4;
                groupsOf[g].Add(Keys.Name(k));
            }
            for (int g = 0; g < named.Length; g++)
                controlRows.Add(new KeyValuePair<string, string>(named[g], groupsOf[g].Count == 0 ? "None" : string.Join(g == 4 ? ", " : "  ", groupsOf[g].ToArray())));
        }

        private static string KeyLabel(string path)
        {
            Key key;
            if (Keys.TryParse(path, out key) && key != Key.None) return Keys.Name(key);
            return path.Length == 0 ? path : char.ToUpperInvariant(path[0]) + path.Substring(1);
        }

        private static void DrawPins(Page p)
        {
            if (Wheel.Pins.Count == 0)
            {
                p.Note("Nothing pinned yet. Press Triangle, or P on a keyboard, on any toggle or action in the menu to put it on the wheel. It holds 8.");
                return;
            }
            p.Section("On the wheel", "the first one sits at the top, the rest go clockwise");
            for (int i = 0; i < Wheel.Pins.Count; i++)
            {
                var pin = Wheel.Pins[i];
                var a = i == 0 ? p.Item(pin.Label, Wheel.Describe(pin), "Unpin") : p.Item(pin.Label, Wheel.Describe(pin), "Unpin", "Move up");
                if (a == 0)
                {
                    Wheel.Remove(i);
                    Toasts.Show("Unpinned " + pin.Label);
                    return;
                }
                if (a == 1)
                {
                    Wheel.MoveUp(i);
                    return;
                }
            }
        }

        private static void DrawNews(Page p)
        {
            Updater.ReadChanges();
            foreach (var release in Updater.Newer) DrawRelease(p, release, "not installed yet");
            foreach (var release in Updater.Installed) DrawRelease(p, release, release.Date);
            if (Updater.Newer.Count + Updater.Installed.Count == 0) p.Note("CHANGELOG.md is missing from the MoreSledders folder.");
        }

        private static void DrawRelease(Page p, Updater.Release release, string note)
        {
            p.Section(release.Name, note);
            foreach (var change in release.Changes) p.Paragraph(change);
        }

        private static void DrawSettings(Page p)
        {
            p.Section("Updates");
            var waiting = Updater.Now == Updater.State.Offered || Updater.Now == Updater.State.Failed;
            if (p.Action(Updater.RowLabel, waiting ? ButtonKind.Primary : ButtonKind.Normal, Updater.RowValue, false)) Updater.Press();
            p.Toggle(Updater.AtStart);
            if (p.Link("What's new", null, "What changed in each version")) OpenSub(SubNews);

            p.Section("Opening the menu");
            p.Keybind(menuKey);
            p.PadBind(menuPad);
            p.Toggle(stickCombo);
            p.Toggle(wheelHold);
            if (DevConsole.KeyPref != null) p.Keybind(DevConsole.KeyPref);

            p.Section("Look");
            p.Choice(side);
            p.Slider(uiScale, "x");
            p.Choice(accent);
            p.Choice(fontName);
            p.Choice(readouts);

            p.Section("Controller");
            p.Toggle(blockInput);
            if (Rumble.Allow != null) p.Toggle(Rumble.Allow);

            p.Section("Favourites wheel");
            if (p.Link("Pinned", Wheel.Count, "See, reorder and unpin what is on the wheel")) OpenSub(SubPins);

            p.Section("Game controls");
            if (p.Link("Controls", null, "What the game already uses on the pad and keyboard, and which keys are free")) OpenSub(SubControls);

            if (Compat.Gaps.Count > 0)
            {
                p.Section("Off in this version of Sledders");
                foreach (var gap in Compat.Gaps) p.Note(gap.Feature + ": " + gap.Effect + ".", true);
            }

            p.Section("Files");
            p.Stat("Loader folder", Boot.Root);
            if (p.Button("Open settings folder")) Host.OpenFolder(Boot.ConfigDir);

            p.Section("Reset");
            var idle = Pad.Active ? "Hold Cross" : "Hold Enter or mouse";
            if (p.Hold("Reset everything", idle, 1.5f, "Every setting in every tab goes back to default. Your menu key, menu button and console key stay.")) ResetEverything();
            if (Prefs.CanUndo && p.Button("Undo the last reset")) UndoReset();
        }

        private static void ResetEverything()
        {
            if (!Prefs.AnyChangedAnywhere)
            {
                Toasts.Show("Everything is already default");
                return;
            }
            var path = Prefs.ResetEverything();
            if (path == null)
            {
                Toasts.Show("Could not save the backup, so nothing was reset. The console has the reason.", Toasts.Kind.Error);
                return;
            }
            changedKey = null;
            Toasts.Show("Everything is back to default. Settings has an undo", Toasts.Kind.Good);
        }

        private static void UndoReset()
        {
            var done = ConCommands.UndoReset();
            changedKey = null;
            Toasts.Show(done ? "Your settings from before the reset are back" : "Could not undo the reset. The console has the reason", done ? Toasts.Kind.Good : Toasts.Kind.Error);
        }
    }
}
