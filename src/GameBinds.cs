using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    public static class GameBinds
    {
        private static readonly Dictionary<string, HashSet<string>> byPath = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> conflicts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<Key, string> keyPaths = new Dictionary<Key, string>();
        private static float nextScan;
        private static int assets;

        public static int Assets { get { Scan(); return assets; } }

        private static void Scan()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + (byPath.Count == 0 ? 2f : 20f);
            try
            {
                var found = Resources.FindObjectsOfTypeAll<InputActionAsset>();
                if (found == null || found.Length == 0) return;
                byPath.Clear();
                conflicts.Clear();
                assets = found.Length;
                foreach (var asset in found)
                {
                    if (asset == null) continue;
                    foreach (var map in asset.actionMaps)
                    {
                        if (map.name == "UI") continue;
                        foreach (var action in map.actions)
                        {
                            foreach (var binding in action.bindings)
                            {
                                if (binding.isComposite) continue;
                                var path = binding.effectivePath;
                                if (string.IsNullOrEmpty(path)) continue;
                                Add(path, action.name);
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn("Binds", "Could not read game bindings: " + e.Message);
            }
        }

        private static void Add(string path, string action)
        {
            path = path.ToLowerInvariant();
            foreach (var p in Expand(path))
            {
                HashSet<string> set;
                if (!byPath.TryGetValue(p, out set)) byPath[p] = set = new HashSet<string>();
                set.Add(Pretty(action));
            }
        }

        private static IEnumerable<string> Expand(string path)
        {
            yield return path;
            switch (path)
            {
                case "<keyboard>/shift": yield return "<keyboard>/leftshift"; yield return "<keyboard>/rightshift"; break;
                case "<keyboard>/alt": yield return "<keyboard>/leftalt"; yield return "<keyboard>/rightalt"; break;
                case "<keyboard>/ctrl": yield return "<keyboard>/leftctrl"; yield return "<keyboard>/rightctrl"; break;
                case "<gamepad>/dpad":
                    yield return "<gamepad>/dpad/up"; yield return "<gamepad>/dpad/down";
                    yield return "<gamepad>/dpad/left"; yield return "<gamepad>/dpad/right"; break;
            }
        }

        private static string Pretty(string action)
        {
            var s = MapAccess.Pretty(action);
            return s.Replace("Route Picker ", "Route editor: ").Replace("Race ", "Race: ");
        }

        public static string KeyPath(Key key)
        {
            if (key == Key.None) return "";
            string known;
            if (keyPaths.TryGetValue(key, out known)) return known;
            try
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    known = "<keyboard>/" + kb[key].name.ToLowerInvariant();
                    keyPaths[key] = known;
                    return known;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
            }
            return "<keyboard>/" + key.ToString().ToLowerInvariant();
        }

        public static List<string> For(Key key)
        {
            Scan();
            HashSet<string> set;
            return key != Key.None && byPath.TryGetValue(KeyPath(key), out set) ? set.OrderBy(s => s).ToList() : new List<string>();
        }

        public static List<string> For(PadButton button)
        {
            Scan();
            HashSet<string> set;
            return button != PadButton.None && byPath.TryGetValue(Pad.BindingPath(button), out set) ? set.OrderBy(s => s).ToList() : new List<string>();
        }

        internal static string Shared<T>(Pref<T> pref)
        {
            if (EqualityComparer<T>.Default.Equals(pref.Value, default(T))) return null;
            List<string> names = null;
            foreach (var group in Prefs.All)
                foreach (var item in group.Items)
                {
                    var other = item as Pref<T>;
                    if (other == null || other == pref || !EqualityComparer<T>.Default.Equals(other.Value, pref.Value)) continue;
                    if (names == null) names = new List<string>();
                    names.Add(other.Label);
                }
            return names == null ? null : string.Join(" and ", names.ToArray());
        }

        internal static string Conflict(Pref<Key> pref)
        {
            return Join(Shared(pref), Conflict(pref.Value));
        }

        internal static string Conflict(Pref<PadButton> pref)
        {
            return Join(Shared(pref), Conflict(pref.Value));
        }

        private static string Join(string shared, string game)
        {
            if (shared == null) return game;
            shared = "Also set for " + shared + ".";
            return game == null ? shared : shared + " " + game;
        }

        public static string Conflict(Key key)
        {
            if (key == Key.None) return null;
            Scan();
            return Conflict(KeyPath(key));
        }

        public static string Conflict(PadButton button)
        {
            if (button == PadButton.None) return null;
            Scan();
            return Conflict(Pad.BindingPath(button));
        }

        private static string Conflict(string path)
        {
            string text;
            if (conflicts.TryGetValue(path, out text)) return text;
            HashSet<string> set;
            if (byPath.TryGetValue(path, out set) && set.Count > 0)
            {
                var list = set.OrderBy(s => s).ToList();
                text = "The game uses it for " + string.Join(", ", list.Take(3).ToArray()) + (list.Count > 3 ? " and " + (list.Count - 3) + " more" : "") + ".";
            }
            conflicts[path] = text;
            return text;
        }

        public static List<Key> FreeKeys()
        {
            Scan();
            var free = new List<Key>();
            foreach (Key k in Enum.GetValues(typeof(Key)))
            {
                if (k == Key.None || k >= Key.OEM1) continue;
                if (k == Key.ContextMenu || k == Key.PrintScreen || k == Key.LeftMeta || k == Key.RightMeta) continue;
                if (For(k).Count == 0 && !free.Contains(k)) free.Add(k);
            }
            return free;
        }

        public static List<KeyValuePair<string, string>> Table(bool pad)
        {
            Scan();
            var rows = new List<KeyValuePair<string, string>>();
            if (pad)
            {
                foreach (PadButton b in Enum.GetValues(typeof(PadButton)))
                {
                    if (b == PadButton.None) continue;
                    var used = For(b);
                    rows.Add(new KeyValuePair<string, string>(Pad.Name(b), used.Count == 0 ? "" : string.Join(", ", used.ToArray())));
                }
            }
            else
            {
                foreach (var pair in byPath.Where(p => p.Key.StartsWith("<keyboard>/")).OrderBy(p => p.Key))
                    rows.Add(new KeyValuePair<string, string>(pair.Key.Substring(11), string.Join(", ", pair.Value.OrderBy(s => s).ToArray())));
            }
            return rows;
        }
    }
}
