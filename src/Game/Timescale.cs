using System;
using UnityEngine;

namespace MoreSledders
{
    internal static class Timescale
    {
        private static float baseFixed;
        private static bool applied;
        private static bool held;

        internal static float World = 1f;
        internal static float Slow = 1f;
        internal static bool Frozen;

        internal static void Tick()
        {
            if (Frozen)
            {
                Capture();
                if (Time.timeScale != 0f) Time.timeScale = 0f;
                held = true;
                return;
            }
            var want = World * Slow;
            var normal = Math.Abs(want - 1f) < 0.001f;
            if (normal && !applied) return;
            Capture();
            if ((held || Time.timeScale > 0f) && Math.Abs(Time.timeScale - want) > 0.0001f) Time.timeScale = want;
            held = false;
            var step = baseFixed * Mathf.Min(1f, want);
            if (Math.Abs(Time.fixedDeltaTime - step) > 1e-6f) Time.fixedDeltaTime = step;
            if (normal) applied = false;
        }

        private static void Capture()
        {
            if (applied) return;
            baseFixed = Time.fixedDeltaTime;
            applied = true;
        }
    }
}
