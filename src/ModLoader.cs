using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace MoreSledders
{
    public sealed class ModEntry
    {
        public SleddersMod Mod;
        public Assembly Assembly;
        public string File;
        public bool Builtin;
        public bool Enabled;
        public bool Faulted;
        public string LastError = "";
        public Pref<bool> EnabledPref;
        internal DateTime FileStamp;
        internal float errorWindowStart;
        internal int errorCount;
        internal bool autoPatch;
        internal bool loadFailed;
    }

    internal enum ModHook
    {
        Update,
        FixedUpdate,
        LateUpdate,
        GUI
    }

    public static class ModLoader
    {
        private static readonly List<ModEntry> entries = new List<ModEntry>();
        private static Prefs loaderPrefs;
        private static FileSystemWatcher watcher;
        private static readonly HashSet<string> changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object changedGate = new object();
        private static readonly HashSet<Pref<bool>> hooked = new HashSet<Pref<bool>>();
        private static readonly ReadOnlyCollection<ModEntry> entriesView = entries.AsReadOnly();
        private static readonly string[] hookNames = { "OnUpdate", "OnFixedUpdate", "OnLateUpdate", "OnGUI" };
        private static float reloadAt;
        private static int generation;
        private static int quiet;

        public static IList<ModEntry> Entries { get { return entriesView; } }
        public static int Revision { get; private set; }
        public static Pref<bool> HotReload { get; private set; }

        internal static void Init()
        {
            loaderPrefs = new Prefs("Loader");
            HotReload = loaderPrefs.Toggle("hot_reload", true, "Hot reload", "Reload a mod as soon as its .dll changes");
        }

        internal static void AddBuiltin(SleddersMod mod, string name, string description)
        {
            var entry = new ModEntry { Mod = mod, Builtin = true, Assembly = typeof(ModLoader).Assembly };
            mod.Name = name;
            mod.Version = Boot.Version;
            mod.Author = "More Sledders";
            mod.Description = description;
            Register(entry);
        }

        internal static void LoadFolder()
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(Boot.ModsDir, "*.dll");
            }
            catch (Exception e)
            {
                Log.Error("Loader", "Cannot read Mods folder: " + e.Message);
                return;
            }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files) LoadFile(file, false);
            StartWatcher();
        }

        private static readonly Dictionary<string, DateTime> stamps = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static void LoadFile(string file, bool reload)
        {
            stamps[file] = Stamp(file);
            Assembly assembly;
            try
            {
                assembly = reload ? LoadRenamed(file) : LoadBytes(file);
            }
            catch (Exception e)
            {
                Log.Error("Loader", "Failed to load " + Path.GetFileName(file) + ": " + e.Message);
                return;
            }

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray();
                foreach (var inner in e.LoaderExceptions.Take(3))
                    Log.Warn("Loader", Path.GetFileName(file) + ": " + inner.Message);
            }

            int found = 0;
            foreach (var type in types)
            {
                if (type.IsAbstract || !typeof(SleddersMod).IsAssignableFrom(type)) continue;
                SleddersMod mod;
                try
                {
                    mod = (SleddersMod)Activator.CreateInstance(type);
                }
                catch (Exception e)
                {
                    Log.Error("Loader", "Could not create " + type.FullName + ": " + (e.InnerException ?? e).Message);
                    continue;
                }
                var info = (ModInfoAttribute)Attribute.GetCustomAttribute(type, typeof(ModInfoAttribute));
                mod.Name = info != null ? info.Name : type.Name;
                mod.Version = info != null ? info.Version : assembly.GetName().Version.ToString();
                mod.Author = info != null ? info.Author : "";
                mod.Description = info != null ? info.Description ?? "" : "";
                var entry = new ModEntry { Mod = mod, Assembly = assembly, File = file, FileStamp = Stamp(file) };
                entry.autoPatch = HasHarmonyPatches(types);
                Register(entry);
                found++;
            }
            if (found == 0) Log.Warn("Loader", Path.GetFileName(file) + " has no SleddersMod classes");
        }

        private static bool HasHarmonyPatches(Type[] types)
        {
            foreach (var type in types)
                if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length > 0) return true;
            return false;
        }

        private static Assembly LoadBytes(string file)
        {
            var bytes = File.ReadAllBytes(file);
            var pdb = Path.ChangeExtension(file, ".pdb");
            if (File.Exists(pdb)) return Assembly.Load(bytes, File.ReadAllBytes(pdb));
            return Assembly.Load(bytes);
        }

        private static Assembly LoadRenamed(string file)
        {
            generation++;
            using (var input = new MemoryStream(File.ReadAllBytes(file)))
            using (var definition = Mono.Cecil.AssemblyDefinition.ReadAssembly(input))
            {
                definition.Name.Name = definition.Name.Name + "-r" + generation;
                using (var output = new MemoryStream())
                {
                    definition.Write(output);
                    return Assembly.Load(output.ToArray());
                }
            }
        }

        private static DateTime Stamp(string file)
        {
            try { return File.GetLastWriteTimeUtc(file); }
            catch (IOException) { return DateTime.MinValue; }
            catch (UnauthorizedAccessException) { return DateTime.MinValue; }
        }

        private static void Register(ModEntry entry)
        {
            var mod = entry.Mod;
            mod.Entry = entry;
            mod.Log = new Logger(mod.Name);
            mod.Prefs = new Prefs(mod.Name);
            mod.Harmony = new Harmony("moresledders." + Prefs.Sanitize(mod.Name).ToLowerInvariant());
            var enabledPref = loaderPrefs.Toggle("mod." + Prefs.Sanitize(mod.Name), true, mod.Name);
            if (hooked.Add(enabledPref)) enabledPref.Changed += on => EnabledPrefChanged(enabledPref, on);
            entry.EnabledPref = enabledPref;
            entries.Add(entry);
            Revision++;
            var before = ConCommands.AddingFor;
            ConCommands.AddingFor = entry;
            try
            {
                if (!Guard(entry, "OnLoad", mod.OnLoad))
                {
                    entry.Faulted = true;
                    entry.loadFailed = true;
                    return;
                }
                Log.Info("Loader", "Loaded " + mod.Name + " " + mod.Version + (entry.Builtin ? " (built in)" : ""));
                if (entry.EnabledPref.Value) SetEnabled(entry, true);
            }
            finally
            {
                ConCommands.AddingFor = before;
            }
        }

        private static void EnabledPrefChanged(Pref<bool> pref, bool on)
        {
            if (quiet > 0) return;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.EnabledPref == pref && entry.Enabled != on && !entry.loadFailed) SetEnabled(entry, on);
            }
        }

        public static void SetEnabled(ModEntry entry, bool enabled)
        {
            if (entry.Enabled == enabled) return;
            quiet++;
            try { entry.EnabledPref.Value = enabled; }
            finally { quiet--; }
            if (enabled)
            {
                entry.Faulted = false;
                entry.errorCount = 0;
                entry.Enabled = true;
                if (entry.autoPatch && !entry.Builtin)
                {
                    try
                    {
                        entry.Mod.Harmony.PatchAll(entry.Assembly);
                    }
                    catch (Exception e)
                    {
                        Fault(entry, "Harmony patching failed: " + e.Message);
                        return;
                    }
                }
                var before = ConCommands.AddingFor;
                ConCommands.AddingFor = entry;
                try { Guard(entry, "OnEnable", entry.Mod.OnEnable); }
                finally { ConCommands.AddingFor = before; }
            }
            else
            {
                Guard(entry, "OnDisable", entry.Mod.OnDisable);
                entry.Enabled = false;
                try
                {
                    entry.Mod.Harmony.UnpatchSelf();
                }
                catch (Exception e)
                {
                    Log.Warn(entry.Mod.Name, "Unpatch failed: " + e.Message);
                }
            }
        }

        private static void Fault(ModEntry entry, string message)
        {
            entry.LastError = message;
            entry.Faulted = true;
            Log.Error(entry.Mod.Name, message);
            if (entry.Enabled)
            {
                entry.Enabled = false;
                try { entry.Mod.OnDisable(); }
                catch (Exception e) { Log.Once(entry.Mod.Name, "turning the mod off", e); }
                try { entry.Mod.Harmony.UnpatchSelf(); }
                catch (Exception e) { Log.Once(entry.Mod.Name, "removing the mod's patches", e); }
            }
            Toasts.Show(entry.Mod.Name + " was turned off after errors", Toasts.Kind.Error);
        }

        internal static bool Guard(ModEntry entry, string what, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception e)
            {
                Failed(entry, what, e);
                return false;
            }
        }

        private static void Failed(ModEntry entry, string what, Exception e)
        {
            var root = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            entry.LastError = what + ": " + root.GetType().Name + ": " + root.Message;
            Log.Error(entry.Mod.Name, what + " threw " + root);
            var now = UnityEngine.Time.realtimeSinceStartup;
            if (now - entry.errorWindowStart > 5f)
            {
                entry.errorWindowStart = now;
                entry.errorCount = 0;
            }
            entry.errorCount++;
            if (entry.errorCount >= 12 || what == "OnLoad" || what == "OnEnable") Fault(entry, entry.LastError);
        }

        internal static void Each(string what, Func<SleddersMod, Action> pick)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!entry.Enabled) continue;
                Guard(entry, what, pick(entry.Mod));
            }
        }

        internal static void Each(ModHook hook)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!entry.Enabled) continue;
                try
                {
                    switch (hook)
                    {
                        case ModHook.Update: entry.Mod.OnUpdate(); break;
                        case ModHook.FixedUpdate: entry.Mod.OnFixedUpdate(); break;
                        case ModHook.LateUpdate: entry.Mod.OnLateUpdate(); break;
                        case ModHook.GUI: entry.Mod.OnGUI(); break;
                    }
                }
                catch (Exception e)
                {
                    Failed(entry, hookNames[(int)hook], e);
                }
            }
        }

        internal static void EachHud(Hud hud)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!entry.Enabled) continue;
                try { entry.Mod.OnHud(hud); }
                catch (Exception e) { Failed(entry, "OnHud", e); }
            }
        }

        public static void Reload(ModEntry entry)
        {
            if (entry.Builtin || entry.File == null) return;
            Unload(entry.File);
            LoadFile(entry.File, true);
            Toasts.Show("Reloaded " + Path.GetFileName(entry.File), Toasts.Kind.Info);
        }

        private static void Unload(string file)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (!string.Equals(entry.File, file, StringComparison.OrdinalIgnoreCase)) continue;
                SetEnabledSilently(entry, false);
                Guard(entry, "OnUnload", entry.Mod.OnUnload);
                Menu.Forget(entry);
                ConCommands.Forget(entry);
                entries.RemoveAt(i);
                Revision++;
            }
        }

        private static void SetEnabledSilently(ModEntry entry, bool enabled)
        {
            var keep = entry.EnabledPref.Value;
            quiet++;
            try
            {
                SetEnabled(entry, enabled);
                entry.EnabledPref.Value = keep;
            }
            finally
            {
                quiet--;
            }
        }

        internal static void UnloadAll()
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                SetEnabledSilently(entry, false);
                Guard(entry, "OnUnload", entry.Mod.OnUnload);
            }
        }

        private static void StartWatcher()
        {
            try
            {
                watcher = new FileSystemWatcher(Boot.ModsDir, "*.dll");
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler onChange = (s, e) => Queue(e.FullPath);
                watcher.Changed += onChange;
                watcher.Created += onChange;
                watcher.Renamed += (s, e) => Queue(e.FullPath);
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                Log.Warn("Loader", "File watching unavailable, polling instead: " + e.Message);
                watcher = null;
            }
        }

        private static void Queue(string path)
        {
            lock (changedGate) changed.Add(path);
        }

        private static float nextPoll;

        internal static void Tick(float now)
        {
            if (!HotReload.Value) return;
            if (now >= nextPoll)
            {
                nextPoll = now + 2f;
                try
                {
                    foreach (var file in Directory.GetFiles(Boot.ModsDir, "*.dll"))
                    {
                        DateTime seen;
                        if (!stamps.TryGetValue(file, out seen) || Stamp(file) != seen) Queue(file);
                    }
                }
                catch (IOException e)
                {
                    Log.Once("Loader", "watching the Mods folder", e);
                }
            }
            string[] pending;
            lock (changedGate)
            {
                if (changed.Count == 0) return;
                if (reloadAt == 0f)
                {
                    reloadAt = now + 0.6f;
                    return;
                }
                if (now < reloadAt) return;
                pending = changed.ToArray();
                changed.Clear();
                reloadAt = 0f;
            }
            foreach (var file in pending)
            {
                if (!File.Exists(file)) continue;
                DateTime seen;
                if (stamps.TryGetValue(file, out seen) && Stamp(file) == seen) continue;
                var isReload = entries.Any(e => string.Equals(e.File, file, StringComparison.OrdinalIgnoreCase));
                if (isReload) Unload(file);
                LoadFile(file, isReload);
                Toasts.Show((isReload ? "Reloaded " : "Loaded ") + Path.GetFileName(file), Toasts.Kind.Info);
            }
        }
    }
}
