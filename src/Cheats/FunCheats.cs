using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class FunCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Fun"; } }
        public override int MenuOrder { get { return 12; } }

        private enum StickMode
        {
            Orbit,
            Hat,
            Shadow
        }

        private Pref<float> yeetStrength, yeetLift, trickTime, trickHop, spinRate, bounciness, bumperPower, missileTime;
        private Pref<float> orbitRadius, orbitSpeed, orbitHeight, shadowGap, slowScale;
        private Pref<bool> yeetTumble, bouncy, bumper, tags, beyblade;
        private Pref<string> stickChoice;
        private Pref<Key> yeetKey, backflipKey, frontflipKey, rollKey, spinKey, beybladeKey, missileKey, unstickKey, slowKey;
        private Pref<PadButton> yeetPad, backflipPad, rollPad, beybladePad, missilePad, slowPad;
        private Pref<float> rewindSeconds, rewindSpeed;
        private Pref<bool> stunts, speedHud;
        private Pref<Key> rewindKey, freezeKey, markerKey;
        private Pref<PadButton> rewindPad, freezePad;

        private sealed class Snapshot
        {
            public Vector3[] Position;
            public Quaternion[] Rotation;
            public Vector3[] Velocity;
            public Vector3[] Spin;
        }

        private readonly List<Snapshot> history = new List<Snapshot>();
        private readonly Stack<Snapshot> snapshotPool = new Stack<Snapshot>();
        private static readonly RaycastHit[] groundHits = new RaycastHit[16];
        private bool rewinding, wantRewind;
        private float rewindCarry;
        private Snapshot rewindLast;
        private readonly List<Rigidbody> pinned = new List<Rigidbody>();

        private bool airborne;
        private int airFrames, groundFrames;
        private float airStart;
        private Vector3 takeoff, airTurn;
        private Quaternion airLast;
        private float bestAir, topSpeed, bestDistance;
        private bool airHelped;
        private string popup;
        private string[] popupLines = new string[0];
        private float tagsAt = -10f;
        private readonly Dictionary<Component, string> tagDistance = new Dictionary<Component, string>();
        private float popupAt = -10f;
        private bool popupBest;

        private bool tricking;
        private Vector3 trickAxis;
        private float trickClock, trickLength, trickOff;
        private int trickLanded;
        private Quaternion trickFrom, trickLevel;
        private Vector3 trickSpeed;

        private RemotePlayer stuck, pendingStick;
        private StickMode stickMode;
        private float orbitAngle;
        private Vector3 stuckLast, stuckVelocity;
        private bool stuckSeen;
        private readonly Dictionary<Rigidbody, bool> gravityBackup = new Dictionary<Rigidbody, bool>();
        private readonly Dictionary<Collider, bool> colliderBackup = new Dictionary<Collider, bool>();

        private bool hasLast;
        private Vector3 lastVelocity, lastPosition;
        private float bounceReady, bumperReady;

        private bool slow;

        public override void OnLoad()
        {
            yeetStrength = Prefs.Slider("yeet", 60f, 10f, 250f, "Yeet strength", "0");
            yeetLift = Prefs.Slider("yeet_lift", 0.35f, 0f, 1.5f, "Yeet upward angle", "0.00", "How much of the yeet goes up instead of forward");
            yeetTumble = Prefs.Toggle("yeet_tumble", true, "Tumble when yeeted");
            trickTime = Prefs.Slider("trick_time", 0.8f, 0.25f, 2f, "Trick rotation time", "0.00", "Seconds for one full flip");
            trickHop = Prefs.Slider("trick_hop", 8f, 0f, 30f, "Trick pop", "0", "Upward kick at the start of a trick. It goes higher by itself when the trick needs more air");
            beyblade = Prefs.Session(Prefs.Toggle("beyblade", false, "Beyblade", "Spins the sled flat while you keep driving"));
            spinRate = Prefs.Slider("spin_rate", 3f, 0.5f, 15f, "Spin speed", "0.0", null);
            bouncy = Prefs.Toggle("bouncy", false, "Bouncy sled", "Hard hits bounce you back off terrain, trees, rocks and landings");
            bounciness = Prefs.Slider("bounciness", 0.9f, 0.2f, 3f, "Bounciness", "0.00", "1 is a perfect bounce, above 1 gains speed every hit");
            bumper = Prefs.Toggle("bumper", false, "Bumper sled", "Ramming another rider launches your sled off them like a pinball. They are not moved");
            bumperPower = Prefs.Slider("bumper_power", 25f, 5f, 120f, "Bumper launch", "0");
            missileTime = Prefs.Slider("missile_time", 1f, 0.4f, 3f, "Missile hang time", "0.00", "Higher arcs take longer to land");
            orbitRadius = Prefs.Slider("orbit_radius", 8f, 2f, 60f, "Orbit radius", "0");
            orbitSpeed = Prefs.Slider("orbit_speed", 20f, 2f, 150f, "Orbit speed", "0");
            orbitHeight = Prefs.Slider("orbit_height", 3f, -2f, 40f, "Orbit height", "0");
            shadowGap = Prefs.Slider("shadow_gap", 6f, 1f, 40f, "Shadow distance", "0");
            stickChoice = Prefs.Choice("stick_mode", "Orbit", new[] { "Orbit", "Hat", "Shadow" }, "Stick style", "Orbit circles them like a moon, Hat sits on their head, Shadow tails right behind them");
            tags = Prefs.Toggle("tags", false, "Player tags", "Name and distance over every rider, visible through terrain. Only you see them");
            slowScale = Prefs.Slider("slow_scale", 0.35f, 0.05f, 1f, "Slow motion speed", "0.00");
            yeetKey = Prefs.Keybind("key_yeet", Key.Digit6, "Yeet");
            backflipKey = Prefs.Keybind("key_backflip", Key.Digit7, "Backflip");
            frontflipKey = Prefs.Keybind("key_frontflip", Key.None, "Frontflip");
            rollKey = Prefs.Keybind("key_roll", Key.Digit8, "Barrel roll");
            spinKey = Prefs.Keybind("key_spin", Key.None, "360 spin");
            beybladeKey = Prefs.Keybind("key_beyblade", Key.Digit9, "Toggle beyblade");
            missileKey = Prefs.Keybind("key_missile", Key.None, "Missile yourself at nearest rider");
            unstickKey = Prefs.Keybind("key_unstick", Key.None, "Let go of rider");
            slowKey = Prefs.Keybind("key_slow", Key.Digit0, "Toggle slow motion");
            yeetPad = Prefs.PadBind("pad_yeet", PadButton.None, "Yeet");
            backflipPad = Prefs.PadBind("pad_backflip", PadButton.None, "Backflip");
            rollPad = Prefs.PadBind("pad_roll", PadButton.None, "Barrel roll");
            beybladePad = Prefs.PadBind("pad_beyblade", PadButton.None, "Toggle beyblade");
            missilePad = Prefs.PadBind("pad_missile", PadButton.None, "Missile yourself at nearest rider");
            slowPad = Prefs.PadBind("pad_slow", PadButton.None, "Toggle slow motion");
            rewindSeconds = Prefs.Slider("rewind_seconds", 10f, 2f, 30f, "Rewind memory", "0", "How far back you can go");
            rewindSpeed = Prefs.Slider("rewind_speed", 1.5f, 0.5f, 4f, "Rewind speed", "0.0");
            stunts = Prefs.Toggle("stunts", false, "Stunt tracker", "Pops up your airtime, jump distance and flips every time you land");
            speedHud = Prefs.Toggle("speed_hud", false, "Airtime and top speed", "How long you are in the air, your best jump and your top speed this session");
            rewindKey = Prefs.Keybind("key_rewind_hold", Key.F5, "Rewind (hold)");
            freezeKey = Prefs.Keybind("key_freeze", Key.None, "Freeze in place");
            markerKey = Prefs.Keybind("key_marker", Key.None, "Missile to map marker");
            rewindPad = Prefs.PadBind("pad_rewind", PadButton.None, "Rewind (hold)");
            freezePad = Prefs.PadBind("pad_freeze", PadButton.None, "Freeze in place");
            Game.SledChanged += OnSledChanged;
        }

        public override void OnDisable()
        {
            Unpin();
            rewinding = false;
            history.Clear();
            Unstick(false);
            SetSlow(false);
            EndTrick(0f);
            hasLast = false;
        }

        private void OnSledChanged(Component sled)
        {
            foreach (var rb in pinned)
                if (rb != null) rb.isKinematic = false;
            pinned.Clear();
            foreach (var pair in gravityBackup)
                if (pair.Key != null) pair.Key.useGravity = pair.Value;
            foreach (var pair in colliderBackup)
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            pendingStick = null;
            RecycleHistory();
            rewindLast = null;
            rewinding = false;
            airborne = false;
            gravityBackup.Clear();
            colliderBackup.Clear();
            stuck = null;
            EndTrick(0f);
            hasLast = false;
        }

        public override void OnUpdate()
        {
            if (slow) Timescale.Slow = slowScale.Value;
            wantRewind = !Menu.InputTaken && Game.HasSled && (Keys.Held(rewindKey.Value) || Pad.Held(rewindPad.Value));
            if (Menu.InputTaken) return;
            if (Game.HasSled && (Keys.Pressed(freezeKey.Value) || Pad.Pressed(freezePad.Value))) TogglePin();
            if (Game.HasSled && Keys.Pressed(markerKey.Value)) MissileToMarker();
            if (Keys.Pressed(slowKey.Value) || Pad.Pressed(slowPad.Value)) SetSlow(!slow);
            if (!Game.HasSled) return;
            if (Keys.Pressed(yeetKey.Value) || Pad.Pressed(yeetPad.Value)) Yeet();
            if (Keys.Pressed(backflipKey.Value) || Pad.Pressed(backflipPad.Value)) Trick(Vector3.left);
            if (Keys.Pressed(frontflipKey.Value)) Trick(Vector3.right);
            if (Keys.Pressed(rollKey.Value) || Pad.Pressed(rollPad.Value)) Trick(Vector3.forward);
            if (Keys.Pressed(spinKey.Value)) Trick(Vector3.up);
            if (Keys.Pressed(missileKey.Value) || Pad.Pressed(missilePad.Value)) Missile(Game.Players.FirstOrDefault());
            if (Keys.Pressed(unstickKey.Value) && stuck != null) Unstick(true);
            if (Keys.Pressed(beybladeKey.Value) || Pad.Pressed(beybladePad.Value))
                beyblade.Value = !beyblade.Value;
        }

        private static IEnumerable<Rigidbody> Live()
        {
            foreach (var rb in Game.Bodies)
                if (rb != null && !rb.isKinematic) yield return rb;
        }

        private static void AddVelocity(Vector3 delta)
        {
            Motion.Pushed();
            foreach (var rb in Live()) rb.linearVelocity += delta;
        }

        private static void SetVelocity(Vector3 v)
        {
            Motion.Pushed();
            foreach (var rb in Live()) rb.linearVelocity = v;
        }

        private static void Tumble(float strength)
        {
            var spin = UnityEngine.Random.onUnitSphere * strength;
            foreach (var rb in Live()) rb.angularVelocity += spin;
        }

        private static Vector3 LookDirection()
        {
            var cam = Camera.main;
            if (cam != null) return cam.transform.forward;
            return Game.Rotation * Vector3.forward;
        }

        private bool Busy()
        {
            var sled = SledCheats.Active;
            return sled != null && sled.Enabled && sled.IsFlying;
        }

        private void Yeet()
        {
            if (stuck != null) Unstick(false);
            var dir = LookDirection();
            dir.y = Mathf.Max(dir.y, 0f) + yeetLift.Value;
            AddVelocity(dir.normalized * yeetStrength.Value);
            if (yeetTumble.Value) Tumble(Mathf.Lerp(3f, 10f, yeetStrength.Value / 250f));
        }

        private void Trick(Vector3 localAxis)
        {
            if (stuck != null || tricking || rewinding || pinned.Count > 0) return;
            if (Busy())
            {
                Toasts.Show("No tricks while you are flying");
                return;
            }
            if (Rider.Off)
            {
                Toasts.Show("Get back on the sled first", Toasts.Kind.Error);
                return;
            }
            var main = Game.Body;
            if (main == null || main.isKinematic) return;
            tricking = true;
            trickAxis = localAxis;
            trickClock = 0f;
            trickOff = 0f;
            trickLanded = 0;
            trickLength = trickTime.Value;
            trickFrom = main.rotation;
            var ahead = Vector3.ProjectOnPlane(main.rotation * Vector3.forward, Vector3.up);
            if (ahead.sqrMagnitude < 0.04f) ahead = Vector3.ProjectOnPlane(main.linearVelocity, Vector3.up);
            trickLevel = Quaternion.LookRotation(ahead.sqrMagnitude < 0.04f ? Vector3.forward : ahead.normalized, Vector3.up);
            Rider.Hold("trick", true);
            var pull = Mathf.Abs(Physics.gravity.y) * SledCheats.GravityScale;
            var need = trickLength + 0.35f;
            RaycastHit below;
            var height = Below(main.position, 200f, out below) ? Mathf.Max(0f, below.distance - 1f) : 200f;
            trickSpeed = main.linearVelocity;
            var rise = trickSpeed.y;
            if (height < 1.5f) rise = Mathf.Max(rise, 0f) + trickHop.Value;
            trickSpeed.y = Mathf.Min(Mathf.Max(rise, pull * need / 2f + 1.5f - height / need), Mathf.Max(rise, 45f));
            Motion.Pushed();
        }

        private void EndTrick(float grace)
        {
            if (!tricking) return;
            tricking = false;
            Rider.Grace(grace);
            Rider.Hold("trick", false);
        }

        private static bool Below(Vector3 from, float reach, out RaycastHit best)
        {
            best = default(RaycastHit);
            var count = Physics.RaycastNonAlloc(from + Vector3.up, Vector3.down, groundHits, reach + 1f, ~0, QueryTriggerInteraction.Ignore);
            var bodies = Game.Bodies;
            var found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.collider == null || (hit.rigidbody != null && bodies.Contains(hit.rigidbody))) continue;
                if (found && hit.distance >= best.distance) continue;
                best = hit;
                found = true;
            }
            return found;
        }

        private void Missile(RemotePlayer target)
        {
            if (target == null)
            {
                Toasts.Show("Nobody to hit", Toasts.Kind.Error);
                return;
            }
            Vector3 pos;
            Quaternion rot;
            if (!Game.LivePose(target, out pos, out rot)) return;
            MissileAt(pos + Vector3.up * 1.2f, target.Name);
        }

        private void MissileToMarker()
        {
            var marker = MapAccess.Markers().LastOrDefault();
            if (marker.Kind == null)
            {
                Toasts.Show("Place a marker on the map first", Toasts.Kind.Error);
                return;
            }
            Vector3 ground;
            var goal = Game.GroundAt(new Vector2(marker.Position.x, marker.Position.z), out ground) ? ground + Vector3.up * 1.5f : marker.Position;
            MissileAt(goal, "your marker");
        }

        private void MissileAt(Vector3 goal, string label)
        {
            if (pinned.Count > 0) Unpin();
            if (stuck != null) Unstick(false);
            var from = Game.Position;
            var flat = new Vector3(goal.x - from.x, 0f, goal.z - from.z).magnitude;
            var t = Mathf.Clamp(flat / 45f, 0.8f, 5f) * missileTime.Value;
            var v = (goal - from) / t - 0.5f * Physics.gravity * t;
            SetVelocity(v);
            var main = Game.Body;
            if (main != null && v.sqrMagnitude > 1f)
            {
                var face = Quaternion.LookRotation(v.normalized, Vector3.up);
                foreach (var rb in Live()) rb.angularVelocity = Vector3.zero;
                main.rotation = face;
            }
            Toasts.Show("Launched at " + label);
        }

        private void TogglePin()
        {
            if (pinned.Count > 0)
            {
                Unpin();
                Toasts.Show("Unfrozen");
                return;
            }
            if (stuck != null) Unstick(false);
            foreach (var rb in Game.Bodies)
            {
                if (rb == null || rb.isKinematic) continue;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                pinned.Add(rb);
            }
            Motion.Pushed();
            Toasts.Show("Frozen in place");
        }

        private void Unpin()
        {
            foreach (var rb in pinned)
                if (rb != null) rb.isKinematic = false;
            if (pinned.Count > 0) Motion.Pushed();
            pinned.Clear();
        }

        private bool StepRewind(float dt)
        {
            var bodies = Game.Bodies;
            if (wantRewind && !rewinding && history.Count > 0 && stuck == null && pinned.Count == 0 && !Busy())
            {
                rewinding = true;
                rewindCarry = 0f;
                EndTrick(0f);
            }
            if (rewinding && (!wantRewind || history.Count == 0))
            {
                rewinding = false;
                if (rewindLast != null && rewindLast.Position.Length == bodies.Count)
                    for (int i = 0; i < bodies.Count; i++)
                    {
                        var rb = bodies[i];
                        if (rb == null || rb.isKinematic) continue;
                        rb.linearVelocity = rewindLast.Velocity[i];
                        rb.angularVelocity = rewindLast.Spin[i];
                    }
                if (history.Count == 0) Toasts.Show("That's as far back as it goes");
                rewindLast = null;
                Motion.Pushed();
                hasLast = false;
                return true;
            }
            if (rewinding)
            {
                rewindCarry += rewindSpeed.Value;
                var steps = Mathf.FloorToInt(rewindCarry);
                rewindCarry -= steps;
                Snapshot snap = null;
                for (int n = 0; n < steps && history.Count > 0; n++)
                {
                    if (snap != null && snap != rewindLast) snapshotPool.Push(snap);
                    snap = history[history.Count - 1];
                    history.RemoveAt(history.Count - 1);
                }
                if (snap != null && snap.Position.Length == bodies.Count)
                {
                    rewindLast = snap;
                    for (int i = 0; i < bodies.Count; i++)
                    {
                        var rb = bodies[i];
                        if (rb == null) continue;
                        rb.position = snap.Position[i];
                        rb.rotation = snap.Rotation[i];
                        if (rb.isKinematic) continue;
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                }
                Motion.Pushed();
                hasLast = false;
                airborne = false;
                return true;
            }
            if (stuck != null || Busy()) return false;
            if (history.Count > 0 && history[history.Count - 1].Position.Length != bodies.Count) RecycleHistory();
            var s = TakeSnapshot(bodies.Count);
            for (int i = 0; i < bodies.Count; i++)
            {
                var rb = bodies[i];
                if (rb == null) continue;
                s.Position[i] = rb.position;
                s.Rotation[i] = rb.rotation;
                s.Velocity[i] = rb.linearVelocity;
                s.Spin[i] = rb.angularVelocity;
            }
            history.Add(s);
            var cap = Mathf.CeilToInt(rewindSeconds.Value / Mathf.Max(dt, 0.001f));
            if (history.Count > cap)
            {
                var drop = history.Count - cap;
                for (int i = 0; i < drop; i++) snapshotPool.Push(history[i]);
                history.RemoveRange(0, drop);
            }
            return false;
        }

        private Snapshot TakeSnapshot(int count)
        {
            while (snapshotPool.Count > 0)
            {
                var pooled = snapshotPool.Pop();
                if (pooled.Position.Length == count) return pooled;
            }
            return new Snapshot
            {
                Position = new Vector3[count],
                Rotation = new Quaternion[count],
                Velocity = new Vector3[count],
                Spin = new Vector3[count]
            };
        }

        private void RecycleHistory()
        {
            foreach (var snap in history) snapshotPool.Push(snap);
            history.Clear();
        }

        private void StepStunts(Rigidbody main, float dt)
        {
            if (!stunts.Value && !speedHud.Value) return;
            var grounded = !Motion.Airborne;
            if (!Motion.Helped) topSpeed = Mathf.Max(topSpeed, main.linearVelocity.magnitude);
            if (!airborne)
            {
                airFrames = grounded ? 0 : airFrames + 1;
                if (airFrames >= 5)
                {
                    airborne = true;
                    airHelped = Motion.Helped;
                    groundFrames = 0;
                    airStart = Time.time - airFrames * dt;
                    takeoff = main.position;
                    airTurn = Vector3.zero;
                    airLast = main.rotation;
                }
                return;
            }
            if (Motion.Helped) airHelped = true;
            var delta = Quaternion.Inverse(airLast) * main.rotation;
            airLast = main.rotation;
            float angle;
            Vector3 axis;
            delta.ToAngleAxis(out angle, out axis);
            if (angle > 180f) angle -= 360f;
            if (!float.IsNaN(axis.x)) airTurn += axis * angle;
            groundFrames = grounded ? groundFrames + 1 : 0;
            if (groundFrames < 3) return;
            airborne = false;
            airFrames = 0;
            if (Motion.LastCarried < airStart - 0.3f) Land(Time.time - airStart - groundFrames * dt, main.position);
        }

        private static int Turns(float degrees)
        {
            return Mathf.FloorToInt((Mathf.Abs(degrees) + 60f) / 360f);
        }

        private void Land(float air, Vector3 at)
        {
            var dist = new Vector2(at.x - takeoff.x, at.z - takeoff.z).magnitude;
            var parts = new List<string>();
            var flips = Turns(airTurn.x);
            if (flips > 0) parts.Add((airTurn.x < 0f ? "Backflip" : "Frontflip") + (flips > 1 ? " x" + flips : ""));
            var rolls = Turns(airTurn.z);
            if (rolls > 0) parts.Add("Barrel roll" + (rolls > 1 ? " x" + rolls : ""));
            var spins = Turns(airTurn.y);
            if (spins > 0) parts.Add((spins * 360) + " spin");
            popupBest = !airHelped && air > bestAir + 0.05f && air >= 1f;
            if (!airHelped)
            {
                bestAir = Mathf.Max(bestAir, air);
                bestDistance = Mathf.Max(bestDistance, dist);
            }
            if (!stunts.Value || (air < 0.9f && parts.Count == 0)) return;
            if (RideCheats.Scoring)
            {
                if (dist >= 5f) RideCheats.Remark(Mathf.RoundToInt(dist) + " m jump" + (popupBest ? ", your longest airtime yet" : ""));
                return;
            }
            var head = air.ToString("0.0") + "s air   " + Mathf.RoundToInt(dist) + " m";
            popup = parts.Count == 0 ? head : string.Join("  +  ", parts.ToArray()) + "\n" + head;
            popupLines = popup.Split('\n');
            popupAt = Time.unscaledTime;
        }

        private void Stick(RemotePlayer p, StickMode mode)
        {
            if (!Game.HasSled)
            {
                Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                return;
            }
            if (Busy())
            {
                SledCheats.Active.StopFlying();
                pendingStick = p;
                stickMode = mode;
                return;
            }
            pendingStick = null;
            Vector3 pos;
            Quaternion rot;
            if (!Game.LivePose(p, out pos, out rot)) return;
            if (stuck == null)
            {
                foreach (var rb in Live())
                {
                    if (!gravityBackup.ContainsKey(rb)) gravityBackup[rb] = rb.useGravity;
                    rb.useGravity = false;
                }
                foreach (var c in Game.Sled.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.isTrigger) continue;
                    colliderBackup[c] = c.enabled;
                    c.enabled = false;
                }
            }
            var offset = Game.Position - pos;
            orbitAngle = Mathf.Atan2(offset.z, offset.x);
            stuck = p;
            stickMode = mode;
            stuckSeen = false;
            stuckVelocity = Vector3.zero;
            EndTrick(0f);
            var what = mode == StickMode.Orbit ? "Orbiting " : mode == StickMode.Hat ? "Riding on " : "Shadowing ";
            Toasts.Show(what + p.Name, Toasts.Kind.Good);
        }

        private void Unstick(bool announce)
        {
            pendingStick = null;
            if (stuck == null && gravityBackup.Count == 0 && colliderBackup.Count == 0) return;
            foreach (var pair in gravityBackup)
                if (pair.Key != null) pair.Key.useGravity = pair.Value;
            gravityBackup.Clear();
            foreach (var pair in colliderBackup)
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            colliderBackup.Clear();
            if (stuck != null && Game.HasSled) SetVelocity(stuckVelocity);
            if (announce && stuck != null) Toasts.Show("Let go of " + stuck.Name);
            stuck = null;
            hasLast = false;
        }

        private void SetSlow(bool on)
        {
            if (on == slow) return;
            Timescale.Slow = on ? slowScale.Value : 1f;
            slow = on;
        }

        public override void OnFixedUpdate()
        {
            var main = Game.Body;
            if (!Game.HasSled || main == null || main.isKinematic)
            {
                hasLast = false;
                airborne = false;
                airFrames = 0;
                EndTrick(0f);
                return;
            }
            var dt = Time.fixedDeltaTime;
            if (StepRewind(dt)) return;
            if (Busy())
            {
                airborne = false;
                airFrames = 0;
            }
            else StepStunts(main, dt);
            if (pendingStick != null && !Busy()) Stick(pendingStick, stickMode);
            if (stuck != null)
            {
                StepStick(main, dt);
                hasLast = false;
                return;
            }
            if (Busy())
            {
                EndTrick(0f);
                hasLast = false;
                return;
            }
            if (tricking) StepTrick(main, dt);
            else if (beyblade.Value) StepSpin(main);
            if (bouncy.Value) StepBounce(main, dt);
            if (bumper.Value) StepBumper(main);
            lastVelocity = main.linearVelocity;
            lastPosition = main.position;
            hasLast = true;
        }

        private void MatchSpin(Rigidbody main)
        {
            foreach (var rb in Live())
                if (rb != main) rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, main.angularVelocity, 0.5f);
        }

        private void StepTrick(Rigidbody main, float dt)
        {
            trickClock += dt;
            var u = Mathf.Clamp01((trickClock + dt) / trickLength);
            var turned = u * u * (3f - 2f * u);
            if (u < 1f)
            {
                if (trickClock > dt * 2f && (main.linearVelocity - trickSpeed).magnitude > 7f) trickOff += dt;
                if (trickOff > 0.08f)
                {
                    EndTrick(0.2f);
                    return;
                }
                var goal = Quaternion.Slerp(trickFrom, trickLevel, turned) * Quaternion.AngleAxis(360f * turned, trickAxis);
                trickSpeed += Physics.gravity * (SledCheats.GravityScale * dt);
                Motion.Turn(main, goal, 0.9f / dt, 40f);
                Motion.Carry(main, trickSpeed);
                return;
            }
            RaycastHit below;
            var up = Below(main.position, 4f, out below) ? Vector3.Slerp(below.normal, Vector3.up, Mathf.InverseLerp(1.5f, 4f, below.distance)) : Vector3.up;
            if (up.y < 0.4f) up = Vector3.up;
            if (!Motion.Airborne) trickLanded++;
            if (trickLanded > 25 || trickClock > trickLength + 8f)
            {
                EndTrick(1f);
                return;
            }
            var speed = main.linearVelocity;
            Motion.Turn(main, Quaternion.LookRotation(Vector3.ProjectOnPlane(trickLevel * Vector3.forward, up).normalized, up), trickLanded == 0 ? 14f : 8f, 12f);
            Motion.Carry(main, speed);
        }

        private void StepSpin(Rigidbody main)
        {
            var av = main.angularVelocity;
            var target = spinRate.Value * Mathf.PI * 2f;
            main.angularVelocity = new Vector3(av.x, target, av.z);
            MatchSpin(main);
        }

        private void StepBounce(Rigidbody main, float dt)
        {
            if (!hasLast || Time.time < bounceReady || Time.time - Mathf.Max(Motion.LastPush, Motion.LastCarried) < 0.15f || Game.TeleportPending) return;
            var expected = lastPosition + lastVelocity * dt;
            if ((main.position - expected).magnitude > 3f) return;
            var dv = main.linearVelocity - lastVelocity;
            var hit = dv.magnitude;
            if (hit < 7f || Vector3.Dot(dv, lastVelocity) >= 0f) return;
            var kick = Mathf.Min(hit * bounciness.Value, 150f);
            foreach (var rb in Live()) rb.linearVelocity += dv.normalized * kick;
            bounceReady = Time.time + 0.12f;
        }

        private void StepBumper(Rigidbody main)
        {
            if (Time.time < bumperReady) return;
            var me = main.position;
            var v = main.linearVelocity;
            foreach (var p in Game.Players)
            {
                Vector3 pos;
                Quaternion rot;
                if (!Game.LivePose(p, out pos, out rot)) continue;
                var d = pos - me;
                var dist = d.magnitude;
                if (dist > 4.5f || dist < 0.01f) continue;
                var closing = Vector3.Dot(v, d / dist);
                if (closing < 6f) continue;
                var away = -d;
                away.y = 0f;
                away = away.sqrMagnitude > 0.01f ? away.normalized : -main.transform.forward;
                var power = bumperPower.Value + closing * 0.5f;
                SetVelocity(v * 0.15f + away * power * 0.6f + Vector3.up * power);
                Tumble(8f);
                bumperReady = Time.time + 1.2f;
                Toasts.Show("Bounced off " + p.Name);
                return;
            }
        }

        private void StepStick(Rigidbody main, float dt)
        {
            Vector3 pos;
            Quaternion rot;
            if (!Game.LivePose(stuck, out pos, out rot))
            {
                var name = stuck.Name;
                Unstick(false);
                Toasts.Show("Lost " + name, Toasts.Kind.Error);
                return;
            }
            if (stuckSeen)
            {
                var raw = (pos - stuckLast) / dt;
                if (raw.magnitude < 400f) stuckVelocity = Vector3.Lerp(stuckVelocity, raw, 0.15f);
            }
            stuckLast = pos;
            stuckSeen = true;
            var yaw = Quaternion.Euler(0f, rot.eulerAngles.y, 0f);
            Vector3 goal;
            Vector3 face;
            switch (stickMode)
            {
                case StickMode.Orbit:
                    orbitAngle += orbitSpeed.Value / Mathf.Max(orbitRadius.Value, 1f) * dt;
                    var ring = new Vector3(Mathf.Cos(orbitAngle), 0f, Mathf.Sin(orbitAngle));
                    goal = pos + ring * orbitRadius.Value + Vector3.up * orbitHeight.Value;
                    face = Vector3.Cross(Vector3.up, ring);
                    break;
                case StickMode.Hat:
                    goal = pos + rot * Vector3.up * 2.4f;
                    face = yaw * Vector3.forward;
                    break;
                default:
                    goal = pos - yaw * Vector3.forward * shadowGap.Value + Vector3.up * 0.6f;
                    face = yaw * Vector3.forward;
                    break;
            }
            var me = main.position;
            if ((goal - me).magnitude > 250f)
            {
                Game.TeleportExact(goal, Quaternion.LookRotation(face, Vector3.up));
                return;
            }
            var want = stuckVelocity + (goal - me) * 6f;
            if (want.magnitude > 300f) want = want.normalized * 300f;
            foreach (var rb in Live())
            {
                rb.useGravity = false;
                rb.linearVelocity = want;
            }
            var up = stickMode == StickMode.Hat ? rot * Vector3.up : Vector3.up;
            var goalRot = Quaternion.LookRotation(face, up);
            var error = goalRot * Quaternion.Inverse(main.rotation);
            float angle;
            Vector3 axis;
            error.ToAngleAxis(out angle, out axis);
            if (angle > 180f) angle -= 360f;
            if (!float.IsNaN(axis.x) && Math.Abs(angle) > 0.01f)
            {
                var spin = axis.normalized * (angle * Mathf.Deg2Rad * 8f);
                if (beyblade.Value) spin.y = spinRate.Value * Mathf.PI * 2f;
                main.angularVelocity = Vector3.Lerp(main.angularVelocity, spin, 0.4f);
            }
            MatchSpin(main);
        }

        public override void OnHud(Hud hud)
        {
            if (rewinding) hud.Status("Rewinding", (history.Count * Time.fixedDeltaTime).ToString("0.0") + " s left");
            else if (pinned.Count > 0) hud.Status("Frozen", freezeKey.Value == Key.None ? null : Keys.Name(freezeKey.Value) + " to let go");
            if (stuck != null)
            {
                var what = stickMode == StickMode.Orbit ? "Orbiting" : stickMode == StickMode.Hat ? "On top of" : "Shadowing";
                hud.Status(what + " " + stuck.Name, unstickKey.Value != Key.None ? Keys.Name(unstickKey.Value) + " or Yeet to let go" : "Yeet to let go");
            }
            if (beyblade.Value) hud.Status("Beyblade", beybladeKey.Value == Key.None ? null : Keys.Name(beybladeKey.Value) + " to stop");
            if (slow) hud.Status("Slow motion", Mathf.RoundToInt(slowScale.Value * 100f) + "%");
            if (speedHud.Value)
            {
                hud.Readout("air", "Airtime", (airborne ? (Time.time - airStart).ToString("0.0") : "0.0") + " s", airborne);
                hud.Readout("best", "Longest", bestAir.ToString("0.0") + " s");
                hud.Readout("top", "Top speed", Mathf.RoundToInt(topSpeed * 3.6f) + " km/h");
            }
            if (tags.Value) DrawTags();
            if (Time.unscaledTime - popupAt < 2.8f && !string.IsNullOrEmpty(popup)) hud.Panel(HudSpot.Top, Draw.S(620), Draw.S(popupLines.Length > 1 ? 88 : 60), DrawPopup);
        }

        private void DrawPopup(Rect r)
        {
            var age = Time.unscaledTime - popupAt;
            var alpha = Mathf.Clamp01(age * 8f) * Mathf.Clamp01((2.8f - age) * 2.5f);
            var y = r.y;
            if (popupBest)
            {
                RideHud.Line(new Rect(r.x, y, r.width, Draw.S(24)), "New longest airtime", 17f, Theme.Fade(Theme.Accent, alpha), Anchor.Center);
                y += Draw.S(24);
            }
            for (int i = 0; i < popupLines.Length; i++)
            {
                if (i == 0) RideHud.Big(new Rect(r.x, y, r.width, Draw.S(36)), popupLines[i], 28f, Theme.Fade(Color.white, alpha), Anchor.Center);
                else RideHud.Line(new Rect(r.x, y, r.width, Draw.S(26)), popupLines[i], 17f, Theme.Fade(Color.white, alpha), Anchor.Center);
                y += Draw.S(i == 0 ? 36 : 26);
            }
        }

        private void DrawTags()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var players = Game.Players;
            if (Time.unscaledTime - tagsAt > 0.25f)
            {
                tagsAt = Time.unscaledTime;
                tagDistance.Clear();
            }
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                Vector3 pos;
                Quaternion rot;
                if (!Game.LivePose(p, out pos, out rot)) continue;
                var sp = cam.WorldToScreenPoint(pos + Vector3.up * 2.6f);
                if (sp.z <= 0.5f) continue;
                var x = sp.x * Screen.width / Mathf.Max(cam.pixelWidth, 1);
                var y = Screen.height - sp.y * Screen.height / Mathf.Max(cam.pixelHeight, 1);
                string dist;
                var known = !ReferenceEquals(p.Component, null);
                if (!known || !tagDistance.TryGetValue(p.Component, out dist))
                {
                    dist = Game.HasSled ? Game.Distance(Vector3.Distance(Game.Position, pos)) : "";
                    if (known) tagDistance[p.Component] = dist;
                }
                var target = stuck != null && ReferenceEquals(stuck.Component, p.Component);
                var nameW = Draw.Width(p.Name, 16, true);
                var distW = Draw.Width(dist, 15);
                var w = nameW + distW + Draw.S(30);
                var h = Draw.S(28);
                var r = new Rect(Mathf.Round(x - w / 2f), Mathf.Round(y - h), w, h);
                Draw.Round(r, Theme.Fade(target ? Theme.Accent : Theme.Window, 0.82f), 0f);
                Draw.Text(new Rect(r.x + Draw.S(10), r.y, nameW + 2, h), p.Name, 16, target ? Theme.OnAccent : Theme.Text, Anchor.Left, true);
                Draw.Text(new Rect(r.x + Draw.S(20) + nameW, r.y, distW + 2, h), dist, 15, target ? Theme.OnAccent : Theme.Soft);
            }
        }

        private static string Bind(Pref<Key> key, Pref<PadButton> pad)
        {
            if (pad != null && Pad.Active && pad.Value != PadButton.None) return Pad.Name(pad.Value);
            return key.Value == Key.None ? "no key" : Keys.Name(key.Value);
        }

        public override void OnMenu(Page p)
        {
            p.Note("Everything here moves only your own sled. Other riders see your sled move but are never moved themselves. Tags only show on your screen. Slow motion slows your game, not theirs. Never bail on the Sled page keeps you on through the landings.");

            p.Section("Launch");
            var act = p.ButtonGrid(3, new[] { "Yeet", "Missile at nearest", "Missile to marker", "Backflip", "Frontflip", "Barrel roll", "360 spin", "Freeze in place" },
                new[] { Bind(yeetKey, yeetPad), Bind(missileKey, missilePad), Bind(markerKey, null), Bind(backflipKey, backflipPad), Bind(frontflipKey, null), Bind(rollKey, rollPad), Bind(spinKey, null), pinned.Count > 0 ? "frozen" : Bind(freezeKey, freezePad) });
            if (act >= 0 && !Game.HasSled) Toasts.Show("Get on a sled first", Toasts.Kind.Error);
            else
                switch (act)
                {
                    case 0: Yeet(); break;
                    case 1: Missile(Game.Players.FirstOrDefault()); break;
                    case 2: MissileToMarker(); break;
                    case 3: Trick(Vector3.left); break;
                    case 4: Trick(Vector3.right); break;
                    case 5: Trick(Vector3.forward); break;
                    case 6: Trick(Vector3.up); break;
                    case 7: TogglePin(); break;
                }
            p.Slider(yeetStrength, " m/s");
            p.Slider(yeetLift);
            p.Toggle(yeetTumble);
            p.Slider(missileTime, "x");
            p.Slider(trickTime, " s");
            p.Slider(trickHop, " m/s");

            p.Section("Rewind", history.Count > 0 ? (history.Count * Time.fixedDeltaTime).ToString("0.0") + "s saved" : null);
            p.Note("Hold " + Bind(rewindKey, rewindPad) + " to run your sled backwards through the last few seconds. Let go and you keep the speed you had back then.");
            p.Slider(rewindSeconds, " s");
            p.Slider(rewindSpeed, "x");

            p.Section("Stunts", bestAir > 0f ? "best " + bestAir.ToString("0.0") + "s, " + Mathf.RoundToInt(bestDistance) + " m" : null);
            p.Toggle(stunts);
            p.Toggle(speedHud);
            if (p.Button("Reset records", ButtonKind.Quiet))
            {
                bestAir = 0f;
                bestDistance = 0f;
                topSpeed = 0f;
            }

            p.Section("Physics");
            p.Toggle(beyblade);
            p.Slider(spinRate, " rev/s");
            p.Toggle(bouncy);
            p.Slider(bounciness, "x");
            p.Toggle(bumper);
            p.Slider(bumperPower, " m/s");

            var players = Game.Players;
            p.Section("Riders", players.Count == 0 ? "nobody else here" : players.Count.ToString());
            if (stuck != null && p.Button("Let go of " + stuck.Name, ButtonKind.Primary)) Unstick(true);
            if (players.Count == 0) p.Note("Other riders show up here. Stick moves your sled to follow them in the style below, Missile arcs your sled down on top of them. Neither moves them.");
            p.Choice(stickChoice);
            foreach (var pl in players)
            {
                var a = p.Item(pl.Name, Game.Distance(pl.Distance) + " " + Game.Heading(Game.Position, pl.Position), "Stick", "Missile");
                if (a == 0) Stick(pl, stickChoice.Value == "Hat" ? StickMode.Hat : stickChoice.Value == "Shadow" ? StickMode.Shadow : StickMode.Orbit);
                if (a == 1) Missile(pl);
            }
            p.Slider(orbitRadius, " m");
            p.Slider(orbitSpeed, " m/s");
            p.Slider(orbitHeight, " m");
            p.Slider(shadowGap, " m");
            p.Toggle(tags);

            p.Section("Slow motion", slow ? "on" : "off");
            if (p.Button(slow ? "Back to normal speed" : "Slow everything down", slow ? ButtonKind.Primary : ButtonKind.Normal)) SetSlow(!slow);
            p.Slider(slowScale, "x");

            p.Section("Keys");
            p.Keybind(yeetKey);
            p.Keybind(missileKey);
            p.Keybind(backflipKey);
            p.Keybind(frontflipKey);
            p.Keybind(rollKey);
            p.Keybind(spinKey);
            p.Keybind(beybladeKey);
            p.Keybind(unstickKey);
            p.Keybind(slowKey);
            p.Keybind(rewindKey);
            p.Keybind(freezeKey);
            p.Keybind(markerKey);
            p.Section("Controller buttons", "every button is already a game control, so pick one you can spare");
            p.PadBind(yeetPad);
            p.PadBind(missilePad);
            p.PadBind(backflipPad);
            p.PadBind(rollPad);
            p.PadBind(beybladePad);
            p.PadBind(slowPad);
            p.PadBind(rewindPad);
            p.PadBind(freezePad);
        }
    }
}
