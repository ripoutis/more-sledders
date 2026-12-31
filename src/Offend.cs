using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    internal static class Offend
    {
        private enum State
        {
            Clear,
            Waiting,
            Unreached,
            Blocked,
            Allowed,
            Removed,
            NotRemoved
        }

        private const string List = "https://raw.githubusercontent.com/ripoutis/more-sledders/main/blocked.txt";

        private const int DaysWithoutAnswer = 7;

        private static Pref<string> last;
        private static Pref<string> cleared;
        private static ulong me;
        private static ulong owner;
        private static bool borrowed;
        private static bool again;
        private static string reason = "";
        private static string problem;
        private static State state;
        private static bool menuWasDown;
        private static int focus;
        private static int pressed = -1;
        private static int stick;
        private static float shown;
        private static CursorLockMode savedLock;
        private static bool savedVisible;
        private static readonly Rect[] places = new Rect[2];

        internal static bool Stopped { get { return state != State.Clear; } }
        internal static bool Open { get; private set; }

        internal static void Init()
        {
            var prefs = new Prefs("Account");
            last = prefs.Hidden("blocked", "");
            cleared = prefs.Hidden("cleared", "");
            if (last.Value.Length > 0) Block(last.Value);
            else if (!ClearedLately()) state = State.Waiting;
            Host.Instance.StartCoroutine(Watch());
        }

        private static bool ClearedLately()
        {
            DateTime day;
            if (!DateTime.TryParseExact(cleared.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return false;
            var age = (DateTime.UtcNow.Date - day).TotalDays;
            return age >= -1 && age <= DaysWithoutAnswer;
        }

        private static IEnumerator Watch()
        {
            for (int tries = 1; !FindAccount(); tries++)
            {
                if (tries % 30 == 0) Unreached("Steam does not say which account this is", "Steam did not say which account this is. Restart Steam and Sledders.");
                yield return new WaitForSecondsRealtime(1f);
            }
            if (last.Value.Length > 0 && !IsMine(last.Value))
            {
                last.Value = "";
                state = State.Waiting;
            }
            while (state != State.Removed)
            {
                float next;
                using (var request = UnityWebRequest.Get(List))
                {
                    request.timeout = 20;
                    yield return request.SendWebRequest();
                    var reached = request.result == UnityWebRequest.Result.Success;
                    next = Time.realtimeSinceStartup + (reached ? 120f : 60f);
                    if (reached) Read(request.downloadHandler.text);
                    else Unreached("GitHub did not answer: " + request.error, "It has to look at the block list on GitHub once a week, and GitHub did not answer. Check your internet connection.");
                }
                again = false;
                while (!again && Time.realtimeSinceStartup < next) yield return null;
            }
        }

        private static bool FindAccount()
        {
            try
            {
                AskSteam();
                return me != 0;
            }
            catch (Exception e)
            {
                Log.Once("Block list", "Asking Steam for the account failed", e);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AskSteam()
        {
            if (!Steamworks.SteamClient.IsValid) return;
            me = Steamworks.SteamClient.SteamId.Value;
            owner = Steamworks.SteamApps.AppOwner.Value;
        }

        private static bool IsMine(string line)
        {
            ulong id;
            if (!ulong.TryParse(line.Split(' ')[0], out id)) return false;
            borrowed = id == owner && id != me;
            return id == me || id == owner;
        }

        private static void Read(string text)
        {
            foreach (var row in text.Split('\n'))
            {
                var line = row.Trim();
                if (!IsMine(line)) continue;
                last.Value = line;
                cleared.Value = "";
                Block(line);
                return;
            }
            Allow();
        }

        private static void Unreached(string why, string say)
        {
            Log.Info("Block list", why);
            if (state != State.Waiting) return;
            problem = say;
            state = State.Unreached;
            Host.Instance.StartCoroutine(OpenOnceLoaded());
        }

        private static void Block(string line)
        {
            var space = line.IndexOf(' ');
            reason = space < 0 ? "" : line.Substring(space + 1);
            if (state == State.Blocked || state == State.Removed || state == State.NotRemoved) return;
            if (state == State.Clear) Host.Instance.Unload();
            state = State.Blocked;
            Log.Info("Block list", "This Steam account is blocked from More Sledders");
            Host.Instance.StartCoroutine(OpenOnceLoaded());
        }

        private static void Allow()
        {
            last.Value = "";
            cleared.Value = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (state != State.Waiting && state != State.Unreached && state != State.Blocked) return;
            Log.Info("Block list", "This Steam account is not on it");
            if (Host.Instance.Loaded)
            {
                state = State.Allowed;
                return;
            }
            SetOpen(false);
            state = State.Clear;
            Host.Instance.Load();
        }

        private static IEnumerator OpenOnceLoaded()
        {
            while (SceneManager.GetActiveScene().buildIndex <= 0) yield return null;
            if (Stopped) SetOpen(true);
        }

        private static void SetOpen(bool open)
        {
            if (Open == open) return;
            Open = open;
            InputBlock.Set("offend", open);
            if (open)
            {
                savedLock = Cursor.lockState;
                savedVisible = Cursor.visible;
                focus = 0;
                pressed = -1;
            }
            else
            {
                Cursor.lockState = savedLock;
                Cursor.visible = savedVisible;
            }
        }

        private static string Title
        {
            get
            {
                switch (state)
                {
                    case State.Waiting: return "More Sledders is starting";
                    case State.Unreached: return "More Sledders could not start";
                    case State.Allowed: return "You can use More Sledders again";
                    case State.Removed: return "More Sledders is removed";
                    case State.NotRemoved: return "More Sledders could not be removed";
                }
                return "You can't use More Sledders";
            }
        }

        private static string Body
        {
            get
            {
                switch (state)
                {
                    case State.Waiting: return "It is looking at the block list first.";
                    case State.Allowed: return "Restart Sledders to start it.";
                    case State.Removed: return "It won't start with the game any more. Your settings, photos and other mods are still in the MoreSledders folder. If you don't want them, delete that folder after you close Sledders.";
                    case State.Unreached:
                    case State.NotRemoved: return problem;
                }
                return "Xyxes, who makes the mod, blocked " + (borrowed ? "the Steam account this copy of Sledders is shared from." : "this Steam account.") + " You can still play Sledders. This message comes back every time you start it until you remove the mod.";
            }
        }

        private static string Button(int index)
        {
            if (state == State.Waiting || state == State.Allowed || state == State.Removed) return index == 0 ? "Close" : null;
            if (index == 0) return "Play without it";
            return state == State.Blocked ? "Remove More Sledders" : "Try again";
        }

        internal static void Update()
        {
            Keys.Sync();
            Pad.Track();
            TitleGuard.Tick();
            InputBlock.Tick();
            GameArt.Tick();
            var down = Menu.MenuDown();
            if (down && !menuWasDown && state != State.Removed) SetOpen(!Open);
            menuWasDown = down;
            if (!Open) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var step = Step();
            if (step != 0) focus = Button(1) == null ? 0 : Mathf.Clamp(focus + step, 0, 1);
            if (Keys.RawPressed(Key.Escape) || Pad.Pressed(PadButton.Circle)) SetOpen(false);
            else if (Keys.RawPressed(Key.Enter) || Keys.RawPressed(Key.NumpadEnter) || Keys.RawPressed(Key.Space) || Pad.Pressed(PadButton.Cross)) Press(focus);
            else if (pressed >= 0) Press(pressed);
            pressed = -1;
        }

        private static int Step()
        {
            if (Keys.RawPressed(Key.LeftArrow) || Keys.RawPressed(Key.UpArrow) || Pad.Pressed(PadButton.DpadLeft) || Pad.Pressed(PadButton.DpadUp)) return -1;
            if (Keys.RawPressed(Key.RightArrow) || Keys.RawPressed(Key.DownArrow) || Pad.Pressed(PadButton.DpadRight) || Pad.Pressed(PadButton.DpadDown)) return 1;
            var x = Pad.LeftStick.x;
            var way = x > 0.55f ? 1 : x < -0.55f ? -1 : 0;
            var moved = way != stick ? way : 0;
            stick = way;
            return moved;
        }

        private static void Press(int index)
        {
            if (index == 0) SetOpen(false);
            else if (state == State.Unreached)
            {
                state = State.Waiting;
                focus = 0;
                again = true;
            }
            else Remove();
        }

        private static void Remove()
        {
            Log.Info("Block list", "Removing More Sledders");
            Log.Close();
            try
            {
                if (Boot.Loader == "Doorstop")
                {
                    foreach (var name in new[] { "winhttp.dll", "winhttp.dll.old", "doorstop_config.ini" }) Drop(Path.Combine(Boot.GameRoot, name));
                }
                foreach (var name in new[] { "MoreSledders.Melon.dll", "MoreSledders.Melon.dll.old" }) Drop(Path.Combine(Path.Combine(Boot.GameRoot, "Mods"), name));
                foreach (var name in new[] { "MoreSledders.dll", "MoreSledders.pdb", "version.txt", "CHANGELOG.md" }) Drop(Path.Combine(Boot.Root, name));
                foreach (var name in new[] { "core", "licences", "ExampleMod", "Logs" })
                {
                    var folder = Path.Combine(Boot.Root, name);
                    if (!Directory.Exists(folder)) continue;
                    foreach (var file in Directory.GetFiles(folder)) Drop(file);
                    if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
                }
                state = State.Removed;
            }
            catch (Exception e)
            {
                state = State.NotRemoved;
                problem = "Close Sledders and run the install command again to remove it. " + e.Message;
            }
            focus = 0;
        }

        private static void Drop(string path)
        {
            if (!File.Exists(path)) return;
            var aside = Path.Combine(Boot.Root, Path.GetFileName(path) + ".old");
            while (File.Exists(aside)) aside += ".old";
            File.Move(path, aside);
            try
            {
                File.Delete(aside);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        internal static void OnGUI()
        {
            var e = Event.current;
            Menu.SetLook();
            if (e.type == EventType.Repaint) shown = Mathf.MoveTowards(shown, Open ? 1f : 0f, Time.unscaledDeltaTime / 0.2f);
            if (shown <= 0f) return;
            GUI.color = new Color(1f, 1f, 1f, Anim.EaseOut(shown));
            Paint();
            GUI.color = Color.white;
            if (!Open) return;
            if (Pad.MouseMoved)
                for (int i = 0; i < 2; i++)
                    if (places[i].Contains(e.mousePosition)) focus = i;
            if (e.type == EventType.MouseDown && e.button == 0)
                for (int i = 0; i < 2; i++)
                    if (places[i].Contains(e.mousePosition)) pressed = i;
            if (e.isKey || e.isMouse) e.Use();
        }

        private static void Paint()
        {
            Draw.Round(new Rect(0f, 0f, Screen.width, Screen.height), Theme.Backdrop, 0f);
            var pad = Draw.S(28);
            var w = Mathf.Min(Draw.S(500), Screen.width - Draw.S(40));
            var inner = w - pad * 2f;
            var why = state == State.Blocked && reason.Length > 0 ? "Reason: " + reason : null;
            var body = Draw.WrappedHeight(Body, 20, inner);
            var more = why == null ? 0f : Draw.WrappedHeight(why, 20, inner);
            var gap = why == null ? 0f : Draw.S(16);
            var h = pad + Draw.S(44) + Draw.S(26) + body + gap + more + Draw.S(28) + Draw.S(49) + Draw.S(25);
            var box = new Rect(Mathf.Round((Screen.width - w) / 2f), Mathf.Round((Screen.height - h) / 2f), w, h);
            Draw.Round(box, Theme.Hex(0x0d0d0d, 1f), 0f);
            Draw.Round(new Rect(box.x + Draw.S(2), box.y + Draw.S(2), box.width - Draw.S(4), box.height - Draw.S(4)), Theme.Hex(0x141414, 1f), 0f);
            var x = box.x + pad;
            var y = box.y + pad;
            Draw.Title(new Rect(x, y, inner, Draw.S(44)), Title, 36, Theme.Text);
            y += Draw.S(70);
            Draw.Wrapped(new Rect(x, y, inner, body), Body, 20, Theme.Soft);
            y += body + gap;
            if (why != null) Draw.Wrapped(new Rect(x, y, inner, more), why, 20, Theme.Soft);
            var right = box.xMax - Draw.S(25);
            for (int i = 1; i >= 0; i--)
            {
                var text = Button(i);
                places[i] = default(Rect);
                if (text == null) continue;
                var bw = Draw.TitleWidth(text, 20) + Draw.S(28);
                right -= bw;
                places[i] = new Rect(right, box.yMax - Draw.S(25) - Draw.S(49), bw, Draw.S(49));
                if (focus == i) Draw.Outline(places[i], Theme.Accent, Draw.S(2), 0f);
                Draw.Title(places[i], text, 20, Theme.Text, Anchor.Center);
            }
        }
    }
}
