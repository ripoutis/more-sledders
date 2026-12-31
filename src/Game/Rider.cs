using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MoreSledders
{
    internal static class Rider
    {
        private static readonly HashSet<string> holders = new HashSet<string>();
        private static float graceUntil = -1f;
        private static object manager;
        private static Component collisions;
        private static Component sled;
        private static float drownOriginal;
        private static bool drownHeld;

        internal static bool Held { get { return holders.Count > 0 || Time.time < graceUntil; } }

        internal static bool Off
        {
            get
            {
                Track();
                return manager != null && R.Get<bool>(manager, "isRagdoll");
            }
        }

        internal static void Init()
        {
            var type = R.T("RagDollManager");
            var prefix = new HarmonyMethod(typeof(Rider), "BeforeRagdoll");
            var harmony = new Harmony("moresledders.rider");
            var count = 0;
            if (type != null)
                foreach (var method in type.GetMethods(R.All))
                {
                    if (method.Name != "SetRagdoll" || method.DeclaringType != type) continue;
                    var args = method.GetParameters();
                    if (args.Length == 0 || args[0].ParameterType != typeof(bool)) continue;
                    harmony.Patch(method, prefix);
                    count++;
                }
            if (count == 0) Compat.Missing("Never bail", "RagDollManager.SetRagdoll", "the rider can still be thrown while flying, during tricks and with Never bail on");
        }

        private static bool BeforeRagdoll(object __instance, bool __0)
        {
            if (!__0 || !Held) return true;
            Track();
            return !ReferenceEquals(__instance, manager);
        }

        private static void Track()
        {
            var current = Game.Sled;
            if (ReferenceEquals(current, sled) && (current == null || R.Alive(manager))) return;
            sled = current;
            manager = current == null ? null : R.Get(Game.PhysicsBase, "ragdollController");
            collisions = current == null ? null : R.Get(current, "ragDollCollisionController") as Component;
            drownHeld = false;
        }

        internal static void Hold(string owner, bool on)
        {
            if (on ? !holders.Add(owner) : !holders.Remove(owner)) return;
            if (!on) Settle();
            ApplyWater();
        }

        internal static void Grace(float seconds)
        {
            graceUntil = Mathf.Max(graceUntil, Time.time + seconds);
        }

        private static void Settle()
        {
            Track();
            Grace(0.75f);
            if (collisions == null || !collisions.gameObject.activeInHierarchy) return;
            var method = R.Method(collisions.GetType(), "TemporarilyDisable", typeof(float));
            if (method == null)
            {
                Compat.Missing("Never bail", "TemporarilyDisable", "a hard stop right after flying can throw the rider");
                return;
            }
            method.Invoke(collisions, new object[] { 0.75f });
        }

        internal static void Tick()
        {
            Track();
            if (sled != null) ApplyWater();
        }

        private static void ApplyWater()
        {
            if (sled == null) return;
            var want = holders.Count > 0;
            if (want == drownHeld) return;
            var member = R.Member(sled.GetType(), "drowningTime");
            if (!Compat.Need(member != null, "Never bail", "drowningTime", "the rider can still drown")) return;
            if (want)
            {
                drownOriginal = R.Get<float>(sled, "drowningTime");
                R.Write(sled, member, 1e9f);
            }
            else R.Write(sled, member, drownOriginal);
            drownHeld = want;
        }

        internal static bool Remount()
        {
            if (!Off) return false;
            var rotation = Quaternion.Euler(0f, Game.Rotation.eulerAngles.y, 0f);
            return Game.TeleportExact(Game.Position + Vector3.up * 0.8f, rotation);
        }
    }
}
