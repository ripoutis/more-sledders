using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    public static class Rumble
    {
        public static Pref<bool> Allow { get; private set; }
        private static Harmony harmony;
        private static int patched;

        internal static void Init()
        {
            var prefs = new Prefs("Controller");
            Allow = prefs.Toggle("vibration", false, "Controller vibration", "Off stops the game from rumbling your pad");
            Allow.Changed += on => { if (!on) Stop(); };
            harmony = new Harmony("moresledders.rumble");
            var assembly = typeof(Gamepad).Assembly;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            var prefix = new HarmonyMethod(typeof(Rumble), "Block");
            foreach (var type in types)
            {
                foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.IsAbstract || m.GetMethodBody() == null) continue;
                    if (!m.Name.StartsWith("SetMotorSpeeds") && m.Name != "ResumeHaptics") continue;
                    if (m.Name.StartsWith("SetMotorSpeeds") && m.GetParameters().Length < 2) continue;
                    try
                    {
                        harmony.Patch(m, prefix);
                        patched++;
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Rumble", "Could not patch " + type.Name + "." + m.Name + ": " + e.Message);
                    }
                }
            }
            Log.Info("Rumble", "Vibration control on " + patched + " methods, vibration " + (Allow.Value ? "allowed" : "blocked"));
            if (!Allow.Value) Stop();
        }

        private static bool Block()
        {
            return Allow == null || Allow.Value;
        }

        public static void Stop()
        {
            try
            {
                foreach (var device in InputSystem.devices)
                {
                    var pad = device as Gamepad;
                    if (pad != null) pad.ResetHaptics();
                }
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}
