using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace MoreSledders
{
    internal static class TitleGuard
    {
        private static object target;
        private static MethodInfo waiting;
        private static bool passing;

        internal static void Init()
        {
            var title = R.T("TitleScreenController");
            if (title == null)
            {
                Compat.Missing("Title screen", "TitleScreenController", "the menu key also counts as Press Any Button");
                return;
            }
            var harmony = new Harmony("moresledders.title");
            var prefix = new HarmonyMethod(typeof(TitleGuard), "BeforeAnyKey");
            var count = 0;
            foreach (var nested in title.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                foreach (var method in nested.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    var args = method.GetParameters();
                    if (method.ReturnType != typeof(void) || args.Length != 1 || args[0].ParameterType != typeof(InputControl)) continue;
                    harmony.Patch(method, prefix);
                    count++;
                }
            if (count == 0) Compat.Missing("Title screen", "the any-button handler", "the menu key also counts as Press Any Button");
        }

        private static bool BeforeAnyKey(object __instance, MethodBase __originalMethod, InputControl __0)
        {
            if (passing || !(Menu.InputTaken || InputBlock.Swallowing || Menu.Opens(__0))) return true;
            target = __instance;
            waiting = __originalMethod as MethodInfo;
            return false;
        }

        internal static void Tick()
        {
            if (waiting == null || Menu.InputTaken || InputBlock.Swallowing) return;
            var method = waiting;
            var owner = target;
            waiting = null;
            target = null;
            InputSystem.onAnyButtonPress.CallOnce(control =>
            {
                if (Menu.InputTaken || InputBlock.Swallowing || Menu.Opens(control))
                {
                    waiting = method;
                    target = owner;
                    return;
                }
                passing = true;
                try { method.Invoke(owner, new object[] { control }); }
                finally { passing = false; }
            });
        }
    }
}
