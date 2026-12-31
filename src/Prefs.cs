using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    public enum PrefKind
    {
        Toggle,
        Slider,
        Keybind,
        PadBind,
        Text,
        Choice,
        Hidden
    }

    public abstract class Pref
    {
        public string Key { get; internal set; }
        public string Label { get; internal set; }
        public string Hint { get; internal set; }
        public PrefKind Kind { get; internal set; }
        public string Cvar { get; internal set; }
        public bool Temporary { get; internal set; }
        internal bool ForgottenOnReset;
        internal Prefs Owner;

        public string Group { get { return Owner != null ? Owner.Name : ""; } }
        public string ValueText { get { return Serialize(); } }
        public abstract string DefaultText { get; }
        public abstract bool TrySet(string text);

        internal abstract string Serialize();
        internal abstract void Deserialize(string text);
        public abstract void Reset();
        public abstract bool IsDefault { get; }
    }

    public sealed class Pref<T> : Pref
    {
        private T value;
        public T Default { get; internal set; }
        public float Min { get; internal set; }
        public float Max { get; internal set; }
        public string Format { get; internal set; }
        public string[] Options { get; internal set; }
        internal float LowestSet { get; set; }

        public event Action<T> Changed;

        public T Value
        {
            get { return value; }
            set
            {
                if (EqualityComparer<T>.Default.Equals(this.value, value)) return;
                this.value = value;
                if (Owner != null) Owner.MarkDirty();
                var handler = Changed;
                if (handler != null)
                {
                    try { handler(value); }
                    catch (Exception e) { Log.Error(Owner != null ? Owner.Name : "Prefs", "Pref " + Key + " handler failed: " + e); }
                }
            }
        }

        public static implicit operator T(Pref<T> pref) { return pref.value; }

        internal void SetSilently(T next) { value = next; }

        private static readonly Func<T, T, bool> same = Comparer();

        private static Func<T, T, bool> Comparer()
        {
            if (typeof(T) == typeof(float))
                return (Func<T, T, bool>)(object)new Func<float, float, bool>((a, b) => Math.Abs(a - b) <= 1e-4f * Math.Max(1f, Math.Abs(b)));
            if (typeof(T) == typeof(string))
                return (Func<T, T, bool>)(object)new Func<string, string, bool>((a, b) => string.Equals(a ?? "", b ?? "", StringComparison.Ordinal));
            var comparer = EqualityComparer<T>.Default;
            return comparer.Equals;
        }

        public override void Reset() { Value = Default; }

        public override bool IsDefault { get { return same(value, Default); } }

        private static string Text(T v)
        {
            object boxed = v;
            if (boxed is float) return ((float)boxed).ToString("R", CultureInfo.InvariantCulture);
            if (boxed is bool) return (bool)boxed ? "true" : "false";
            return boxed == null ? "" : boxed.ToString().Replace("\n", " ");
        }

        internal override string Serialize() { return Text(value); }

        public override string DefaultText { get { return Text(Default); } }

        public override bool TrySet(string text)
        {
            T parsed;
            if (!TryParse(text ?? "", out parsed)) return false;
            if (Options != null && Options.Length > 0 && typeof(T) == typeof(string))
            {
                string match = null;
                foreach (var option in Options)
                    if (string.Equals(option, (string)(object)parsed, StringComparison.OrdinalIgnoreCase)) match = option;
                if (match == null) return false;
                parsed = (T)(object)match;
            }
            Value = parsed;
            return true;
        }

        internal override void Deserialize(string text)
        {
            T parsed;
            if (TryParse(text, out parsed)) value = parsed;
            else Log.Warn(Owner != null ? Owner.Name : "Prefs", Label + " can't be \"" + text + "\". Using " + DefaultText);
        }

        internal bool Load(string text)
        {
            T parsed;
            if (!TryParse(text, out parsed)) return false;
            value = parsed;
            return true;
        }

        private bool TryParse(string text, out T result)
        {
            result = default(T);
            try
            {
                object parsed = null;
                var type = typeof(T);
                if (type == typeof(float))
                {
                    float f;
                    if (float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f) && !float.IsNaN(f) && !float.IsInfinity(f))
                        parsed = Math.Max(Min, Math.Min(Max, f));
                }
                else if (type == typeof(int))
                {
                    int i;
                    if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) parsed = i;
                }
                else if (type == typeof(bool))
                {
                    var t = text.Trim().ToLowerInvariant();
                    if (t == "true" || t == "1" || t == "on" || t == "yes") parsed = true;
                    else if (t == "false" || t == "0" || t == "off" || t == "no") parsed = false;
                }
                else if (type == typeof(string)) parsed = text;
                else if (type == typeof(Key))
                {
                    Key k;
                    if (Keys.TryParse(text, out k)) parsed = k;
                }
                else if (type.IsEnum)
                {
                    var t = text.Trim();
                    int n;
                    if (t.Length > 0 && !int.TryParse(t, out n)) parsed = Enum.Parse(type, t, true);
                }
                if (parsed == null) return false;
                result = (T)parsed;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    public sealed class Prefs
    {
        public const string BackupFile = "before_reset.cfg";
        private const int BackupsKept = 5;
        private const int Layout = 2;

        private static readonly List<Prefs> registry = new List<Prefs>();
        private static readonly ReadOnlyCollection<Prefs> registryView = registry.AsReadOnly();
        private static readonly HashSet<string> pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "menu_menu_key", "menu_menu_pad", "console_key" };
        private readonly List<Pref> items = new List<Pref>();
        private readonly ReadOnlyCollection<Pref> itemsView;
        private readonly Dictionary<string, string> stored = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly string path;
        private bool unreadable;
        private bool dirty;
        private float saveAt;

        public string Name { get; private set; }
        public IList<Pref> Items { get { return itemsView; } }

        public Prefs(string name)
        {
            Name = name;
            itemsView = items.AsReadOnly();
            path = Path.Combine(Boot.ConfigDir ?? ".", Sanitize(name) + ".cfg");
            foreach (var old in registry)
                if (old.Name == name && old.dirty) old.Save();
            Load();
            registry.RemoveAll(p => p.Name == name);
            registry.Add(this);
            Host.RegisterPrefs(this);
        }

        public static IList<Prefs> All { get { return registryView; } }

        public static bool KeptOnReset(Pref pref)
        {
            return pref != null && pinned.Contains(pref.Cvar);
        }

        private static bool Resettable(Pref pref)
        {
            return pref.Kind != PrefKind.Hidden && !KeptOnReset(pref);
        }

        public bool AnyChanged
        {
            get
            {
                for (int i = 0; i < items.Count; i++)
                    if (Resettable(items[i]) && !items[i].IsDefault) return true;
                return false;
            }
        }

        public int ResetAll()
        {
            if (!AnyChanged) return 0;
            return Backup(new[] { this }) == null ? -1 : ResetGroup();
        }

        internal static int ResetSome(List<Pref> some)
        {
            var owners = new List<Prefs>();
            var count = 0;
            foreach (var pref in some)
                if (Resettable(pref) && !pref.IsDefault && pref.Owner != null && !owners.Contains(pref.Owner)) owners.Add(pref.Owner);
            if (owners.Count == 0) return 0;
            if (Backup(owners) == null) return -1;
            foreach (var pref in some)
            {
                if (!Resettable(pref) || pref.IsDefault) continue;
                pref.Reset();
                count++;
            }
            foreach (var owner in owners) owner.Save();
            return count;
        }

        internal static bool CanReset(Pref pref) { return Resettable(pref); }

        private int ResetGroup()
        {
            var count = 0;
            for (int i = 0; i < items.Count; i++)
            {
                var pref = items[i];
                if (pref.ForgottenOnReset) pref.Reset();
                if (!Resettable(pref) || pref.IsDefault) continue;
                pref.Reset();
                count++;
            }
            if (count == 0) return 0;
            Save();
            return count;
        }

        public static bool AnyChangedAnywhere
        {
            get
            {
                for (int i = 0; i < registry.Count; i++)
                    if (registry[i].AnyChanged) return true;
                return false;
            }
        }

        public static string CfgLine(Pref pref)
        {
            return pref.Cvar + " \"" + pref.ValueText.Replace("\"", "'") + "\"";
        }

        private static string BackupPath(int n)
        {
            return Path.Combine(Boot.ConfigDir ?? ".", n == 0 ? BackupFile : "before_reset_" + (n + 1) + ".cfg");
        }

        internal static bool CanUndo { get { return File.Exists(BackupPath(0)); } }

        private static string Backup(IEnumerable<Prefs> groups)
        {
            var lines = new List<string>();
            foreach (var group in groups)
                foreach (var pref in group.items)
                {
                    if (pref.IsDefault) continue;
                    if (pref.ForgottenOnReset) lines.Add("restore_saved \"" + group.Name + "\" " + pref.Key + " \"" + pref.ValueText.Replace("\"", "'") + "\"");
                    else if (Resettable(pref)) lines.Add(CfgLine(pref));
                }
            try
            {
                for (int i = BackupsKept - 1; i > 0; i--)
                {
                    if (!File.Exists(BackupPath(i - 1))) continue;
                    if (File.Exists(BackupPath(i))) File.Delete(BackupPath(i));
                    File.Move(BackupPath(i - 1), BackupPath(i));
                }
                File.WriteAllLines(BackupPath(0), lines.ToArray());
                return BackupPath(0);
            }
            catch (Exception e)
            {
                Log.Warn("Prefs", "Could not write " + BackupFile + ", nothing was reset: " + e.Message);
                return null;
            }
        }

        internal static void ForgetBackup()
        {
            for (int i = 0; i < BackupsKept; i++)
            {
                if (File.Exists(BackupPath(i))) File.Delete(BackupPath(i));
                if (i + 1 < BackupsKept && File.Exists(BackupPath(i + 1))) File.Move(BackupPath(i + 1), BackupPath(i));
            }
        }

        public static string ResetEverything()
        {
            if (!AnyChangedAnywhere) return BackupPath(0);
            var path = Backup(registry.ToArray());
            if (path == null) return null;
            var count = 0;
            foreach (var group in registry.ToArray()) count += group.ResetGroup();
            Log.Info("Prefs", "Reset " + count + " settings to default. exec " + Path.GetFileNameWithoutExtension(BackupFile) + " puts the old values back");
            return path;
        }

        internal static bool RestoreSaved(string group, string key, string text)
        {
            foreach (var prefs in registry)
                foreach (var pref in prefs.items)
                    if (pref.ForgottenOnReset && prefs.Name == group && pref.Key == key) return pref.TrySet(text);
            return false;
        }

        internal static void Migrate()
        {
            var dir = Boot.ConfigDir ?? ".";
            var stamp = Path.Combine(dir, "layout.txt");
            try
            {
                int have;
                if (File.Exists(stamp) && int.TryParse(File.ReadAllText(stamp).Trim(), out have) && have >= Layout) return;
                var files = Directory.GetFiles(dir, "*.cfg");
                if (files.Length > 0)
                {
                    var copy = Path.Combine(dir, "before-" + Boot.Version);
                    Directory.CreateDirectory(copy);
                    foreach (var file in files) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)), true);
                    Log.Info("Prefs", "Copied the settings from the last version to " + copy);
                    var corner = Peek(dir, "Fun", "hud_corner");
                    if (corner != null) Poke(dir, "Menu", "readouts", corner);
                    if (string.Equals(Peek(dir, "Developer", "net_graph"), "true", StringComparison.OrdinalIgnoreCase)) Poke(dir, "Performance", "fps_hud", "true");
                    if (!string.Equals(Peek(dir, "World", "lock_weather"), "true", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(Peek(dir, "World", "weather"))) Poke(dir, "World", "weather", "Forecast");
                }
                File.WriteAllText(stamp, Layout.ToString());
            }
            catch (Exception e)
            {
                Log.Warn("Prefs", "Could not copy the old settings aside: " + e.Message);
            }
        }

        private static string Peek(string dir, string group, string key)
        {
            var file = Path.Combine(dir, group + ".cfg");
            if (!File.Exists(file)) return null;
            foreach (var line in File.ReadAllLines(file))
            {
                var cut = line.IndexOf('=');
                if (cut > 0 && string.Equals(line.Substring(0, cut).Trim(), key, StringComparison.OrdinalIgnoreCase)) return line.Substring(cut + 1).Trim();
            }
            return null;
        }

        private static void Poke(string dir, string group, string key, string value)
        {
            var file = Path.Combine(dir, group + ".cfg");
            var lines = new List<string>();
            if (File.Exists(file))
                foreach (var line in File.ReadAllLines(file))
                    if (!line.StartsWith(key + " ", StringComparison.OrdinalIgnoreCase)) lines.Add(line);
            lines.Add(key + " = " + value);
            File.WriteAllLines(file, lines.ToArray());
        }

        internal Pref<T> Session<T>(Pref<T> pref)
        {
            pref.Temporary = true;
            string text;
            if (stored.TryGetValue(pref.Key, out text))
            {
                stored.Remove(pref.Key);
                if (!pref.IsDefault) Log.Info(Name, pref.Label + " was left at " + text + ". It now starts at " + pref.DefaultText + " every time");
                dirty = true;
            }
            pref.SetSilently(pref.Default);
            return pref;
        }

        public static string CvarName(string group, string key)
        {
            var chars = ((group ?? "") + "_" + (key ?? "")).ToLowerInvariant().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_') chars[i] = '_';
            return new string(chars);
        }

        public static List<Pref> Cvars()
        {
            var list = new List<Pref>();
            foreach (var group in registry)
                foreach (var pref in group.items)
                    if (pref.Kind != PrefKind.Hidden) list.Add(pref);
            list.Sort((a, b) => string.CompareOrdinal(a.Cvar, b.Cvar));
            return list;
        }

        public static Pref FindCvar(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var group in registry)
                foreach (var pref in group.items)
                    if (pref.Kind != PrefKind.Hidden && string.Equals(pref.Cvar, name, StringComparison.OrdinalIgnoreCase)) return pref;
            return null;
        }

        public static string Sanitize(string name)
        {
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_') chars[i] = '_';
            return new string(chars);
        }

        private Pref<T> Add<T>(string key, T def, string label, PrefKind kind, string hint)
        {
            foreach (var existing in items)
                if (existing.Key == key && existing is Pref<T>) return (Pref<T>)existing;
            var pref = new Pref<T> { LowestSet = float.NaN, Key = key, Label = label ?? key, Kind = kind, Hint = hint, Default = def, Owner = this, Min = float.MinValue, Max = float.MaxValue, Cvar = CvarName(Name, key) };
            pref.SetSilently(def);
            string text;
            if (stored.TryGetValue(key, out text)) pref.Deserialize(text);
            items.Add(pref);
            return pref;
        }

        public Pref<bool> Toggle(string key, bool def, string label = null, string hint = null)
        {
            return Add(key, def, label, PrefKind.Toggle, hint);
        }

        public Pref<float> Slider(string key, float def, float min, float max, string label = null, string format = "0.00", string hint = null)
        {
            string text;
            var had = stored.TryGetValue(key, out text);
            var pref = Add(key, def, label, PrefKind.Slider, hint);
            pref.Min = min;
            pref.Max = max;
            pref.Format = format;
            pref.Default = Math.Max(min, Math.Min(max, def));
            if (!had || !pref.Load(text)) pref.SetSilently(pref.Default);
            return pref;
        }

        internal Pref<float> GameSlider(string key, float unset, float min, float max, string label, string format, string hint = null)
        {
            var pref = Slider(key, unset, unset, max, label, format, hint);
            pref.LowestSet = min;
            return pref;
        }

        public Pref<Key> Keybind(string key, Key def, string label = null, string hint = null)
        {
            return Add(key, def, label, PrefKind.Keybind, hint);
        }

        public Pref<PadButton> PadBind(string key, PadButton def, string label = null, string hint = null)
        {
            return Add(key, def, label, PrefKind.PadBind, hint);
        }

        public Pref<string> Text(string key, string def, string label = null, string hint = null)
        {
            return Add(key, def ?? "", label, PrefKind.Text, hint);
        }

        public Pref<string> Choice(string key, string def, string[] options, string label = null, string hint = null)
        {
            var pref = OpenChoice(key, def, options, label, hint);
            if (Array.IndexOf(options, pref.Value) >= 0) return pref;
            Log.Warn(Name, pref.Label + " was set to \"" + pref.Value + "\", which is not one of the choices. Using " + def);
            pref.Value = def;
            return pref;
        }

        internal Pref<string> OpenChoice(string key, string def, string[] options, string label, string hint)
        {
            var pref = Add(key, def, label, PrefKind.Choice, hint);
            pref.Options = options;
            return pref;
        }

        public Pref<string> Hidden(string key, string def)
        {
            return Add(key, def ?? "", key, PrefKind.Hidden, null);
        }

        internal void MarkDirty()
        {
            dirty = true;
            saveAt = UnityEngine.Time.realtimeSinceStartup + 0.75f;
        }

        internal void Tick(float now)
        {
            if (dirty && now >= saveAt) Save();
        }

        public void Save()
        {
            dirty = false;
            try
            {
                if (unreadable)
                {
                    if (File.Exists(path)) File.Copy(path, path + ".unreadable", true);
                    unreadable = false;
                }
                foreach (var pref in items)
                    if (!pref.Temporary) stored[pref.Key] = pref.Serialize();
                var lines = new List<string>();
                lines.Add("[" + Name + "]");
                foreach (var pair in stored) lines.Add(pair.Key + " = " + pair.Value);
                var next = path + ".new";
                File.WriteAllLines(next, lines.ToArray());
                if (File.Exists(path)) File.Delete(path);
                File.Move(next, path);
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException) Log.Warn(Name, "Could not save settings: " + e.Message);
                else Log.Once(Name, "Could not save settings", e);
                if (toldNotSaved) return;
                toldNotSaved = true;
                Toasts.Show("Your settings can't be saved. The console has the reason.", Toasts.Kind.Error);
            }
        }

        private static bool toldNotSaved;

        internal static readonly List<string> Damaged = new List<string>();

        private void Unreadable()
        {
            unreadable = true;
            if (!Damaged.Contains(Name)) Damaged.Add(Name);
        }

        private void Load()
        {
            try
            {
                var from = File.Exists(path) ? path : path + ".new";
                if (!File.Exists(from)) return;
                var number = 0;
                var bad = 0;
                foreach (var raw in File.ReadAllLines(from))
                {
                    number++;
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                    var split = line.IndexOf('=');
                    if (split <= 0)
                    {
                        if (bad++ == 0) Log.Warn(Name, "Line " + number + " of " + Path.GetFileName(path) + " makes no sense and was skipped");
                        Unreadable();
                        continue;
                    }
                    stored[line.Substring(0, split).Trim()] = line.Substring(split + 1).Trim();
                }
            }
            catch (Exception e)
            {
                Unreadable();
                Log.Warn(Name, "Could not read settings, using defaults. The file is kept as " + Path.GetFileName(path) + ".unreadable: " + e.Message);
            }
        }
    }
}
