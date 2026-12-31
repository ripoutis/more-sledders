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
            try
            {
                var hostPrefs = new Prefs("Host");
                unityLog = hostPrefs.Toggle("unity_log", true, "Capture game log");
                Application.logMessageReceivedThreaded += OnUnityLog;
                SceneManager.sceneLoaded += OnSceneLoaded;
                DevConsole.Init();
                Menu.Init();
                Rumble.Init();
                ModLoader.Init();
                Builtins.Register();
                foreach (var entry in ModLoader.Entries) Menu.AddModTab(entry);
                ModLoader.LoadFolder();
                foreach (var entry in ModLoader.Entries) Menu.AddModTab(entry);
                Menu.BuildSystemPages();
            }
            catch (Exception e)
            {
                Log.Error("Loader", "Startup failed: " + e);
            }
            try
            {
                ConCommands.Startup();
                var open = Keys.Name(Menu.MenuKey);
                if (Menu.OpenHint != open) open += " or " + Menu.OpenHint;
                Log.Info("Loader", "Ready. " + ModLoader.Entries.Count + " mods. Press " + open + " for the menu, " + Keys.Name(DevConsole.ConsoleKey) + " for the console.");
                Toasts.Show("More Sledders ready. Press " + open, Toasts.Kind.Good);
            }
            catch (Exception e)
            {
                Log.Error("Loader", "Console startup failed: " + e);
            }
        }

        private int knownRevision;

        private void OnUnityLog(string message, string stack, LogType type)
        {
            if (unityLog != null && !unityLog.Value) return;
            var level = type == LogType.Error || type == LogType.Exception || type == LogType.Assert ? LogLevel.Error
                : type == LogType.Warning ? LogLevel.Warning : LogLevel.Debug;
            if (type == LogType.Exception && !string.IsNullOrEmpty(stack)) message += "\n" + stack;
            Log.Write(level, "Unity", message);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log.Info("Loader", "Scene " + scene.name + " (" + scene.buildIndex + ")");
            Keys.ForgetDocuments();
            ModLoader.Each("OnSceneLoaded", m => () => m.OnSceneLoaded(scene.name, scene.buildIndex));
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartup;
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
            Timescale.Tick();
            for (int i = 0; i < allPrefs.Count; i++) allPrefs[i].Tick(now);
        }

        private void FixedUpdate()
        {
            try { Game.FixedTick(); }
            catch (Exception e) { Log.Error("Teleport", e.ToString()); }
            ModLoader.Each(ModHook.FixedUpdate);
        }

        private void LateUpdate()
        {
            ModLoader.Each(ModHook.LateUpdate);
            if (Menu.IsOpen || DevConsole.Visible)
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
                Draw.Scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 3f);
                ModLoader.Each(ModHook.GUI);
                Menu.OnGUI();
                DevConsole.OnGUI();
                Toasts.OnGUI();
            }
            catch (Exception e)
            {
                if (Event.current.type == EventType.Repaint) Log.Error("Menu", e.ToString());
            }
        }

        private void OnApplicationQuit()
        {
            foreach (var prefs in allPrefs) prefs.Save();
            Menu.ResumeGame();
            ModLoader.UnloadAll();
        }

        public static void OpenFolder(string path)
        {
            try
            {
                Application.OpenURL("file:///" + path.Replace('\\', '/'));
            }
            catch (Exception e)
            {
                Log.Warn("Loader", "Could not open folder: " + e.Message);
            }
        }
    }
}
