using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace MoreSledders
{
    internal static class ServerNet
    {
        private static MethodInfo writeMessage;
        private static FieldInfo envManager, envModel;

        internal static object Client { get { return Live(R.Instance("NetClient")); } }
        internal static object Server { get { return InSession ? Live(R.Instance("NetServer")) : null; } }
        internal static object Chat { get { return Live(R.Instance("ChatController")); } }
        internal static object Gameplay { get { return Live(R.Instance("NetClientGameplayController")); } }

        private static object Live(object o)
        {
            return R.Alive(o) ? o : null;
        }

        private static bool Flag(string name)
        {
            var type = R.T("NetClient");
            return type != null && R.GetStatic(type, name) is bool b && b;
        }

        internal static bool InSession { get { return Client != null && Flag("IsMultiplayer"); } }
        internal static bool IsAdmin { get { return InSession && Flag("IsAdmin"); } }
        internal static bool Hosting { get { return Server != null; } }

        internal static ulong? LocalId { get { return R.Get(Client, "LocalClientId") is ulong id ? id : (ulong?)null; } }
        internal static ulong? AdminId { get { return R.Get(Client, "AdminClientId") is ulong id ? id : (ulong?)null; } }

        internal static IDictionary Table { get { return R.Get(Client, "players") as IDictionary; } }

        internal static string Nick(object info)
        {
            return R.Get(info, "NIBABNKPEKH") as string ?? "";
        }

        internal static object LocalInfo { get { return R.Get(Client, "LocalPlayer"); } }
        internal static string LocalNick { get { return Nick(LocalInfo); } }

        internal static string Platform(object info)
        {
            var raw = R.Get(info, "OAFNDMNIPBM");
            switch (raw == null ? "" : raw.ToString())
            {
                case "XBox": return "Xbox";
                case "PS": return "PlayStation";
                case "Steam": return "Steam";
                default: return "";
            }
        }

        internal static string NameOf(ulong id)
        {
            if (LocalId == id) return LocalNick;
            var table = Table;
            return table != null && table.Contains(id) ? Nick(table[id]) : "#" + id;
        }

        private static string Info(string field)
        {
            var s = R.Get(R.Get(Client, "ClientGameModelInfo"), field) as string;
            return string.IsNullOrEmpty(s) ? null : s;
        }

        internal static string JoinCode { get { return Info("FEHHAPKMEEE"); } }
        internal static string ServerName { get { return Info("ICLEFDPKJGM"); } }
        internal static string Region { get { return Info("JNLCGJFOPKB"); } }

        internal static int? Ping
        {
            get
            {
                var c = Client;
                if (!(R.Get(c, "PingEnabled") is int on) || on <= 0) return null;
                return R.Get(c, "PingMs") is int ms ? ms : (int?)null;
            }
        }

        internal static void PingUsers(object client, int delta)
        {
            if (!R.Alive(client) || !(R.Get(client, "PingEnabled") is int now)) return;
            if (delta < 0 && now <= 0) return;
            R.Call(client, "set_PingEnabled", new[] { typeof(int) }, now + delta);
        }

        private static void Put(object box, string field, object value)
        {
            box.GetType().GetField(field, R.All).SetValue(box, value);
        }

        private static bool Send(string messageType, byte id, Action<object> fill, string pipeline)
        {
            var net = R.Get(Client, "netInterface");
            var type = R.T(messageType);
            var pipes = R.T("BIMHPJPECDH");
            var ext = R.T("MHGPLJPOELA");
            if (net == null || type == null || pipes == null || ext == null) return false;
            var open = R.Method(net.GetType(), "MDNBFANMMHH", Type.EmptyTypes);
            if (open == null) return false;
            var send = R.Method(net.GetType(), "FGFICFGOCDL", pipes, open.ReturnType);
            if (writeMessage == null)
                writeMessage = ext.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "JILGKJMCOLD" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3);
            if (send == null || writeMessage == null) return false;
            var message = Activator.CreateInstance(type);
            if (fill != null) fill(message);
            var args = new object[] { open.Invoke(net, null), id, message };
            writeMessage.MakeGenericMethod(type).Invoke(null, args);
            send.Invoke(net, new[] { Enum.Parse(pipes, pipeline), args[0] });
            return true;
        }

        internal static bool Kick(ulong target)
        {
            return Send("OPADCEKNLBA", 70, m => Put(m, "ELIPEANPCIE", target), "ReliableSequenced");
        }

        internal static bool Freeride()
        {
            if (!Send("NNBMJDIJJEL", 50, null, "ReliableSequenced")) return false;
            R.Call(Live(R.Instance("TimeController")), "RefreshEnvironment", Type.EmptyTypes);
            return true;
        }

        internal static bool EndRace()
        {
            var host = Live(R.Instance("NetServerGameplayController"));
            if (host == null || R.Method(host.GetType(), "EndRace", Type.EmptyTypes) == null) return false;
            R.Call(host, "EndRace", Type.EmptyTypes);
            return true;
        }

        internal static bool IsMuted(ulong id)
        {
            return R.Call(Chat, "IsMuted", new[] { typeof(ulong) }, id) is bool b && b;
        }

        internal static bool ToggleMute(ulong id)
        {
            var chat = Chat;
            if (chat == null || R.Method(chat.GetType(), "ToggleMute", typeof(ulong)) == null) return false;
            R.Call(chat, "ToggleMute", new[] { typeof(ulong) }, id);
            return true;
        }

        internal static IEnumerable ChatLines { get { return R.Get(Chat, "JNKKPPOBANF") as IEnumerable; } }

        internal static ulong? LineSender(object line)
        {
            return R.Get(line, "LIMNFNLEGDJ") is ulong id ? id : (ulong?)null;
        }

        internal static string LineNick(object line) { return R.Get(line, "NIBABNKPEKH") as string ?? ""; }
        internal static string LineText(object line) { return R.Get(line, "IJKOAKACDNL") as string ?? ""; }

        private static bool Filtered(string text)
        {
            var manager = R.T("Crosstales.BWF.BWFManager");
            var singleton = R.T("Crosstales.Common.Util.Singleton`1");
            var mask = R.T("Crosstales.BWF.Model.Enum.ManagerMask");
            if (manager == null || singleton == null || mask == null) return false;
            var instance = R.GetStatic(singleton.MakeGenericType(manager), "Instance");
            var contains = R.Method(manager, "Contains", typeof(string), mask, typeof(string[]));
            if (instance == null || contains == null) return false;
            return contains.Invoke(instance, new object[] { text, Enum.ToObject(mask, 1), new string[0] }) is bool b && b;
        }

        internal static string Say(string text)
        {
            var chat = Chat;
            var local = LocalId;
            var lineType = R.T("CIHNIGOGAIF");
            if (!InSession || chat == null || local == null || lineType == null) return "Chat only works in an online session";
            if (Filtered(text)) return "The game's word filter blocked that";
            var to = new List<ulong>();
            if (R.Get(chat, "receiverSet") is IEnumerable set)
                foreach (var o in set)
                    if (o is ulong id && id != local.Value && !IsMuted(id)) to.Add(id);
            if (to.Count > 0 && !Send("BFEAANELKCH", 30, m =>
            {
                Put(m, "IJKOAKACDNL", text);
                Put(m, "LIMNFNLEGDJ", local.Value);
                Put(m, "EHPNFEKBNEN", to.Count);
                Put(m, "NEOODBJAPJE", to.ToArray());
            }, "ReliableFragmentedSequenced")) return "Could not reach the game's chat";
            var line = Activator.CreateInstance(lineType);
            Put(line, "LIMNFNLEGDJ", local.Value);
            Put(line, "IJKOAKACDNL", text);
            Put(line, "NIBABNKPEKH", LocalNick);
            R.Call(chat, "AddMessage", new[] { lineType }, line);
            return null;
        }

        internal static object EnvManager
        {
            get
            {
                var type = R.T("EnvironmentOptionsManager");
                if (type == null) return null;
                if (envManager == null) envManager = type.GetFields(R.All).FirstOrDefault(f => f.IsStatic && f.FieldType == type);
                return envManager == null ? null : envManager.GetValue(null);
            }
        }

        internal static object Env
        {
            get
            {
                var manager = EnvManager;
                var type = R.T("EnvironmentOptionsModel");
                if (manager == null || type == null) return null;
                if (envModel == null) envModel = manager.GetType().GetFields(R.All).FirstOrDefault(f => !f.IsStatic && f.FieldType == type);
                return envModel == null ? null : envModel.GetValue(manager);
            }
        }

        internal static object CopyEnv(object model)
        {
            var copy = Activator.CreateInstance(model.GetType());
            foreach (var f in model.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)) f.SetValue(copy, f.GetValue(model));
            return copy;
        }

        internal static bool ApplyEnv(object model)
        {
            var manager = EnvManager;
            if (manager == null || model == null) return false;
            var apply = R.Method(manager.GetType(), "BMBAGBOPJON", model.GetType(), typeof(bool));
            if (apply == null) return false;
            apply.Invoke(manager, new object[] { model, false });
            return true;
        }

        internal static List<string> WeatherNames()
        {
            var names = new List<string>();
            if (R.Get(Live(R.Instance("WeatherManager")), "setupsInitial") is IEnumerable setups)
                foreach (var s in setups)
                    if (s is UnityEngine.Object o && o != null) names.Add(o.name);
            return names;
        }

        internal static string[] SnowNames()
        {
            var type = R.T("EnvironmentOptionsModel");
            var field = type == null ? null : type.GetField("SnowCondition");
            return field == null ? new string[0] : Enum.GetNames(field.FieldType);
        }

        internal static string State
        {
            get
            {
                var s = R.ObservableGet(R.Get(Gameplay, "state"));
                return s == null ? null : s.ToString();
            }
        }

        internal static string StateText(string state)
        {
            switch (state)
            {
                case "Freeride": return "Free ride";
                case "RaceStarting": return "Race starting";
                case "PickSled": return "Picking sleds";
                case "DetermineRoutePicker": return "Choosing who picks the route";
                case "PickRoute": return "Picking the route";
                case "CommitRoute": return "Route picked";
                case "PlanRoute": return "Planning the route";
                case "Ride": return "Racing";
                case "RideTimeout": return "Race time is up";
                case "ViewResults": return "Results";
                default: return state ?? "";
            }
        }

        internal static string Stage
        {
            get
            {
                var info = R.Get(Gameplay, "checkpointRaceInfo");
                var stage = R.Get(info, "currentStage");
                var count = R.Get(R.Get(info, "rules"), "stageCount");
                if (stage == null || count == null) return null;
                return "stage " + (Convert.ToInt32(stage) + 1) + " of " + Convert.ToInt32(count);
            }
        }

        internal static bool? Collisions
        {
            get { return R.Call(Gameplay, "ArePlayerCollisionsEnabled", Type.EmptyTypes) as bool?; }
        }

        internal static float? LiveHour
        {
            get { return R.ObservableGet(R.Get(Live(R.Instance("TimeController")), "TimeOfDay")) as float?; }
        }

        internal static string LiveSnow
        {
            get
            {
                var s = R.Call(Live(R.Instance("SnowConditionController")), "GetSnowCondition", Type.EmptyTypes);
                return s == null ? null : s.ToString();
            }
        }

        private static object Settings(out object config, out FieldInfo field)
        {
            config = R.Get(Server, "KLAPIHDHMMB");
            field = config == null ? null : R.Member(config.GetType(), "IALCMKBPBED") as FieldInfo;
            return field == null ? null : field.GetValue(config);
        }

        private static bool Change(string name, object value)
        {
            object config;
            FieldInfo field;
            var settings = Settings(out config, out field);
            if (settings == null) return false;
            Put(settings, name, value);
            field.SetValue(config, settings);
            R.Call(Server, "InvalidateServerListing", Type.EmptyTypes);
            return true;
        }

        internal static int MaxRiders
        {
            get
            {
                object config;
                FieldInfo field;
                return R.Get(Settings(out config, out field), "LPOMLDOIBHL") is int n ? n : 0;
            }
        }

        internal static int MaxCap
        {
            get
            {
                var limits = R.Get(R.Get(Server, "KLAPIHDHMMB"), "FAABEHGODBJ");
                return R.Get(limits, "LOHEJGJIMHG") is int n ? n : 0;
            }
        }

        internal static bool SetMaxRiders(int n) { return Change("LPOMLDOIBHL", n); }

        internal static string Password
        {
            get
            {
                object config;
                FieldInfo field;
                return R.Get(Settings(out config, out field), "BNNNAOAOKHK") as string ?? "";
            }
        }

        internal static bool SetPassword(string text) { return Change("BNNNAOAOKHK", text ?? ""); }

        internal static int KickedCount
        {
            get { return R.Get(R.Get(Server, "MDENMJKLHBH"), "Count") is int n ? n : 0; }
        }

        internal static bool ClearKicked()
        {
            var set = R.Get(Server, "MDENMJKLHBH");
            if (set == null) return false;
            R.Call(set, "Clear", Type.EmptyTypes);
            return true;
        }

        internal static bool Mark(Vector3 at)
        {
            var markers = Live(R.Instance("MapPlayerMarkerManager"));
            var add = markers == null ? null : markers.GetType().GetMethods(R.All).FirstOrDefault(m => m.Name == "TryAddMarker" && m.GetParameters().Length == 2);
            if (add == null) return false;
            var kind = Enum.Parse(add.GetParameters()[0].ParameterType, "Peak");
            add.Invoke(markers, new[] { kind, new Vector3(at.x, 0f, at.z) });
            return true;
        }
    }
}
