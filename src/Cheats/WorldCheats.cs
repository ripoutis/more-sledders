using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MoreSledders
{
    internal sealed class WorldCheats : SleddersMod
    {
        internal static WorldCheats Active;

        public override string MenuTitle { get { return "World"; } }
        public override int MenuOrder { get { return 20; } }

        private Pref<bool> lockTime, lockWeather, fastTravel, freeTravel;
        private Pref<float> hour, gameSpeed;
        private Pref<string> weatherName;
        private bool ourWeatherCall;
        private float nextWeatherCheck;
        private readonly Dictionary<Component, object[]> travelBackup = new Dictionary<Component, object[]>();
        private static readonly string[] travelFields = { "fastTravelEnabled", "fastTravelFromAnywhere", "fastTravelDestinationEnabled", "fastTravelTimeCost" };
        private float nextTravelSync;

        public override void OnLoad()
        {
            Active = this;
            lockTime = Prefs.Toggle("lock_time", false, "Lock time of day");
            hour = Prefs.Slider("hour", 12f, 0f, 24f, "Time", "0.00");
            lockWeather = Prefs.Toggle("lock_weather", false, "Keep this weather", "Stops the forecast from changing it");
            weatherName = Prefs.Hidden("weather", "");
            gameSpeed = Prefs.Slider("speed", 1f, 0.1f, 2f, "Game speed", "0.00", "Slow motion or fast forward, only in your game. Stacks with slow motion on the Fun tab.");
            fastTravel = Prefs.Toggle("fast_travel", false, "Fast travel from anywhere", "Use the game's fast travel to any point on the map, found or not");
            freeTravel = Prefs.Toggle("free_travel", false, "Free fast travel", "Fast travel costs no in-game time");
        }

        public override void OnEnable()
        {
            var core = R.T("UnityEngine.AzureSky.AzureCoreSystem");
            foreach (var name in new[] { "ExternalUpdate", "UpdateSystems" })
            {
                var m = core == null ? null : R.Method(core, name, Type.EmptyTypes);
                if (m != null) Harmony.Patch(m, new HarmonyMethod(typeof(WorldCheats), "AzurePrefix"));
            }
            var tc = R.T("TimeController");
            var update = tc == null ? null : R.Method(tc, "Update", Type.EmptyTypes);
            if (update != null) Harmony.Patch(update, null, new HarmonyMethod(typeof(WorldCheats), "TimePostfix"));
            var ws = R.T("UnityEngine.AzureSky.AzureWeatherSystem");
            if (ws != null)
                foreach (var m in ws.GetMethods(R.All))
                    if (m.Name == "SetGlobalWeather" && m.DeclaringType == ws) Harmony.Patch(m, new HarmonyMethod(typeof(WorldCheats), "WeatherPrefix"));
            var dpm = R.T("DiscoveryPointManager");
            var unlocked = dpm == null ? null : R.Method(dpm, "get_IsFastTravelUnlocked", Type.EmptyTypes);
            if (unlocked != null) Harmony.Patch(unlocked, null, new HarmonyMethod(typeof(WorldCheats), "UnlockedPostfix"));
        }

        public override void OnDisable()
        {
            Timescale.World = 1f;
            RestoreTravel();
        }

        private static object Azure { get { return R.Instance("UnityEngine.AzureSky.AzureCoreSystem"); } }
        private static object TimeSystem { get { return R.Call(Azure, "get_timeSystem", Type.EmptyTypes); } }
        private static object WeatherSystem { get { return R.Call(Azure, "get_weatherSystem", Type.EmptyTypes); } }

        private static void AzurePrefix(object __instance)
        {
            var self = Active;
            if (self == null || !self.Enabled || !self.lockTime.Value) return;
            try
            {
                var ts = R.Call(__instance, "get_timeSystem", Type.EmptyTypes);
                R.Call(ts, "set_timeline", new[] { typeof(float) }, self.hour.Value);
            }
            catch
            {
            }
        }

        private static void TimePostfix(object __instance)
        {
            var self = Active;
            if (self == null || !self.Enabled || !self.lockTime.Value) return;
            var obs = R.Get(__instance, "TimeOfDay");
            var current = R.ObservableGet(obs);
            if (current is float && Mathf.Abs((float)current - self.hour.Value) > 0.0005f) R.ObservableSet(obs, self.hour.Value);
        }

        private static bool WeatherPrefix()
        {
            var self = Active;
            if (self == null || !self.Enabled || !self.lockWeather.Value || self.ourWeatherCall) return true;
            return string.IsNullOrEmpty(self.weatherName.Value);
        }

        private static void UnlockedPostfix(ref bool __result)
        {
            var self = Active;
            if (self != null && self.Enabled && self.fastTravel.Value) __result = true;
        }

        private List<string> WeatherNames()
        {
            var names = new List<string>();
            var list = R.Call(WeatherSystem, "get_globalWeatherList", Type.EmptyTypes) as IList;
            if (list == null) return names;
            foreach (var item in list)
            {
                var preset = R.Call(item, "get_weatherPreset", Type.EmptyTypes) as UnityEngine.Object;
                names.Add(preset != null ? preset.name : "Weather " + (names.Count + 1));
            }
            return names;
        }

        private bool SetWeather(string name)
        {
            var names = WeatherNames();
            var index = names.IndexOf(name);
            if (index < 0) return false;
            ourWeatherCall = true;
            try
            {
                R.Call(WeatherSystem, "SetGlobalWeather", new[] { typeof(int) }, index);
                return true;
            }
            catch (Exception e)
            {
                Log.Warn("Weather change failed: " + (e.InnerException ?? e).Message);
                return false;
            }
            finally
            {
                ourWeatherCall = false;
            }
        }

        private int CurrentWeather()
        {
            var v = R.Call(WeatherSystem, "get_globalWeatherIndex", Type.EmptyTypes);
            return v is int ? (int)v : -1;
        }

        public override void OnUpdate()
        {
            Timescale.World = gameSpeed.Value;

            var now = Time.unscaledTime;
            if (lockWeather.Value && !string.IsNullOrEmpty(weatherName.Value) && now >= nextWeatherCheck)
            {
                nextWeatherCheck = now + 2f;
                var names = WeatherNames();
                var want = names.IndexOf(weatherName.Value);
                if (want >= 0 && CurrentWeather() != want) SetWeather(weatherName.Value);
            }

            if (now >= nextTravelSync)
            {
                nextTravelSync = now + 1.5f;
                if (fastTravel.Value || freeTravel.Value) ApplyTravel();
                else if (travelBackup.Count > 0) RestoreTravel();
            }
        }

        private void ApplyTravel()
        {
            var manager = R.Instance("DiscoveryPointManager");
            var points = R.Call(manager, "get_discoveryPoints", Type.EmptyTypes) as IEnumerable;
            if (points == null) return;
            foreach (var o in points)
            {
                var dp = o as Component;
                if (dp == null) continue;
                if (!travelBackup.ContainsKey(dp))
                {
                    var saved = new object[travelFields.Length];
                    for (int i = 0; i < travelFields.Length; i++) saved[i] = R.Get(dp, travelFields[i]);
                    travelBackup[dp] = saved;
                }
                var original = travelBackup[dp];
                if (fastTravel.Value)
                {
                    R.Set(dp, "fastTravelEnabled", true);
                    R.Set(dp, "fastTravelFromAnywhere", true);
                    R.Set(dp, "fastTravelDestinationEnabled", true);
                }
                else
                {
                    for (int i = 0; i < 3; i++) if (original[i] != null) R.Set(dp, travelFields[i], original[i]);
                }
                if (freeTravel.Value) R.Set(dp, "fastTravelTimeCost", 0f);
                else if (original[3] != null) R.Set(dp, "fastTravelTimeCost", original[3]);
            }
        }

        private void RestoreTravel()
        {
            foreach (var pair in travelBackup)
            {
                if (pair.Key == null) continue;
                for (int i = 0; i < travelFields.Length; i++)
                    if (pair.Value[i] != null) R.Set(pair.Key, travelFields[i], pair.Value[i]);
            }
            travelBackup.Clear();
        }

        private void RevealMap()
        {
            var manager = R.Instance("MapRevealManager");
            if (manager == null)
            {
                Toasts.Show("No map on this level", Toasts.Kind.Error);
                return;
            }
            var reveal = R.Method(manager.GetType(), "Reveal", typeof(Vector3), typeof(float));
            Rect bounds;
            if (reveal == null || !MapAccess.WorldBounds(out bounds))
            {
                Toasts.Show("Map reveal unavailable", Toasts.Kind.Error);
                return;
            }
            const int steps = 14;
            var cell = Mathf.Max(bounds.width, bounds.height) / steps;
            int calls = 0;
            try
            {
                for (int ix = 0; ix <= steps; ix++)
                    for (int iz = 0; iz <= steps; iz++)
                    {
                        var x = bounds.xMin + bounds.width * ix / steps;
                        var z = bounds.yMin + bounds.height * iz / steps;
                        reveal.Invoke(manager, new object[] { new Vector3(x, 0f, z), cell * 1.1f });
                        calls++;
                    }
                Toasts.Show("Map revealed", Toasts.Kind.Good);
                Log.Info("Revealed map with " + calls + " passes over " + bounds);
            }
            catch (Exception e)
            {
                Log.Warn("Reveal failed after " + calls + " passes: " + (e.InnerException ?? e).Message);
                Toasts.Show("Map reveal failed", Toasts.Kind.Error);
            }
        }

        private static string Clock(float h)
        {
            h = Mathf.Repeat(h, 24f);
            var hh = Mathf.FloorToInt(h);
            var mm = Mathf.FloorToInt((h - hh) * 60f);
            return hh.ToString("00") + ":" + mm.ToString("00");
        }

        public override void OnMenu(Page p)
        {
            var tc = R.Instance("TimeController");
            var now = tc == null ? null : R.ObservableGet(R.Get(tc, "TimeOfDay"));
            p.Section("Time", now is float ? "now " + Clock((float)now) : null);
            p.Toggle(lockTime);
            var h = p.Slider(hour.Label, hour.Value, 0f, 24f, "0.00", float.NaN, Clock(hour.Value), "");
            if (Math.Abs(h - hour.Value) > 0.0001f)
            {
                hour.Value = h;
                if (!lockTime.Value) lockTime.Value = true;
            }
            var preset = p.Buttons("Dawn", "Noon", "Sunset", "Night");
            if (preset >= 0)
            {
                hour.Value = new[] { 6.5f, 12f, 18.6f, 23f }[preset];
                lockTime.Value = true;
            }

            var names = WeatherNames();
            var current = CurrentWeather();
            p.Section("Weather", current >= 0 && current < names.Count ? "now " + MapAccess.Pretty(names[current]) : null);
            if (names.Count == 0) p.Note("Weather controls show up once you are in a level.");
            else
            {
                var labels = names.ConvertAll(n => MapAccess.Pretty(n)).ToArray();
                var pick = p.ButtonGrid(3, labels, null);
                if (pick >= 0)
                {
                    weatherName.Value = names[pick];
                    if (SetWeather(names[pick])) Toasts.Show("Weather: " + labels[pick]);
                }
                p.Toggle(lockWeather);
            }

            p.Section("Map");
            if (p.Button("Reveal the whole map", ButtonKind.Primary, "Clears the fog on the map for this level")) RevealMap();
            p.Toggle(fastTravel);
            p.Toggle(freeTravel);

            p.Section("Game");
            p.Slider(gameSpeed, "x");
            p.Note("Time and weather are yours to change in single player. In someone else's session the host sends theirs, so locked values may flicker back.");
        }
    }
}
