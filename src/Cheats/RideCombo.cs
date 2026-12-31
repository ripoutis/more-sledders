using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MoreSledders
{
    internal sealed class RideCombo
    {
        private const float MinAir = 0.8f;
        private const float MinSpeed = 12f;

        private readonly RideCheats mod;

        private Func<bool> inAir;
        private Component boundTo;
        private bool bound;
        private AccessTools.FieldRef<object, bool> ragdollRef;
        private object ragdoll;
        private static readonly RaycastHit[] groundHits = new RaycastHit[16];

        private bool airborne;
        private int airSteps, groundSteps;
        private float airTime, pitch, yaw, roll;
        private bool hasPrev;
        private Vector3 prevPos, prevVel;

        internal bool Active;
        private int basePoints, count;
        private float groundTime;
        private readonly string[] lines = new string[4];
        private readonly float[] lineAt = new float[4];
        private int lineCount;
        private string scoreText;

        private float bankAt = -10f, bailAt = -10f;
        private string bankText, bankSub, bailText, bailSub;

        private readonly Collider[] near = new Collider[48];
        private readonly int[] trackId = new int[24];
        private readonly float[] trackMin = new float[24];
        private readonly float[] trackSpeed = new float[24];
        private readonly int[] trackSeen = new int[24];
        private readonly string[] trackName = new string[24];
        private int tracks, step;

        private Pref<string> bestPref;
        private string bestLevel;
        internal int Best;

        internal RideCombo(RideCheats mod)
        {
            this.mod = mod;
        }

        private void Bind(Component sled)
        {
            bound = true;
            boundTo = sled;
            inAir = null;
            ragdollRef = null;
            ragdoll = null;
            airborne = false;
            airSteps = 0;
            hasPrev = false;
            tracks = 0;
            if (sled == null) return;
            try
            {
                var m = sled.GetType().GetMethod("IsInAir", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (m != null && m.ReturnType == typeof(bool)) inAir = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), sled, m);
            }
            catch (Exception e)
            {
                Log.Warn("Ride", "IsInAir not usable, using a ground ray: " + e.Message);
            }
            try
            {
                var manager = R.Get(Game.PhysicsBase, "ragdollController");
                if (manager != null && R.Member(manager.GetType(), "isRagdoll") is FieldInfo)
                {
                    ragdollRef = AccessTools.FieldRefAccess<bool>(manager.GetType(), "isRagdoll");
                    ragdoll = manager;
                }
            }
            catch (Exception e)
            {
                Log.Warn("Ride", "Ragdoll state not readable: " + e.Message);
            }
        }

        internal void Reset()
        {
            Active = false;
            airborne = false;
            airSteps = 0;
            hasPrev = false;
            tracks = 0;
            lineCount = 0;
            bankAt = -10f;
            bailAt = -10f;
            bestLevel = null;
            bound = false;
        }

        internal void Pause()
        {
            hasPrev = false;
            airborne = false;
            airSteps = 0;
            tracks = 0;
        }

        internal void LoadBest(string level)
        {
            if (level == bestLevel && bestPref != null) return;
            bestLevel = level;
            bestPref = mod.Prefs.Hidden("best_combo_" + Prefs.Sanitize(level).ToLowerInvariant(), "0");
            int n;
            Best = int.TryParse(bestPref.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        internal void WipeBest(string level)
        {
            LoadBest(level);
            Best = 0;
            bestPref.Value = "0";
        }

        private bool InAir(Rigidbody main)
        {
            if (inAir != null)
            {
                try { return inAir(); }
                catch { inAir = null; }
            }
            int n;
            try
            {
                n = Physics.RaycastNonAlloc(main.position + Vector3.up * 0.5f, Vector3.down, groundHits, 3f, ~0, QueryTriggerInteraction.Ignore);
            }
            catch
            {
                return false;
            }
            var bodies = Game.Bodies;
            for (int i = 0; i < n; i++)
            {
                var rb = groundHits[i].collider != null ? groundHits[i].collider.attachedRigidbody : null;
                if (rb != null && bodies.Contains(rb)) continue;
                if (groundHits[i].distance < 2.2f) return false;
            }
            return true;
        }

        private bool Ragdolled()
        {
            if (ragdollRef == null || !R.Alive(ragdoll)) return false;
            try { return ragdollRef(ragdoll); }
            catch { ragdollRef = null; return false; }
        }

        internal void FixedTick(Rigidbody main, float dt)
        {
            var sled = Game.Sled;
            if (!bound || !ReferenceEquals(boundTo, sled)) Bind(sled);
            step++;
            var pos = main.position;
            var vel = main.linearVelocity;
            var jumped = false;
            var hit = false;
            if (hasPrev)
            {
                jumped = (pos - (prevPos + prevVel * dt)).sqrMagnitude > 1.44f || Game.TeleportPending;
                hit = (vel - prevVel).sqrMagnitude > 49f && vel.sqrMagnitude < prevVel.sqrMagnitude;
            }
            prevPos = pos;
            prevVel = vel;
            hasPrev = true;
            var sledMod = SledCheats.Active;
            if (jumped || (sledMod != null && sledMod.Enabled && sledMod.IsFlying))
            {
                airborne = false;
                airSteps = 0;
                tracks = 0;
                return;
            }
            if (Ragdolled())
            {
                if (Active) Bail("Bailed");
                airborne = false;
                airSteps = 0;
                tracks = 0;
                return;
            }
            var up = InAir(main);
            if (!airborne)
            {
                airSteps = up ? airSteps + 1 : 0;
                if (airSteps >= 3)
                {
                    airborne = true;
                    groundSteps = 0;
                    airTime = airSteps * dt;
                    pitch = 0f;
                    yaw = 0f;
                    roll = 0f;
                }
            }
            else
            {
                airTime += dt;
                var local = Quaternion.Inverse(main.rotation) * main.angularVelocity * (dt * Mathf.Rad2Deg);
                pitch += local.x;
                yaw += local.y;
                roll += local.z;
                groundSteps = up ? 0 : groundSteps + 1;
                if (groundSteps >= 2) Land(main, dt);
            }
            if (Active && !airborne)
            {
                groundTime += dt;
                if (groundTime >= mod.ComboWindow.Value) Bank();
            }
            if (mod.NearMiss.Value) Near(pos, vel, hit);
            else tracks = 0;
        }

        private static int Turns(float degrees, float slack)
        {
            return Mathf.FloorToInt((Mathf.Abs(degrees) + slack) / 360f);
        }

        private static string Many(int n, string one, string rest)
        {
            if (n == 1) return one;
            if (n == 2) return "Double " + rest;
            if (n == 3) return "Triple " + rest;
            return n + "x " + rest;
        }

        private void Land(Rigidbody main, float dt)
        {
            airborne = false;
            airSteps = 0;
            var air = airTime - groundSteps * dt;
            var upright = (main.rotation * Vector3.up).y;
            var flips = Turns(pitch, 70f);
            var rolls = Turns(roll, 70f);
            var spins = Mathf.FloorToInt((Mathf.Abs(yaw) + 40f) / 180f);
            var tricked = flips > 0 || rolls > 0 || spins > 0 || air >= MinAir;
            if (upright < 0.35f)
            {
                if (Active || tricked) Bail("Bad landing");
                return;
            }
            if (flips > 0)
            {
                var back = pitch < 0f;
                Add(Many(flips, back ? "Backflip" : "Frontflip", back ? "backflip" : "frontflip"), 600 * flips + 300 * (flips - 1));
            }
            if (rolls > 0) Add(Many(rolls, "Barrel roll", "barrel roll"), 450 * rolls + 250 * (rolls - 1));
            if (spins > 0) Add((spins * 180).ToString(CultureInfo.InvariantCulture) + " spin", 150 * spins);
            if (air >= MinAir) Add((air >= 3f ? "Huge air " : "Air ") + air.ToString("0.0", CultureInfo.InvariantCulture) + "s", Mathf.RoundToInt(air * 15f) * 10);
            if ((flips > 0 || rolls > 0) && upright > 0.94f) Add("Clean landing", 150);
        }

        private void Add(string name, int points)
        {
            if (!Active)
            {
                Active = true;
                basePoints = 0;
                count = 0;
                lineCount = 0;
                bankAt = -10f;
                bailAt = -10f;
            }
            basePoints += points;
            count++;
            groundTime = 0f;
            if (lineCount == lines.Length)
            {
                for (int i = 1; i < lines.Length; i++)
                {
                    lines[i - 1] = lines[i];
                    lineAt[i - 1] = lineAt[i];
                }
                lineCount--;
            }
            lines[lineCount] = name + "  +" + RideHud.Points(points);
            lineAt[lineCount] = Time.unscaledTime;
            lineCount++;
            scoreText = RideHud.Points(basePoints) + "  x" + count;
        }

        private void Bank()
        {
            var score = basePoints * count;
            var tricks = count;
            Active = false;
            LoadBest(RideGhost.Level());
            var best = score > Best;
            if (best)
            {
                Best = score;
                bestPref.Value = score.ToString(CultureInfo.InvariantCulture);
            }
            bankText = "+" + RideHud.Points(score);
            bankSub = best ? (tricks > 1 ? tricks + " tricks, best on this map" : "Best on this map") : tricks > 1 ? tricks + " tricks" : null;
            bankAt = Time.unscaledTime;
        }

        private void Bail(string reason)
        {
            var lost = Active ? basePoints * count : 0;
            Active = false;
            bailText = reason;
            bailSub = lost > 0 ? "Lost " + RideHud.Points(lost) : null;
            bailAt = Time.unscaledTime;
            bankAt = -10f;
        }

        private static bool Primitive(Collider c)
        {
            if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider) return true;
            var mc = c as MeshCollider;
            return mc != null && mc.convex;
        }

        private void Near(Vector3 pos, Vector3 vel, bool hit)
        {
            if (hit)
                for (int i = 0; i < tracks; i++) trackMin[i] = -1f;
            var speed = vel.magnitude;
            var limit = mod.NearDistance.Value;
            if (speed >= MinSpeed)
            {
                int n;
                try
                {
                    n = Physics.OverlapSphereNonAlloc(pos, limit + 2f, near, ~0, QueryTriggerInteraction.Ignore);
                }
                catch
                {
                    n = 0;
                }
                var sled = Game.Sled;
                var root = sled != null ? sled.transform : null;
                var bodies = Game.Bodies;
                for (int i = 0; i < n; i++)
                {
                    var c = near[i];
                    if (c == null || c is TerrainCollider) continue;
                    var rb = c.attachedRigidbody;
                    if (rb != null && bodies.Contains(rb)) continue;
                    if (root != null && c.transform.IsChildOf(root)) continue;
                    var b = c.bounds;
                    if (b.size.x > 14f || b.size.z > 14f || b.max.y < pos.y + 0.4f || b.min.y > pos.y + 3f) continue;
                    var p = Primitive(c) ? c.ClosestPoint(pos) : b.ClosestPoint(pos);
                    var dx = p.x - pos.x;
                    var dz = p.z - pos.z;
                    Track(c.GetInstanceID(), Mathf.Sqrt(dx * dx + dz * dz), speed, null);
                }
                foreach (var pl in Game.Players)
                {
                    Vector3 pp;
                    Quaternion pr;
                    if (!Game.LivePose(pl, out pp, out pr)) continue;
                    var d = (pp - pos).magnitude - 1.2f;
                    if (d > limit + 2f) continue;
                    Track(pl.Component.GetInstanceID(), Mathf.Max(0f, d), speed, pl.Name);
                }
            }
            for (int i = tracks - 1; i >= 0; i--)
            {
                if (trackSeen[i] == step) continue;
                var min = trackMin[i];
                if (min > 0.7f && min <= limit && trackSpeed[i] >= MinSpeed)
                {
                    var bonus = Mathf.Max(0, Mathf.RoundToInt((trackSpeed[i] * 3.6f - 50f) / 10f)) * 50;
                    Add(trackName[i] == null ? "Near miss" : "Close pass " + trackName[i], 200 + bonus);
                }
                tracks--;
                trackId[i] = trackId[tracks];
                trackMin[i] = trackMin[tracks];
                trackSpeed[i] = trackSpeed[tracks];
                trackSeen[i] = trackSeen[tracks];
                trackName[i] = trackName[tracks];
                trackName[tracks] = null;
            }
        }

        private void Track(int id, float d, float speed, string name)
        {
            for (int i = 0; i < tracks; i++)
            {
                if (trackId[i] != id) continue;
                trackSeen[i] = step;
                if (trackMin[i] >= 0f && d < trackMin[i])
                {
                    trackMin[i] = d;
                    trackSpeed[i] = speed;
                }
                return;
            }
            if (tracks >= trackId.Length) return;
            trackId[tracks] = id;
            trackMin[tracks] = d;
            trackSpeed[tracks] = speed;
            trackSeen[tracks] = step;
            trackName[tracks] = name;
            tracks++;
        }

        internal void DrawHud()
        {
            var w = Draw.S(520f);
            var x = Screen.width - Draw.S(40f) - w;
            var scoreY = Mathf.Round(Screen.height * 0.58f);
            var now = Time.unscaledTime;
            if (Active)
            {
                var lineH = Draw.S(26f);
                for (int k = 0; k < lineCount; k++)
                {
                    var i = lineCount - 1 - k;
                    var age = now - lineAt[i];
                    var slide = (1f - Mathf.Clamp01(age * 8f)) * Draw.S(28f);
                    var alpha = Mathf.Clamp01(age * 10f) * (k == 0 ? 1f : 0.75f - k * 0.12f);
                    RideHud.Line(new Rect(x + slide, scoreY - lineH * (k + 1) - Draw.S(4f), w, lineH), lines[i], 17f, Theme.Fade(Color.white, alpha));
                }
                var pop = Mathf.Clamp01((now - lineAt[lineCount - 1]) * 6f);
                RideHud.Big(new Rect(x, scoreY, w, Draw.S(50f)), scoreText, Mathf.Lerp(48f, 42f, pop), Color.white);
                if (!airborne)
                {
                    var left = Mathf.Clamp01(1f - groundTime / Mathf.Max(0.1f, mod.ComboWindow.Value));
                    var bw = Draw.S(160f) * left;
                    Draw.Box(new Rect(x + w - bw, scoreY + Draw.S(52f), bw, Draw.S(3f)), Theme.Fade(Theme.Accent, 0.9f), 0f);
                }
                return;
            }
            var since = now - bankAt;
            if (since < 2.6f && bankText != null)
            {
                var a = Mathf.Clamp01((2.6f - since) * 2f);
                RideHud.Big(new Rect(x, scoreY, w, Draw.S(50f)), bankText, Mathf.Lerp(54f, 46f, Mathf.Clamp01(since * 5f)), Theme.Fade(Theme.Accent, a));
                if (bankSub != null) RideHud.Line(new Rect(x, scoreY + Draw.S(50f), w, Draw.S(24f)), bankSub, 16f, Theme.Fade(Color.white, 0.85f * a));
                return;
            }
            since = now - bailAt;
            if (since < 2.2f && bailText != null)
            {
                var a = Mathf.Clamp01((2.2f - since) * 2f);
                RideHud.Big(new Rect(x, scoreY, w, Draw.S(50f)), bailText, 44f, Theme.Fade(Theme.Danger, a));
                if (bailSub != null) RideHud.Line(new Rect(x, scoreY + Draw.S(50f), w, Draw.S(24f)), bailSub, 16f, Theme.Fade(Color.white, 0.7f * a));
            }
        }
    }
}
