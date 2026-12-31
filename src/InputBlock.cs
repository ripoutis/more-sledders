using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal static class InputBlock
    {
        private static readonly HashSet<string> owners = new HashSet<string>();
        private static readonly List<InputAction> paused = new List<InputAction>();
        private static readonly List<InputAction> enabled = new List<InputAction>();

        public static bool Active { get { return owners.Count > 0; } }

        public static void Set(string owner, bool on)
        {
            if (on) owners.Add(owner);
            else owners.Remove(owner);
            if (owners.Count > 0) Tick();
            else Release();
        }

        public static void Tick()
        {
            if (owners.Count == 0) return;
            try
            {
                enabled.Clear();
                InputSystem.ListEnabledActions(enabled);
                for (int i = 0; i < enabled.Count; i++)
                {
                    var action = enabled[i];
                    if (action == null || !action.enabled) continue;
                    action.Disable();
                    if (!paused.Contains(action)) paused.Add(action);
                }
                enabled.Clear();
            }
            catch (Exception e)
            {
                Log.Warn("Input", "Could not pause game controls: " + e.Message);
            }
        }

        public static void Release()
        {
            owners.Clear();
            if (paused.Count == 0) return;
            foreach (var action in paused)
            {
                try
                {
                    if (action != null && !action.enabled) action.Enable();
                }
                catch
                {
                }
            }
            paused.Clear();
        }
    }
}
