using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class ConCommand
    {
        public string Name;
        public string Help;
        public Action<string[]> Run;
        public ModEntry Owner;
    }

    public static class ConCommands
    {
        private const int MaxDepth = 32;
        private const int MaxSteps = 16384;
        private static readonly char[] nameBreaks = { ' ', '\t', ';', '"' };
        private static readonly char[] pathBreaks = { '/', '\\', ':' };
        private static readonly Dictionary<string, ConCommand> commands = new Dictionary<string, ConCommand>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<Key, string> binds = new Dictionary<Key, string>();
        private static readonly HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static KeyValuePair<Key, string>[] bindList = new KeyValuePair<Key, string>[0];
        private static int depth;
        private static int steps;
        private static bool stopped;
        private static string expanding;
        private static bool loadingBinds;
        private static bool started;
        private static bool core;

        internal static ModEntry AddingFor;

        static ConCommands()
        {
            core = true;
            try
            {
                AddBuiltins();
                GameCommands.Register();
            }
            finally
            {
                core = false;
            }
        }

        internal static IEnumerable<ConCommand> All { get { return commands.Values; } }
        internal static IEnumerable<string> AliasNames { get { return aliases.Keys; } }

        public static void Add(string name, string help, Action<string[]> run)
        {
            name = name == null ? "" : name.Trim();
            if (name.Length == 0 || run == null || name.IndexOfAny(nameBreaks) >= 0)
            {
                Warn("Could not add command \"" + name + "\", it needs a name without spaces, quotes or ; and something to run");
                return;
            }
            ConCommand existing;
            if (!core && commands.TryGetValue(name, out existing) && (existing.Owner == null || existing.Owner.Builtin) && (AddingFor == null || existing.Owner != AddingFor))
            {
                Warn((AddingFor != null ? AddingFor.Mod.Name : "A mod") + " tried to replace the built in command " + existing.Name + ", kept the built in one");
                return;
            }
            commands[name] = new ConCommand { Name = name.ToLowerInvariant(), Help = help ?? "", Run = run, Owner = AddingFor };
        }

        internal static void Forget(ModEntry entry)
        {
            var gone = new List<string>();
            foreach (var pair in commands)
                if (pair.Value.Owner == entry) gone.Add(pair.Key);
            foreach (var name in gone) commands.Remove(name);
        }

        public static void Print(string text) { Log.Write(LogLevel.Info, "Console", text); }
        public static void Warn(string text) { Log.Write(LogLevel.Warning, "Console", text); }

        internal static void Startup()
        {
            if (started) return;
            started = true;
            loadingBinds = true;
            try
            {
                var path = ConfigPath("binds.cfg");
                if (File.Exists(path)) RunFile(path, false);
            }
            finally
            {
                loadingBinds = false;
            }
            var auto = ConfigPath("autoexec.cfg");
            if (File.Exists(auto))
            {
                Print("Running autoexec.cfg");
                RunFile(auto, true);
            }
        }

        public static void Run(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (depth == 0)
            {
                steps = 0;
                stopped = false;
                expanding = null;
            }
            if (stopped) return;
            if (depth >= MaxDepth)
            {
                Stop(expanding != null ? "Alias loop in \"" + expanding + "\", stopped" : "Commands nest too deep, stopped");
                return;
            }
            depth++;
            try
            {
                foreach (var statement in SplitStatements(line))
                {
                    if (stopped) return;
                    if (++steps > MaxSteps)
                    {
                        Stop("Stopped after " + MaxSteps + " commands in one go, check your aliases");
                        return;
                    }
                    var tokens = Tokenize(statement);
                    if (tokens.Count > 0) RunTokens(tokens);
                }
            }
            finally
            {
                depth--;
            }
        }

        private static void Stop(string why)
        {
            stopped = true;
            Warn(why);
        }

        private static void RunTokens(List<string> tokens)
        {
            var name = tokens[0];
            var args = tokens.GetRange(1, tokens.Count - 1).ToArray();
            string alias;
            if (aliases.TryGetValue(name, out alias))
            {
                expanding = name;
                Run(alias);
                return;
            }
            ConCommand command;
            if (commands.TryGetValue(name, out command))
            {
                if (command.Owner != null && !command.Owner.Enabled)
                {
                    Warn(command.Name + " needs the " + command.Owner.Mod.Name + " mod, which is turned off");
                    return;
                }
                try { command.Run(args); }
                catch (Exception e) { Log.Error("Console", name + " failed: " + (e.InnerException ?? e).Message); }
                return;
            }
            var cvar = Prefs.FindCvar(name);
            if (cvar != null)
            {
                if (args.Length == 0) Describe(cvar);
                else if (!cvar.TrySet(string.Join(" ", args))) Warn("Bad value for " + cvar.Cvar + ": " + string.Join(" ", args) + Expect(cvar));
                return;
            }
            Warn("Unknown command \"" + name + "\"");
        }

        internal static void Describe(Pref cvar)
        {
            var line = "\"" + cvar.Cvar + "\" = \"" + cvar.ValueText + "\" ( def. \"" + cvar.DefaultText + "\" )";
            var slider = cvar as Pref<float>;
            if (slider != null && slider.Min > float.MinValue) line += " min. " + Num(slider.Min) + " max. " + Num(slider.Max);
            var choice = cvar as Pref<string>;
            if (choice != null && choice.Options != null) line += " options " + string.Join(", ", choice.Options);
            Print(line);
            Print(" - " + cvar.Group + ": " + cvar.Label + (string.IsNullOrEmpty(cvar.Hint) ? "" : ". " + cvar.Hint));
        }

        private static string HelpLine(ConCommand c)
        {
            if (c.Help.Length == 0) return c.Name;
            if (c.Help.Equals(c.Name, StringComparison.OrdinalIgnoreCase)
                || c.Help.StartsWith(c.Name + " ", StringComparison.OrdinalIgnoreCase)
                || c.Help.StartsWith(c.Name + ":", StringComparison.OrdinalIgnoreCase)) return c.Help;
            return c.Name + ": " + c.Help;
        }

        private static string Expect(Pref cvar)
        {
            switch (cvar.Kind)
            {
                case PrefKind.Toggle: return " (use 0 or 1)";
                case PrefKind.Slider: return " (use a number)";
                case PrefKind.Keybind: return " (use a key name like f, f5, kp_1 or none)";
                case PrefKind.PadBind: return " (use a controller button name)";
                case PrefKind.Choice:
                    var choice = cvar as Pref<string>;
                    return choice != null && choice.Options != null ? " (use " + string.Join(", ", choice.Options) + ")" : "";
            }
            return "";
        }

        internal static string Num(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        internal static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool NumberOf(Pref cvar, out float value)
        {
            var flag = cvar as Pref<bool>;
            if (flag != null)
            {
                value = flag.Value ? 1f : 0f;
                return true;
            }
            return TryFloat(cvar.ValueText, out value);
        }

        internal static List<string> SplitStatements(string line)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            var quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (c == '"') quoted = !quoted;
                if (!quoted && c == '/' && i + 1 < line.Length && line[i + 1] == '/')
                {
                    while (i < line.Length && line[i] != '\n') i++;
                    list.Add(sb.ToString());
                    sb.Length = 0;
                    continue;
                }
                if (!quoted && (c == ';' || c == '\n' || c == '\r'))
                {
                    list.Add(sb.ToString());
                    sb.Length = 0;
                    continue;
                }
                sb.Append(c);
            }
            list.Add(sb.ToString());
            return list;
        }

        internal static List<string> Tokenize(string statement)
        {
            var tokens = new List<string>();
            var sb = new StringBuilder();
            var quoted = false;
            var has = false;
            foreach (var c in statement)
            {
                if (c == '"')
                {
                    quoted = !quoted;
                    has = true;
                    continue;
                }
                if (!quoted && char.IsWhiteSpace(c))
                {
                    if (has) tokens.Add(sb.ToString());
                    sb.Length = 0;
                    has = false;
                    continue;
                }
                sb.Append(c);
                has = true;
            }
            if (has) tokens.Add(sb.ToString());
            return tokens;
        }

        internal static string ConfigPath(string file)
        {
            return Path.Combine(Boot.ConfigDir ?? ".", file);
        }

        private static bool IsSettings(string[] lines)
        {
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length > 0) return line[0] == '[';
            }
            return false;
        }

        private static bool RunFile(string path, bool loud)
        {
            var file = Path.GetFileName(path);
            if (!running.Add(path))
            {
                Warn(file + " runs itself, skipped");
                return false;
            }
            try
            {
                var lines = File.ReadAllLines(path);
                if (IsSettings(lines))
                {
                    Warn(file + " is a More Sledders settings file, not a script");
                    return false;
                }
                foreach (var raw in lines)
                {
                    if (stopped && depth > 0) break;
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("//") || line.StartsWith("#")) continue;
                    Run(line);
                }
                return true;
            }
            catch (Exception e)
            {
                if (loud) Warn("Could not read " + file + ": " + e.Message);
                return false;
            }
            finally
            {
                running.Remove(path);
            }
        }

        internal static bool UndoReset()
        {
            if (!Prefs.CanUndo || !RunFile(ConfigPath(Prefs.BackupFile), true)) return false;
            try { Prefs.ForgetBackup(); }
            catch (Exception e) { Log.Once("Prefs", "Could not remove the used backup", e); }
            Print("Settings from before the last reset are back");
            return true;
        }

        internal static void Tick()
        {
            var list = bindList;
            if (list.Length == 0 || Menu.InputTaken || GUIUtility.keyboardControl != 0) return;
            for (int i = 0; i < list.Length; i++)
                if (Keys.Pressed(list[i].Key)) Run(list[i].Value);
        }

        private static void BindsChanged()
        {
            var list = new List<KeyValuePair<Key, string>>(binds);
            list.Sort((a, b) => string.CompareOrdinal(Keys.ConName(a.Key), Keys.ConName(b.Key)));
            bindList = list.ToArray();
            if (loadingBinds || !started) return;
            try
            {
                var lines = new List<string>();
                foreach (var pair in bindList) lines.Add(BindLine(pair.Key, pair.Value));
                File.WriteAllLines(ConfigPath("binds.cfg"), lines.ToArray());
            }
            catch (Exception e)
            {
                Warn("Could not save binds.cfg: " + e.Message);
            }
        }

        private static string Quoted(string commands)
        {
            if (commands.IndexOf('"') < 0) return "\"" + commands + "\"";
            if (SplitStatements(commands).Count == 1) return commands;
            return "\"" + commands.Replace('"', '\'') + "\"";
        }

        private static string BindLine(Key key, string command)
        {
            return "bind \"" + Keys.ConName(key) + "\" " + Quoted(command);
        }

        private static string Rest(string[] args, int from)
        {
            if (args.Length <= from) return "";
            var parts = new string[args.Length - from];
            Array.Copy(args, from, parts, 0, parts.Length);
            return string.Join(" ", parts);
        }

        private static string Body(string[] args, int from)
        {
            if (args.Length - from == 1) return args[from];
            var sb = new StringBuilder();
            for (int i = from; i < args.Length; i++)
            {
                if (i > from) sb.Append(' ');
                var a = args[i];
                if (a.Length == 0 || a.IndexOfAny(nameBreaks) >= 0) sb.Append('"').Append(a).Append('"');
                else sb.Append(a);
            }
            return sb.ToString();
        }

        private static Pref NeedCvar(string name)
        {
            var cvar = Prefs.FindCvar(name);
            if (cvar == null) Warn("No cvar named \"" + name + "\". Try find " + name);
            return cvar;
        }

        private static string SafeFile(string name)
        {
            name = name == null ? "" : name.Trim();
            if (name.Length == 0 || name.Contains("..") || name.IndexOfAny(pathBreaks) >= 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            var file = name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) ? name : name + ".cfg";
            var stem = file.Substring(0, file.IndexOf('.')).ToLowerInvariant();
            if (stem.Length == 0 || stem == "con" || stem == "prn" || stem == "aux" || stem == "nul") return null;
            if (stem.Length == 4 && (stem.StartsWith("com") || stem.StartsWith("lpt")) && char.IsDigit(stem[3])) return null;
            return file;
        }

        private static string Norm(string name)
        {
            var chars = (name ?? "").Trim().ToLowerInvariant().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i])) chars[i] = '_';
            return new string(chars).Trim('_');
        }

        private static int ChangedIn(Prefs group)
        {
            var count = 0;
            foreach (var pref in group.Items)
                if (pref.Kind != PrefKind.Hidden && !Prefs.KeptOnReset(pref) && !pref.IsDefault) count++;
            return count;
        }

        private static void Revert(string[] args, string usage)
        {
            if (args.Length == 0) { Warn(usage); return; }
            foreach (var name in args)
            {
                var cvar = NeedCvar(name);
                if (cvar == null) continue;
                if (cvar.IsDefault)
                {
                    Print(cvar.Cvar + " is already at default (" + cvar.DefaultText + ")");
                    continue;
                }
                cvar.Reset();
                Print(cvar.Cvar + " = " + cvar.ValueText + " (default)");
            }
        }

        private static void AddBuiltins()
        {
            Add("help", "help [name]: lists commands, or explains one command or cvar", args =>
            {
                if (args.Length > 0)
                {
                    ConCommand c;
                    if (commands.TryGetValue(args[0], out c)) { Print(HelpLine(c)); return; }
                    var cvar = Prefs.FindCvar(args[0]);
                    if (cvar != null) { Describe(cvar); return; }
                    string a;
                    if (aliases.TryGetValue(args[0], out a)) { Print("alias " + args[0] + " " + Quoted(a)); return; }
                    Warn("Nothing called \"" + args[0] + "\"");
                    return;
                }
                var names = new List<string>(commands.Keys);
                names.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (var n in names) Print(HelpLine(commands[n]));
                Print(names.Count + " commands. cvarlist shows the " + Prefs.Cvars().Count + " settings you can type, Tab completes both.");
            });
            Add("cvarlist", "cvarlist [filter]: every setting as a cvar with its value", args =>
            {
                var filter = args.Length > 0 ? args[0] : null;
                var count = 0;
                foreach (var cvar in Prefs.Cvars())
                {
                    if (filter != null && cvar.Cvar.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Print(cvar.Cvar.PadRight(32) + " " + cvar.ValueText.PadRight(10) + " " + cvar.Label);
                    count++;
                }
                Print(count + " cvars");
            });
            Add("find", "find <text>: searches command and cvar names and descriptions", args =>
            {
                if (args.Length == 0) { Warn("find <text>"); return; }
                var text = Rest(args, 0);
                var count = 0;
                foreach (var c in commands.Values)
                    if (c.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || c.Help.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { Print(HelpLine(c)); count++; }
                foreach (var cvar in Prefs.Cvars())
                {
                    var blob = cvar.Cvar + " " + cvar.Label + " " + cvar.Hint;
                    if (blob.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Print(cvar.Cvar + " = " + cvar.ValueText + "  " + cvar.Label);
                    count++;
                }
                if (count == 0) Print("Nothing matches \"" + text + "\"");
            });
            Add("differences", "differences: every cvar that is not at its default, with value and default", args =>
            {
                var count = 0;
                foreach (var cvar in Prefs.Cvars())
                {
                    if (cvar.IsDefault) continue;
                    Describe(cvar);
                    count++;
                }
                Print(count == 0 ? "Everything is at default" : count + " cvars changed. revert <cvar> puts one back, revert_all puts them all back");
            });
            Add("revert", "revert <cvar> [more...]: puts cvars back to their default", args => Revert(args, "revert <cvar> [more...]"));
            Add("reset", "reset <cvar> [more...]: same as revert", args => Revert(args, "reset <cvar> [more...]"));
            Add("revert_group", "revert_group <group>: puts every setting in one tab back to default, the menu and console keys stay", args =>
            {
                if (args.Length == 0)
                {
                    if (!Prefs.AnyChangedAnywhere) { Print("Everything is at default"); return; }
                    Print("revert_group <group>. Groups with changes:");
                    foreach (var g in Prefs.All)
                    {
                        var changed = ChangedIn(g);
                        if (changed > 0) Print("  " + Norm(g.Name).PadRight(20) + " " + changed + " changed");
                    }
                    return;
                }
                var wanted = Norm(Rest(args, 0));
                Prefs group = null;
                foreach (var g in Prefs.All)
                    if (Norm(g.Name) == wanted) group = g;
                if (group == null) { Warn("No group \"" + Rest(args, 0) + "\". revert_group on its own lists the changed ones"); return; }
                var count = group.ResetAll();
                if (count < 0) { Warn("Nothing was reset, " + Prefs.BackupFile + " could not be written"); return; }
                Print(count == 0 ? group.Name + " is already at default" : group.Name + ": " + count + " settings back to default. undo_reset puts them back");
            });
            Add("undo_reset", "undo_reset: puts back the settings from before the last reset. Works five resets deep", args =>
            {
                if (!UndoReset()) Warn("There is no reset to undo");
            });
            Add("restore_saved", "restore_saved <group> <key> <value>: used by before_reset.cfg to bring back sled paint", args =>
            {
                if (args.Length < 3 || !Prefs.RestoreSaved(args[0], args[1], args[2])) Warn("restore_saved <group> <key> <value>");
            });
            Add("revert_all", "revert_all: puts every setting back to default, saves the old values to before_reset.cfg first. The menu and console keys stay", args =>
            {
                if (!Prefs.AnyChangedAnywhere) { Print("Everything is already at default"); return; }
                if (Prefs.ResetEverything() == null) { Warn("Nothing was reset, " + Prefs.BackupFile + " could not be written"); return; }
                foreach (var cvar in Prefs.Cvars())
                    if (Prefs.KeptOnReset(cvar) && !cvar.IsDefault) Print("Kept " + cvar.Cvar + " = " + cvar.ValueText);
            });
            Add("echo", "echo <text>: prints the text", args => Print(Rest(args, 0)));
            Add("clear", "clear: empties the console. Logs/latest.log keeps everything", args => Log.Clear());
            Add("toggle", "toggle <cvar> [values...]: flips a 0/1 cvar or steps through the values you give", args =>
            {
                if (args.Length == 0) { Warn("toggle <cvar> [values...]"); return; }
                var cvar = NeedCvar(args[0]);
                if (cvar == null) return;
                if (args.Length == 1)
                {
                    var flag = cvar as Pref<bool>;
                    if (flag == null) { Warn(cvar.Cvar + " is not on/off, give the values to cycle"); return; }
                    flag.Value = !flag.Value;
                    Print(cvar.Cvar + " = " + cvar.ValueText);
                    return;
                }
                var current = cvar.ValueText;
                float cur;
                var numeric = NumberOf(cvar, out cur);
                var next = 0;
                for (int i = 1; i < args.Length; i++)
                {
                    float v;
                    var same = numeric && TryFloat(args[i], out v) ? Math.Abs(v - cur) < 0.0001f : string.Equals(args[i], current, StringComparison.OrdinalIgnoreCase);
                    if (same) { next = i % (args.Length - 1); break; }
                }
                if (!cvar.TrySet(args[next + 1])) Warn("Bad value for " + cvar.Cvar + ": " + args[next + 1] + Expect(cvar));
                else Print(cvar.Cvar + " = " + cvar.ValueText);
            });
            Add("incrementvar", "incrementvar <cvar> <min> <max> <delta>: adds delta, wraps around inside min and max", args =>
            {
                if (args.Length < 4) { Warn("incrementvar <cvar> <min> <max> <delta>"); return; }
                var cvar = NeedCvar(args[0]);
                if (cvar == null) return;
                float min, max, delta, cur;
                if (!TryFloat(args[1], out min) || !TryFloat(args[2], out max) || !TryFloat(args[3], out delta)) { Warn("min, max and delta must be numbers"); return; }
                if (!NumberOf(cvar, out cur)) { Warn(cvar.Cvar + " is not a number"); return; }
                var next = cur + delta;
                if (next > max + 0.0001f) next = min;
                else if (next < min - 0.0001f) next = max;
                cvar.TrySet(next.ToString("R", CultureInfo.InvariantCulture));
                Print(cvar.Cvar + " = " + cvar.ValueText);
            });
            Add("bind", "bind <key> \"<commands>\": runs the commands when you press the key in game", args =>
            {
                if (args.Length == 0) { Warn("bind <key> \"<commands>\""); return; }
                Key key;
                if (!Keys.TryParse(args[0], out key) || key == Key.None) { Warn("Unknown key \"" + args[0] + "\""); return; }
                if (args.Length == 1)
                {
                    string cmd;
                    Print(binds.TryGetValue(key, out cmd) ? BindLine(key, cmd) : "\"" + Keys.ConName(key) + "\" is not bound");
                    return;
                }
                binds[key] = Body(args, 1);
                BindsChanged();
                if (loadingBinds) return;
                if (key == DevConsole.ConsoleKey) Warn("That is also the console key, both will happen");
                else if (key == Menu.MenuKey) Warn("That is also the menu key, both will happen");
            });
            Add("unbind", "unbind <key>: removes a bind", args =>
            {
                Key key;
                if (args.Length == 0 || !Keys.TryParse(args[0], out key)) { Warn("unbind <key>"); return; }
                if (binds.Remove(key)) BindsChanged();
                else Print("\"" + Keys.ConName(key) + "\" is not bound");
            });
            Add("unbindall", "unbindall: removes every console bind (menu hotkeys stay)", args =>
            {
                binds.Clear();
                BindsChanged();
            });
            Add("binds", "binds: lists console binds", args =>
            {
                foreach (var pair in bindList) Print(BindLine(pair.Key, pair.Value));
                Print(bindList.Length + " binds");
            });
            Add("alias", "alias <name> \"<commands>\": makes a new command out of others, lasts until the game closes", args =>
            {
                if (args.Length == 0)
                {
                    foreach (var pair in aliases) Print("alias " + pair.Key + " " + Quoted(pair.Value));
                    Print(aliases.Count + " aliases");
                    return;
                }
                var name = args[0];
                if (args.Length == 1)
                {
                    string a;
                    if (aliases.TryGetValue(name, out a)) Print("alias " + name + " " + Quoted(a));
                    else Print("No alias \"" + name + "\"");
                    return;
                }
                if (name.Length == 0 || name.IndexOfAny(nameBreaks) >= 0) { Warn("Alias names can't have spaces, quotes or ;"); return; }
                if (commands.ContainsKey(name)) { Warn(name + " is already a command"); return; }
                if (Prefs.FindCvar(name) != null) { Warn(name + " is already a cvar"); return; }
                aliases[name] = Body(args, 1);
            });
            Add("exec", "exec <file>: runs MoreSledders/Config/<file>.cfg line by line", args =>
            {
                var file = SafeFile(args.Length > 0 ? args[0] : null);
                if (file == null) { Warn("exec <file>, a plain file name inside MoreSledders/Config"); return; }
                var path = ConfigPath(file);
                if (!File.Exists(path)) { Warn("No " + file + " in MoreSledders/Config"); return; }
                RunFile(path, true);
            });
            Add("writecfg", "writecfg [name]: saves binds and changed cvars to MoreSledders/Config/<name>.cfg, config.cfg by default", args =>
            {
                var file = SafeFile(args.Length > 0 ? args[0] : "config");
                if (file == null) { Warn("writecfg [name], a plain file name"); return; }
                if (file.Equals("binds.cfg", StringComparison.OrdinalIgnoreCase)) { Warn("binds.cfg is kept up to date already"); return; }
                if (file.Equals("spots.cfg", StringComparison.OrdinalIgnoreCase)) { Warn("Spots.cfg holds your saved spots, pick another name"); return; }
                var path = ConfigPath(file);
                foreach (var group in Prefs.All)
                    if ((Prefs.Sanitize(group.Name) + ".cfg").Equals(file, StringComparison.OrdinalIgnoreCase)) { Warn(file + " is a settings file, pick another name"); return; }
                try
                {
                    if (File.Exists(path) && IsSettings(File.ReadAllLines(path))) { Warn(file + " is a settings file, pick another name"); return; }
                }
                catch (Exception e)
                {
                    Warn("Could not read " + file + ": " + e.Message);
                    return;
                }
                var lines = new List<string> { "unbindall" };
                foreach (var pair in bindList) lines.Add(BindLine(pair.Key, pair.Value));
                foreach (var cvar in Prefs.Cvars())
                    if (!cvar.IsDefault) lines.Add(Prefs.CfgLine(cvar));
                try
                {
                    File.WriteAllLines(path, lines.ToArray());
                    Print("Wrote " + file + " (" + (lines.Count - 1) + " lines), load it with exec " + Path.GetFileNameWithoutExtension(file));
                }
                catch (Exception e)
                {
                    Warn("Could not write " + file + ": " + e.Message);
                }
            });
            Add("toggleconsole", "toggleconsole: opens or closes the console window", args => DevConsole.Toggle());
        }
    }
}
