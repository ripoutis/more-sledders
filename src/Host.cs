using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    public sealed class Host : MonoBehaviour
    {
        public static Host Instance { get; private set; }
        public static string StatusLine = "";
        public static bool StatusGood;

        private static readonly List<Prefs> allPrefs = new List<Prefs>();
        private bool started;
        private Pref<bool> unityLog;

        internal static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("More Sledders");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            Instance = go.AddComponent<Host>();
        }

        internal static void RegisterPrefs(Prefs prefs)
        {
            allPrefs.RemoveAll(p => p.Name == prefs.Name);
            allPrefs.Add(prefs);
        }

        private void Start()
        {
            if (started) return;
            started = true;
            Run("bringing old settings up to date", Prefs.Migrate);
            Run("listening to the game", () =>
            {
                unityLog = new Prefs("Host").Toggle("unity_log", true, "Capture game log");
                Application.logMessageReceivedThreaded += OnUnityLog;
                SceneManager.sceneLoaded += OnSceneLoaded;
            });
            Run("checking the game version", GameNames.Check);
            Run("the console", DevConsole.Init);
            Run("the menu", Menu.Init, true);
            Run("the title screen", TitleGuard.Init);
            if (Halted()) return;
            Run("the block list", Offend.Init);
            if (!Offend.Stopped) Load();
        }

        internal bool Loaded { get; private set; }

        internal void Load()
        {
            Loaded = true;
            Run("the rider", Rider.Init);
            Run("rumble", Rumble.Init);
            Run("the mod folder", ModLoader.Init, true);
            Run("the built-in tabs", Builtins.Register);
            Run("your mods", ModLoader.LoadFolder);
            Run("the menu tabs", () =>
            {
                foreach (var entry in ModLoader.Entries) Menu.AddModTab(entry);
                Menu.BuildSystemPages();
            }, true);
            if (Halted()) return;
            Run("the startup commands", ConCommands.Startup);
            Run("looking for updates", Updater.Begin);
            Run("the player count", Counter.Begin);
            var open = Keys.Name(Menu.MenuKey);
            if (Menu.OpenHint != open) open += " or " + Menu.OpenHint;
            Log.Info("Loader", "Ready. " + ModLoader.Entries.Count + " mods. Press " + open + " for the menu, " + Keys.Name(DevConsole.ConsoleKey) + " for the console.");
            Toasts.Show("More Sledders ready. Press " + open, Toasts.Kind.Good);
            if (Boot.Notice != null) Toasts.Show(Boot.Notice, Toasts.Kind.Error);
            if (Prefs.Damaged.Count > 0) Toasts.Show("Some of your settings are broken in " + string.Join(", ", Prefs.Damaged.ToArray()) + ", so those are back to default. The old files are still in the settings folder", Toasts.Kind.Error);
            if (broken.Count > 0) Toasts.Show("Couldn't start " + string.Join(", ", broken.ToArray()) + ". The console says why", Toasts.Kind.Error);
            else if (Compat.Gaps.Count > 0) Toasts.Show("Sledders got an update and some of the mod broke. Setup shows what's off", Toasts.Kind.Error);
        }

        internal void Unload()
        {
            if (!Loaded) return;
            Menu.SetOpen(false);
            Wheel.Cancel();
            DevConsole.SetVisible(false);
            ModLoader.UnloadAll();
            InputBlock.Release();
        }

        private bool Halted()
        {
            if (fatal == null) return false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.logMessageReceivedThreaded -= OnUnityLog;
            enabled = false;
            Boot.Stop("starting " + fatalPart, fatal);
            return true;
        }

        private static readonly List<string> broken = new List<string>();

        private static Exception fatal;
        private static string fatalPart;

        private static void Run(string what, Action step, bool needed = false)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                broken.Add(what);
                if (needed && fatal == null)
                {
                    fatal = e;
                    fatalPart = what;
                }
                Log.Error("Loader", "Couldn't start " + what + ": " + e);
            }
        }

        private int knownRevision;

        private void OnUnityLog(string message, string stack, LogType type)
        {
            if (unityLog != null && !unityLog.Value) return;
            var level = type == LogType.Error || type == LogType.Exception || type == LogType.Assert ? LogLevel.Error
                : type == LogType.Warning ? LogLevel.Warning : LogLevel.Debug;
            if (type == LogType.Exception && !string.IsNullOrEmpty(stack)) message += "\n" + stack;
            Log.Write(level, Log.GameSource, message);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log.Info("Loader", "Scene " + scene.name + " (" + scene.buildIndex + ")");
            Keys.ForgetDocuments();
            GameScreen.Forget();
            HudMap.Forget();
            ModLoader.Each("OnSceneLoaded", m => () => m.OnSceneLoaded(scene.name, scene.buildIndex));
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartup;
            if (Offend.Stopped) Offend.Update();
            else Play(now);
            Rider.Tick();
            HideHud.Tick();
            Timescale.Tick();
            for (int i = 0; i < allPrefs.Count; i++) allPrefs[i].Tick(now);
        }

        private void Play(float now)
        {
            GameScreen.Tick();
            Menu.Update();
            DevConsole.Update();
            ModLoader.Tick(now);
            if (knownRevision != ModLoader.Revision)
            {
                knownRevision = ModLoader.Revision;
                foreach (var entry in ModLoader.Entries) Menu.AddModTab(entry);
            }
            Diag.Tick();
            ModLoader.Each(ModHook.Update);
        }

        private void FixedUpdate()
        {
            try { Game.FixedTick(); }
            catch (Exception e) { Log.Once("Teleport", "Moving the sled failed", e); }
            try { Motion.FixedTick(); }
            catch (Exception e) { Log.Once("Sled", "Checking if the sled is in the air failed", e); }
            ModLoader.Each(ModHook.FixedUpdate);
        }

        private void LateUpdate()
        {
            ModLoader.Each(ModHook.LateUpdate);
            if (Menu.IsOpen || DevConsole.Visible || Offend.Open)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void OnGUI()
        {
            GUI.depth = -1000;
            try
            {
                if (Offend.Stopped)
                {
                    Offend.OnGUI();
                    return;
                }
                Draw.Scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 3f);
                Draw.SettleFocus();
                ModLoader.Each(ModHook.GUI);
                Hud.Shared.Paint();
                Menu.OnGUI();
                DevConsole.OnGUI();
            }
            catch (Exception e)
            {
                Log.Once("Menu", "Drawing the menu failed", e);
            }
        }

        private void OnApplicationQuit()
        {
            foreach (var prefs in allPrefs) prefs.Save();
            InputBlock.Release();
            if (!Offend.Stopped) ModLoader.UnloadAll();
        }

        public static void OpenFolder(string path)
        {
            try
            {
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
            }
            catch (Exception e)
            {
                Log.Warn("Loader", "Couldn't open folder: " + e.Message);
            }
        }
    }
}
