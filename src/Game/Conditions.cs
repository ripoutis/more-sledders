using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoreSledders
{
    internal static class Conditions
    {
        internal struct Weather
        {
            public string Name;
            public string Title;
            public string Preset;
        }

        private const float Blend = 4f;

        private static object clock;
        private static float clockHour = float.NaN;
        private static FieldInfo optionsField;
        private static object forecastOwner, source;
        private static string sourceName;
        private static MethodInfo push, pop;

        private static BaseField<int> timeSlider, timeMode, weatherField;
        private static int shownTime, shownMode, shownWeather, realTime, realMode, realWeather;
        private static bool editingTime, editingWeather;

        internal static float Hour = float.NaN;
        internal static event Action TimeTaken;
        internal static event Action WeatherTaken;

        internal static bool Holding { get { return !float.IsNaN(Hour); } }

        internal static bool TimeReady { get; private set; }

        internal static void Hook(Harmony harmony)
        {
            var screen = R.T("EnvironmentOptionsUIController");
            var controller = R.T("TimeController");
            var getClock = Named(screen, "GetClock");
            clock = Frozen(Named(controller, "TweenTime"));
            TimeReady = Compat.Need(getClock != null && clock != null, "Time of day", "the game clock", "locking the time does nothing");
            if (TimeReady) harmony.Patch(getClock, null, new HarmonyMethod(typeof(Conditions), "ClockPostfix"));

            var opened = new HarmonyMethod(typeof(Conditions), "OpenedPostfix");
            foreach (var name in new[] { "Open", "BindControls" })
            {
                var m = Named(screen, name);
                if (m != null) harmony.Patch(m, null, opened);
            }
            var closing = Named(screen, "UnbindControls");
            if (closing != null) harmony.Patch(closing, new HarmonyMethod(typeof(Conditions), "ClosingPrefix"));
        }

        private static MethodInfo Named(Type type, string name)
        {
            if (type == null) return null;
            foreach (var m in type.GetMethods(R.All))
                if (m.Name == name && m.DeclaringType == type) return m;
            return null;
        }

        private static object Frozen(MethodInfo tween)
        {
            if (tween == null) return null;
            var kind = tween.GetParameters()[0].ParameterType;
            Type best = null;
            var least = int.MaxValue;
            foreach (var t in kind.GetNestedTypes(R.All))
            {
                if (t.IsAbstract || !kind.IsAssignableFrom(t) || t.GetConstructor(Type.EmptyTypes) == null) continue;
                var fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length;
                if (fields >= least) continue;
                least = fields;
                best = t;
            }
            return best == null ? null : Activator.CreateInstance(best);
        }

        private static void ClockPostfix(ref object __0)
        {
            if (__0 != null || !Holding) return;
            var hour = Mathf.Repeat(Hour, 24f);
            if (hour != clockHour)
            {
                var controller = R.Instance("TimeController");
                R.Call(controller, "TweenTime", null, clock, hour, 0f);
                clockHour = hour;
            }
            __0 = clock;
        }

        internal static float Now
        {
            get
            {
                var value = R.ObservableGet(R.Get(R.Instance("TimeController"), "TimeOfDay"));
                return value is float ? (float)value : float.NaN;
            }
        }

        internal static List<Weather> Setups()
        {
            var list = new List<Weather>();
            var setups = R.Get(R.Instance("WeatherManager"), "setupsInitial") as IEnumerable;
            if (setups == null) return list;
            foreach (var o in setups)
            {
                var setup = o as UnityEngine.Object;
                if (setup == null) continue;
                var title = R.Get<string>(setup, "displayName");
                list.Add(new Weather { Name = setup.name, Title = string.IsNullOrEmpty(title) ? MapAccess.Pretty(setup.name) : title, Preset = R.Get<string>(setup, "azureWeatherPresetName") });
            }
            return list;
        }

        internal static string CurrentWeather
        {
            get
            {
                var manager = R.Instance("WeatherManager");
                if (!R.Alive(manager) || R.Get(manager, "Forecast") == null) return null;
                var setup = R.Call(manager, "get_WeatherCurrent", Type.EmptyTypes) as UnityEngine.Object;
                return setup != null ? R.Get<string>(setup, "displayName") : null;
            }
        }

        internal static string Match(string wanted)
        {
            if (string.IsNullOrEmpty(wanted)) return null;
            foreach (var w in Setups())
                if (Same(w.Name, wanted) || Same(w.Title, wanted) || Same(w.Preset, wanted)) return w.Name;
            return null;
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool HoldWeather(string name)
        {
            var manager = R.Instance("WeatherManager");
            if (!R.Alive(manager)) return false;
            var forecast = R.Get(manager, "Forecast");
            if (forecast == null) return false;
            if (!ReferenceEquals(manager, forecastOwner))
            {
                forecastOwner = manager;
                source = null;
                sourceName = null;
            }
            if (sourceName == name) return true;
            if (name == null)
            {
                pop.Invoke(forecast, new[] { source });
                source = null;
                sourceName = null;
                return true;
            }
            var fixedForecast = R.Call(manager, "CreateFixedForecast", new[] { typeof(string) }, name);
            if (fixedForecast == null || !Sources(forecast.GetType())) return false;
            if (source != null) R.ObservableSet(source, fixedForecast);
            else
            {
                source = Activator.CreateInstance(push.GetParameters()[0].ParameterType, fixedForecast);
                push.Invoke(forecast, new[] { source, Blend, Blend, true });
            }
            sourceName = name;
            return true;
        }

        private static bool Sources(Type type)
        {
            if (push != null && push.DeclaringType == type) return pop != null;
            push = pop = null;
            foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (m.ReturnType != typeof(void) || m.IsSpecialName) continue;
                var args = m.GetParameters();
                if (args.Length == 4 && args[1].ParameterType == typeof(float) && args[2].ParameterType == typeof(float) && args[3].ParameterType == typeof(bool)) push = m;
                else if (args.Length == 1 && args[0].ParameterType.IsGenericType) pop = m;
            }
            return Compat.Need(push != null && pop != null, "Weather", "the forecast", "picking a weather does nothing");
        }

        private static BaseField<int> Field(string name)
        {
            foreach (var document in GameScreen.Documents)
            {
                if (!document.isActiveAndEnabled || document.rootVisualElement == null) continue;
                var found = document.rootVisualElement.Q(name) as BaseField<int>;
                if (found != null) return found;
            }
            return null;
        }

        private static object Options
        {
            get
            {
                var type = R.T("EnvironmentOptionsManager");
                if (type == null) return null;
                if (optionsField == null)
                    foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                        if (f.FieldType.Name == "EnvironmentOptionsModel") optionsField = f;
                var manager = R.Instance("EnvironmentOptionsManager");
                return manager == null || optionsField == null ? null : optionsField.GetValue(manager);
            }
        }

        private static void OpenedPostfix()
        {
            if (editingTime || editingWeather || Options == null) return;
            timeSlider = Field("TimeOfDaySlider");
            timeMode = Field("TimeOfDayAdvance");
            weatherField = Field("Weather");
            if (Holding && timeSlider != null && timeMode != null && timeSlider.enabledSelf)
            {
                editingTime = true;
                realTime = timeSlider.value;
                realMode = timeMode.value;
                timeMode.SetValueWithoutNotify(1);
                timeSlider.SetValueWithoutNotify(Mathf.RoundToInt(Mathf.Repeat(Hour, 24f)));
                shownTime = timeSlider.value;
                shownMode = timeMode.value;
                Readout();
            }
            if (sourceName != null && weatherField != null && weatherField.enabledSelf)
            {
                var names = weatherField.userData as object[];
                var index = names == null ? -1 : Array.IndexOf(names, sourceName);
                if (index >= 0)
                {
                    editingWeather = true;
                    realWeather = weatherField.value;
                    weatherField.SetValueWithoutNotify(index);
                    shownWeather = weatherField.value;
                    Icon();
                }
            }
        }

        private static void Icon()
        {
            var icon = weatherField.panel == null ? null : weatherField.panel.visualTree.Q(null, "game-env__weather-icon");
            if (icon == null) return;
            var setups = R.Get(R.Instance("WeatherManager"), "setupsInitial") as IEnumerable;
            if (setups == null) return;
            foreach (var o in setups)
            {
                var setup = o as UnityEngine.Object;
                if (setup == null || setup.name != sourceName) continue;
                var picture = R.Get(setup, "iconSmall") as Texture2D;
                icon.EnableInClassList("game-env__weather-icon--dynamic", false);
                if (picture != null) icon.style.backgroundImage = new StyleBackground(picture);
            }
        }

        private static void Readout()
        {
            var root = timeSlider.panel == null ? null : timeSlider.panel.visualTree;
            var label = root == null ? null : root.Q<Label>("TimeOfDayReadout");
            if (label != null) label.text = timeSlider.value.ToString("00") + ":00";
        }

        private static void ClosingPrefix()
        {
            if (editingTime)
            {
                editingTime = false;
                if (timeSlider.value == shownTime && timeMode.value == shownMode)
                {
                    timeSlider.SetValueWithoutNotify(realTime);
                    timeMode.SetValueWithoutNotify(realMode);
                }
                else if (TimeTaken != null) TimeTaken();
            }
            if (editingWeather)
            {
                editingWeather = false;
                if (weatherField.value == shownWeather) weatherField.SetValueWithoutNotify(realWeather);
                else if (WeatherTaken != null) WeatherTaken();
            }
        }
    }
}
