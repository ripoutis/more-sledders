using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class RideCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Ride"; } }
        public override int MenuOrder { get { return 13; } }

        private const string KeyHelp = "Mouse looks, WASD moves, Space and Ctrl go up and down, Shift is faster. Q and E roll, the wheel zooms, - and = change exposure, F toggles depth of field, R levels the camera. Click or Enter saves a shot, Tab hides the help, Esc leaves.";
        private const string PadHelp = "Sticks move and look, R2 and L2 go up and down, L3 is faster. L1 and R1 roll, D-pad up and down zoom, left and right change exposure. Square toggles depth of field, Triangle levels the camera. Cross saves a shot, Options hides the help, Circle leaves.";

        internal Pref<bool> GhostShow, RaceTags, PhotoFreeze, PhotoHideHud, PhotoDof, PhotoAutofocus, Combos, NearMiss;
        internal Pref<string> GhostLook, PhotoShotSize;
        internal Pref<float> GhostOpacity, GateWidth, FinishRadius, PhotoSpeed, PhotoLook, PhotoExposure, PhotoFocus, PhotoAperture, ComboWindow, NearDistance;
        internal Pref<Key> PhotoKey, RestartKey, StartKey, FinishKey;
        internal Pref<PadButton> PhotoPad, RestartPad;

        private static RideCheats active;
        private RideGhost ghost;
        private RidePhoto photo;
        private RideCombo combo;

        internal static bool Scoring { get { return active != null && active.Enabled && active.Combos.Value; } }

        internal static void Remark(string text)
        {
            active.combo.Remark(text);
        }

        internal static bool PhotoOpen { get { return active != null && active.photo != null && active.photo.Active; } }

        private string renaming;
        private string renameText = "";
        private string confirmDelete;
        private float confirmWipeAt = -10f, confirmComboAt = -10f;

        public override void OnLoad()
        {
            GhostShow = Prefs.Toggle("ghost", true, "Show the ghost", "Your best run rides the route with you. Only you see it");
            GhostLook = Prefs.Choice("ghost_look", "See-through", new[] { "See-through", "Solid" }, "Ghost look", "See-through needs a material that allows it, anything else stays solid");
            GhostOpacity = Prefs.Slider("ghost_opacity", 0.4f, 0.1f, 0.9f, "Ghost opacity", "0.00");
            GateWidth = Prefs.Slider("gate_width", 16f, 4f, 60f, "Start line width", "0", "Cross it going forward to start a run");
            FinishRadius = Prefs.Slider("finish_radius", 12f, 3f, 50f, "Finish size", "0", "How close to the finish counts as finished");
            RaceTags = Prefs.Toggle("race_tags", true, "Start and finish tags", "Shows where the start or finish is and how far. Only you see them");
            PhotoFreeze = Prefs.Toggle("photo_freeze", true, "Freeze time", "Stops your game while you frame the shot. Other riders keep moving on their screens");
            PhotoHideHud = Prefs.Toggle("photo_hide_hud", true, "Hide the game HUD");
            PhotoShotSize = Prefs.Choice("photo_shot_size", "Screen", new[] { "Screen", "2x" }, "Shot size", "2x saves at twice your screen resolution");
            PhotoExposure = Prefs.Slider("photo_exposure", 0f, -3f, 3f, "Exposure", "0.00");
            PhotoDof = Prefs.Toggle("photo_dof", false, "Depth of field");
            PhotoAutofocus = Prefs.Toggle("photo_autofocus", true, "Focus on the centre", "Keeps whatever is in the middle of the frame sharp");
            PhotoFocus = Prefs.Slider("photo_focus", 10f, 0.5f, 300f, "Focus distance", "0.0", "Used when focus on the centre is off");
            PhotoAperture = Prefs.Slider("photo_aperture", 2.8f, 1f, 22f, "Aperture", "0.0", "Lower blurs more around the focus. Zooming in blurs more too");
            PhotoSpeed = Prefs.Slider("photo_speed", 8f, 1f, 60f, "Camera speed", "0");
            PhotoLook = Prefs.Slider("photo_look", 1f, 0.2f, 3f, "Look sensitivity", "0.00");
            Combos = Prefs.Toggle("combos", true, "Trick combos", "Popups on the right side. Only you see them");
            ComboWindow = Prefs.Slider("combo_window", 2f, 0.5f, 5f, "Combo ends after", "0.0", "How long you can stay on the ground before the combo is over");
            NearMiss = Prefs.Toggle("near_miss", true, "Near misses count", "Passing close to trees, rocks or riders at speed");
            NearDistance = Prefs.Slider("near_miss_distance", 2.5f, 1f, 5f, "Near miss distance", "0.0", "Gap between your sled and the thing you pass");
            PhotoKey = Prefs.Keybind("key_photo", Key.F11, "Photo mode");
            RestartKey = Prefs.Keybind("key_restart", Key.Home, "Back to start");
            StartKey = Prefs.Keybind("key_start", Key.None, "Set start here");
            FinishKey = Prefs.Keybind("key_finish", Key.None, "Set finish here");
            PhotoPad = Prefs.PadBind("pad_photo", PadButton.None, "Photo mode");
            RestartPad = Prefs.PadBind("pad_restart", PadButton.None, "Back to start");

            active = this;
            ghost = new RideGhost(this);
            photo = new RidePhoto(this);
            combo = new RideCombo(this);
            Game.SledChanged += OnSledChanged;
            GhostLook.Changed += v => ghost.DestroyModel();

            ConCommands.Add("ghost_start", "ghost_start: puts a start line 2 m ahead of your sled, across the way you are going", a => { if (Ready()) ghost.SetStart(); });
            ConCommands.Add("ghost_finish", "ghost_finish [marker]: sets the finish where you are, or at your last map marker, and saves the route", a =>
            {
                if (Ready()) ghost.SetFinish(a.Length > 0 && string.Equals(a[0], "marker", StringComparison.OrdinalIgnoreCase));
            });
            ConCommands.Add("ghost_reset", "ghost_reset [best]: stops the run and puts the current route away. ghost_reset best wipes that route's best time and ghost", a =>
            {
                if (!Ready()) return;
                if (a.Length > 0 && string.Equals(a[0], "best", StringComparison.OrdinalIgnoreCase))
                {
                    if (ghost.ResetBest()) ConCommands.Print("Best time wiped");
                    else ConCommands.Warn("No saved route is active");
                    return;
                }
                ghost.Clear();
                ConCommands.Print("Route put away");
            });
            ConCommands.Add("ghost_restart", "ghost_restart: puts you just behind the start line of the current route", a => { if (Ready()) ghost.BackToStart(); });
            ConCommands.Add("ghost_routes", "ghost_routes: lists the saved routes on this map with their best times", a =>
            {
                if (!Ready()) return;
                var list = ghost.Routes();
                if (list.Count == 0) ConCommands.Print("No routes on " + RideGhost.Level());
                foreach (var r in list) ConCommands.Print(r.Name + "  " + (r.Best > 0f ? RideHud.Clock(r.Best, true) : "no time"));
            });
            ConCommands.Add("photo_mode", "photo_mode: opens or closes photo mode", a => { if (Ready()) photo.Toggle(); });
            ConCommands.Add("photo_shot", "photo_shot: saves a shot, only while photo mode is open", a =>
            {
                if (!Ready()) return;
                if (!photo.Active) ConCommands.Warn("Open photo mode first");
                else photo.Shoot();
            });
            ConCommands.Add("combo_best", "combo_best: prints your best combo on this map", a =>
            {
                if (!Ready()) return;
                combo.LoadBest(RideGhost.Level());
                ConCommands.Print("Best combo on " + RideGhost.Level() + ": " + RideHud.Points(combo.Best));
            });
        }

        private bool Ready()
        {
            if (Enabled) return true;
            ConCommands.Warn("The Ride mod is turned off");
            return false;
        }

        public override void OnDisable()
        {
            photo.Shutdown();
            ghost.Clear();
            ghost.DestroyModel();
            combo.Reset();
        }

        public override void OnSceneLoaded(string scene, int index)
        {
            photo.Exit();
            ghost.OnScene();
            combo.Reset();
        }

        private void OnSledChanged(Component sled)
        {
            ghost.OnSled();
            combo.Pause();
        }

        public override void OnUpdate()
        {
            if (!Menu.InputTaken)
            {
                if (Keys.Pressed(PhotoKey.Value) || Pad.Pressed(PhotoPad.Value)) photo.Enter();
                else
                {
                    if (Keys.Pressed(RestartKey.Value) || Pad.Pressed(RestartPad.Value)) ghost.BackToStart();
                    if (Keys.Pressed(StartKey.Value)) ghost.SetStart();
                    if (Keys.Pressed(FinishKey.Value)) ghost.SetFinish(false);
                }
            }
            photo.Tick();
        }

        public override void OnFixedUpdate()
        {
            var main = Game.Body;
            if (!Game.HasSled || main == null || main.isKinematic)
            {
                ghost.Pause();
                combo.Pause();
                return;
            }
            var dt = Time.fixedDeltaTime;
            ghost.FixedTick(main, dt);
            if (Combos.Value) combo.FixedTick(main, dt);
            else if (combo.Active) combo.Reset();
        }

        public override void OnLateUpdate()
        {
            photo.Late();
            ghost.LateTick();
        }

        public override void OnGUI()
        {
            if (!Draw.Repaint) return;
            if (photo.Active) photo.DrawHud();
        }

        public override void OnHud(Hud hud)
        {
            ghost.OnHud(hud);
            if (Combos.Value) combo.OnHud(hud);
        }

        private static string Bind(Pref<Key> key, Pref<PadButton> pad)
        {
            if (pad != null && Pad.Active && pad.Value != PadButton.None) return Pad.Name(pad.Value);
            return key.Value == Key.None ? "no key" : Keys.Name(key.Value);
        }

        private static string Subtitle(RideRoute r)
        {
            var s = r.Best > 0f ? "Best " + RideHud.Clock(r.Best, true) : "No time yet";
            if (r.Length > 0f) s += ", " + Game.Distance(r.Length) + " long";
            if (Game.HasSled) s += ", start " + Game.Distance(Vector3.Distance(Game.Position, r.Start)) + " " + Game.Heading(Game.Position, r.Start);
            return s;
        }

        public override void OnMenu(Page p)
        {
            var route = ghost.Route;
            p.Section("Ghost race", ghost.Status);
            if (route == null)
                p.Note("Set a start, ride the line you want, then set the finish where it ends. That first ride becomes your ghost. Cross the start line again to race it. Only you see the ghost, the timer and the tags.");
            else if (ghost.Building)
                p.Note(ghost.Running ? "Timing this ride. Set the finish where it should end and it becomes your first ghost." : "Start set. Ride through the start line, then set the finish where the route ends.");
            var act = p.ButtonGrid(3, new[] { "Set start here", "Set finish here", "Finish at map marker" }, new[] { Bind(StartKey, null), Bind(FinishKey, null), "your last marker" });
            if (act == 0) ghost.SetStart();
            if (act == 1) ghost.SetFinish(false);
            if (act == 2) ghost.SetFinish(true);
            if (route != null && !ghost.Building)
            {
                p.Stat("Route", route.Name);
                p.Stat("Best", route.Best > 0f ? RideHud.Clock(route.Best, true) : "no time yet");
                if (ghost.LastRun > 0f) p.Stat("Last run", RideHud.Clock(ghost.LastRun, true));
                var wipeArmed = Time.unscaledTime - confirmWipeAt < 4f;
                var b = p.ButtonGrid(3, new[] { "Back to start", ghost.Running ? "Stop run" : "Put route away", wipeArmed ? "Sure?" : "Wipe best time" },
                    new[] { Bind(RestartKey, RestartPad), ghost.Running ? "the timer stops" : "the saved route stays", wipeArmed ? "click again to wipe" : "the ghost goes with it" });
                if (b == 0)
                {
                    ghost.BackToStart();
                    Menu.SetOpen(false);
                }
                if (b == 1)
                {
                    if (ghost.Running) ghost.StopRun();
                    else ghost.Clear();
                }
                if (b == 2)
                {
                    if (!wipeArmed) confirmWipeAt = Time.unscaledTime;
                    else
                    {
                        confirmWipeAt = -10f;
                        if (ghost.ResetBest()) Toasts.Show("Best time wiped on " + route.Name);
                    }
                }
            }

            var list = ghost.Routes();
            p.Section("Routes on this map", list.Count == 0 ? "none yet" : list.Count.ToString());
            if (list.Count == 0) p.Note("Every route you finish setting up is saved here, one list per map.");
            foreach (var r in list)
            {
                if (renaming != null && string.Equals(renaming, r.File, StringComparison.OrdinalIgnoreCase))
                {
                    renameText = p.TextField("New name for " + r.Name, renameText, r.Name);
                    var n = p.Buttons("Save name", "Cancel");
                    if (n == 0 && ghost.Rename(r, renameText)) renaming = null;
                    if (n == 1) renaming = null;
                    continue;
                }
                var armed = confirmDelete != null && string.Equals(confirmDelete, r.File, StringComparison.OrdinalIgnoreCase);
                var title = ghost.IsActive(r) ? r.Name + "  (riding)" : r.Name;
                var a = p.Item(title, Subtitle(r), "Ride", "Rename", armed ? "Sure?" : "Delete");
                if (a == 0)
                {
                    confirmDelete = null;
                    ghost.Select(r);
                    Menu.SetOpen(false);
                }
                if (a == 1)
                {
                    confirmDelete = null;
                    renaming = r.File;
                    renameText = r.Name;
                }
                if (a == 2)
                {
                    if (armed)
                    {
                        confirmDelete = null;
                        ghost.Delete(r);
                        break;
                    }
                    confirmDelete = r.File;
                }
            }

            p.Section("Ghost and timer");
            p.Toggle(GhostShow);
            p.Choice(GhostLook);
            p.Slider(GhostOpacity);
            p.Slider(GateWidth, " m");
            p.Slider(FinishRadius, " m");
            p.Toggle(RaceTags);

            p.Section("Photo mode", photo.Active ? "open" : null);
            if (!photo.Active)
            {
                if (p.Button("Open photo mode", ButtonKind.Primary, Bind(PhotoKey, PhotoPad)))
                {
                    Menu.SetOpen(false);
                    photo.Enter();
                }
            }
            else
            {
                var n = p.Buttons("Save shot", "Leave photo mode");
                if (n == 0) photo.Shoot();
                if (n == 1) photo.Exit();
            }
            p.Note(Pad.Active ? PadHelp : KeyHelp);
            p.Toggle(PhotoFreeze);
            p.Toggle(PhotoHideHud);
            p.Choice(PhotoShotSize);
            p.Slider(PhotoExposure);
            p.Toggle(PhotoDof);
            p.Toggle(PhotoAutofocus);
            p.Slider(PhotoFocus, " m");
            p.Slider(PhotoAperture);
            p.Slider(PhotoSpeed, " m/s");
            p.Slider(PhotoLook, "x");
            if (photo.LastShot != null) p.Stat("Last shot", photo.LastShot);
            if (p.Button("Open the shots folder", ButtonKind.Quiet, "MoreSledders/Shots"))
            {
                try
                {
                    Directory.CreateDirectory(RidePhoto.ShotsDir);
                    Host.OpenFolder(RidePhoto.ShotsDir);
                }
                catch (Exception e)
                {
                    Toasts.Show("Could not open the folder", Toasts.Kind.Error);
                    Log.Warn(e.Message);
                }
            }

            var level = RideGhost.Level();
            combo.LoadBest(level);
            p.Section("Combos", combo.Best > 0 ? "best here " + RideHud.Points(combo.Best) : null);
            p.Toggle(Combos);
            p.Note("Flips, rolls, spins, big air and near misses each add points and raise the multiplier. Spend longer on the ground than the time below and the combo is banked. Bail or land on your side and it's gone. Teleports and rewinds don't score. Your best is kept per map.");
            p.Slider(ComboWindow, " s");
            p.Toggle(NearMiss);
            p.Slider(NearDistance, " m");
            if (combo.Best > 0)
            {
                var armed = Time.unscaledTime - confirmComboAt < 4f;
                if (p.Button(armed ? "Sure? Click again to wipe it" : "Wipe best combo on this map", ButtonKind.Quiet))
                {
                    if (!armed) confirmComboAt = Time.unscaledTime;
                    else
                    {
                        confirmComboAt = -10f;
                        combo.WipeBest(level);
                    }
                }
            }

            p.Section("Keys");
            p.Keybind(PhotoKey);
            p.Keybind(RestartKey);
            p.Keybind(StartKey);
            p.Keybind(FinishKey);
            p.Section("Controller buttons", "every button is already a game control, so pick one you can spare");
            p.PadBind(PhotoPad);
            p.PadBind(RestartPad);
        }
    }
}
