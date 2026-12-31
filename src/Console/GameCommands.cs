using System;
using UnityEngine;

namespace MoreSledders
{
    internal static class GameCommands
    {
        internal static void Register()
        {
            ConCommands.Add("noclip", "noclip: toggles sled fly (sled_fly). Set sled_fly_noclip 1 to also pass through things", args => Flip("sled_fly", "Fly"));
            ConCommands.Add("god", "god: toggles never bail (sled_no_bail), crashes stop throwing you off", args => Flip("sled_no_bail", "Never bail"));
            ConCommands.Add("sv_gravity", "sv_gravity [value]: gravity on your sled in Source units, 800 is normal, 0 to 2400. Sets sled_gravity", args =>
            {
                var pref = Prefs.FindCvar("sled_gravity") as Pref<float>;
                if (pref == null) { ConCommands.Warn("The Sled mod is not loaded"); return; }
                if (args.Length == 0) { ConCommands.Print("sv_gravity = " + ConCommands.Num(pref.Value * 800f) + " (sled_gravity " + ConCommands.Num(pref.Value) + ")"); return; }
                float g;
                if (!ConCommands.TryFloat(args[0], out g)) { ConCommands.Warn("sv_gravity <number>"); return; }
                pref.Value = Mathf.Clamp(g / 800f, pref.Min, pref.Max);
                ConCommands.Print("sv_gravity = " + ConCommands.Num(pref.Value * 800f));
                WarnIfOff(pref);
            });
            ConCommands.Add("host_timescale", "host_timescale [value]: game speed in your game, 1 is normal, 0.1 to 2. Sets world_speed", args =>
            {
                var pref = Prefs.FindCvar("world_speed") as Pref<float>;
                if (pref == null) { ConCommands.Warn("The World mod is not loaded"); return; }
                if (args.Length == 0) { ConCommands.Print("host_timescale = " + ConCommands.Num(pref.Value) + " (world_speed)"); return; }
                float s;
                if (!ConCommands.TryFloat(args[0], out s)) { ConCommands.Warn("host_timescale <number>"); return; }
                pref.Value = Mathf.Clamp(s, pref.Min, pref.Max);
                ConCommands.Print("host_timescale = " + ConCommands.Num(pref.Value));
                WarnIfOff(pref);
            });
            ConCommands.Add("getpos", "getpos: prints your sled position as a setpos line you can paste back", args =>
            {
                if (!Game.HasSled) { ConCommands.Warn("Get on a sled first"); return; }
                var p = Game.Position;
                ConCommands.Print("setpos " + ConCommands.Num(p.x) + " " + ConCommands.Num(p.y) + " " + ConCommands.Num(p.z) + " " + ConCommands.Num(Game.Rotation.eulerAngles.y));
            });
            ConCommands.Add("setpos", "setpos <x> <y> <z> [yaw]: moves your sled there, other riders see it", args =>
            {
                if (args.Length < 3) { ConCommands.Warn("setpos <x> <y> <z> [yaw]"); return; }
                if (!Game.HasSled) { ConCommands.Warn("Get on a sled first"); return; }
                float x, y, z, yaw = Game.Rotation.eulerAngles.y;
                if (!ConCommands.TryFloat(args[0], out x) || !ConCommands.TryFloat(args[1], out y) || !ConCommands.TryFloat(args[2], out z) || (args.Length > 3 && !ConCommands.TryFloat(args[3], out yaw)))
                {
                    ConCommands.Warn("setpos needs numbers");
                    return;
                }
                if (!Game.TeleportExact(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f))) ConCommands.Warn("Could not move the sled");
            });
            ConCommands.Add("kill", "kill: puts your sled back at its last checkpoint", args =>
            {
                if (!Game.HasSled) { ConCommands.Warn("Get on a sled first"); return; }
                var spawn = R.Get(Game.Sled, "lastValidSpawn");
                if (!(spawn is Pose)) { ConCommands.Warn("Could not read the sled's checkpoint"); return; }
                var pose = (Pose)spawn;
                if (!Game.TeleportExact(pose.position, pose.rotation)) ConCommands.Warn("Could not move the sled");
            });
            ConCommands.Add("fps_max", "fps_max [value]: frame rate cap up to 360, 0 keeps the game setting. Sets performance_fps_cap", args =>
            {
                var pref = Prefs.FindCvar("performance_fps_cap") as Pref<float>;
                if (args.Length == 0)
                {
                    ConCommands.Print("fps_max = " + (pref != null ? ConCommands.Num(pref.Value) : Application.targetFrameRate.ToString()));
                    return;
                }
                float f;
                if (!ConCommands.TryFloat(args[0], out f) || f < 0f) { ConCommands.Warn("fps_max <number>"); return; }
                if (pref != null)
                {
                    pref.Value = Mathf.Clamp(Mathf.Round(f), pref.Min, pref.Max);
                    ConCommands.Print("fps_max = " + ConCommands.Num(pref.Value));
                    WarnIfOff(pref);
                }
                else
                {
                    Application.targetFrameRate = f < 1f ? -1 : Mathf.RoundToInt(f);
                    ConCommands.Print("fps_max = " + Application.targetFrameRate);
                }
            });
        }

        private static void Flip(string cvar, string label)
        {
            var pref = Prefs.FindCvar(cvar) as Pref<bool>;
            if (pref == null) { ConCommands.Warn("The Sled mod is not loaded"); return; }
            pref.Value = !pref.Value;
            ConCommands.Print(label + (pref.Value ? " on" : " off"));
            WarnIfOff(pref);
        }

        private static void WarnIfOff(Pref pref)
        {
            foreach (var entry in ModLoader.Entries)
            {
                if (entry.Mod == null || !ReferenceEquals(entry.Mod.Prefs, pref.Owner)) continue;
                if (!entry.Enabled) ConCommands.Warn("The " + entry.Mod.Name + " tab is turned off in Mods, so this does nothing until it is back on");
                return;
            }
        }
    }
}
