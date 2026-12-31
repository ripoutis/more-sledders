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
            public Part[] Parts;
        }

        private sealed class Part
        {
            public readonly string Key;
            public readonly string[] Sections;

            public Part(string mod, params string[] sections)
            {
                Key = "mod:" + mod;
                Sections = sections;
            }
        }

        public static bool IsOpen { get; private set; }

        internal static int ClosedFrame { get; private set; }

        public static bool InputTaken { get { return IsOpen || Wheel.Showing || DevConsole.Visible || RideCheats.PhotoOpen; } }

        private const string SearchControl = "moresledders-search";
        private const string SubControls = "controls";
        private const string SubPins = "pins";
        private const string SubNews = "news";
        private const string SubKeys = "keys";
        private const string Setup = "sys:settings";
        private const string OtherMods = "cat:mods";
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
        private static int changedCount;
        private static int resettableCount;
        private static float switchedAt = -10f;
        private static int switchDir;
        private static bool searchTyping;
        private static float shownScale = 1f;
        private static string changedText = "";
        private static int changedTextFor = -1;
        private static readonly List<Pref> changedHere = new List<Pref>();
        private static readonly List<HintCap> caps = new List<HintCap>();
        private static readonly List<Pref<Key>> keyRows = new List<Pref<Key>>();
        private static readonly List<Pref<PadButton>> padRows = new List<Pref<PadButton>>();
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
            Counter.Init(prefs);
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
            AddCategory("sled", "Sled", 1,
                new Part("Sled", "", "Actions", "Rider"),
                new Part("Sled", "Fly"),
                new Part("Sled", "Boost and hop"),
                new Part("Sled", "Engine", "Handling"),
                new Part("Chaos", "Garage paint"));
            AddCategory("tricks", "Tricks", 2,
                new Part("Fun", "Flips and launches", "Rewind"),
                new Part("Fun", "Slow motion"),
                new Part("Fun", "Physics", "Stunts"),
                new Part("Ride", "Combos", "Ghost race", "Routes on this map", "Ghost and timer"));
            AddCategory("travel", "Travel", 3,
                new Part("Teleport", "", "Map", "Saved spots"),
                new Part("Teleport", "Riders"),
                new Part("World", "Fast travel"),
                new Part("Teleport", "Options"),
                new Part("Teleport", "Places"));
            AddCategory("world", "World", 4,
                new Part("World", "Time", "Weather"),
                new Part("Visuals", "Sky"),
                new Part("World", "Speed"),
                new Part("Chaos", "Planet"),
                new Part("Sandbox", "Props", "Physgun", "Duplicator"),
                new Part("Chaos", "Avalanche", "Gravity gun", "Shockwave"));
            AddCategory("camera", "Camera", 5,
                new Part("Camera", "Camera"),
                new Part("Ride", "Photo mode"),
                new Part("Visuals", "View", "Blur and grain", "Colours"),
                new Part("Camera", "Freecam feel", "Orbit feel"));
            AddCategory("online", "Online", 6,
                new Part("Server", null),
                new Part("Fun", "Riders"),
                new Part("Camera", "Spectate"));
            AddPage(Setup, "Setup", null, 920, DrawSettings);
            FindTab(Setup).Prefs = prefs;
            AddPage("sys:mods", "Mods", null, 900, DrawMods, true);
            AddPage("sys:console", "Console", null, 910, p => { }, true, false);
            FindTab("sys:console").Raw = DevConsole.DrawPanel;
        }

        private static void AddCategory(string key, string title, int order, params Part[] parts)
        {
            AddPage("cat:" + key, title, null, order, null, false, false);
            FindTab("cat:" + key).Parts = parts;
        }

        private static Tab FindTab(string key)
        {
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Key == key) return tabs[i];
            return null;
        }

        internal static string Place(string key, string section)
        {
            foreach (var tab in tabs)
            {
                if (tab.Parts == null) continue;
                foreach (var part in tab.Parts)
                    if (part.Key == key && (part.Sections == null || Array.IndexOf(part.Sections, section ?? "") >= 0)) return tab.Title;
            }
            var own = FindTab(key);
            return own == null ? "" : own.Entry != null && !own.Entry.Builtin ? "Mods" : "Setup";
        }

        private static List<Tab> Ordered()
        {
            if (!orderDirty) return ordered;
            orderDirty = false;
            tabs.RemoveAll(t => t.Key == OtherMods);
            ordered.Clear();
            Tab setup = null;
            var others = new List<Part>();
            foreach (var t in tabs)
            {
                if (t.Key == Setup) setup = t;
                else if (t.Parts != null) ordered.Add(t);
                else if (t.Entry != null && !t.Entry.Builtin) others.Add(new Part(t.Entry.Mod.Name, null));
            }
            if (others.Count > 0)
            {
                var tab = new Tab { Key = OtherMods, Title = "Mods", Searchable = false, Parts = others.ToArray() };
                tabs.Add(tab);
                ordered.Add(tab);
            }
            if (setup != null) ordered.Add(setup);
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
                if (kb.tabKey.wasPressedThisFrame)
                {
                    if (kb.shiftKey.isPressed) Nav.PageUp = true;
                    else Nav.PageDown = true;
                    Took();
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

        private static Tab SubPage { get { return sub != null && sub.StartsWith("tab:") ? FindTab(sub.Substring(4)) : null; } }

        private static bool RawActive
        {
            get
            {
                var t = SubPage;
                return t != null && t.Raw != null && !searchMode;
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
            var w = Mathf.Min(Draw.S(760), Screen.width);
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
                || e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Tab || e.character == '\t' || (Keys.Matches(e, menuKey.Value) && !(typing && TypesText(menuKey.Value))))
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
            var w = Mathf.Min(Draw.S(600), Screen.width);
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
            var list = Ordered();
            if (list.Count == 0)
            {
                if (Draw.Repaint) Nav.Drop();
                return;
            }
            var right = DrawerOnRight;
            Backdrop(d, right);
            var active = FindTab(activeKey);
            if (active == null || IndexOf(list, active.Key) < 0) active = list[0];
            activeKey = active.Key;
            var left = right ? d.xMax - Draw.S(640) : d.x + Draw.S(40);
            var width = Mathf.Min(Draw.S(600), d.width - Draw.S(60));
            Draw.Logo(new Rect(left, Draw.S(28), width, Draw.S(32)), "MORE SLEDDERS", 32, Theme.Logo);

            var row = new Rect(left, Draw.S(78), width, Draw.S(46));
            if (searchMode) SearchHeader(row);
            else if (sub != null) SubHeader(row);
            else TabHeader(row, right ? d.xMax - Draw.S(12) - TabsWidth(list) : d.x + Draw.S(14), list, active);

            var strip = Screen.height - Draw.S(68);
            var bottom = UpdateBar(new Rect(left, strip - Draw.S(60), width, Draw.S(46)), strip - Draw.S(12));
            var body = new Rect(left, Draw.S(146), width, bottom - Draw.S(146));
            var raw = RawActive ? SubPage : null;
            if (raw != null)
            {
                Nav.BeginPage();
                Nav.Forget();
                if (Draw.Repaint) Page.ClearFocus();
                try
                {
                    raw.Raw(body);
                }
                catch (Exception ex)
                {
                    if (Draw.Repaint) Log.Error("Menu", raw.Title + " panel failed: " + ex);
                }
                if (Draw.Repaint) Nav.Drop();
            }
            else DrawList(new Rect(right ? body.x - Draw.S(20) : body.xMax + Draw.S(12), body.y, Draw.S(8), body.height), body, searchMode ? searchTab : sub != null ? subTab : active);

            DrawTip(d, body, right);
            DrawStrip(left, strip);
        }

        private static void Backdrop(Rect d, bool right)
        {
            var edge = GameArt.Edge;
            var solid = Mathf.Min(Draw.S(edge == null ? 700 : 600), d.width);
            Draw.Round(new Rect(right ? d.xMax - solid : d.x, 0f, solid, Screen.height), Theme.Fade(Color.black, 0.98f), 0f);
            if (edge == null) return;
            var w = Draw.S(256);
            var r = new Rect(right ? d.xMax - solid - w : d.x + solid, 0f, w, Screen.height);
            Draw.Piece(r, edge, right ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f), Theme.Fade(Color.black, 0.98f));
        }

        private static float TabWidth(Tab tab)
        {
            return Draw.TitleWidth(Upper(tab.Title), 23) + Draw.S(26);
        }

        private static float TabsWidth(List<Tab> list)
        {
            var width = Draw.S(52);
            for (int i = 0; i < list.Count; i++) width += TabWidth(list[i]);
            return width;
        }

        private static void TabHeader(Rect row, float x, List<Tab> list, Tab active)
        {
            var e = Event.current;
            var back = Pad.Active ? "L1" : "Q";
            var next = Pad.Active ? "R1" : "E";
            var side = new Rect(x, row.y, Draw.S(26), row.height);
            if (Step(side, back)) SwitchTab(-1);
            x = side.xMax;
            var index = IndexOf(list, active.Key);
            for (int i = 0; i < list.Count; i++)
            {
                var title = Upper(list[i].Title);
                var r = new Rect(x, row.y, TabWidth(list[i]), row.height);
                x = r.xMax;
                var hot = IsOpen && r.Contains(e.mousePosition);
                if (i == index)
                {
                    Draw.Round(r, Theme.Hex(0x141414, 1f), 0f);
                    Draw.Outline(r, Theme.Accent, Draw.S(2), 0f);
                }
                Draw.Title(r, title, 23, i == index ? Theme.Accent : hot ? Theme.Text : Theme.Soft, Anchor.Center);
                if (!hot || i == index || e.type != EventType.MouseDown || e.button != 0) continue;
                Jump(list[i], i > index ? 1 : -1);
                e.Use();
            }
            if (Step(new Rect(x, row.y, Draw.S(26), row.height), next)) SwitchTab(1);
        }

        private static bool Step(Rect r, string key)
        {
            var e = Event.current;
            var hot = IsOpen && r.Contains(e.mousePosition);
            Draw.Text(r, key, 18, hot ? Theme.Text : Theme.Edge, Anchor.Center);
            if (!hot || e.type != EventType.MouseDown || e.button != 0) return false;
            e.Use();
            return true;
        }

        private static readonly Dictionary<string, string> uppers = new Dictionary<string, string>();

        private static string Upper(string text)
        {
            string upper;
            if (!uppers.TryGetValue(text, out upper)) uppers[text] = upper = text.ToUpperInvariant();
            return upper;
        }

        private static float UpdateBar(Rect r, float bottom)
        {
            var text = Updater.BarText;
            if (text == null || searchMode || sub != null) return bottom;
            var e = Event.current;
            var action = Updater.BarAction;
            var hot = IsOpen && action != null && r.Contains(e.mousePosition);
            var room = r.width;
            if (action != null)
            {
                var ar = new Rect(r.xMax - Draw.TitleWidth(action, 20), r.y, Draw.TitleWidth(action, 20) + Draw.S(2), r.height);
                Draw.Title(ar, action, 20, hot ? Theme.Text : Theme.Accent);
                var key = Pad.Active ? Pad.Name(PadButton.Share) : "U";
                var kw = Mathf.Max(Draw.S(28), Draw.Width(key, 16) + Draw.S(14));
                var kr = new Rect(ar.x - kw - Draw.S(12), Mathf.Round(r.center.y - Draw.S(14)), kw, Draw.S(28));
                Draw.Outline(kr, Theme.Accent, Draw.S(2), 0f);
                Draw.Text(kr, key, 16, Theme.Accent, Anchor.Center);
                room = kr.x - r.x - Draw.S(12);
            }
            Draw.Text(new Rect(r.x + Draw.S(2), r.y, room, r.height), text, 18, Theme.Soft);
            if (hot && e.type == EventType.MouseDown && e.button == 0)
            {
                PressBar();
                e.Use();
            }
            return r.y - Draw.S(8);
        }

        private static void PressBar()
        {
            if (Updater.BarText == null || searchMode || sub != null) return;
            if (Updater.Now == Updater.State.Offered || Updater.Now == Updater.State.Failed) Updater.Press();
            else if (Updater.BarAction != null) OpenSub(SubNews);
        }

        private static string SubTitle
        {
            get
            {
                switch (sub)
                {
                    case SubControls: return "Game controls";
                    case SubNews: return "What's new";
                    case SubKeys: return "Keys and buttons";
                    case SubPins: return "Favourites wheel";
                }
                var tab = SubPage;
                return tab == null ? "" : tab.Key == "mod:Performance" ? "Frame rate and graphics" : tab.Title;
            }
        }

        private static void SubHeader(Rect row)
        {
            var e = Event.current;
            var title = Upper(SubTitle);
            var r = new Rect(row.x, row.y, Draw.TitleWidth(title, 23) + Draw.S(40), row.height);
            var hot = IsOpen && r.Contains(e.mousePosition);
            Icons.Paint("left", new Vector2(r.x + Draw.S(8), r.center.y), Draw.S(24), hot ? Theme.Text : Theme.Accent);
            Draw.Title(new Rect(r.x + Draw.S(28), r.y, r.width, r.height), title, 23, hot ? Theme.Text : Theme.Accent);
            if (!hot || e.type != EventType.MouseDown || e.button != 0) return;
            Back();
            e.Use();
        }

        private static void SearchHeader(Rect row)
        {
            var e = Event.current;
            var countW = Draw.S(130);
            Draw.Outline(row, Theme.Accent, Draw.S(2), 0f);
            var field = new Rect(row.x + Draw.S(12), row.y, row.width - countW - Draw.S(24), row.height);
            var focused = GUI.GetNameOfFocusedControl() == SearchControl;
            if (e.type == EventType.Repaint) searchTyping = focused;
            GUI.SetNextControlName(SearchControl);
            var typed = GUI.TextField(field, search, 48, Draw.BigField(23));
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
            if (search.Length == 0) Draw.Title(field, "Search everything", 23, Theme.Edge, Anchor.Left);
            if (search.Trim().Length == 0) return;
            if (matchTextFor != lastMatches)
            {
                matchTextFor = lastMatches;
                matchText = lastMatches == 0 ? "No matches" : lastMatches == 1 ? "1 match" : Number(lastMatches) + " matches";
            }
            Draw.Text(new Rect(row.xMax - countW - Draw.S(12), row.y, countW, row.height), matchText, 16, Theme.Muted, Anchor.Right);
        }

        private static void DrawList(Rect track, Rect body, Tab tab)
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
                if (!float.IsNaN(Nav.Jump) && Nav.Focus > 0) tab.ScrollTarget += Nav.Jump;
                else if (!tab.Free && Nav.HasFocusRect)
                {
                    var fr = Nav.FocusRect;
                    var margin = Draw.S(36);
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
                Draw.Round(track, Theme.Fade(Color.white, 0.08f), 0f);
                Draw.Round(thumb, scrollDrag || hitTrack.Contains(e.mousePosition) ? Theme.Soft : Theme.Edge, 0f);
            }
            if (e.rawType == EventType.MouseUp) scrollDrag = false;
            tab.ScrollTarget = Mathf.Clamp(tab.ScrollTarget, 0f, maxScroll);
            if (e.type == EventType.Repaint) tab.Scroll = Mathf.Lerp(tab.Scroll, tab.ScrollTarget, 1f - Mathf.Exp(-20f * Mathf.Max(Time.unscaledDeltaTime, 0.004f)));
            if (Mathf.Abs(tab.Scroll - tab.ScrollTarget) < 0.5f) tab.Scroll = tab.ScrollTarget;
        }

        private static void DrawTab(float w, float h, Tab tab)
        {
            page.Begin(tab.Key, w, h, tab.Scroll, tab.Wide);
            page.HideBinds = tab.Parts != null && tab.Key != OtherMods;
            if (tab.Parts == null) DrawPage(tab);
            else
            {
                Part last = null;
                foreach (var part in tab.Parts)
                {
                    var own = FindTab(part.Key);
                    if (own == null) continue;
                    var seen = last != null && last.Key == part.Key;
                    last = part;
                    page.BeginPart(own.Key, own.Title, part.Sections);
                    if (!own.Entry.Enabled)
                    {
                        if (!seen) DrawOff(own);
                        continue;
                    }
                    if (tab.Key == OtherMods) page.Section(own.Title);
                    DrawPage(own);
                }
                page.BeginPart(tab.Key, tab.Title, null);
            }
            ResetRow(tab);
            tab.Content = page.End(tab.Scroll);
        }

        private static void DrawOff(Tab own)
        {
            page.BeginPart(own.Key, own.Title, null);
            if (own.Entry.Faulted) page.Note(own.Title + " stopped after an error: " + own.Entry.LastError, true);
            if (page.Item(own.Title + " is turned off", null, "Turn on") == 0) ModLoader.SetEnabled(own.Entry, true);
        }

        private static void DrawPage(Tab tab)
        {
            try
            {
                tab.Draw(page);
            }
            catch (Exception ex)
            {
                if (Draw.Repaint) Log.Error("Menu", tab.Title + " page failed: " + ex);
                if (tab.Entry != null) ModLoader.Guard(tab.Entry, "OnMenu", () => { throw ex; });
            }
        }

        private static void Count(Tab tab)
        {
            if (!Draw.Repaint) return;
            changedHere.Clear();
            changedHere.AddRange(page.Shown);
            if (tab.Prefs != null)
                foreach (var pref in tab.Prefs.Items)
                    if (!changedHere.Contains(pref)) changedHere.Add(pref);
            changedCount = 0;
            resettableCount = 0;
            foreach (var pref in changedHere)
            {
                if (!Prefs.CanReset(pref)) continue;
                resettableCount++;
                if (!pref.IsDefault) changedCount++;
            }
        }

        private static void ResetRow(Tab tab)
        {
            Count(tab);
            if (resettableCount == 0) return;
            var armed = resetArmed == tab.Key && Time.unscaledTime - resetArmedAt < 3f;
            if (changedTextFor != changedCount)
            {
                changedTextFor = changedCount;
                changedText = changedCount == 0 ? "nothing changed" : changedCount == 1 ? "1 changed" : Number(changedCount) + " changed";
            }
            page.Space(18f);
            if (!page.Action(armed ? "Press again to reset" : "Reset this page", armed ? ButtonKind.Danger : ButtonKind.Normal, changedText, false)) return;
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
            var n = Prefs.ResetSome(changedHere);
            if (n < 0)
            {
                Toasts.Show("Could not save a backup, so nothing was reset. The console has the reason.", Toasts.Kind.Error);
                return;
            }
            Toasts.Show(tab.Title + ": " + (n == 1 ? "1 setting" : n + " settings") + " back to default. Setup has an undo", Toasts.Kind.Good);
        }

        private static void DrawSearch(float w, float h, Tab holder)
        {
            var e = Event.current;
            page.BeginSearch(search, w, h, holder.Scroll);
            var query = search.Trim();
            if (query.Length > 0)
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    var tab = tabs[i];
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
            var own = SubPage;
            if (sub == SubControls) DrawControls(page);
            else if (sub == SubNews) DrawNews(page);
            else if (sub == SubKeys) DrawKeys(page);
            else if (own == null) DrawPins(page);
            else
            {
                page.AllowPins = own.Entry != null;
                page.BeginPart(own.Key, own.Title, null);
                if (own.Entry != null && !own.Entry.Enabled) DrawOff(own);
                else
                {
                    page.HideBinds = own.Entry != null;
                    DrawPage(own);
                    page.BeginPart(sub, own.Title, null);
                    if (own.Prefs != null) ResetRow(own);
                }
            }
            holder.Content = page.End(holder.Scroll);
        }

        private static void DrawTip(Rect d, Rect body, bool right)
        {
            if (!Draw.Repaint || !IsOpen) return;
            var warn = false;
            string text;
            if (Page.capturing != null) text = Pad.Active ? "Press the key you want on the keyboard. Circle cancels." : "Press the key you want. Esc clears it.";
            else if (Page.padCapturing != null) text = "Press the button you want on the controller. Esc on the keyboard cancels.";
            else
            {
                text = Page.HoverHint;
                warn = Page.HoverWarn;
            }
            if (string.IsNullOrEmpty(text) || Page.FocusLabel == null || !Nav.HasFocusRect || RawActive) return;
            var w = Draw.S(400);
            var inner = w - Draw.S(74);
            var titleH = Draw.TitleHeight(Page.FocusLabel, 24, inner);
            var textH = Draw.WrappedHeight(text, 18, inner);
            var h = Draw.S(18) + titleH + Draw.S(8) + textH + Draw.S(40);
            var middle = Mathf.Clamp(body.y + Nav.FocusRect.center.y, body.y, body.yMax);
            var top = Mathf.Clamp(middle - Draw.S(31), Draw.S(20), Screen.height - Draw.S(80) - h);
            var r = new Rect(right ? d.xMax - Draw.S(752) - w : d.x + Draw.S(752), Mathf.Round(top), w, h);
            Draw.Tip(r, right);
            var x = r.x + Draw.S(right ? 26 : 48);
            Draw.WrappedTitle(new Rect(x, r.y + Draw.S(18), inner, titleH), Page.FocusLabel, 24, warn ? Theme.Warn : Theme.Accent);
            Draw.Wrapped(new Rect(x, r.y + Draw.S(26) + titleH, inner, textH), text, 18, Theme.Text);
        }

        private struct HintCap
        {
            public PadButton Button;
            public string Key;
            public string Label;
        }

        private static void Hint(PadButton button, string key, string label)
        {
            caps.Add(new HintCap { Button = button, Key = key, Label = Upper(label) });
        }

        private static void DrawStrip(float x, float y)
        {
            if (!Draw.Repaint) return;
            caps.Clear();
            if (Page.capturing != null) Hint(PadButton.Circle, "Esc", Pad.Active ? "Cancel" : "Clear");
            else if (Page.padCapturing != null) Hint(PadButton.None, "Esc", "Cancel");
            else
            {
                if (Page.FocusKind == RowKind.Slider) Hint(PadButton.DpadLeft, "A D", "Adjust");
                else if (Page.FocusAction != null) Hint(PadButton.Cross, "Enter", Page.FocusAction);
                if (Page.FocusSecond != null) Hint(PadButton.Square, "R", Page.FocusSecond);
                if (Page.FocusResettable && Page.FocusChanged) Hint(PadButton.Square, "R", "Back to " + Page.FocusBack);
                if (Page.FocusKind == RowKind.Keybind || Page.FocusKind == RowKind.PadBind) Hint(PadButton.Triangle, "P", "Clear");
                else if (Page.FocusPinnable) Hint(PadButton.Triangle, "P", Page.FocusPinned ? "Unpin" : "Pin");
                if (Nav.HasSections) Hint(PadButton.R2, "Tab", "Next section");
                if (!searchMode && !RawActive) Hint(PadButton.Options, "/", "Search");
                Hint(PadButton.Circle, "Esc", searchMode || sub != null ? "Back" : "Close");
            }
            var h = Draw.S(52);
            var round = Draw.S(42);
            var total = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1 && x + total > Screen.width - Draw.S(20)) x = Mathf.Max(Draw.S(20), Screen.width - Draw.S(20) - total);
                foreach (var cap in caps)
                {
                    var usePad = Pad.Active && cap.Button != PadButton.None;
                    var kw = usePad ? Icons.GlyphWidth(cap.Button) : Draw.Width(cap.Key, 18);
                    var pill = Mathf.Max(round, kw + Draw.S(18));
                    var lw = Draw.Width(cap.Label, 18);
                    var w = Draw.S(6) + pill + Draw.S(12) + lw + Draw.S(12);
                    if (pass == 0)
                    {
                        total += w + Draw.S(12);
                        continue;
                    }
                    Draw.Round(new Rect(x, y, w, h), Theme.Fade(Color.black, 0.9f), 0f);
                    var r = new Rect(x + Draw.S(6), y + (h - round) / 2f, pill, round);
                    Draw.Round(r, Theme.Accent, round / 2f);
                    if (usePad) Icons.Bare(cap.Button, new Rect(r.center.x - kw / 2f, r.center.y - Draw.S(11), kw, Draw.S(22)), Color.black);
                    else Draw.Text(r, cap.Key, 18, Color.black, Anchor.Center);
                    Draw.Text(new Rect(r.xMax + Draw.S(12), y, lw + Draw.S(2), h), cap.Label, 18, Theme.Soft);
                    x += w + Draw.S(12);
                }
            }
        }

        private static string KeyGroup(ModEntry entry)
        {
            if (!entry.Builtin) return entry.Mod.Name;
            switch (entry.Mod.Name)
            {
                case "Teleport": return "Travel";
                case "Fun": return "Tricks";
                case "Ride": return "Races and photo mode";
                case "Sandbox": return "Props";
                case "Chaos": return "Avalanche and gravity gun";
            }
            return entry.Mod.Name;
        }

        private static void DrawKeys(Page p)
        {
            p.Note(Pad.Active ? "Every controller button already does something in the game, so pick ones you can spare." : "Keyboard on the left, controller on the right. Every controller button already does something in the game.");
            p.Section("Menu");
            p.BindHeader();
            p.Binds(menuKey, menuPad);
            if (DevConsole.KeyPref != null) p.Binds(DevConsole.KeyPref, null);
            foreach (var entry in ModLoader.Entries)
            {
                if (!entry.Enabled) continue;
                keyRows.Clear();
                padRows.Clear();
                foreach (var pref in entry.Mod.Prefs.Items)
                {
                    if (pref.Kind == PrefKind.Keybind) keyRows.Add((Pref<Key>)pref);
                    else if (pref.Kind == PrefKind.PadBind) padRows.Add((Pref<PadButton>)pref);
                }
                if (keyRows.Count + padRows.Count == 0) continue;
                p.Section(KeyGroup(entry));
                foreach (var key in keyRows)
                {
                    var match = padRows.FindIndex(b => b.Label == key.Label);
                    p.Binds(key, match < 0 ? null : padRows[match]);
                    if (match >= 0) padRows.RemoveAt(match);
                }
                foreach (var pad in padRows) p.Binds(null, pad);
            }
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
            if (external.Count == 0) p.Note("Drop a mod .dll into MoreSledders/Mods. It loads without restarting the game. ExampleMod in the MoreSledders folder is a template.");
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
            if (p.Link("Keys and buttons", "change what each key does")) OpenSub(SubKeys);
            if (p.Link("Frame rate and graphics", null)) OpenSub("tab:mod:Performance");
            if (p.Link("Favourites wheel", Wheel.Count)) OpenSub(SubPins);
            if (p.Link("Game controls", "what Sledders uses already")) OpenSub(SubControls);
            if (p.Link("Mods", null)) OpenSub("tab:sys:mods");
            if (p.Link("Console", null)) OpenSub("tab:sys:console");
            if (p.Link("Developer", null)) OpenSub("tab:mod:Developer");

            p.Section("Updates");
            var waiting = Updater.Now == Updater.State.Offered || Updater.Now == Updater.State.Failed;
            if (p.Action(Updater.RowLabel, waiting ? ButtonKind.Primary : ButtonKind.Normal, Updater.RowValue, false)) Updater.Press();
            p.Toggle(Updater.AtStart);
            if (Counter.On) p.Toggle(Counter.Allowed);
            if (p.Link("What's new", null)) OpenSub(SubNews);

            p.Section("This menu");
            p.Choice(side);
            p.Slider(uiScale, "x");
            p.Choice(accent);
            p.Choice(fontName);
            p.Toggle(stickCombo);
            p.Toggle(wheelHold);
            p.Toggle(blockInput);

            p.Section("While riding");
            p.Choice(readouts);
            if (Rumble.Allow != null) p.Toggle(Rumble.Allow);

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
            Toasts.Show("Everything is back to default. Setup has an undo", Toasts.Kind.Good);
        }

        private static void UndoReset()
        {
            var done = ConCommands.UndoReset();
            Toasts.Show(done ? "Your settings from before the reset are back" : "Could not undo the reset. The console has the reason", done ? Toasts.Kind.Good : Toasts.Kind.Error);
        }
    }
}
