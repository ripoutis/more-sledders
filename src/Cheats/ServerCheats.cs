using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace MoreSledders
{
    internal sealed class ServerCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Server"; } }
        public override int MenuOrder { get { return 7; } }

        private sealed class Rider
        {
            public ulong Id;
            public string Name;
            public object Info;
            public RemotePlayer Body;
        }

        private sealed class Track
        {
            public Vector3 Position;
            public float Time;
            public float Speed = -1f;
        }

        private sealed class LogLine
        {
            public string Time;
            public string Text;
        }

        private static readonly MethodInfo toPlayer = typeof(TeleportCheats).GetMethod("ToPlayer", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(RemotePlayer) }, null);
        private static readonly MethodInfo spectate = typeof(CameraCheats).GetMethod("Spectate", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(RemotePlayer) }, null);
        private static readonly MethodInfo onChat = typeof(ServerCheats).GetMethod("OnChat", BindingFlags.NonPublic | BindingFlags.Instance);

        private Pref<bool> logChat, logConsole, joinToasts;
        private readonly List<LogLine> log = new List<LogLine>();
        private readonly Dictionary<ulong, string> known = new Dictionary<ulong, string>();
        private readonly HashSet<ulong> kicked = new HashSet<ulong>();
        private readonly List<ulong> gone = new List<ulong>();
        private readonly Dictionary<ulong, Track> tracks = new Dictionary<ulong, Track>();
        private List<Action> pending = new List<Action>();
        private List<Action> running = new List<Action>();
        private bool wasInSession;
        private ulong? lastAdmin;
        private float nextPoll, nextSample, seedUntil, lastDrawn = -10f;
        private object pinged, hookedChat;
        private Delegate chatHandler;
        private ulong? open, confirmKick;
        private float confirmUntil;
        private int? hourWanted, maxWanted;
        private float hourAt, maxAt;
        private string message = "";
        private string password = "";
        private readonly List<Rider> shownRiders = new List<Rider>();
        private float ridersAt = -10f;
        private List<string> weathers = new List<string>();
        private string[] weatherOptions = { "Dynamic" };
        private float weathersAt = -10f;
        private readonly List<object> chatScratch = new List<object>();

        public override void OnLoad()
        {
            logChat = Prefs.Toggle("log_chat", true, "Put chat in the log");
            logConsole = Prefs.Toggle("log_console", false, "Copy the log to the console");
            joinToasts = Prefs.Toggle("join_toasts", false, "Toast when riders join or leave");

            ConCommands.Add("status", "status: server name, region, join code, admin and every rider with #id, platform and distance", a => Status());
            ConCommands.Add("kick", "kick <name|#id>: removes a rider from the session, they can't rejoin it. Admin only", a => KickCommand(a));
            ConCommands.Add("say", "say <text>: sends a chat line to everyone in the session, same as the game's chat box", a => SayCommand(a));
            ConCommands.Add("mute", "mute <name|#id>: hides a rider's chat for you and stops yours reaching them, run again to undo", a => MuteCommand(a));
            ConCommands.Add("sv_rules", "sv_rules: prints the session rules, time, weather, snow, fuel, collisions and your server's limits", a => Rules());
            ConCommands.Add("sv_time", "sv_time [0-23]: hour of day for everyone in the session. Admin only", a => TimeCommand(a));
            ConCommands.Add("sv_weather", "sv_weather [name|dynamic]: weather for everyone in the session, no name lists them. Admin only", a => WeatherCommand(a));
            ConCommands.Add("sv_snow", "sv_snow [name]: snow for everyone in the session, no name lists them. Admin only", a => SnowCommand(a));
            ConCommands.Add("sv_fuel", "sv_fuel [0|1]: fuel use for everyone in the session. Admin only", a => FuelCommand(a));
            ConCommands.Add("sv_password", "sv_password [text]: join password for your server, sv_password \"\" removes it. Host only", a => PasswordCommand(a));
            ConCommands.Add("maxplayers", "maxplayers [n]: most riders your server lets in. Host only", a => MaxCommand(a));
            ConCommands.Add("mp_freeride", "mp_freeride: ends any race and puts everyone back in free ride. Admin only", a => Later(Freeride));
            ConCommands.Add("mp_endrace", "mp_endrace: stops the race and goes to results, like the pause menu. Host only", a => Later(EndRace));
            ConCommands.Add("adminlog", "adminlog: prints the join, leave, kick and chat log", a =>
            {
                if (log.Count == 0) ConCommands.Print("The log is empty");
                foreach (var e in log) ConCommands.Print(e.Time + "  " + e.Text);
            });
        }

        public override void OnDisable()
        {
            Unhook();
            ReleasePing();
            pending.Clear();
            hourWanted = null;
            maxWanted = null;
            confirmKick = null;
        }

        public override void OnUnload()
        {
            Unhook();
            ReleasePing();
        }

        public override void OnUpdate()
        {
            var now = Time.unscaledTime;
            if (pending.Count > 0) Drain();
            if (now >= nextPoll)
            {
                nextPoll = now + 1f;
                Poll(now);
            }
            if (hourWanted != null && now - hourAt > 0.35f)
            {
                var h = hourWanted.Value;
                hourWanted = null;
                SetRule("the time to " + Clock(h), m => R.Set(m, "TimeOfDay", h));
            }
            if (maxWanted != null && now - maxAt > 0.35f)
            {
                var n = maxWanted.Value;
                maxWanted = null;
                SetMax(n);
            }
            var viewing = now - lastDrawn < 1f;
            if (!viewing && pinged != null) ReleasePing();
            if (viewing && now >= nextSample)
            {
                nextSample = now + 0.25f;
                Sample(now);
            }
        }

        private void Later(Action action)
        {
            if (!Enabled)
            {
                ConCommands.Warn("The Server tab is turned off");
                return;
            }
            pending.Add(action);
        }

        private void Drain()
        {
            var swap = running;
            running = pending;
            pending = swap;
            foreach (var action in running)
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Fail("That didn't go through: " + (e.InnerException ?? e).Message);
                }
            }
            running.Clear();
        }

        private void Fail(string text)
        {
            Toasts.Show(text, Toasts.Kind.Error);
            Log.Warn(text);
        }

        private void Add(string text)
        {
            log.Add(new LogLine { Time = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), Text = text });
            if (log.Count > 80) log.RemoveAt(0);
            if (logConsole.Value) Log.Info(text);
        }

        private void Poll(float now)
        {
            var inSession = ServerNet.InSession;
            if (inSession != wasInSession)
            {
                wasInSession = inSession;
                known.Clear();
                kicked.Clear();
                tracks.Clear();
                lastAdmin = null;
                open = null;
                hourWanted = null;
                maxWanted = null;
                confirmKick = null;
                if (inSession)
                {
                    seedUntil = now + 2.5f;
                    Add("Joined " + (ServerNet.ServerName ?? "a session"));
                }
                else Add("Left the session");
            }
            HookChat();
            if (!inSession) return;

            var table = ServerNet.Table;
            if (table != null)
            {
                var seeding = now < seedUntil;
                var en = table.GetEnumerator();
                while (en.MoveNext())
                {
                    if (!(en.Key is ulong id) || known.ContainsKey(id)) continue;
                    var name = ServerNet.Nick(en.Value);
                    if (name.Length == 0) name = "#" + id;
                    known[id] = name;
                    if (seeding) Add(name + " is here");
                    else
                    {
                        Add(name + " joined");
                        if (joinToasts.Value) Toasts.Show(name + " joined");
                    }
                }
                gone.Clear();
                foreach (var id in known.Keys)
                    if (!table.Contains(id)) gone.Add(id);
                foreach (var id in gone)
                {
                    var name = known[id];
                    Add(name + (kicked.Remove(id) ? " was kicked" : " left"));
                    if (joinToasts.Value) Toasts.Show(name + " left");
                    known.Remove(id);
                    tracks.Remove(id);
                    if (open == id) open = null;
                }
            }

            var admin = ServerNet.AdminId;
            if (admin != lastAdmin)
            {
                lastAdmin = admin;
                if (admin != null) Add(admin == ServerNet.LocalId ? "You are admin" : ServerNet.NameOf(admin.Value) + " is admin");
            }
        }

        private void HookChat()
        {
            var chat = ServerNet.Chat;
            if (ReferenceEquals(chat, hookedChat)) return;
            Unhook();
            hookedChat = chat;
            var field = chat == null || onChat == null ? null : R.Member(chat.GetType(), "OnChatMessage") as FieldInfo;
            if (field == null) return;
            try
            {
                chatHandler = Delegate.CreateDelegate(field.FieldType, this, onChat);
            }
            catch (ArgumentException e)
            {
                Log.Warn("Chat log is off, the game's chat event changed: " + e.Message);
                return;
            }
            field.SetValue(chat, Delegate.Combine(field.GetValue(chat) as Delegate, chatHandler));
        }

        private void Unhook()
        {
            if (chatHandler != null && R.Alive(hookedChat))
            {
                var field = R.Member(hookedChat.GetType(), "OnChatMessage") as FieldInfo;
                if (field != null) field.SetValue(hookedChat, Delegate.Remove(field.GetValue(hookedChat) as Delegate, chatHandler));
            }
            hookedChat = null;
            chatHandler = null;
        }

        private void OnChat(object line)
        {
            if (!logChat.Value) return;
            var nick = ServerNet.LineNick(line);
            Add((nick.Length == 0 ? "?" : nick) + ": " + ServerNet.LineText(line));
        }

        private void TouchPing()
        {
            var c = ServerNet.Client;
            if (c == null || ReferenceEquals(c, pinged)) return;
            ReleasePing();
            ServerNet.PingUsers(c, 1);
            pinged = c;
        }

        private void ReleasePing()
        {
            if (pinged != null) ServerNet.PingUsers(pinged, -1);
            pinged = null;
        }

        private void Sample(float now)
        {
            foreach (var p in Game.Players)
            {
                Vector3 pos;
                Quaternion rot;
                if (!Game.LivePose(p, out pos, out rot)) continue;
                Track t;
                if (!tracks.TryGetValue(p.ClientId, out t))
                {
                    tracks[p.ClientId] = new Track { Position = pos, Time = now };
                    continue;
                }
                var dt = now - t.Time;
                if (dt > 1.5f) t.Speed = -1f;
                else if (dt > 0.01f)
                {
                    var raw = Vector3.Distance(pos, t.Position) / dt;
                    t.Speed = t.Speed < 0f ? raw : Mathf.Lerp(t.Speed, raw, 0.5f);
                }
                t.Position = pos;
                t.Time = now;
            }
        }

        private static T Mod<T>() where T : SleddersMod
        {
            foreach (var e in ModLoader.Entries)
                if (e.Mod is T m && m.Enabled) return m;
            return null;
        }

        private List<Rider> Riders()
        {
            var list = new List<Rider>();
            var table = ServerNet.Table;
            if (table == null) return list;
            var bodies = Game.Players;
            var en = table.GetEnumerator();
            while (en.MoveNext())
            {
                if (!(en.Key is ulong id)) continue;
                var r = new Rider { Id = id, Info = en.Value, Name = ServerNet.Nick(en.Value) };
                foreach (var b in bodies)
                    if (b.ClientId == id)
                    {
                        r.Body = b;
                        break;
                    }
                if (r.Name.Length == 0) r.Name = r.Body != null ? r.Body.Name : "#" + id;
                list.Add(r);
            }
            list.Sort((a, b) =>
            {
                if (a.Body != null && b.Body != null) return a.Body.Distance.CompareTo(b.Body.Distance);
                if (a.Body != null) return -1;
                if (b.Body != null) return 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private bool Find(string[] args, out Rider found)
        {
            found = null;
            var query = string.Join(" ", args).Trim().Trim('"');
            if (query.Length == 0) return false;
            var riders = Riders();
            if (query.StartsWith("#"))
            {
                ulong id;
                if (ulong.TryParse(query.Substring(1), out id)) found = riders.FirstOrDefault(r => r.Id == id);
                if (found == null) ConCommands.Warn("No rider with id " + query + ", see status");
                return found != null;
            }
            found = riders.FirstOrDefault(r => string.Equals(r.Name, query, StringComparison.OrdinalIgnoreCase));
            if (found != null) return true;
            var hits = riders.Where(r => r.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (hits.Count == 1)
            {
                found = hits[0];
                return true;
            }
            if (hits.Count == 0) ConCommands.Warn("Nobody called \"" + query + "\" is here, see status");
            else ConCommands.Warn("\"" + query + "\" fits " + string.Join(", ", hits.Select(h => h.Name + " #" + h.Id).ToArray()) + ". Use the #id");
            return false;
        }

        private static string Clock(float hour)
        {
            var h = Mathf.FloorToInt(hour);
            var m = Mathf.FloorToInt((hour - h) * 60f);
            return (h % 24).ToString("00") + ":" + m.ToString("00");
        }

        private static string AdminText()
        {
            var admin = ServerNet.AdminId;
            if (admin == null) return "nobody";
            return admin == ServerNet.LocalId ? "you" : ServerNet.NameOf(admin.Value);
        }

        private static string RiderCount()
        {
            var table = ServerNet.Table;
            var count = (table == null ? 0 : table.Count) + 1;
            var max = ServerNet.Hosting ? ServerNet.MaxRiders : 0;
            return max > 0 ? count + " of " + max : count.ToString();
        }

        private static string GameText()
        {
            var state = ServerNet.State;
            if (state == null) return "unknown";
            var stage = state == "Freeride" ? null : ServerNet.Stage;
            return ServerNet.StateText(state) + (stage == null ? "" : ", " + stage);
        }

        private string Subtitle(Rider r)
        {
            var parts = new List<string>();
            if (r.Body == null) parts.Add("no sled out");
            else
            {
                if (Game.HasSled) parts.Add(Game.Distance(r.Body.Distance) + " " + Game.Heading(Game.Position, r.Body.Position));
                Track t;
                if (tracks.TryGetValue(r.Id, out t) && t.Speed >= 0f) parts.Add(Mathf.RoundToInt(t.Speed * 3.6f) + " km/h");
            }
            var platform = ServerNet.Platform(r.Info);
            if (platform.Length > 0) parts.Add(platform);
            parts.Add("#" + r.Id);
            return string.Join("  ·  ", parts.ToArray());
        }

        private void Teleport(Rider r)
        {
            var mod = Mod<TeleportCheats>();
            if (mod == null || toPlayer == null || r.Body == null) return;
            toPlayer.Invoke(mod, new object[] { r.Body });
        }

        private void Watch(Rider r)
        {
            var mod = Mod<CameraCheats>();
            if (mod == null || spectate == null || r.Body == null) return;
            spectate.Invoke(mod, new object[] { r.Body });
        }

        private void Mark(Rider r)
        {
            Vector3 pos;
            Quaternion rot;
            if (r.Body == null) return;
            if (!Game.LivePose(r.Body, out pos, out rot)) pos = r.Body.Position;
            if (ServerNet.Mark(pos)) Toasts.Show("Marked " + r.Name + " on your map", Toasts.Kind.Good);
            else Fail("The map isn't loaded");
        }

        private void Mute(ulong id, string name)
        {
            if (!ServerNet.ToggleMute(id))
            {
                Fail("The game's chat isn't loaded");
                return;
            }
            var muted = ServerNet.IsMuted(id);
            Add("You " + (muted ? "muted " : "unmuted ") + name);
            Toasts.Show((muted ? "Muted " : "Unmuted ") + name);
        }

        private void Kick(ulong id, string name)
        {
            if (!ServerNet.IsAdmin)
            {
                Fail("Only the admin can kick, that's " + AdminText());
                return;
            }
            if (!ServerNet.Kick(id))
            {
                Fail("Could not reach the game's network to kick " + name);
                return;
            }
            kicked.Add(id);
            Add("You kicked " + name);
            Toasts.Show("Kicked " + name, Toasts.Kind.Good);
        }

        private void Say(string text)
        {
            if (text.Length > 200) text = text.Substring(0, 200);
            var error = ServerNet.Say(text);
            if (error != null) Fail(error);
        }

        private void Freeride()
        {
            if (!ServerNet.IsAdmin)
            {
                Fail("Only the admin can end races, that's " + AdminText());
                return;
            }
            if (!ServerNet.Freeride())
            {
                Fail("Could not reach the game's network");
                return;
            }
            Add("You sent everyone back to free ride");
        }

        private void EndRace()
        {
            if (!ServerNet.Hosting)
            {
                Fail("Only works on a server you host");
                return;
            }
            if (!ServerNet.EndRace())
            {
                Fail("No race to end");
                return;
            }
            Add("You ended the race");
        }

        private void SetRule(string what, Action<object> change)
        {
            Later(() =>
            {
                if (!ServerNet.IsAdmin)
                {
                    Fail("Only the admin can change the rules, that's " + AdminText());
                    return;
                }
                var env = ServerNet.Env;
                if (env == null)
                {
                    Fail("No rules loaded yet");
                    return;
                }
                var copy = ServerNet.CopyEnv(env);
                change(copy);
                if (!ServerNet.ApplyEnv(copy))
                {
                    Fail("The game's options call is missing, nothing changed");
                    return;
                }
                Add("You set " + what);
            });
        }

        private void SetMax(int n)
        {
            if (!ServerNet.Hosting)
            {
                Fail("Only works on a server you host");
                return;
            }
            var cap = ServerNet.MaxCap;
            if (cap < 2) cap = Mathf.Max(2, ServerNet.MaxRiders);
            n = Mathf.Clamp(n, 2, cap);
            if (!ServerNet.SetMaxRiders(n))
            {
                Fail("Could not change your server's settings");
                return;
            }
            Add("You set max riders to " + n);
        }

        private bool SetPassword(string text)
        {
            if (!ServerNet.Hosting)
            {
                Fail("Only works on a server you host");
                return false;
            }
            if (Encoding.UTF8.GetByteCount(text) > 29)
            {
                Fail("Too long, the game takes up to 29 letters");
                return false;
            }
            if (!ServerNet.SetPassword(text))
            {
                Fail("Could not change your server's settings");
                return false;
            }
            Add(text.Length == 0 ? "You removed the password" : "You set a password");
            return true;
        }

        private static string WeatherText(object env, List<string> names)
        {
            var raw = R.Get(env, "Weather") as string;
            return raw != null && names.Contains(raw) ? Label(raw) : "Dynamic";
        }

        private List<string> Weathers()
        {
            var now = Time.unscaledTime;
            if (now - weathersAt < 2f) return weathers;
            weathersAt = now;
            weathers = ServerNet.WeatherNames();
            weatherOptions = new[] { "Dynamic" }.Concat(weathers.Select(Label)).ToArray();
            return weathers;
        }

        private List<Rider> ShownRiders()
        {
            var now = Time.unscaledTime;
            if (now - ridersAt < 0.25f) return shownRiders;
            ridersAt = now;
            shownRiders.Clear();
            shownRiders.AddRange(Riders());
            return shownRiders;
        }

        private static string Label(string raw)
        {
            var s = MapAccess.Pretty(raw);
            return string.IsNullOrEmpty(s) ? s : s.Substring(0, 1) + s.Substring(1).ToLowerInvariant();
        }

        private static Type SnowType(object env)
        {
            var f = env.GetType().GetField("SnowCondition");
            return f == null ? null : f.FieldType;
        }

        public override void OnMenu(Page p)
        {
            lastDrawn = Time.unscaledTime;
            var inSession = ServerNet.InSession;
            var admin = ServerNet.IsAdmin;
            var hosting = ServerNet.Hosting;
            if (inSession) TouchPing();

            p.Section("Session", !inSession ? "offline" : hosting ? "you host" : admin ? "you are admin" : "rider");
            if (!inSession)
            {
                p.Note("Host or join an online session and the riders, rules and chat show up here.");
            }
            else
            {
                var name = ServerNet.ServerName;
                if (name != null) p.Stat("Server", name);
                var region = ServerNet.Region;
                if (region != null) p.Stat("Region", region);
                var code = ServerNet.JoinCode;
                if (code != null)
                {
                    p.Stat("Join code", code);
                    if (p.Button("Copy join code"))
                    {
                        GUIUtility.systemCopyBuffer = code;
                        Toasts.Show("Join code copied");
                    }
                }
                p.Stat("Riders", RiderCount());
                p.Stat("Admin", AdminText());
                var ping = ServerNet.Ping;
                p.Stat("Ping", ping == null ? "measuring" : ping + " ms", ping > 150);
                p.Stat("Game", GameText());
                var collisions = ServerNet.Collisions;
                if (collisions != null) p.Stat("Rider collisions", collisions.Value ? "on" : "off");

                DrawRiders(p, admin);
                DrawRules(p, admin);
                DrawRace(p, admin, hosting);
                if (hosting) DrawHost(p);
                DrawChat(p);
            }
            DrawLog(p);
        }

        private void DrawRiders(Page p, bool admin)
        {
            var riders = ShownRiders();
            p.Section("Riders", riders.Count == 0 ? "just you" : riders.Count == 1 ? "1 other" : riders.Count + " others");
            if (riders.Count == 0)
            {
                p.Note("Nobody else is in the session yet.");
                return;
            }
            var adminId = ServerNet.AdminId;
            var canGo = toPlayer != null && Game.HasSled && Mod<TeleportCheats>() != null;
            foreach (var r in riders)
            {
                var muted = ServerNet.IsMuted(r.Id);
                var title = r.Name + (adminId == r.Id ? "  ·  admin" : "") + (muted ? "  ·  muted" : "");
                var expanded = open == r.Id;
                var go = canGo && r.Body != null;
                var act = go ? p.Item(title, Subtitle(r), "Go", expanded ? "Less" : "More") : p.Item(title, Subtitle(r), expanded ? "Less" : "More");
                if (go && act == 0) Teleport(r);
                if (act == (go ? 1 : 0)) open = expanded ? (ulong?)null : r.Id;
                if (open == r.Id) DrawActions(p, r, admin, muted);
            }
        }

        private void DrawActions(Page p, Rider r, bool admin, bool muted)
        {
            var labels = new List<string>();
            var hints = new List<string>();
            var ids = new List<int>();
            if (spectate != null && r.Body != null && Mod<CameraCheats>() != null)
            {
                labels.Add("Watch");
                hints.Add("Camera follows them, the Camera tab brings it back");
                ids.Add(0);
            }
            if (ServerNet.Chat != null)
            {
                labels.Add(muted ? "Unmute chat" : "Mute chat");
                hints.Add("Hides their chat for you and stops yours reaching them");
                ids.Add(1);
            }
            if (r.Body != null)
            {
                labels.Add("Mark on map");
                hints.Add("A marker where they are now. Only you see this");
                ids.Add(2);
            }
            var now = Time.unscaledTime;
            if (admin)
            {
                var confirm = confirmKick == r.Id && now < confirmUntil;
                labels.Add(confirm ? "Press again to kick" : "Kick");
                hints.Add("Removes them from the session. They can't rejoin it");
                ids.Add(3);
            }
            var pick = labels.Count == 0 ? -1 : p.ButtonGrid(2, labels.ToArray(), hints.ToArray());
            if (!admin) p.Note("Only the admin can kick. The admin is " + AdminText() + ".");
            if (pick < 0) return;
            var id = r.Id;
            var name = r.Name;
            switch (ids[pick])
            {
                case 0: Watch(r); break;
                case 1: Later(() => Mute(id, name)); break;
                case 2: Mark(r); break;
                case 3:
                    if (confirmKick == id && now < confirmUntil)
                    {
                        confirmKick = null;
                        Later(() => Kick(id, name));
                    }
                    else
                    {
                        confirmKick = id;
                        confirmUntil = now + 3f;
                    }
                    break;
            }
        }

        private void DrawRules(Page p, bool admin)
        {
            p.Section("Rules", admin ? "for everyone" : "set by the admin");
            var env = ServerNet.Env;
            if (!admin || env == null)
            {
                var hour = ServerNet.LiveHour;
                if (hour != null) p.Stat("Time of day", Clock(hour.Value));
                var snow = ServerNet.LiveSnow;
                if (snow != null) p.Stat("Snow", Label(snow));
                p.Note(admin ? "The game's options aren't loaded yet." : "Only the admin can change these. The World tab sets time and weather just for you.");
                return;
            }

            var current = hourWanted ?? R.Get<int>(env, "TimeOfDay");
            var picked = Mathf.RoundToInt(p.Slider("Time of day", current, 0f, 23f, "00", float.NaN, "Sets the clock for everyone", ":00"));
            if (picked != current)
            {
                hourWanted = picked;
                hourAt = Time.unscaledTime;
            }

            var ticking = R.Get<bool>(env, "TimeOfDayAutoAdvance");
            if (p.Toggle("Clock runs", ticking, "Off holds the time of day where it is") != ticking)
                SetRule(ticking ? "the clock to stop" : "the clock to run", m => R.Set(m, "TimeOfDayAutoAdvance", !ticking));

            var names = Weathers();
            var options = weatherOptions;
            var shown = WeatherText(env, names);
            var weather = p.Choice("Weather", shown, options, "Dynamic lets the forecast change on its own");
            if (weather != shown)
            {
                var index = Array.IndexOf(options, weather);
                var raw = index <= 0 ? "" : names[index - 1];
                SetRule("the weather to " + weather, m => R.Set(m, "Weather", raw));
            }

            var snowType = SnowType(env);
            var snowNow = R.Get(env, "SnowCondition");
            if (snowType != null && snowNow != null)
            {
                var raws = Enum.GetNames(snowType);
                var labels = raws.Select(Label).ToArray();
                var now = Label(snowNow.ToString());
                var snow = p.Choice("Snow", now, labels, "How hard the snow is for everyone");
                if (snow != now)
                {
                    var value = Enum.Parse(snowType, raws[Array.IndexOf(labels, snow)]);
                    SetRule("the snow to " + snow, m => R.Set(m, "SnowCondition", value));
                }
            }

            var fuel = R.Get<bool>(env, "FuelUsageEnabled");
            if (p.Toggle("Fuel use", fuel, "Off means nobody runs out") != fuel)
                SetRule("fuel use " + (fuel ? "off" : "on"), m => R.Set(m, "FuelUsageEnabled", !fuel));

            p.Note("Changes reach every rider right away and last until the session ends. Riders who turned off following the host's time and weather keep their own.");
        }

        private void DrawRace(Page p, bool admin, bool hosting)
        {
            var state = ServerNet.State;
            if (state == null || state == "Freeride") return;
            p.Section("Race", GameText().ToLowerInvariant());
            if (!admin)
            {
                p.Note("Only the admin can stop races.");
                return;
            }
            var labels = hosting ? new[] { "Back to free ride", "End the race" } : new[] { "Back to free ride" };
            var hints = hosting ? new[] { "Drops the race and puts everyone in free ride", "Goes to results, like the pause menu" } : new[] { "Drops the race and puts everyone in free ride" };
            var pick = p.ButtonGrid(2, labels, hints);
            if (pick == 0) Later(Freeride);
            if (pick == 1) Later(EndRace);
        }

        private void DrawHost(Page p)
        {
            p.Section("Your server", "affects new joins only");
            var max = ServerNet.MaxRiders;
            var cap = Mathf.Max(ServerNet.MaxCap, max);
            if (max > 0 && cap > 2)
            {
                var shown = maxWanted ?? max;
                var picked = Mathf.RoundToInt(p.Slider("Max riders", shown, 2f, cap, "0", float.NaN, "Nobody already in gets removed"));
                if (picked != shown)
                {
                    maxWanted = picked;
                    maxAt = Time.unscaledTime;
                }
            }
            var locked = ServerNet.Password.Length > 0;
            p.Stat("Password", locked ? "set" : "none");
            password = p.TextField("New password", password, "up to 29 letters");
            var act = locked ? p.Buttons("Set password", "Remove password") : p.Buttons("Set password");
            if (act == 0)
            {
                var text = password.Trim();
                if (text.Length == 0) Fail("Type a password first");
                else if (SetPassword(text)) password = "";
            }
            if (act == 1) SetPassword("");
            var count = ServerNet.KickedCount;
            p.Stat("Kicked this session", count.ToString());
            if (count > 0 && p.Button("Let kicked riders back in", ButtonKind.Normal, "Clears the kick list, they can join again"))
            {
                if (ServerNet.ClearKicked()) Add("You let kicked riders back in");
            }
        }

        private void DrawChat(Page p)
        {
            p.Section("Chat");
            if (ServerNet.Chat == null)
            {
                p.Note("The game's chat isn't loaded.");
                return;
            }
            message = p.TextField("Message", message, "say something");
            if (p.Button("Send to everyone", ButtonKind.Primary))
            {
                var text = message.Trim();
                if (text.Length == 0) Fail("Type a message first");
                else
                {
                    Later(() => Say(text));
                    message = "";
                }
            }
            if (p.Searching) return;
            var lines = ServerNet.ChatLines;
            if (lines == null) return;
            var recent = chatScratch;
            recent.Clear();
            foreach (var line in lines) recent.Add(line);
            if (recent.Count == 0)
            {
                p.Note("No chat yet.");
                return;
            }
            var shown = Math.Min(recent.Count, 8);
            var row = Draw.S(22);
            var r = p.Custom(shown * 22f);
            for (int i = 0; i < shown; i++)
            {
                var line = recent[recent.Count - shown + i];
                var nick = ServerNet.LineNick(line) + ":";
                var y = r.y + row * i;
                var nw = Draw.Width(nick, 14, true) + Draw.S(8);
                Draw.Text(new Rect(r.x, y, nw, row), nick, 14, Theme.Muted, Anchor.Left, true);
                Draw.Text(new Rect(r.x + nw, y, r.width - nw, row), ServerNet.LineText(line), 14, Theme.Text);
            }
        }

        private void DrawLog(Page p)
        {
            p.Section("Log", log.Count == 0 ? "empty" : null);
            if (log.Count == 0) p.Note("Joins, leaves, admin changes, kicks and chat land here while the game runs. Only you see this.");
            else if (!p.Searching)
            {
                var shown = Math.Min(log.Count, 14);
                var row = Draw.S(21);
                var r = p.Custom(shown * 21f);
                var tw = Draw.Width("00:00:00", 14) + Draw.S(12);
                for (int i = 0; i < shown; i++)
                {
                    var e = log[log.Count - shown + i];
                    var y = r.y + row * i;
                    Draw.Text(new Rect(r.x, y, tw, row), e.Time, 14, Theme.Faint);
                    Draw.Text(new Rect(r.x + tw, y, r.width - tw, row), e.Text, 14, Theme.Text);
                }
                if (p.Button("Clear log", ButtonKind.Quiet)) log.Clear();
            }
            p.Toggle(logChat);
            p.Toggle(logConsole);
            p.Toggle(joinToasts);
        }

        private void Status()
        {
            if (!ServerNet.InSession)
            {
                ConCommands.Print("Not in an online session");
                return;
            }
            ConCommands.Print("hostname: " + (ServerNet.ServerName ?? "unknown"));
            if (ServerNet.Region != null) ConCommands.Print("region  : " + ServerNet.Region);
            if (ServerNet.JoinCode != null) ConCommands.Print("code    : " + ServerNet.JoinCode);
            ConCommands.Print("players : " + RiderCount());
            ConCommands.Print("admin   : " + AdminText());
            ConCommands.Print("game    : " + GameText());
            var ping = ServerNet.Ping;
            if (ping != null) ConCommands.Print("ping    : " + ping + " ms");
            ConCommands.Print("# id    name                      platform     distance");
            var local = ServerNet.LocalId;
            if (local != null) ConCommands.Print(Row(local.Value, ServerNet.LocalNick, ServerNet.Platform(ServerNet.LocalInfo), "you"));
            foreach (var r in Riders())
            {
                var where = r.Body == null ? "no sled" : Game.HasSled ? Game.Distance(r.Body.Distance) : "";
                ConCommands.Print(Row(r.Id, r.Name, ServerNet.Platform(r.Info), where));
            }
        }

        private static string Row(ulong id, string name, string platform, string where)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0,4}  {1,-25} {2,-12} {3}", id, "\"" + name + "\"", platform, where);
        }

        private void Rules()
        {
            if (!ServerNet.InSession)
            {
                ConCommands.Print("Not in an online session");
                return;
            }
            var env = ServerNet.IsAdmin ? ServerNet.Env : null;
            if (env != null)
            {
                ConCommands.Print("time       : " + Clock(R.Get<int>(env, "TimeOfDay")) + (R.Get<bool>(env, "TimeOfDayAutoAdvance") ? ", clock runs" : ", clock stopped"));
                ConCommands.Print("weather    : " + WeatherText(env, ServerNet.WeatherNames()));
                var snow = R.Get(env, "SnowCondition");
                if (snow != null) ConCommands.Print("snow       : " + Label(snow.ToString()));
                ConCommands.Print("fuel use   : " + (R.Get<bool>(env, "FuelUsageEnabled") ? "on" : "off"));
            }
            else
            {
                var hour = ServerNet.LiveHour;
                if (hour != null) ConCommands.Print("time       : " + Clock(hour.Value));
                var snow = ServerNet.LiveSnow;
                if (snow != null) ConCommands.Print("snow       : " + Label(snow));
            }
            var collisions = ServerNet.Collisions;
            if (collisions != null) ConCommands.Print("collisions : " + (collisions.Value ? "on" : "off"));
            ConCommands.Print("game       : " + GameText());
            if (ServerNet.Hosting)
            {
                ConCommands.Print("maxplayers : " + ServerNet.MaxRiders + " (cap " + ServerNet.MaxCap + ")");
                ConCommands.Print("password   : " + (ServerNet.Password.Length > 0 ? "set" : "none"));
                ConCommands.Print("kicked     : " + ServerNet.KickedCount);
            }
            if (!ServerNet.IsAdmin) ConCommands.Print("Only the admin can change these, the admin is " + AdminText());
        }

        private void KickCommand(string[] a)
        {
            if (a.Length == 0)
            {
                ConCommands.Warn("kick <name|#id>");
                return;
            }
            if (!ServerNet.IsAdmin)
            {
                ConCommands.Warn("Only the admin can kick, the admin is " + AdminText());
                return;
            }
            Rider r;
            if (!Find(a, out r)) return;
            var id = r.Id;
            var name = r.Name;
            Later(() => Kick(id, name));
        }

        private void SayCommand(string[] a)
        {
            var text = string.Join(" ", a).Trim();
            if (text.Length == 0)
            {
                ConCommands.Warn("say <text>");
                return;
            }
            Later(() => Say(text));
        }

        private void MuteCommand(string[] a)
        {
            if (a.Length == 0)
            {
                ConCommands.Warn("mute <name|#id>");
                return;
            }
            Rider r;
            if (!Find(a, out r)) return;
            var id = r.Id;
            var name = r.Name;
            Later(() => Mute(id, name));
        }

        private void TimeCommand(string[] a)
        {
            var env = ServerNet.Env;
            if (a.Length == 0)
            {
                ConCommands.Print("sv_time = " + (env == null ? "unknown" : R.Get<int>(env, "TimeOfDay").ToString()));
                return;
            }
            float h;
            if (!ConCommands.TryFloat(a[0], out h))
            {
                ConCommands.Warn("sv_time <0-23>");
                return;
            }
            var hour = Mathf.Clamp(Mathf.RoundToInt(h), 0, 23);
            SetRule("the time to " + Clock(hour), m => R.Set(m, "TimeOfDay", hour));
        }

        private void WeatherCommand(string[] a)
        {
            var names = ServerNet.WeatherNames();
            var list = "dynamic" + (names.Count > 0 ? ", " + string.Join(", ", names.ToArray()) : "");
            if (a.Length == 0)
            {
                var env = ServerNet.Env;
                ConCommands.Print("sv_weather = " + (env == null ? "unknown" : WeatherText(env, names)) + ". Options: " + list);
                return;
            }
            var want = string.Join(" ", a).Trim();
            string raw;
            if (want.Equals("dynamic", StringComparison.OrdinalIgnoreCase)) raw = "";
            else raw = names.FirstOrDefault(n => n.Equals(want, StringComparison.OrdinalIgnoreCase) || Label(n).Equals(want, StringComparison.OrdinalIgnoreCase))
                ?? names.FirstOrDefault(n => n.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
            if (raw == null)
            {
                ConCommands.Warn("No weather called \"" + want + "\". Options: " + list);
                return;
            }
            SetRule("the weather to " + (raw.Length == 0 ? "Dynamic" : Label(raw)), m => R.Set(m, "Weather", raw));
        }

        private void SnowCommand(string[] a)
        {
            var env = ServerNet.Env;
            var type = env == null ? null : SnowType(env);
            if (type == null)
            {
                ConCommands.Warn("No rules loaded yet");
                return;
            }
            var raws = Enum.GetNames(type);
            if (a.Length == 0)
            {
                ConCommands.Print("sv_snow = " + R.Get(env, "SnowCondition") + ". Options: " + string.Join(", ", raws));
                return;
            }
            var want = string.Join(" ", a).Trim();
            var raw = raws.FirstOrDefault(n => n.Equals(want, StringComparison.OrdinalIgnoreCase) || Label(n).Equals(want, StringComparison.OrdinalIgnoreCase))
                ?? raws.FirstOrDefault(n => n.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
            if (raw == null)
            {
                ConCommands.Warn("No snow called \"" + want + "\". Options: " + string.Join(", ", raws));
                return;
            }
            var value = Enum.Parse(type, raw);
            SetRule("the snow to " + Label(raw), m => R.Set(m, "SnowCondition", value));
        }

        private void FuelCommand(string[] a)
        {
            var env = ServerNet.Env;
            if (a.Length == 0)
            {
                ConCommands.Print("sv_fuel = " + (env == null ? "unknown" : R.Get<bool>(env, "FuelUsageEnabled") ? "1" : "0"));
                return;
            }
            var on = a[0] == "1" || a[0].Equals("on", StringComparison.OrdinalIgnoreCase) || a[0].Equals("true", StringComparison.OrdinalIgnoreCase);
            SetRule("fuel use " + (on ? "on" : "off"), m => R.Set(m, "FuelUsageEnabled", on));
        }

        private void PasswordCommand(string[] a)
        {
            if (a.Length == 0)
            {
                ConCommands.Print("sv_password is " + (!ServerNet.Hosting ? "only for servers you host" : ServerNet.Password.Length > 0 ? "set" : "not set"));
                return;
            }
            var text = string.Join(" ", a).Trim();
            Later(() => SetPassword(text));
        }

        private void MaxCommand(string[] a)
        {
            if (a.Length == 0)
            {
                ConCommands.Print(ServerNet.Hosting ? "maxplayers = " + ServerNet.MaxRiders + " (cap " + ServerNet.MaxCap + ")" : "maxplayers is only for servers you host");
                return;
            }
            float n;
            if (!ConCommands.TryFloat(a[0], out n))
            {
                ConCommands.Warn("maxplayers <number>");
                return;
            }
            var count = Mathf.RoundToInt(n);
            Later(() => SetMax(count));
        }
    }
}
