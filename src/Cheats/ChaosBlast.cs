using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Rng = UnityEngine.Random;

namespace MoreSledders
{
    internal sealed class ChaosBlast
    {
        private sealed class Puff
        {
            public GameObject Go;
            public Component Vfx;
            public ParticleSystem Particles;
            public float StopAt;
            public float HideAt;
            public bool Stopped;
        }

        private readonly ChaosCheats mod;
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] near = new Collider[1024];
        private readonly HashSet<Rigidbody> touched = new HashSet<Rigidbody>();
        private readonly List<Transform> riders = new List<Transform>();
        private readonly List<Puff> puffs = new List<Puff>();

        private Type vfxType;
        private MethodInfo setFloat, setVector, setBool, setInt, getInt, hasFloat, hasVector, hasBool, hasInt, play, stop, reinit;
        private PropertyInfo assetProperty;
        private Component vfxSource;
        private Component vfxFor;
        private bool vfxSearched;
        private ParticleSystem particleSource;
        private bool particlesSearched;

        internal string SnowSource { get; private set; }

        internal ChaosBlast(ChaosCheats mod)
        {
            this.mod = mod;
        }

        private void Riders()
        {
            riders.Clear();
            foreach (var p in Game.Players)
            {
                if (p.Body != null) riders.Add(p.Body.transform.root);
                if (p.Component != null) riders.Add(p.Component.transform.root);
            }
        }

        private bool Excluded(Rigidbody rb)
        {
            if (rb == null || rb.isKinematic) return true;
            if (Game.Bodies.Contains(rb)) return true;
            var root = rb.transform.root;
            var sled = Game.Sled;
            if (sled != null && root == sled.transform.root) return true;
            for (int i = 0; i < riders.Count; i++)
                if (riders[i] == root) return true;
            return false;
        }

        private Rigidbody Aimed(Camera cam)
        {
            var from = cam.transform.position;
            var anchor = Game.HasSled ? Game.Position : from;
            var reach = mod.reach.Value;
            var length = reach + Vector3.Distance(from, anchor);
            var n = Physics.SphereCastNonAlloc(from, 0.5f, cam.transform.forward, hits, length, ~0, QueryTriggerInteraction.Ignore);
            Riders();
            Rigidbody best = null;
            var bestDistance = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                var rb = h.rigidbody;
                if (Excluded(rb)) continue;
                var point = h.distance <= 0f ? rb.position : h.point;
                if ((point - anchor).sqrMagnitude > (reach + 2f) * (reach + 2f)) continue;
                if (h.distance < bestDistance)
                {
                    bestDistance = h.distance;
                    best = rb;
                }
            }
            return best;
        }

        internal bool Punt(out string message)
        {
            var cam = Camera.main;
            var rb = cam == null ? null : Aimed(cam);
            if (rb == null)
            {
                message = "Nothing loose within " + Mathf.RoundToInt(mod.reach.Value) + " m";
                return false;
            }
            var dir = (cam.transform.forward + Vector3.up * 0.12f).normalized;
            rb.WakeUp();
            rb.AddForce(dir * mod.puntPower.Value, ForceMode.VelocityChange);
            rb.AddTorque(Rng.insideUnitSphere * 6f, ForceMode.VelocityChange);
            message = "Punted " + Name(rb);
            return true;
        }

        internal bool Pull(out string message)
        {
            var cam = Camera.main;
            var rb = cam == null ? null : Aimed(cam);
            if (rb == null)
            {
                message = "Nothing loose within " + Mathf.RoundToInt(mod.reach.Value) + " m";
                return false;
            }
            Vector3 goal;
            if (Game.HasSled)
            {
                var flat = cam.transform.forward;
                flat.y = 0f;
                flat = flat.sqrMagnitude > 0.001f ? flat.normalized : Vector3.forward;
                goal = Game.Position + Vector3.up * 2.5f + flat * 5f;
            }
            else goal = cam.transform.position + cam.transform.forward * 4f;
            var delta = goal - rb.position;
            var t = Mathf.Clamp(delta.magnitude / 16f, 0.35f, 1.1f);
            var v = delta / t - 0.5f * Physics.gravity * t;
            rb.WakeUp();
            rb.AddForce(v - rb.linearVelocity, ForceMode.VelocityChange);
            rb.angularVelocity *= 0.3f;
            message = "Pulled " + Name(rb);
            return true;
        }

        private static string Name(Rigidbody rb)
        {
            var n = rb.gameObject.name;
            if (n.StartsWith("Chaos ")) return n.Substring(6);
            var cut = n.IndexOf('(');
            return (cut > 0 ? n.Substring(0, cut) : n).Trim();
        }

        internal bool Shockwave(out string message)
        {
            if (!Game.HasSled)
            {
                message = "Load into a map first";
                return false;
            }
            var center = Game.Position;
            var radius = mod.shockRadius.Value;
            var n = Physics.OverlapSphereNonAlloc(center, radius, near, ~0, QueryTriggerInteraction.Ignore);
            Riders();
            touched.Clear();
            var moved = 0;
            var power = mod.shockPower.Value;
            var lift = mod.shockLift.Value;
            for (int i = 0; i < n; i++)
            {
                var rb = near[i].attachedRigidbody;
                if (Excluded(rb) || !touched.Add(rb)) continue;
                var d = rb.worldCenterOfMass - center;
                var flat = new Vector3(d.x, 0f, d.z);
                var away = flat.sqrMagnitude > 0.01f ? flat.normalized : Quaternion.Euler(0f, Rng.Range(0f, 360f), 0f) * Vector3.forward;
                var fall = Mathf.Pow(1f - Mathf.Clamp01(d.magnitude / radius), 0.7f);
                rb.WakeUp();
                rb.AddForce((away + Vector3.up * lift) * (power * fall), ForceMode.VelocityChange);
                rb.AddTorque(Rng.insideUnitSphere * (5f * fall), ForceMode.VelocityChange);
                moved++;
            }
            touched.Clear();
            if (mod.shockSnow.Value) Snow(center, radius);
            message = moved == 0 ? "Shockwave, nothing loose nearby" : "Shockwave, " + moved + (moved == 1 ? " object" : " objects") + " thrown";
            return true;
        }

        private void Snow(Vector3 center, float radius)
        {
            if (!FindVfx() && !FindParticles()) return;
            var count = Mathf.Clamp(Mathf.RoundToInt(radius / 3.5f), 4, 10);
            Emit(center, Rng.onUnitSphere, 1f);
            for (int i = 1; i < count; i++)
            {
                var dir = Quaternion.Euler(0f, Rng.Range(0f, 360f), 0f) * Vector3.forward;
                var pos = center + dir * (Rng.Range(0.15f, 0.75f) * radius);
                RaycastHit hit;
                if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out hit, 80f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null) pos.y = hit.point.y + 0.3f;
                else pos.y = center.y - 0.5f;
                Emit(pos, dir, Rng.Range(0.7f, 1.2f));
            }
        }

        private bool FindVfx()
        {
            var sled = Game.Sled;
            if (vfxSearched && ReferenceEquals(sled, vfxFor) && vfxSource != null) return true;
            if (vfxSearched && ReferenceEquals(sled, vfxFor)) return false;
            vfxSearched = true;
            vfxFor = sled;
            vfxSource = null;
            if (sled == null) return false;
            var controllerType = R.T("SnowmobileVFXController");
            if (vfxType == null) Bind();
            if (controllerType == null || vfxType == null || setFloat == null || play == null || assetProperty == null) return false;
            var controller = sled.transform.root.GetComponentInChildren(controllerType, true);
            if (controller == null) return false;
            foreach (var field in new[] { "snowContactVFX", "snowDustVFX", "snowDustFrontVFX" })
            {
                var c = R.Get(controller, field) as Component;
                if (c == null) continue;
                vfxSource = c;
                SnowSource = "the sled's own snow spray (" + c.gameObject.name + ")";
                return true;
            }
            return false;
        }

        private void Bind()
        {
            vfxType = R.T("UnityEngine.VFX.VisualEffect");
            if (vfxType == null) return;
            setFloat = R.Method(vfxType, "SetFloat", typeof(string), typeof(float));
            setVector = R.Method(vfxType, "SetVector3", typeof(string), typeof(Vector3));
            setBool = R.Method(vfxType, "SetBool", typeof(string), typeof(bool));
            setInt = R.Method(vfxType, "SetInt", typeof(string), typeof(int));
            getInt = R.Method(vfxType, "GetInt", typeof(string));
            hasFloat = R.Method(vfxType, "HasFloat", typeof(string));
            hasVector = R.Method(vfxType, "HasVector3", typeof(string));
            hasBool = R.Method(vfxType, "HasBool", typeof(string));
            hasInt = R.Method(vfxType, "HasInt", typeof(string));
            play = R.Method(vfxType, "Play", Type.EmptyTypes);
            stop = R.Method(vfxType, "Stop", Type.EmptyTypes);
            reinit = R.Method(vfxType, "Reinit", Type.EmptyTypes);
            assetProperty = vfxType.GetProperty("visualEffectAsset", BindingFlags.Public | BindingFlags.Instance);
        }

        private bool FindParticles()
        {
            if (particlesSearched) return particleSource != null;
            particlesSearched = true;
            foreach (var ps in Resources.FindObjectsOfTypeAll<ParticleSystem>())
            {
                if (ps == null || ps.main.loop) continue;
                var n = ps.gameObject.name;
                if (n.IndexOf("snow", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("powder", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ps.transform.parent != null && ps.transform.parent.GetComponentInParent<ParticleSystem>() != null) continue;
                if (ps.GetComponentsInChildren<MonoBehaviour>(true).Length > 0) continue;
                particleSource = ps;
                SnowSource = "the game's " + n + " effect";
                return true;
            }
            return false;
        }

        private static bool Has(MethodInfo m, Component vfx, string name)
        {
            if (m == null) return true;
            try { return m.Invoke(vfx, new object[] { name }) is bool b && b; }
            catch (Exception e)
            {
                Log.Once("Chaos", "reading a snow effect", e);
                return false;
            }
        }

        private static void Call(MethodInfo m, Component target, params object[] args)
        {
            if (m == null || target == null) return;
            try { m.Invoke(target, args); }
            catch (Exception e) { Log.Once("Chaos", "driving a snow effect", e); }
        }

        private void Emit(Vector3 pos, Vector3 dir, float strength)
        {
            var now = Time.time;
            Puff puff = null;
            foreach (var p in puffs)
                if (p.Go == null || now >= p.HideAt) { puff = p; break; }
            if (puff != null && puff.Go == null)
            {
                puffs.Remove(puff);
                puff = null;
            }
            if (puff == null)
            {
                if (puffs.Count >= 16) return;
                puff = Make();
                if (puff == null) return;
                puffs.Add(puff);
            }
            dir.y = Mathf.Abs(dir.y) * 0.3f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            dir.Normalize();
            puff.Go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-dir, Vector3.up));
            puff.Go.SetActive(true);
            puff.Stopped = false;
            puff.StopAt = now + 0.45f;
            puff.HideAt = now + 6f;
            if (puff.Vfx != null)
            {
                var speed = mod.shockPower.Value * 2.5f * strength;
                Call(reinit, puff.Vfx);
                Feed(puff.Vfx, speed, dir * speed, 1f, true);
                Call(play, puff.Vfx);
            }
            else if (puff.Particles != null)
            {
                puff.Particles.Clear(true);
                puff.Particles.Play(true);
            }
        }

        private void Feed(Component vfx, float speed, Vector3 velocity, float flow, bool contact)
        {
            if (Has(hasFloat, vfx, "speed")) Call(setFloat, vfx, "speed", speed);
            if (Has(hasFloat, vfx, "snowFlowOut")) Call(setFloat, vfx, "snowFlowOut", flow);
            if (Has(hasFloat, vfx, "snowTrackFlowOut")) Call(setFloat, vfx, "snowTrackFlowOut", flow);
            if (Has(hasFloat, vfx, "RPM")) Call(setFloat, vfx, "RPM", contact ? 9000f : 0f);
            if (Has(hasVector, vfx, "velocity")) Call(setVector, vfx, "velocity", velocity);
            if (Has(hasBool, vfx, "LeftTrackInContact")) Call(setBool, vfx, "LeftTrackInContact", contact);
            if (Has(hasBool, vfx, "RightTrackInContact")) Call(setBool, vfx, "RightTrackInContact", contact);
            if (Has(hasBool, vfx, "IsWater")) Call(setBool, vfx, "IsWater", false);
        }

        private Puff Make()
        {
            if (vfxSource != null) return MakeVfx();
            if (particleSource == null) return null;
            GameObject go;
            try { go = UnityEngine.Object.Instantiate(particleSource.gameObject); }
            catch (Exception e)
            {
                Log.Once("Chaos", "copying a snow effect", e);
                return null;
            }
            go.name = "Chaos snow cloud";
            return new Puff { Go = go, Particles = go.GetComponent<ParticleSystem>() };
        }

        private Puff MakeVfx()
        {
            var asset = assetProperty == null ? null : assetProperty.GetValue(vfxSource, null);
            if (asset == null) return null;
            var go = new GameObject("Chaos snow cloud");
            go.transform.localScale = vfxSource.transform.lossyScale;
            Component vfx;
            try
            {
                vfx = go.AddComponent(vfxType);
                assetProperty.SetValue(vfx, asset, null);
            }
            catch (Exception e)
            {
                Log.Once("Chaos", "starting a game effect", e);
                UnityEngine.Object.Destroy(go);
                return null;
            }
            if (getInt != null && setInt != null && Has(hasInt, vfxSource, "_Quality") && Has(hasInt, vfx, "_Quality"))
            {
                object q = null;
                try { q = getInt.Invoke(vfxSource, new object[] { "_Quality" }); }
                catch (Exception e) { Log.Once("Chaos", "reading a snow effect", e); }
                if (q is int) Call(setInt, vfx, "_Quality", (int)q);
            }
            return new Puff { Go = go, Vfx = vfx };
        }

        internal void Tick()
        {
            if (puffs.Count == 0) return;
            var now = Time.time;
            for (int i = 0; i < puffs.Count; i++)
            {
                var p = puffs[i];
                if (p.Go == null || !p.Go.activeSelf) continue;
                if (!p.Stopped && now >= p.StopAt)
                {
                    p.Stopped = true;
                    if (p.Vfx != null)
                    {
                        Feed(p.Vfx, 0f, Vector3.zero, 0f, false);
                        Call(stop, p.Vfx);
                    }
                }
                if (now >= p.HideAt) p.Go.SetActive(false);
            }
        }

        internal void Reset()
        {
            foreach (var p in puffs)
                if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
            puffs.Clear();
            vfxSource = null;
            vfxFor = null;
            vfxSearched = false;
            particleSource = null;
            particlesSearched = false;
            SnowSource = null;
        }
    }
}
