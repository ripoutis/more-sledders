using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    internal sealed class TeleportCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Teleport"; } }
        public override int MenuOrder { get { return 5; } }

        private sealed class Spot
        {
            public string Scene;
            public string Name;
            public Vector3 Position;
            public float Yaw;
        }

        private Pref<string> mode;
        private Pref<bool> mapButton, closeMap;
        private Pref<Key> mapKey, nearestKey;
        private Pref<PadButton> mapPad, nearestPad;
        private Pref<float> behind;
        private string list = "Places";
        private string filter = "";
        private string spotName = "";
        private readonly List<Spot> spots = new List<Spot>();
        private string spotsPath;
        private bool loggedMapCheck;

        public override void OnLoad()
        {
            mode = Prefs.Choice("mode", "Instant", new[] { "Instant", "Game spawn" }, "Teleport style", "Instant just puts you there. Game spawn goes through the game's own respawn.");
            Game.TeleportMode = mode;
            mapButton = Prefs.Toggle("map_button", true, "Teleport button on the map", "Shows a button under the map while it is open");
            closeMap = Prefs.Toggle("close_map", true, "Close the map after teleporting");
            mapKey = Prefs.Keybind("key_map", Key.Space, "Teleport to map cursor", "Works while the map is open");
            mapPad = Prefs.PadBind("pad_map", PadButton.R3, "Teleport to map cursor", "Works while the map is open");
            nearestPad = Prefs.PadBind("pad_nearest", PadButton.None, "Teleport to nearest rider");
            nearestKey = Prefs.Keybind("key_nearest", Key.None, "Teleport to nearest rider");
            behind = Prefs.Slider("behind", 6f, 0f, 30f, "Land behind riders by", "0", null);
            spotsPath = Path.Combine(Boot.ConfigDir, "Spots.cfg");
            LoadSpots();
        }

        private string Scene
        {
            get
            {
                var s = Game.Sled;
                return s != null ? s.gameObject.scene.name : SceneManager.GetActiveScene().name;
            }
        }

        public override void OnUpdate()
        {
            if (Menu.InputTaken) return;
            if (MapAccess.IsOpen)
            {
                if (!loggedMapCheck && Game.HasSled)
                {
                    loggedMapCheck = true;
                    Vector2 xz;
                    if (MapAccess.CursorWorld(out xz))
                        Log.Info("Map check: sled at " + Fmt(Game.Position) + ", cursor at " + xz.x.ToString("0") + ", " + xz.y.ToString("0"));
                }
                if (Keys.Pressed(mapKey.Value) || Pad.Pressed(mapPad.Value)) ToCursor();
            }
            if (Keys.Pressed(nearestKey.Value) || (!MapAccess.IsOpen && Pad.Pressed(nearestPad.Value)))
            {
                var nearest = Game.Players.FirstOrDefault();
                if (nearest != null) ToPlayer(nearest);
                else Toasts.Show("Nobody else is here", Toasts.Kind.Error);
            }
        }

        private void ToCursor()
        {
            Vector2 xz;
            if (!MapAccess.CursorWorld(out xz))
            {
                Toasts.Show("You can't teleport to the cursor right now", Toasts.Kind.Error);
                return;
            }
            var from = Game.Position;
            var target = new Vector3(xz.x, from.y, xz.y);
            var face = target - from;
            face.y = 0f;
            var rot = face.sqrMagnitude > 1f ? Quaternion.LookRotation(face) : Game.Rotation;
            if (Game.TeleportTo(target, rot, "map cursor") && closeMap.Value)
            {
                var view = MapAccess.View;
                try { R.Call(view, "CloseView", Type.EmptyTypes); }
                catch (Exception e) { MoreSledders.Log.Once("Travel", "closing the map", e); }
            }
        }

        private void ToPlayer(RemotePlayer p)
        {
            var yaw = Quaternion.Euler(0f, p.Rotation.eulerAngles.y, 0f);
            var spot = p.Position - yaw * Vector3.forward * behind.Value;
            Game.TeleportTo(spot, yaw, p.Name, 1.6f);
        }

        public override void OnGUI()
        {
            if (!mapButton.Value || Menu.IsOpen || !MapAccess.IsOpen || !Game.HasSled) return;
            var e = Event.current;
            Vector2 xz;
            var have = MapAccess.CursorWorld(out xz);
            var label = "Teleport to cursor";
            var detail = have ? Game.Distance(Vector2.Distance(new Vector2(Game.Position.x, Game.Position.z), xz)) + " " + Game.Heading(Game.Position, new Vector3(xz.x, 0f, xz.y)) : "cursor unavailable";
            var key = Pad.Active && mapPad.Value != PadButton.None ? Pad.Short(mapPad.Value) : Keys.Name(mapKey.Value);
            var w = Draw.Width(label, 16, true) + Draw.Width(detail, 13.5f) + Draw.Width(key, 13, true) + Draw.S(96);
            var h = Draw.S(50);
            var r = new Rect((Screen.width - w) / 2f, Screen.height - h - Draw.S(96), w, h);
            var hover = r.Contains(e.mousePosition);
            Draw.Box(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), Theme.Fade(Color.black, 0.3f), h / 2f + 1);
            Draw.Box(r, hover ? Theme.Accent : Theme.Fade(Theme.Window, 0.96f), h / 2f);
            var fg = hover ? Theme.OnAccent : Theme.Text;
            var x = r.x + Draw.S(12);
            var chip = new Rect(x, r.y + Draw.S(10), Draw.Width(key, 13, true) + Draw.S(18), h - Draw.S(20));
            Draw.Box(chip, hover ? Theme.Fade(Theme.OnAccent, 0.18f) : Theme.Control, Draw.S(8));
            Draw.Text(chip, key, 13, fg, Anchor.Center, true);
            x = chip.xMax + Draw.S(14);
            Draw.Text(new Rect(x, r.y, w, h), label, 16, fg, Anchor.Left, true);
            x += Draw.Width(label, 16, true) + Draw.S(12);
            Draw.Text(new Rect(x, r.y, w, h), detail, 13.5f, hover ? Theme.Fade(fg, 0.75f) : Theme.Muted);
            if (hover && e.type == EventType.MouseDown && e.button == 0)
            {
                e.Use();
                ToCursor();
            }
        }

        public override void OnMenu(Page p)
        {
            if (!Game.HasSled) p.Note("Get on a sled first, then you can teleport.", false);

            var players = Game.Players;
            p.Section("Riders", players.Count == 0 ? "nobody else here" : players.Count.ToString());
            if (players.Count == 0) p.Note("Anyone in your session shows up here. Hit Go and you're next to them.");
            foreach (var pl in players)
                if (p.Item(pl.Name, Game.Distance(pl.Distance) + " " + Game.Heading(Game.Position, pl.Position), "Go") == 0) ToPlayer(pl);

            p.Section("Map");
            p.Note("Open the map, put the circle where you want to go, then press " + Keys.Name(mapKey.Value) + (mapPad.Value != PadButton.None ? " or " + Pad.Name(mapPad.Value) : "") + ", or click the button under the map.");
            var mapAct = p.Buttons("Go to map cursor", "Go to newest marker");
            if (mapAct == 0) ToCursor();
            if (mapAct == 1)
            {
                var m = MapAccess.Markers().LastOrDefault();
                if (m.Kind != null) Game.TeleportTo(m.Position, Game.Rotation, "marker");
                else Toasts.Show("Place a marker on the map first", Toasts.Kind.Error);
            }

            p.Section("Saved spots");
            spotName = p.TextField("Name", spotName, "Spot " + (spots.Count(s => s.Scene == Scene) + 1));
            if (p.Button("Save this spot", ButtonKind.Primary)) SaveHere();
            foreach (var s in spots.Where(s => s.Scene == Scene).ToList())
            {
                var act = p.Item(s.Name, Game.Distance(Vector3.Distance(Game.Position, s.Position)) + " " + Game.Heading(Game.Position, s.Position), "Go", "Delete");
                if (act == 0) Game.TeleportExact(s.Position + Vector3.up * 0.5f, Quaternion.Euler(0f, s.Yaw, 0f));
                if (act == 1)
                {
                    spots.Remove(s);
                    WriteSpots();
                }
            }

            p.Section("Places");
            list = p.Choice("List", list, new[] { "Places", "Spawns", "Markers" });
            filter = p.TextField("Filter", filter, "type to search");
            List<MapPoint> points;
            if (list == "Spawns") points = MapAccess.SpawnPoints();
            else if (list == "Markers") points = MapAccess.Markers();
            else points = MapAccess.DiscoveryPoints();
            if (!string.IsNullOrEmpty(filter))
                points = points.Where(pt => (pt.Name + " " + pt.Kind).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var here = Game.Position;
            points = points.OrderBy(pt => Vector3.Distance(here, pt.Position)).ToList();
            if (points.Count == 0) p.Note(list == "Markers" ? "No markers yet. Put some on the map." : "Nothing on this map yet.");
            foreach (var pt in points.Take(80))
            {
                if (p.Item(pt.Name, Game.Distance(Vector3.Distance(here, pt.Position)) + " " + Game.Heading(here, pt.Position) + (string.IsNullOrEmpty(pt.Kind) ? "" : ", " + pt.Kind), "Go") == 0)
                {
                    if (pt.Exact) Game.TeleportExact(pt.Position + Vector3.up * 1f, pt.Rotation);
                    else Game.TeleportTo(pt.Position, pt.Rotation, pt.Name);
                }
            }

            p.Section("Options");
            p.Choice(mode);
            p.Toggle(mapButton);
            p.Toggle(closeMap);
            p.Keybind(mapKey);
            p.PadBind(mapPad);
            p.Keybind(nearestKey);
            p.PadBind(nearestPad);
            p.Slider(behind, " m");
        }

        private void SaveHere()
        {
            if (!Game.HasSled)
            {
                Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                return;
            }
            var name = string.IsNullOrEmpty(spotName.Trim()) ? "Spot " + (spots.Count(s => s.Scene == Scene) + 1) : spotName.Trim();
            spots.Add(new Spot { Scene = Scene, Name = name.Replace("|", "/"), Position = Game.Position, Yaw = Game.Rotation.eulerAngles.y });
            spotName = "";
            WriteSpots();
            Toasts.Show("Saved " + name, Toasts.Kind.Good);
        }

        private static string Fmt(Vector3 v)
        {
            return v.x.ToString("0") + ", " + v.y.ToString("0") + ", " + v.z.ToString("0");
        }

        private void LoadSpots()
        {
            try
            {
                if (!File.Exists(spotsPath)) return;
                foreach (var line in File.ReadAllLines(spotsPath))
                {
                    var parts = line.Split('|');
                    if (parts.Length != 6) continue;
                    float x, y, z, yaw;
                    var ic = CultureInfo.InvariantCulture;
                    if (!float.TryParse(parts[2], NumberStyles.Float, ic, out x) || !float.TryParse(parts[3], NumberStyles.Float, ic, out y)
                        || !float.TryParse(parts[4], NumberStyles.Float, ic, out z) || !float.TryParse(parts[5], NumberStyles.Float, ic, out yaw)) continue;
                    spots.Add(new Spot { Scene = parts[0], Name = parts[1], Position = new Vector3(x, y, z), Yaw = yaw });
                }
            }
            catch (Exception e)
            {
                Log.Warn("Couldn't read spots: " + e.Message);
            }
        }

        private void WriteSpots()
        {
            try
            {
                var ic = CultureInfo.InvariantCulture;
                File.WriteAllLines(spotsPath, spots.Select(s => s.Scene + "|" + s.Name + "|" + s.Position.x.ToString("R", ic) + "|" + s.Position.y.ToString("R", ic) + "|" + s.Position.z.ToString("R", ic) + "|" + s.Yaw.ToString("R", ic)).ToArray());
            }
            catch (Exception e)
            {
                Log.Warn("Couldn't save spots: " + e.Message);
            }
        }
    }
}
