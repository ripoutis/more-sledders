using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MoreSledders
{
    internal sealed class WorldCheats : SleddersMod
    {
        internal static WorldCheats Active;

        public override string MenuTitle { get { return "World"; } }
        public override int MenuOrder { get { return 20; } }

        private const string Forecast = "Forecast";

        private Pref<bool> lockTime, fastTravel, freeTravel;
        private Pref<float> hour, gameSpeed;
        private Pref<string> weatherName;
        private float nextWeatherCheck;
        private bool weatherSet;
        private readonly Dictionary<Component, object[]> travelBackup = new Dictionary<Component, object[]>();
        private static readonly string[] travelFields = { "fastTravelEnabled", "fastTravelFromAnywhere", "fastTravelDestinationEnabled", "fastTravelTimeCost" };
        private float nextTravelSync;

        public override void OnLoad()
        {
            Active = this;
            lockTime = Prefs.Toggle("lock_time", false, "Hold the time of day");
            hour = Prefs.Slider("hour", 12f, 0f, 24f, "Time", "0.00");
            weatherName = Prefs.Text("weather", Forecast, "Weather", "Forecast leaves it to the game");
            weatherName.Changed += v => nextWeatherCheck = 0f;
            gameSpeed = Prefs.Slider("speed", 1f, 0.1f, 2f, "Game speed", "0.00", "Slow motion or fast forward, only in your game. Stacks with slow motion on the Fun tab.");
            fastTravel = Prefs.Toggle("fast_travel", false, "Fast travel from anywhere", "Use the game's fast travel to any point on the map, found or not");
            freeTravel = Prefs.Toggle("free_travel", false, "Free fast travel", "Fast travel costs no in-game time");
            Conditions.TimeTaken += () =>
            {
                if (!lockTime.Value) return;
                lockTime.Value = false;
                Toasts.Show("The time is back to what you set in Game environment");
            };
            Conditions.WeatherTaken += () =>
            {
                if (weatherName.Value == Forecast) return;
                weatherName.Value = Forecast;
                Toasts.Show("The weather is back to what you set in Game environment");
            };
        }

        public override void OnEnable()
        {
            Conditions.Hook(Harmony);
            var dpm = R.T("DiscoveryPointManager");
            var unlocked = dpm == null ? null : R.Method(dpm, "get_IsFastTravelUnlocked", Type.EmptyTypes);
            if (unlocked != null) Harmony.Patch(unlocked, null, new HarmonyMethod(typeof(WorldCheats), "UnlockedPostfix"));
        }

        public override void OnDisable()
        {
            Timescale.World = 1f;
            Conditions.Hour = float.NaN;
            Conditions.HoldWeather(null);
            RestoreTravel();
        }

        private static void UnlockedPostfix(ref bool __result)
        {
            var self = Active;
            if (self != null && self.Enabled && self.fastTravel.Value) __result = true;
        }

        private void ApplyWeather()
        {
            var wanted = weatherName.Value;
            var name = Conditions.Match(wanted);
            if (name == null && !string.Equals(wanted, Forecast, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(wanted) && Conditions.Setups().Count > 0)
                {
                    Log.Warn("This version of the game has no weather called " + wanted);
                    weatherName.Value = Forecast;
                }
                if (!string.IsNullOrEmpty(wanted)) return;
            }
            if (name == null && !weatherSet) return;
            weatherSet = Conditions.HoldWeather(name) && name != null;
        }

        public override void OnUpdate()
        {
            Timescale.World = gameSpeed.Value;
            Conditions.Hour = lockTime.Value ? hour.Value : SkyPainter.Hour(VisualCheats.ShownSky);

            var now = Time.unscaledTime;
            if (now >= nextWeatherCheck)
            {
                nextWeatherCheck = now + 1f;
                ApplyWeather();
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
            var now = Conditions.Now;
            p.Section("Time", float.IsNaN(now) ? null : "now " + Clock(now));
            if (!Conditions.TimeReady) p.Note("This version of Sledders keeps its clock somewhere else, so the time cannot be held.", true);
            p.Toggle(lockTime);
            var shown = lockTime.Value || float.IsNaN(now) ? hour.Value : now;
            p.Owns(hour);
            p.Owns(weatherName);
            var h = p.Slider(hour.Label, shown, 0f, 24f, "0.00", float.NaN, Clock(shown), "");
            if (Math.Abs(h - shown) > 0.0001f)
            {
                hour.Value = h;
                lockTime.Value = true;
            }
            var preset = p.Buttons("Dawn", "Noon", "Sunset", "Night");
            if (preset >= 0)
            {
                hour.Value = new[] { 6.5f, 12f, 18.6f, 23f }[preset];
                lockTime.Value = true;
            }
            if (!lockTime.Value && Conditions.Holding) p.Note("The " + VisualCheats.ShownSky + " sky keeps it at " + Clock(Conditions.Hour) + " so the light fits.");

            var setups = Conditions.Setups();
            var current = Conditions.CurrentWeather;
            p.Section("Weather", current == null ? null : "now " + current.ToLowerInvariant());
            if (setups.Count == 0) p.Note("Load into a map to pick the weather.");
            else
            {
                var labels = new string[setups.Count + 1];
                var picked = Conditions.Match(weatherName.Value);
                labels[0] = "Game forecast";
                var selected = 0;
                for (int i = 0; i < setups.Count; i++)
                {
                    labels[i + 1] = setups[i].Title;
                    if (setups[i].Name == picked) selected = i + 1;
                }
                var next = Array.IndexOf(labels, p.Choice("Weather", labels[selected], labels, null));
                if (next >= 0 && next != selected) weatherName.Value = next == 0 ? Forecast : setups[next - 1].Name;
            }

            p.Section("Fast travel");
            if (p.Button("Reveal the whole map", ButtonKind.Primary, "Clears the fog on the map for this level")) RevealMap();
            p.Toggle(fastTravel);
            p.Toggle(freeTravel);

            p.Section("Speed");
            p.Slider(gameSpeed, "x");
        }
    }
}
