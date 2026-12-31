using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class Binding
    {
        private readonly object owner;
        private readonly MemberInfo parent;
        private readonly MemberInfo leaf;
        private readonly bool isDouble;
        public readonly double Original;

        private Binding(object owner, MemberInfo parent, MemberInfo leaf, double original, bool isDouble)
        {
            this.owner = owner;
            this.parent = parent;
            this.leaf = leaf;
            this.isDouble = isDouble;
            Original = original;
        }

        public static Binding Make(object owner, string field, string parentField = null)
        {
            if (owner == null) return null;
            MemberInfo parent = null;
            var target = owner;
            if (parentField != null)
            {
                parent = R.Member(owner.GetType(), parentField);
                target = R.Read(owner, parent);
                if (target == null) return null;
            }
            var leaf = R.Member(target.GetType(), field);
            if (leaf == null) return null;
            var value = R.Read(target, leaf);
            if (value is float) return new Binding(owner, parent, leaf, (float)value, false);
            if (value is double) return new Binding(owner, parent, leaf, (double)value, true);
            return null;
        }

        public void Set(double value)
        {
            var target = parent == null ? owner : R.Read(owner, parent);
            if (target == null) return;
            if (!R.Write(target, leaf, isDouble ? (object)value : (object)(float)value)) return;
            if (parent != null && target.GetType().IsValueType) R.Write(owner, parent, target);
        }

        public void Scale(double factor) { Set(Original * factor); }
        public void Restore() { Set(Original); }
    }

    internal sealed class BindingGroup
    {
        public readonly List<Binding> Items = new List<Binding>();
        private double applied = 1.0;

        public void Add(Binding b) { if (b != null) Items.Add(b); }

        public void Apply(double factor)
        {
            if (Math.Abs(factor - applied) < 1e-6) return;
            foreach (var b in Items) b.Scale(factor);
            applied = factor;
        }

        public void Restore()
        {
            if (Math.Abs(applied - 1.0) < 1e-6) return;
            foreach (var b in Items) b.Restore();
            applied = 1.0;
        }
    }

    internal sealed class SledCheats : SleddersMod
    {
        internal static SledCheats Active;

        public override string MenuTitle { get { return "Sled"; } }
        public override int MenuOrder { get { return 10; } }

        private Pref<float> speed, power, weight, brakes, grip, steering, air, antiRoll, spring, damping, track, gravity;
        private Pref<bool> noBail, infiniteFuel, headlights, fly, noclip, followCamera, keepMomentum;
        private Pref<float> boostStrength, hopStrength, flySpeed;
        private Pref<Key> boostKey, hopKey, uprightKey, flyKey, stopKey;
        private Pref<PadButton> boostPad, hopPad, uprightPad, flyPad, stopPad;

        private readonly Dictionary<string, BindingGroup> groups = new Dictionary<string, BindingGroup>();
        private Binding fallThreshold, fuelUsage;
        private MemberInfo fuelEnabledMember;
        private object fuelOwner;
        private bool fuelOriginal;
        private object mesh;
        private MemberInfo powerMember;
        private object headlight;
        private Component captured;
        private bool appliedNoBail, appliedFuel;
        private readonly Dictionary<Rigidbody, bool> gravityBackup = new Dictionary<Rigidbody, bool>();
        private readonly HashSet<Component> swamps = new HashSet<Component>();
        private Component swampSled;
        private static FieldInfo swampField;
        private Vector3 markPosition;
        private Quaternion markRotation;
        private bool hasMark;
        private int markScene;

        public override void OnLoad()
        {
            Active = this;
            speed = Prefs.Slider("top_speed", 1f, 1f, 10f, "Top speed", "0.0", "Raises the drivetrain speed limit");
            power = Prefs.Slider("power", 1f, 1f, 10f, "Engine power", "0.0");
            weight = Prefs.Slider("weight", 1f, 0.1f, 3f, "Sled weight", "0.00");
            brakes = Prefs.Slider("brakes", 1f, 0.25f, 5f, "Brakes", "0.00");
            grip = Prefs.Slider("grip", 1f, 0.25f, 5f, "Grip", "0.00");
            steering = Prefs.Slider("steering", 1f, 0.5f, 3f, "Ski steering angle", "0.00");
            air = Prefs.Slider("air", 1f, 0f, 6f, "Air control", "0.00", "How hard leaning rotates you in the air");
            antiRoll = Prefs.Slider("anti_roll", 1f, 0.25f, 5f, "Roll stability", "0.00");
            spring = Prefs.Slider("spring", 1f, 0.25f, 4f, "Suspension spring", "0.00");
            damping = Prefs.Slider("damping", 1f, 0.25f, 4f, "Suspension damping", "0.00");
            track = Prefs.Slider("track", 1f, 0.25f, 4f, "Track stiffness", "0.00");
            gravity = Prefs.Slider("gravity", 1f, 0f, 3f, "Gravity on your sled", "0.00");
            noBail = Prefs.Toggle("no_bail", false, "Never bail", "Crashes no longer throw you off");
            infiniteFuel = Prefs.Toggle("infinite_fuel", false, "Infinite fuel");
            headlights = Prefs.Toggle("headlights", false, "Headlights always on");
            fly = Prefs.Toggle("fly", false, "Fly", "WASD or left stick, Space/R2 up, Ctrl/L2 down, Shift/L3 faster, scroll for speed");
            flySpeed = Prefs.Slider("fly_speed", 35f, 5f, 200f, "Fly speed", "0", null);
            followCamera = Prefs.Toggle("fly_camera", true, "Fly where you look", "Off keeps forward flat so you only climb with Space or R2");
            noclip = Prefs.Toggle("fly_noclip", false, "Pass through things while flying");
            keepMomentum = Prefs.Toggle("fly_momentum", true, "Keep speed when you stop flying");
            boostStrength = Prefs.Slider("boost", 20f, 5f, 80f, "Boost strength", "0");
            hopStrength = Prefs.Slider("hop", 9f, 2f, 40f, "Hop strength", "0");
            boostKey = Prefs.Keybind("key_boost", Key.B, "Boost");
            hopKey = Prefs.Keybind("key_hop", Key.H, "Hop");
            uprightKey = Prefs.Keybind("key_upright", Key.Digit3, "Flip upright");
            flyKey = Prefs.Keybind("key_fly", Key.Digit4, "Toggle fly");
            stopKey = Prefs.Keybind("key_stop", Key.Digit5, "Full stop");
            boostPad = Prefs.PadBind("pad_boost", PadButton.None, "Boost");
            hopPad = Prefs.PadBind("pad_hop", PadButton.None, "Hop");
            uprightPad = Prefs.PadBind("pad_upright", PadButton.None, "Flip upright");
            flyPad = Prefs.PadBind("pad_fly", PadButton.None, "Toggle fly");
            stopPad = Prefs.PadBind("pad_stop", PadButton.None, "Full stop");
            Game.SledChanged += OnSledChanged;
        }

        public override void OnEnable()
        {
            var sledType = R.T("SnowmobileController");
            if (sledType != null)
            {
                int n = 0;
                foreach (var m in sledType.GetMethods(R.All))
                {
                    if (m.Name != "UpdateSimulation" || m.IsAbstract || m.DeclaringType != sledType) continue;
                    Harmony.Patch(m, new HarmonyMethod(typeof(SledCheats), "PowerPrefix"), new HarmonyMethod(typeof(SledCheats), "PowerPostfix"), null, new HarmonyMethod(typeof(SledCheats), "PowerFinalizer"), null);
                    n++;
                }
                foreach (var m in sledType.GetMethods(R.All))
                    if (m.Name == "LocalInit" && !m.IsAbstract && m.DeclaringType == sledType)
                        Harmony.Patch(m, new HarmonyMethod(typeof(SledCheats), "BeforeInit"), new HarmonyMethod(typeof(SledCheats), "AfterInit"));
                if (n == 0) Log.Warn("UpdateSimulation not found, engine power is unavailable");
            }
            var headType = R.T("HeadLight");
            var refresh = headType == null ? null : R.Method(headType, "Refresh", typeof(bool));
            if (refresh != null) Harmony.Patch(refresh, new HarmonyMethod(typeof(SledCheats), "HeadlightPrefix"));
            var swampType = R.T("AntiSwamp");
            if (swampType != null)
            {
                swampField = swampType.GetField("gravityEffectedRigidbodies", R.All);
                MethodInfo simulate = null;
                foreach (var m in swampType.GetMethods(R.All))
                    if (m.Name == "Simulate" && m.DeclaringType == swampType && m.ReturnType == typeof(float)) simulate = m;
                if (simulate != null && swampField != null) Harmony.Patch(simulate, null, new HarmonyMethod(typeof(SledCheats), "SwampPostfix"));
                else Log.Warn("AntiSwamp.Simulate not found, the gravity slider only reaches part of the sled");
            }
        }

        public override void OnDisable()
        {
            if (flying) EndFlight();
            RestoreAll();
            Clear();
        }

        private void OnSledChanged(Component sled)
        {
            RestoreAll();
            flying = false;
            RestoreColliders();
            Clear();
            if (hasMark && (sled == null || sled.gameObject.scene.handle != markScene)) hasMark = false;
        }

        private void Clear()
        {
            groups.Clear();
            fallThreshold = null;
            fuelUsage = null;
            fuelEnabledMember = null;
            fuelOwner = null;
            mesh = null;
            powerMember = null;
            headlight = null;
            captured = null;
            appliedNoBail = false;
            appliedFuel = false;
            gravityBackup.Clear();
            swamps.Clear();
            swampSled = null;
        }

        private BindingGroup Group(string name)
        {
            BindingGroup g;
            if (!groups.TryGetValue(name, out g)) groups[name] = g = new BindingGroup();
            return g;
        }

        private void Capture(Component sled)
        {
            Clear();
            captured = sled;
            var pb = Game.PhysicsBase;
            mesh = pb == null ? null : R.Get(pb, "meshInterpretter");
            headlight = pb == null ? null : R.Get(pb, "headLightController");
            if (mesh != null)
            {
                Group("speed").Add(Binding.Make(mesh, "drivetrainMaxSpeed1"));
                Group("speed").Add(Binding.Make(mesh, "drivetrainMaxSpeed2"));
                Group("brakes").Add(Binding.Make(mesh, "breakForce"));
                powerMember = R.Member(mesh.GetType(), "power");
            }
            Group("steering").Add(Binding.Make(pb, "skisMaxAngle"));
            Group("air").Add(Binding.Make(sled, "driverTorgueFactorPitch"));
            Group("air").Add(Binding.Make(sled, "driverTorgueFactorRoll"));
            Group("weight").Add(Binding.Make(Game.Body, "mass"));
            var seen = new HashSet<object>();
            foreach (var c in sled.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var n = c.GetType().Name;
                if (n == "SkiHardSurfaceContact" || n == "TrackHardSurfaceContact")
                    Group("grip").Add(Binding.Make(c, "grip", "contactBase"));
                else if (n == "SuspensionController")
                {
                    Group("track").Add(Binding.Make(c, "trackRigidityFront"));
                    Group("track").Add(Binding.Make(c, "trackRigidityRear"));
                    Group("anti_roll").Add(Binding.Make(c, "antiRollBarFactor"));
                }
                else if (n == "Shock")
                {
                    foreach (var s in new[] { "soft", "hard" })
                    {
                        var settings = R.Get(c, s);
                        if (settings == null || !seen.Add(settings)) continue;
                        Group("spring").Add(Binding.Make(settings, "springFactor"));
                        Group("damping").Add(Binding.Make(settings, "damperFactor"));
                    }
                }
            }
            var ragdoll = R.Get(sled, "ragDollCollisionController");
            fallThreshold = Binding.Make(ragdoll, "ragdollTreshold");
            fuelUsage = Binding.Make(sled, "fuelUsageMultiplier");
            fuelEnabledMember = R.Member(sled.GetType(), "enableFuelConsumption");
            fuelOwner = sled;
            var fe = R.Read(sled, fuelEnabledMember);
            fuelOriginal = fe is bool && (bool)fe;
            var count = 0;
            foreach (var g in groups.Values) count += g.Items.Count;
            Log.Info("Captured " + Game.SledName + " (" + count + " tunables, power " + (powerMember != null) + ")");
        }

        private void Apply()
        {
            Group("speed").Apply(speed.Value);
            Group("brakes").Apply(brakes.Value);
            Group("steering").Apply(steering.Value);
            Group("air").Apply(air.Value);
            Group("weight").Apply(weight.Value);
            Group("grip").Apply(grip.Value);
            Group("track").Apply(track.Value);
            Group("anti_roll").Apply(antiRoll.Value);
            Group("spring").Apply(spring.Value);
            Group("damping").Apply(damping.Value);
            if (fallThreshold != null && (noBail.Value || appliedNoBail))
            {
                fallThreshold.Set(noBail.Value ? 1e7 : fallThreshold.Original);
                appliedNoBail = noBail.Value;
            }
            if (infiniteFuel.Value || appliedFuel)
            {
                if (infiniteFuel.Value && !appliedFuel) Refuel();
                if (fuelEnabledMember != null) R.Write(fuelOwner, fuelEnabledMember, infiniteFuel.Value ? false : fuelOriginal);
                if (fuelUsage != null) fuelUsage.Set(infiniteFuel.Value ? 0.0 : fuelUsage.Original);
                appliedFuel = infiniteFuel.Value;
            }
        }

        private void RestoreAll()
        {
            foreach (var g in groups.Values) g.Restore();
            if (appliedNoBail && fallThreshold != null) fallThreshold.Restore();
            if (appliedFuel)
            {
                if (fuelEnabledMember != null) R.Write(fuelOwner, fuelEnabledMember, fuelOriginal);
                if (fuelUsage != null) fuelUsage.Restore();
            }
            appliedNoBail = false;
            appliedFuel = false;
            RestoreGravity();
        }

        private void RestoreGravity()
        {
            foreach (var pair in gravityBackup)
                if (pair.Key != null) pair.Key.useGravity = pair.Value;
            gravityBackup.Clear();
        }

        public override void OnUpdate()
        {
            var sled = Game.Sled;
            if (sled == null)
            {
                if (flying) EndFlight();
                return;
            }
            if (!ReferenceEquals(sled, captured)) Capture(sled);
            Apply();
            if (Menu.InputTaken) return;
            if (Keys.Pressed(boostKey.Value) || Pad.Pressed(boostPad.Value)) Boost();
            if (Keys.Pressed(hopKey.Value) || Pad.Pressed(hopPad.Value)) Hop();
            if (Keys.Pressed(uprightKey.Value) || Pad.Pressed(uprightPad.Value)) Upright();
            if (Keys.Pressed(stopKey.Value) || Pad.Pressed(stopPad.Value)) Stop();
            if (Keys.Pressed(flyKey.Value) || Pad.Pressed(flyPad.Value))
            {
                fly.Value = !fly.Value;
                Toasts.Show(fly.Value ? "Fly on" : "Fly off");
            }
            if (flying)
            {
                try
                {
                    var mouse = Mouse.current;
                    var wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
                    if (Math.Abs(wheel) > 0.01f)
                    {
                        flySpeed.Value = Mathf.Clamp(Mathf.Round(flySpeed.Value * (wheel > 0f ? 1.2f : 1f / 1.2f)), flySpeed.Min, flySpeed.Max);
                        speedShownUntil = Time.unscaledTime + 1.2f;
                    }
                }
                catch
                {
                }
            }
        }

        private bool flying;
        private float flyTextAt = -10f;
        private string flyText = "";

        internal bool IsFlying { get { return flying || fly.Value; } }

        internal void StopFlying()
        {
            if (fly.Value) fly.Value = false;
        }
        private float speedShownUntil;
        private Vector3 flyVelocity;
        private readonly Dictionary<Collider, bool> colliderBackup = new Dictionary<Collider, bool>();

        private void BeginFlight()
        {
            flying = true;
            var main = Game.Body;
            flyVelocity = main != null ? main.linearVelocity : Vector3.zero;
            foreach (var rb in Game.Bodies)
            {
                if (rb == null) continue;
                if (!gravityBackup.ContainsKey(rb)) gravityBackup[rb] = rb.useGravity;
                rb.useGravity = false;
            }
        }

        private void EndFlight()
        {
            flying = false;
            RestoreGravity();
            RestoreColliders();
        }

        private void SetNoclip(bool on)
        {
            if (on && colliderBackup.Count == 0 && Game.Sled != null)
            {
                foreach (var c in Game.Sled.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.isTrigger) continue;
                    colliderBackup[c] = c.enabled;
                    c.enabled = false;
                }
            }
            else if (!on && colliderBackup.Count > 0) RestoreColliders();
        }

        private void RestoreColliders()
        {
            foreach (var pair in colliderBackup)
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            colliderBackup.Clear();
        }

        private Vector3 FlyInput(out bool fast)
        {
            fast = false;
            var move = Vector3.zero;
            if (Menu.InputTaken) return move;
            if (Keys.Held(Key.W)) move.z += 1f;
            if (Keys.Held(Key.S)) move.z -= 1f;
            if (Keys.Held(Key.D)) move.x += 1f;
            if (Keys.Held(Key.A)) move.x -= 1f;
            if (Keys.Held(Key.Space)) move.y += 1f;
            if (Keys.Held(Key.LeftCtrl)) move.y -= 1f;
            fast = Keys.Held(Key.LeftShift);
            var pad = Pad.Current;
            if (pad != null)
            {
                try
                {
                    var stick = pad.leftStick.ReadValue();
                    if (stick.sqrMagnitude > 0.02f)
                    {
                        move.x += stick.x;
                        move.z += stick.y;
                    }
                    move.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                    if (pad.leftStickButton.isPressed) fast = true;
                }
                catch
                {
                }
            }
            return move;
        }

        public override void OnFixedUpdate()
        {
            if (!Game.HasSled) return;
            var bodies = Game.Bodies;
            if (fly.Value)
            {
                if (!flying) BeginFlight();
                SetNoclip(noclip.Value);
                var main = Game.Body;
                if (main == null || main.isKinematic) return;
                var dt = Time.fixedDeltaTime;
                var cam = Camera.main;
                var look = cam != null ? cam.transform.forward : main.rotation * Vector3.forward;
                var flat = new Vector3(look.x, 0f, look.z);
                if (flat.sqrMagnitude < 0.0001f) flat = main.rotation * Vector3.forward;
                flat.Normalize();
                var right = Vector3.Cross(Vector3.up, flat);
                bool fast;
                var input = FlyInput(out fast);
                var forward = followCamera.Value ? look.normalized : flat;
                var wish = forward * input.z + right * input.x + Vector3.up * input.y;
                if (wish.sqrMagnitude > 1f) wish.Normalize();
                var top = flySpeed.Value * (fast ? 2.5f : 1f);
                var target = wish * top;
                var rate = target.sqrMagnitude > 0.01f ? top * 1.6f : top * 2.4f;
                flyVelocity = Vector3.MoveTowards(flyVelocity, target, Mathf.Max(rate, 20f) * dt);
                foreach (var rb in bodies)
                {
                    if (rb == null || rb.isKinematic) continue;
                    rb.useGravity = false;
                    rb.linearVelocity = flyVelocity;
                }

                var horizontal = new Vector3(flyVelocity.x, 0f, flyVelocity.z);
                var heading = horizontal.magnitude > 3f ? horizontal.normalized : flat;
                var sideways = Vector3.Dot(target - flyVelocity, right) / Mathf.Max(top, 1f);
                var climb = flyVelocity.y / Mathf.Max(top, 1f);
                var bank = Mathf.Clamp(-input.x * 18f - sideways * 25f, -35f, 35f);
                var pitch = Mathf.Clamp(-climb * 25f, -30f, 30f);
                var goal = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(pitch, 0f, bank);
                var error = goal * Quaternion.Inverse(main.rotation);
                float angle;
                Vector3 axis;
                error.ToAngleAxis(out angle, out axis);
                if (angle > 180f) angle -= 360f;
                if (!float.IsNaN(axis.x) && Math.Abs(angle) > 0.01f)
                {
                    var wanted = axis.normalized * (angle * Mathf.Deg2Rad * 6f);
                    main.angularVelocity = Vector3.Lerp(main.angularVelocity, wanted, 0.35f);
                }
                foreach (var rb in bodies)
                    if (rb != null && rb != main && !rb.isKinematic) rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, main.angularVelocity, 0.5f);
                return;
            }
            if (flying)
            {
                EndFlight();
                var main = Game.Body;
                if (main != null && !keepMomentum.Value)
                    foreach (var rb in bodies)
                        if (rb != null && !rb.isKinematic) rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, 5f);
            }
            if (gravityBackup.Count > 0) RestoreGravity();
            if (Math.Abs(gravity.Value - 1f) > 0.001f)
            {
                CaptureSwamps();
                var extra = Physics.gravity * (gravity.Value - 1f);
                foreach (var rb in bodies)
                    if (rb != null && !rb.isKinematic && rb.useGravity) rb.AddForce(extra, ForceMode.Acceleration);
            }
        }

        private void CaptureSwamps()
        {
            var sled = Game.Sled;
            if (sled == swampSled) return;
            swampSled = sled;
            swamps.Clear();
            if (sled == null || swampField == null) return;
            foreach (var c in sled.transform.root.GetComponentsInChildren(swampField.DeclaringType, true))
                if (c != null) swamps.Add(c);
        }

        private static void SwampPostfix(Component __instance, float __result)
        {
            var self = Active;
            if (self == null || !self.Enabled || self.flying || swampField == null) return;
            var g = self.gravity.Value;
            if (Math.Abs(g - 1f) <= 0.001f || !self.swamps.Contains(__instance)) return;
            var list = swampField.GetValue(__instance) as Rigidbody[];
            if (list == null) return;
            var extra = Physics.gravity * ((g - 1f) * __result);
            for (int i = 0; i < list.Length; i++)
            {
                var rb = list[i];
                if (rb != null && !rb.isKinematic) rb.AddForce(extra, ForceMode.Acceleration);
            }
        }

        public override void OnGUI()
        {
            if (!flying || Menu.IsOpen || Toasts.Muted || !Draw.Repaint) return;
            if (Time.unscaledTime - flyTextAt > 0.1f)
            {
                flyTextAt = Time.unscaledTime;
                flyText = "FLYING  " + Mathf.RoundToInt(flyVelocity.magnitude) + " / " + Mathf.RoundToInt(flySpeed.Value) + " m/s";
            }
            var text = flyText;
            var showSpeed = Time.unscaledTime < speedShownUntil;
            var w = Draw.Width(text, 14, true) + Draw.S(36);
            var r = new Rect((Screen.width - w) / 2f, Draw.S(22), w, Draw.S(34));
            Draw.Box(r, Theme.Fade(Theme.Window, 0.8f), r.height / 2f);
            Draw.Circle(new Vector2(r.x + Draw.S(16), r.center.y), Draw.S(4), showSpeed ? Theme.Text : Theme.Accent);
            Draw.Text(new Rect(r.x + Draw.S(26), r.y, w, r.height), text, 14, Theme.Text, Anchor.Left, true);
        }

        private static string Bind(Pref<Key> key, Pref<PadButton> pad)
        {
            if (Pad.Active && pad.Value != PadButton.None) return Pad.Name(pad.Value);
            return Keys.Name(key.Value);
        }

        private void Boost()
        {
            Game.MarkImpulse();
            var b = Game.Body;
            if (b != null) b.AddForce(b.transform.forward * boostStrength.Value, ForceMode.VelocityChange);
        }

        private void Hop()
        {
            Game.MarkImpulse();
            var b = Game.Body;
            if (b != null) b.AddForce(Vector3.up * hopStrength.Value, ForceMode.VelocityChange);
        }

        private void Upright()
        {
            if (!Game.HasSled) return;
            Game.TeleportExact(Game.Position + Vector3.up * 1.5f, Game.Rotation);
        }

        private void Stop()
        {
            Game.MarkImpulse();
            foreach (var rb in Game.Bodies)
            {
                if (rb == null || rb.isKinematic) continue;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        private bool Refuel()
        {
            var sled = Game.Sled;
            var m = sled == null ? null : R.Method(sled.GetType(), "SetFuel", typeof(float));
            if (m == null) return false;
            try
            {
                m.Invoke(sled, new object[] { 1f });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool LastCheckpoint()
        {
            var sled = Game.Sled;
            var spawn = R.Get(sled, "lastValidSpawn");
            if (!(spawn is Pose)) return false;
            var pose = (Pose)spawn;
            return Game.TeleportExact(pose.position, pose.rotation);
        }

        public override void OnMenu(Page p)
        {
            if (!Game.HasSled) p.Note("Get on a sled to use these. Settings stay saved and apply as soon as you ride.");
            else p.Note("Riding " + Game.SledName + ". Right click a slider to reset it.");

            p.Section("Actions");
            var act = p.ButtonGrid(3, new[] { "Boost", "Hop", "Flip upright", "Full stop", "Refuel", "Last checkpoint", "Mark spot", "Back to mark", "Reset all" },
                new[] { Bind(boostKey, boostPad), Bind(hopKey, hopPad), Bind(uprightKey, uprightPad), Bind(stopKey, stopPad), "fills the tank", "game respawn", "remember here", hasMark ? "ready" : "none yet", "defaults" });
            switch (act)
            {
                case 0: Boost(); break;
                case 1: Hop(); break;
                case 2: Upright(); break;
                case 3: Stop(); break;
                case 4: Toasts.Show(Refuel() ? "Tank full" : "No fuel on this sled"); break;
                case 5: if (!LastCheckpoint()) Toasts.Show("No checkpoint yet", Toasts.Kind.Error); break;
                case 6:
                    if (Game.HasSled)
                    {
                        markPosition = Game.Position;
                        markRotation = Game.Rotation;
                        markScene = Game.Sled.gameObject.scene.handle;
                        hasMark = true;
                        Toasts.Show("Spot marked", Toasts.Kind.Good);
                    }
                    break;
                case 7:
                    if (hasMark) Game.TeleportExact(markPosition + Vector3.up * 0.5f, markRotation);
                    else Toasts.Show("Mark a spot first", Toasts.Kind.Error);
                    break;
                case 8:
                    foreach (var pref in Prefs.Items) if (pref.Kind == PrefKind.Slider || pref.Kind == PrefKind.Toggle) pref.Reset();
                    Toasts.Show("Sled back to stock");
                    break;
            }

            p.Section("Engine");
            p.Slider(speed, "x");
            p.Slider(power, "x");
            p.Slider(weight, "x");
            p.Slider(brakes, "x");

            p.Section("Handling");
            p.Slider(grip, "x");
            p.Slider(steering, "x");
            p.Slider(air, "x");
            p.Slider(antiRoll, "x");
            p.Slider(spring, "x");
            p.Slider(damping, "x");
            p.Slider(track, "x");

            p.Section("Ride");
            p.Toggle(noBail);
            p.Toggle(infiniteFuel);
            p.Toggle(headlights);
            p.Slider(gravity, "x");
            p.Section("Fly");
            p.Toggle(fly);
            p.Slider(flySpeed, " m/s");
            p.Toggle(followCamera);
            p.Toggle(noclip);
            p.Toggle(keepMomentum);
            p.Section("Launch");
            p.Slider(boostStrength);
            p.Slider(hopStrength);

            p.Section("Keys");
            p.Keybind(boostKey);
            p.Keybind(hopKey);
            p.Keybind(uprightKey);
            p.Keybind(stopKey);
            p.Keybind(flyKey);
            p.Section("Controller buttons", "every button is already a game control, so pick one you can spare");
            p.PadBind(boostPad);
            p.PadBind(hopPad);
            p.PadBind(uprightPad);
            p.PadBind(stopPad);
            p.PadBind(flyPad);
        }

        private sealed class PowerState
        {
            public object Mesh;
            public MemberInfo Member;
            public float Original;
        }

        private static void PowerPrefix(object __instance, ref PowerState __state)
        {
            var self = Active;
            if (self == null || !self.Enabled || self.power.Value <= 1.001f || self.mesh == null || self.powerMember == null) return;
            if (!ReferenceEquals(__instance, self.captured)) return;
            var value = R.Read(self.mesh, self.powerMember);
            if (!(value is float)) return;
            var original = (float)value;
            if (!R.Write(self.mesh, self.powerMember, original * self.power.Value)) return;
            __state = new PowerState { Mesh = self.mesh, Member = self.powerMember, Original = original };
        }

        private static void PowerPostfix(PowerState __state)
        {
            if (__state != null) R.Write(__state.Mesh, __state.Member, __state.Original);
        }

        private static Exception PowerFinalizer(Exception __exception, PowerState __state)
        {
            if (__state != null) R.Write(__state.Mesh, __state.Member, __state.Original);
            return __exception;
        }

        private static void BeforeInit(object __instance)
        {
            var self = Active;
            if (self != null && ReferenceEquals(self.captured, __instance))
            {
                self.RestoreAll();
                self.Clear();
            }
        }

        private static void AfterInit()
        {
            var self = Active;
            if (self != null) self.captured = null;
            Game.Invalidate();
        }

        private static void HeadlightPrefix(object __instance, ref bool __0)
        {
            var self = Active;
            if (self == null || !self.Enabled || !self.headlights.Value || !ReferenceEquals(self.headlight, __instance)) return;
            __0 = true;
        }
    }
}
