using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace MoreSledders
{
    internal sealed class CameraCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Camera"; } }
        public override int MenuOrder { get { return 22; } }

        private enum Mode
        {
            Off,
            Free,
            Spectate,
            Orbit
        }

        private Pref<float> freeSpeed, lookSpeed, smoothing, specDistance, specHeight, orbitDistance, orbitHeight, orbitSpeed;
        private Pref<bool> freezeSled, hideHud, hideToasts;
        private Pref<Key> freeKey, specKey, orbitKey, hudKey;
        private Pref<PadButton> freePad, specPad;

        private Mode mode;
        private Camera cam;
        private Behaviour brain;
        private bool brainWasEnabled;
        private Vector3 camPos, wantPos;
        private Quaternion camRot, wantRot;
        private float yaw, pitch, orbitAngle;
        private RemotePlayer target;
        private readonly List<Rigidbody> frozen = new List<Rigidbody>();
        private CursorLockMode savedLock;
        private bool savedVisible;
        private readonly List<Canvas> hidden = new List<Canvas>();
        private float nextHudScan;
        private float speedShownUntil;

        public override void OnLoad()
        {
            freeSpeed = Prefs.Slider("free_speed", 14f, 1f, 150f, "Freecam speed", "0", "Scroll while flying to change it, Shift or L3 for 4x");
            lookSpeed = Prefs.Slider("look_speed", 1f, 0.2f, 4f, "Look sensitivity", "0.00");
            smoothing = Prefs.Slider("smoothing", 0.5f, 0f, 0.95f, "Smoothing", "0.00", "Higher glides more, good for clips");
            freezeSled = Prefs.Toggle("freeze_sled", true, "Park your sled while the camera is out", "Your sled holds still and ignores your controls");
            specDistance = Prefs.Slider("spec_distance", 8f, 2f, 40f, "Spectate distance", "0");
            specHeight = Prefs.Slider("spec_height", 2.5f, 0f, 20f, "Spectate height", "0.0");
            orbitDistance = Prefs.Slider("orbit_distance", 10f, 3f, 60f, "Orbit distance", "0");
            orbitHeight = Prefs.Slider("orbit_height", 3f, -1f, 30f, "Orbit height", "0.0");
            orbitSpeed = Prefs.Slider("orbit_speed", 14f, -90f, 90f, "Orbit speed", "0", "Degrees per second, negative goes the other way");
            hideHud = Prefs.Toggle("hide_hud", false, "Hide the game HUD", "Clean frames for screenshots and clips");
            hideToasts = Prefs.Toggle("hide_toasts", false, "Hide More Sledders popups too");
            freeKey = Prefs.Keybind("key_free", Key.F6, "Toggle freecam");
            specKey = Prefs.Keybind("key_spec", Key.F7, "Spectate next rider");
            orbitKey = Prefs.Keybind("key_orbit", Key.F8, "Toggle orbit cam");
            hudKey = Prefs.Keybind("key_hud", Key.F9, "Toggle game HUD");
            freePad = Prefs.PadBind("pad_free", PadButton.None, "Toggle freecam");
            specPad = Prefs.PadBind("pad_spec", PadButton.None, "Spectate next rider");
            Game.SledChanged += s => Unfreeze();
        }

        public override void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        public override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            SetMode(Mode.Off);
            ShowHud();
            Toasts.Muted = false;
        }

        private static Behaviour FindBrain(Camera c)
        {
            if (c == null) return null;
            foreach (var b in c.GetComponents<Behaviour>())
                if (b != null && b.GetType().Name == "CinemachineBrain") return b;
            return null;
        }

        private void SetMode(Mode next)
        {
            if (next == mode) return;
            if (mode == Mode.Off)
            {
                cam = Camera.main;
                if (cam == null)
                {
                    Toasts.Show("No camera yet", Toasts.Kind.Error);
                    return;
                }
                brain = FindBrain(cam);
                brainWasEnabled = brain != null && brain.enabled;
                if (brain != null) brain.enabled = false;
                camPos = wantPos = cam.transform.position;
                camRot = wantRot = cam.transform.rotation;
                var e = camRot.eulerAngles;
                yaw = e.y;
                pitch = e.x > 180f ? e.x - 360f : e.x;
                savedLock = Cursor.lockState;
                savedVisible = Cursor.visible;
            }
            mode = next;
            if (mode == Mode.Off)
            {
                if (brain != null) brain.enabled = brainWasEnabled;
                brain = null;
                cam = null;
                target = null;
                InputBlock.Set("camera", false);
                Unfreeze();
                if (!Menu.IsOpen)
                {
                    Cursor.lockState = savedLock;
                    Cursor.visible = savedVisible;
                }
                return;
            }
            var park = mode != Mode.Orbit && freezeSled.Value;
            InputBlock.Set("camera", park || mode == Mode.Free);
            if (park) Freeze();
            else Unfreeze();
            if (mode == Mode.Orbit && Game.HasSled)
            {
                var d = camPos - Game.Position;
                orbitAngle = Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg;
            }
        }

        private void Freeze()
        {
            if (frozen.Count > 0) return;
            foreach (var rb in Game.Bodies)
            {
                if (rb == null || rb.isKinematic) continue;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                frozen.Add(rb);
            }
        }

        private void Unfreeze()
        {
            foreach (var rb in frozen)
                if (rb != null) rb.isKinematic = false;
            frozen.Clear();
        }

        private void NextSpectate()
        {
            var players = Game.Players;
            if (players.Count == 0)
            {
                Toasts.Show("Nobody to spectate", Toasts.Kind.Error);
                return;
            }
            var index = target == null ? -1 : players.FindIndex(p => ReferenceEquals(p.Component, target.Component));
            if (mode == Mode.Spectate && index == players.Count - 1)
            {
                SetMode(Mode.Off);
                Toasts.Show("Back to your sled");
                return;
            }
            Spectate(players[index + 1]);
        }

        private void Spectate(RemotePlayer p)
        {
            target = p;
            SetMode(Mode.Spectate);
            if (mode == Mode.Spectate) Toasts.Show("Watching " + p.Name);
        }

        public override void OnUpdate()
        {
            if (hideHud.Value) HideHud();
            else if (hidden.Count > 0) ShowHud();
            Toasts.Muted = hideToasts.Value && (hideHud.Value || mode != Mode.Off);

            if (!Menu.InputTaken)
            {
                if (Keys.Pressed(freeKey.Value) || Pad.Pressed(freePad.Value)) SetMode(mode == Mode.Free ? Mode.Off : Mode.Free);
                if (Keys.Pressed(specKey.Value) || Pad.Pressed(specPad.Value)) NextSpectate();
                if (Keys.Pressed(orbitKey.Value)) SetMode(mode == Mode.Orbit ? Mode.Off : Mode.Orbit);
                if (Keys.Pressed(hudKey.Value)) hideHud.Value = !hideHud.Value;
            }
            if (mode == Mode.Off) return;
            if (cam == null || !cam.isActiveAndEnabled)
            {
                SetMode(Mode.Off);
                return;
            }
            if (brain != null && brain.enabled) brain.enabled = false;
            if (mode == Mode.Free && !Menu.IsOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            var dt = Time.unscaledDeltaTime;
            switch (mode)
            {
                case Mode.Free: StepFree(dt); break;
                case Mode.Spectate: StepSpectate(); break;
                case Mode.Orbit: StepOrbit(dt); break;
            }
            var k = smoothing.Value <= 0.001f ? 1f : 1f - Mathf.Pow(smoothing.Value, dt * 12f);
            camPos = Vector3.Lerp(camPos, wantPos, k);
            camRot = Quaternion.Slerp(camRot, wantRot, k);
        }

        private void StepFree(float dt)
        {
            var look = Vector2.zero;
            var move = Vector3.zero;
            var fast = false;
            if (!Menu.InputTaken)
            {
                try
                {
                    var mouse = Mouse.current;
                    if (mouse != null)
                    {
                        look += mouse.delta.ReadValue() * 0.09f;
                        var wheel = mouse.scroll.ReadValue().y;
                        if (Math.Abs(wheel) > 0.01f)
                        {
                            freeSpeed.Value = Mathf.Clamp(Mathf.Round(freeSpeed.Value * (wheel > 0f ? 1.2f : 1f / 1.2f)), freeSpeed.Min, freeSpeed.Max);
                            speedShownUntil = Time.unscaledTime + 1.2f;
                        }
                    }
                }
                catch
                {
                }
                if (Keys.Held(Key.W)) move.z += 1f;
                if (Keys.Held(Key.S)) move.z -= 1f;
                if (Keys.Held(Key.D)) move.x += 1f;
                if (Keys.Held(Key.A)) move.x -= 1f;
                if (Keys.Held(Key.Space) || Keys.Held(Key.E)) move.y += 1f;
                if (Keys.Held(Key.LeftCtrl) || Keys.Held(Key.Q)) move.y -= 1f;
                fast = Keys.Held(Key.LeftShift);
                var pad = Pad.Current;
                if (pad != null)
                {
                    try
                    {
                        var ls = pad.leftStick.ReadValue();
                        var rs = pad.rightStick.ReadValue();
                        if (ls.sqrMagnitude > 0.02f) move += new Vector3(ls.x, 0f, ls.y);
                        if (rs.sqrMagnitude > 0.02f) look += new Vector2(rs.x, rs.y) * 160f * dt;
                        move.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                        if (pad.leftStickButton.isPressed) fast = true;
                    }
                    catch
                    {
                    }
                }
            }
            yaw += look.x * lookSpeed.Value;
            pitch = Mathf.Clamp(pitch - look.y * lookSpeed.Value, -89f, 89f);
            wantRot = Quaternion.Euler(pitch, yaw, 0f);
            if (move.sqrMagnitude > 1f) move.Normalize();
            var world = wantRot * new Vector3(move.x, 0f, move.z) + Vector3.up * move.y;
            wantPos += world * freeSpeed.Value * (fast ? 4f : 1f) * dt;
        }

        private void StepSpectate()
        {
            Vector3 pos;
            Quaternion rot;
            if (!Game.LivePose(target, out pos, out rot))
            {
                SetMode(Mode.Off);
                Toasts.Show("They left", Toasts.Kind.Error);
                return;
            }
            var flat = rot * Vector3.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            flat.Normalize();
            wantPos = pos - flat * specDistance.Value + Vector3.up * specHeight.Value;
            wantRot = Quaternion.LookRotation(pos + Vector3.up * 1f - wantPos, Vector3.up);
        }

        private void StepOrbit(float dt)
        {
            if (!Game.HasSled) return;
            orbitAngle += orbitSpeed.Value * dt;
            var center = Game.Position;
            var a = orbitAngle * Mathf.Deg2Rad;
            wantPos = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * orbitDistance.Value + Vector3.up * orbitHeight.Value;
            wantRot = Quaternion.LookRotation(center + Vector3.up * 0.8f - wantPos, Vector3.up);
        }

        public override void OnLateUpdate()
        {
            if (mode != Mode.Off && cam != null) cam.transform.SetPositionAndRotation(camPos, camRot);
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera c)
        {
            if (mode == Mode.Off || c == null || c != cam) return;
            c.transform.SetPositionAndRotation(camPos, camRot);
        }

        private void HideHud()
        {
            if (Time.unscaledTime < nextHudScan) return;
            nextHudScan = Time.unscaledTime + 1f;
            try
            {
                foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (canvas == null || !canvas.enabled || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
                    canvas.enabled = false;
                    hidden.Add(canvas);
                }
            }
            catch
            {
            }
        }

        private void ShowHud()
        {
            foreach (var canvas in hidden)
                if (canvas != null) canvas.enabled = true;
            hidden.Clear();
            nextHudScan = 0f;
        }

        public override void OnGUI()
        {
            if (mode != Mode.Free || Menu.IsOpen || Toasts.Muted || !Draw.Repaint) return;
            var text = Time.unscaledTime < speedShownUntil ? "FREECAM  " + Mathf.RoundToInt(freeSpeed.Value) + " m/s" : "FREECAM";
            var w = Draw.Width(text, 13, true) + Draw.S(34);
            var r = new Rect((Screen.width - w) / 2f, Draw.S(22), w, Draw.S(30));
            Draw.Box(r, Theme.Fade(Theme.Window, 0.8f), r.height / 2f);
            Draw.Circle(new Vector2(r.x + Draw.S(15), r.center.y), Draw.S(3.5f), Theme.Accent);
            Draw.Text(new Rect(r.x + Draw.S(25), r.y, w, r.height), text, 13, Theme.Text, Anchor.Left, true);
        }

        private static string Bind(Pref<Key> key)
        {
            return key.Value == Key.None ? "no key" : Keys.Name(key.Value);
        }

        public override void OnMenu(Page p)
        {
            p.Section("Camera", mode == Mode.Off ? "following your sled" : mode == Mode.Free ? "freecam" : mode == Mode.Spectate ? "watching " + (target != null ? target.Name : "") : "orbiting you");
            var act = p.ButtonGrid(2, new[] { mode == Mode.Free ? "Stop freecam" : "Freecam", mode == Mode.Orbit ? "Stop orbit" : "Orbit my sled", "Back to normal", hideHud.Value ? "Show HUD" : "Hide HUD" },
                new[] { Bind(freeKey), Bind(orbitKey), "camera follows you", Bind(hudKey) });
            if (act == 0) SetMode(mode == Mode.Free ? Mode.Off : Mode.Free);
            if (act == 1) SetMode(mode == Mode.Orbit ? Mode.Off : Mode.Orbit);
            if (act == 2) SetMode(Mode.Off);
            if (act == 3) hideHud.Value = !hideHud.Value;
            p.Toggle(freezeSled);
            p.Toggle(hideHud);
            p.Toggle(hideToasts);

            var players = Game.Players;
            p.Section("Spectate", players.Count == 0 ? "nobody else here" : players.Count + " riding");
            if (players.Count == 0) p.Note("Other riders show up here. " + Bind(specKey) + " cycles through them.");
            foreach (var pl in players)
            {
                var watching = mode == Mode.Spectate && target != null && ReferenceEquals(target.Component, pl.Component);
                var a = p.Item(pl.Name, Game.Distance(pl.Distance) + " " + Game.Heading(Game.Position, pl.Position), watching ? "Stop" : "Watch");
                if (a == 0)
                {
                    if (watching) SetMode(Mode.Off);
                    else Spectate(pl);
                }
            }
            p.Slider(specDistance, " m");
            p.Slider(specHeight, " m");

            p.Section("Freecam");
            p.Slider(freeSpeed, " m/s");
            p.Slider(lookSpeed, "x");
            p.Slider(smoothing);
            p.Note("WASD to fly, mouse to look, Space and Ctrl for up and down. On a pad: sticks, R2 and L2.");

            p.Section("Orbit");
            p.Slider(orbitDistance, " m");
            p.Slider(orbitHeight, " m");
            p.Slider(orbitSpeed, " °/s");

            p.Section("Keys");
            p.Keybind(freeKey);
            p.Keybind(specKey);
            p.Keybind(orbitKey);
            p.Keybind(hudKey);
            p.PadBind(freePad);
            p.PadBind(specPad);
        }
    }
}
