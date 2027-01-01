using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    internal sealed class RideRoute
    {
        public string Name = "";
        public string Level = "";
        public string Sled = "";
        public string File;
        public Vector3 Start;
        public float Yaw;
        public Vector3 Finish;
        public bool HasFinish;
        public float Best = -1f;
        public float Length;
        public long When;
        public int Samples;
    }

    internal sealed class RideGhost
    {
        private const int Max = 30 * 60 * 15;
        private const float Step = 1f / 30f;
        private const string Magic = "SLEEPGHOST";
        private const int Version = 1;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int MainColor = Shader.PropertyToID("_Color");

        private readonly RideCheats mod;

        private float[] runT, bestT, bestCum;
        private Vector3[] runPos, bestPos;
        private Quaternion[] runRot, bestRot;
        private int runCount, bestCount;

        internal RideRoute Route;
        internal bool Building;
        internal bool Running;
        internal bool Scouting;
        internal float LastRun = -1f;

        private Vector3 gateFwd = Vector3.forward;
        private Vector3 gateRight = Vector3.right;
        private float runStart, nextSample;
        private bool leftFinish;
        private float fairFrom;
        private Vector3 prevPos;
        private Quaternion prevRot;
        private bool hasPrev;

        private int matchCursor, nextSplit, ghostCursor;
        private readonly int[] splitIdx = new int[7];
        private float splitDelta, splitAt = -10f;
        private bool hasSplit;
        private string splitText, clockText, subText;
        private int clockValue = -1;

        private float resultAt = -10f;
        private bool resultBest, resultHasDelta;
        private float resultDelta;
        private string resultClock, resultDeltaText, resultSub;

        private int tagMeters = -1;
        private bool tagFinish;
        private string tagText;

        private readonly List<RideRoute> routes = new List<RideRoute>();
        private string listLevel;
        private bool listDirty = true;

        private GameObject model;
        private Component modelFor, failedFor;
        private bool modelSeeThrough;
        private float modelOpacity = -1f;
        private readonly List<Material> modelMats = new List<Material>();
        private readonly List<float> modelAlpha = new List<float>();
        private readonly List<Mesh> modelMeshes = new List<Mesh>();

        internal RideGhost(RideCheats mod)
        {
            this.mod = mod;
        }

        internal static string Level()
        {
            var s = Game.Sled;
            var name = s != null ? s.gameObject.scene.name : SceneManager.GetActiveScene().name;
            return string.IsNullOrEmpty(name) ? "Unknown" : name;
        }

        internal static string Dir { get { return Path.Combine(Boot.ConfigDir, "ghosts"); } }

        private static string FileFor(string level, string name)
        {
            return Path.Combine(Dir, Prefs.Sanitize(level) + "-" + Prefs.Sanitize(name) + ".ghost");
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized;
        }

        internal string Status
        {
            get
            {
                if (Route == null) return null;
                if (Building) return Running ? "timing your first ride" : "start set";
                if (Running) return "racing " + Route.Name;
                return Route.Name;
            }
        }

        private void Ensure()
        {
            if (runT != null) return;
            runT = new float[Max];
            runPos = new Vector3[Max];
            runRot = new Quaternion[Max];
            bestT = new float[Max];
            bestPos = new Vector3[Max];
            bestRot = new Quaternion[Max];
            bestCum = new float[Max];
        }

        private void Gate()
        {
            var yaw = Route.Yaw * Mathf.Deg2Rad;
            gateFwd = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            gateRight = new Vector3(gateFwd.z, 0f, -gateFwd.x);
        }

        private string RestartHint()
        {
            var key = mod.RestartKey.Value;
            return key != UnityEngine.InputSystem.Key.None ? "Press " + Keys.Name(key) : "Use Back to start";
        }

        internal void SetStart()
        {
            if (!Game.HasSled)
            {
                Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                return;
            }
            Ensure();
            Running = false;
            Scouting = false;
            var body = Game.Body;
            var v = body != null ? body.linearVelocity : Vector3.zero;
            v.y = 0f;
            var fwd = v.sqrMagnitude > 9f ? Flat(v) : Flat(Game.Rotation * Vector3.forward);
            Route = new RideRoute
            {
                Level = Level(),
                Sled = Game.SledName,
                Start = Game.Position + fwd * 2f,
                Yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg
            };
            Building = true;
            bestCount = 0;
            Gate();
            hasPrev = false;
            resultAt = -10f;
            LastRun = -1f;
            Toasts.Show("Start set. Ride through it, then set the finish where the route ends", Toasts.Kind.Good);
        }

        internal void SetFinish(bool marker)
        {
            if (Route == null)
            {
                Toasts.Show("Set a start first", Toasts.Kind.Error);
                return;
            }
            Vector3 at;
            if (marker)
            {
                var markers = MapAccess.Markers();
                if (markers.Count == 0)
                {
                    Toasts.Show("Place a marker on the map first", Toasts.Kind.Error);
                    return;
                }
                var m = markers[markers.Count - 1].Position;
                Vector3 ground;
                at = Game.GroundAt(new Vector2(m.x, m.z), out ground) ? ground : m;
            }
            else
            {
                if (!Game.HasSled)
                {
                    Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                    return;
                }
                at = Game.Position;
            }
            Ensure();
            if (!Building)
            {
                var old = Route;
                Route = new RideRoute { Level = old.Level, Start = old.Start, Yaw = old.Yaw };
                Building = true;
                bestCount = 0;
                if (Running) Scouting = true;
            }
            Route.Finish = at;
            Route.HasFinish = true;
            Route.Name = NextName(Route.Level);
            Route.Sled = Game.SledName;
            Building = false;
            var time = Running && Scouting ? TrimAtFinish() : -1f;
            var helped = time > 0f && Motion.HelpedSince(fairFrom);
            if (helped) time = -1f;
            Running = false;
            Scouting = false;
            if (time > 0f)
            {
                CopyRunToBest();
                Route.Best = time;
                Route.When = DateTime.Now.Ticks;
                LastRun = time;
                Result(time, -1f, true, false);
            }
            else
            {
                bestCount = 0;
                Route.Best = -1f;
                Route.Length = 0f;
            }
            if (!Save(Route)) return;
            listDirty = true;
            Toasts.Show(time > 0f ? Route.Name + " saved with your first ride as the ghost"
                : Route.Name + " saved. " + (helped ? "That ride was boosted, so it has no time yet. " : "") + RestartHint() + " and ride it to set a time", Toasts.Kind.Good);
        }

        private string NextName(string level)
        {
            var list = Routes(level);
            for (int n = 1; ; n++)
            {
                var name = "Route " + n;
                var taken = false;
                foreach (var r in list)
                    if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase) || File.Exists(FileFor(level, name))) taken = true;
                if (!taken) return name;
            }
        }

        private bool Reached(Vector3 p)
        {
            var dx = p.x - Route.Finish.x;
            var dz = p.z - Route.Finish.z;
            var r = mod.FinishRadius.Value;
            return dx * dx + dz * dz <= r * r && Mathf.Abs(p.y - Route.Finish.y) <= 30f;
        }

        private float Entry(Vector3 a, Vector3 b)
        {
            var r = mod.FinishRadius.Value;
            var ax = a.x - Route.Finish.x;
            var az = a.z - Route.Finish.z;
            var dx = b.x - a.x;
            var dz = b.z - a.z;
            var qa = dx * dx + dz * dz;
            if (qa < 1e-6f) return 1f;
            var qb = 2f * (ax * dx + az * dz);
            var qc = ax * ax + az * az - r * r;
            var disc = qb * qb - 4f * qa * qc;
            if (disc < 0f) return 1f;
            return Mathf.Clamp01((-qb - Mathf.Sqrt(disc)) / (2f * qa));
        }

        private float TrimAtFinish()
        {
            if (runCount < 2) return -1f;
            var left = !Reached(runPos[0]);
            for (int i = 1; i < runCount; i++)
            {
                if (!Reached(runPos[i]))
                {
                    left = true;
                    continue;
                }
                if (!left) continue;
                var f = Entry(runPos[i - 1], runPos[i]);
                var t = Mathf.Lerp(runT[i - 1], runT[i], f);
                var p = Vector3.Lerp(runPos[i - 1], runPos[i], f);
                var q = Quaternion.Slerp(runRot[i - 1], runRot[i], f);
                runCount = i;
                Append(t, p, q);
                return t;
            }
            return -1f;
        }

        private void Append(float t, Vector3 p, Quaternion q)
        {
            if (runCount >= Max) return;
            runT[runCount] = t;
            runPos[runCount] = p;
            runRot[runCount] = q;
            runCount++;
        }

        private void CopyRunToBest()
        {
            Array.Copy(runT, bestT, runCount);
            Array.Copy(runPos, bestPos, runCount);
            Array.Copy(runRot, bestRot, runCount);
            bestCount = runCount;
            Prepare();
        }

        private void Prepare()
        {
            if (bestCount == 0)
            {
                if (Route != null) Route.Length = 0f;
                return;
            }
            bestCum[0] = 0f;
            for (int i = 1; i < bestCount; i++) bestCum[i] = bestCum[i - 1] + Vector3.Distance(bestPos[i - 1], bestPos[i]);
            var total = bestCum[bestCount - 1];
            var k = 0;
            for (int i = 0; i < bestCount && k < splitIdx.Length; i++)
                while (k < splitIdx.Length && bestCum[i] >= total * (k + 1) / 8f) splitIdx[k++] = i;
            while (k < splitIdx.Length) splitIdx[k++] = bestCount - 1;
            if (Route != null) Route.Length = total;
        }

        private void Begin(float t0, Vector3 pos, Quaternion rot)
        {
            Ensure();
            Running = true;
            Scouting = Building;
            runStart = t0;
            fairFrom = Mathf.Max(Motion.LastPlaced, Time.time - 4f);
            runCount = 0;
            Append(0f, pos, rot);
            nextSample = Step;
            matchCursor = 0;
            nextSplit = 0;
            ghostCursor = 0;
            hasSplit = false;
            clockValue = -1;
            resultAt = -10f;
            leftFinish = !(Route.HasFinish && !Building && Reached(pos));
            subText = Scouting ? "Set the finish to keep this ride"
                : Route.Best > 0f ? "Best " + RideHud.Clock(Route.Best, true)
                : "First run on " + Route.Name;
        }

        private void Finish(float t)
        {
            Running = false;
            Scouting = false;
            LastRun = t;
            var old = Route.Best;
            var helped = Motion.HelpedSince(fairFrom);
            var better = !helped && (old <= 0f || t < old);
            if (better)
            {
                CopyRunToBest();
                Route.Best = t;
                Route.When = DateTime.Now.Ticks;
                Route.Sled = Game.SledName;
                if (Save(Route)) listDirty = true;
            }
            Result(t, old, better, helped);
        }

        private void Result(float t, float old, bool better, bool helped)
        {
            resultAt = Time.unscaledTime;
            resultBest = better;
            resultHasDelta = old > 0f;
            resultDelta = t - old;
            resultClock = RideHud.Clock(t, true);
            resultDeltaText = resultHasDelta ? RideHud.Delta(resultDelta) : null;
            resultSub = helped ? "Boosted, so it isn't a record"
                : !resultHasDelta ? "First time on " + Route.Name
                : better ? "New best on " + Route.Name
                : "Best " + RideHud.Clock(old, true);
        }

        internal void FixedTick(Rigidbody main, float dt)
        {
            if (Route == null)
            {
                hasPrev = false;
                return;
            }
            var pos = main.position;
            var rot = main.rotation;
            var now = Time.fixedTime;
            if (hasPrev && ((pos - prevPos).sqrMagnitude > 625f || Game.TeleportPending))
            {
                if (Running)
                {
                    Running = false;
                    Scouting = false;
                    Toasts.Show("Run stopped, you teleported", Toasts.Kind.Error);
                }
                hasPrev = false;
            }
            if (!hasPrev)
            {
                prevPos = pos;
                prevRot = rot;
                hasPrev = true;
                return;
            }
            if (Running && Route.HasFinish && !Building)
            {
                if (!Reached(pos)) leftFinish = true;
                else if (leftFinish)
                {
                    var f = Entry(prevPos, pos);
                    var t = now - dt + f * dt - runStart;
                    Append(t, Vector3.Lerp(prevPos, pos, f), Quaternion.Slerp(prevRot, rot, f));
                    Finish(t);
                    prevPos = pos;
                    prevRot = rot;
                    return;
                }
            }
            var a = Vector3.Dot(prevPos - Route.Start, gateFwd);
            var b = Vector3.Dot(pos - Route.Start, gateFwd);
            var crossed = false;
            if (a < 0f && b >= 0f)
            {
                var f = a / (a - b);
                var cross = Vector3.Lerp(prevPos, pos, f);
                if (Mathf.Abs(Vector3.Dot(cross - Route.Start, gateRight)) <= mod.GateWidth.Value * 0.5f && Mathf.Abs(cross.y - Route.Start.y) <= 25f)
                {
                    Begin(now - dt + f * dt, cross, Quaternion.Slerp(prevRot, rot, f));
                    crossed = true;
                }
            }
            if (Running && !crossed)
            {
                var rt = now - runStart;
                if (rt >= nextSample)
                {
                    if (runCount >= Max - 2)
                    {
                        Running = false;
                        Scouting = false;
                        Toasts.Show("Runs stop after 15 minutes", Toasts.Kind.Error);
                    }
                    else
                    {
                        Append(rt, pos, rot);
                        nextSample += Step;
                        if (nextSample <= rt) nextSample = rt + Step;
                    }
                }
                if (Running && !Scouting && bestCount > 1) Match(pos, rt);
            }
            prevPos = pos;
            prevRot = rot;
        }

        private void Match(Vector3 pos, float rt)
        {
            var from = Mathf.Max(0, matchCursor - 10);
            var to = Mathf.Min(bestCount - 1, matchCursor + 150);
            var found = -1;
            var bd = 45f * 45f;
            for (int j = from; j <= to; j++)
            {
                var d = (bestPos[j] - pos).sqrMagnitude;
                if (d < bd)
                {
                    bd = d;
                    found = j;
                }
            }
            if (found < 0) return;
            matchCursor = found;
            while (nextSplit < splitIdx.Length && matchCursor >= splitIdx[nextSplit])
            {
                var j = matchCursor;
                var tb = bestT[j];
                if (j + 1 < bestCount)
                {
                    var seg = bestPos[j + 1] - bestPos[j];
                    var len = seg.sqrMagnitude;
                    if (len > 1e-4f) tb = Mathf.Lerp(bestT[j], bestT[j + 1], Mathf.Clamp01(Vector3.Dot(pos - bestPos[j], seg) / len));
                }
                splitDelta = rt - tb;
                splitAt = Time.unscaledTime;
                hasSplit = true;
                splitText = RideHud.Delta(splitDelta);
                nextSplit++;
            }
        }

        private void Pose(float t, out Vector3 p, out Quaternion r)
        {
            var last = bestCount - 1;
            if (t <= bestT[0])
            {
                p = bestPos[0];
                r = bestRot[0];
                ghostCursor = 0;
                return;
            }
            if (t >= bestT[last])
            {
                p = bestPos[last];
                r = bestRot[last];
                return;
            }
            if (ghostCursor >= last) ghostCursor = 0;
            while (ghostCursor > 0 && bestT[ghostCursor] > t) ghostCursor--;
            while (ghostCursor < last - 1 && bestT[ghostCursor + 1] <= t) ghostCursor++;
            var i = ghostCursor;
            var span = bestT[i + 1] - bestT[i];
            var f = span > 1e-5f ? (t - bestT[i]) / span : 0f;
            var p0 = bestPos[i > 0 ? i - 1 : i];
            var p1 = bestPos[i];
            var p2 = bestPos[i + 1];
            var p3 = bestPos[i + 2 <= last ? i + 2 : last];
            var f2 = f * f;
            var f3 = f2 * f;
            p = 0.5f * (2f * p1 + (p2 - p0) * f + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f2 + (3f * p1 - p0 - 3f * p2 + p3) * f3);
            r = Quaternion.Slerp(bestRot[i], bestRot[i + 1], f);
        }

        internal void LateTick()
        {
            var want = mod.GhostShow.Value && Route != null && !Building && bestCount > 1 && Game.HasSled;
            var t = 0f;
            if (want)
            {
                if (Running && !Scouting)
                {
                    t = Time.time - runStart;
                    if (t > bestT[bestCount - 1] + 2f) want = false;
                }
                else if (Running) want = false;
                else want = (Game.Position - bestPos[0]).sqrMagnitude < 400f * 400f && Time.unscaledTime - resultAt > 3f;
            }
            if (!want)
            {
                if (model != null && model.activeSelf) model.SetActive(false);
                return;
            }
            if (!BuildModel()) return;
            if (!model.activeSelf) model.SetActive(true);
            if (Math.Abs(modelOpacity - mod.GhostOpacity.Value) > 0.001f) Fade(mod.GhostOpacity.Value);
            Vector3 p;
            Quaternion r;
            Pose(t, out p, out r);
            model.transform.SetPositionAndRotation(p, r);
        }

        private bool BuildModel()
        {
            var see = mod.GhostLook.Value != "Solid";
            var sled = Game.Sled;
            if (model != null && ReferenceEquals(modelFor, sled) && modelSeeThrough == see) return true;
            if (model == null && ReferenceEquals(failedFor, sled) && modelSeeThrough == see) return false;
            DestroyModel();
            var body = Game.Body;
            if (sled == null || body == null) return false;
            modelFor = sled;
            modelSeeThrough = see;
            try
            {
                var sources = new List<Renderer>();
                var skip = new HashSet<Renderer>();
                Collect(sled, sources, skip);
                var character = R.Get(Game.PhysicsBase, "character") as Component;
                if (character != null && !character.transform.IsChildOf(sled.transform)) Collect(character, sources, skip);
                var cam = Camera.main;
                var mask = cam != null ? cam.cullingMask : ~0;
                model = new GameObject("More Sledders ghost");
                UnityEngine.Object.DontDestroyOnLoad(model);
                model.hideFlags = HideFlags.HideAndDontSave;
                model.SetActive(false);
                var basis = body.transform.worldToLocalMatrix;
                var copies = new Dictionary<Material, Material>();
                var made = 0;
                foreach (var r in sources)
                {
                    if (made >= 96) break;
                    if (r == null || !r.enabled || r.forceRenderingOff || skip.Contains(r)) continue;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                    if ((mask & (1 << r.gameObject.layer)) == 0) continue;
                    var shared = r.sharedMaterial;
                    if (shared != null && shared.shader != null && shared.shader.name.IndexOf("TextMesh", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    Mesh mesh;
                    var baked = false;
                    var smr = r as SkinnedMeshRenderer;
                    if (smr != null)
                    {
                        if (smr.sharedMesh == null) continue;
                        mesh = new Mesh();
                        mesh.hideFlags = HideFlags.HideAndDontSave;
                        smr.BakeMesh(mesh, true);
                        modelMeshes.Add(mesh);
                        baked = true;
                    }
                    else if (r is MeshRenderer)
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        mesh = mf.sharedMesh;
                    }
                    else continue;
                    var m = basis * r.transform.localToWorldMatrix;
                    var go = new GameObject(r.name);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.layer = r.gameObject.layer;
                    go.transform.SetParent(model.transform, false);
                    go.transform.localPosition = m.GetColumn(3);
                    go.transform.localRotation = m.rotation;
                    go.transform.localScale = baked ? Vector3.one : m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    var src = r.sharedMaterials;
                    var mats = new Material[src.Length];
                    for (int i = 0; i < src.Length; i++) mats[i] = Ghostly(src[i], copies, see);
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = see ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    mr.receiveShadows = r.receiveShadows;
                    mr.renderingLayerMask = r.renderingLayerMask;
                    mr.lightProbeUsage = r.lightProbeUsage;
                    mr.reflectionProbeUsage = r.reflectionProbeUsage;
                    made++;
                }
                if (made == 0)
                {
                    DestroyModel();
                    failedFor = sled;
                    modelSeeThrough = see;
                    Log.Warn("Ride", "No renderers to copy for the ghost on " + sled.name);
                    return false;
                }
                failedFor = null;
                modelOpacity = -1f;
                return true;
            }
            catch (Exception e)
            {
                DestroyModel();
                failedFor = sled;
                modelSeeThrough = see;
                Log.Warn("Ride", "Couldn't build the ghost: " + e.Message);
                return false;
            }
        }

        private static void Collect(Component root, List<Renderer> into, HashSet<Renderer> skip)
        {
            var found = new List<Renderer>();
            root.GetComponentsInChildren(false, found);
            into.AddRange(found);
            foreach (var group in root.GetComponentsInChildren<LODGroup>(false))
            {
                var lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                        if (r != null) skip.Add(r);
            }
        }

        private Material Ghostly(Material src, Dictionary<Material, Material> copies, bool see)
        {
            if (src == null || !see) return src;
            Material made;
            if (copies.TryGetValue(src, out made)) return made;
            made = src;
            if (src.HasProperty("_Surface"))
            {
                made = new Material(src);
                made.name = src.name + " (ghost)";
                made.hideFlags = HideFlags.HideAndDontSave;
                made.SetFloat("_Surface", 1f);
                if (made.HasProperty("_Blend")) made.SetFloat("_Blend", 0f);
                if (made.HasProperty("_SrcBlend")) made.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (made.HasProperty("_DstBlend")) made.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (made.HasProperty("_SrcBlendAlpha")) made.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (made.HasProperty("_DstBlendAlpha")) made.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                if (made.HasProperty("_ZWrite")) made.SetFloat("_ZWrite", 1f);
                made.SetOverrideTag("RenderType", "Transparent");
                made.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                made.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                made.renderQueue = (int)RenderQueue.Transparent;
                var id = made.HasProperty(BaseColor) ? BaseColor : made.HasProperty(MainColor) ? MainColor : -1;
                modelMats.Add(made);
                modelAlpha.Add(id >= 0 ? made.GetColor(id).a : 1f);
            }
            copies[src] = made;
            return made;
        }

        private void Fade(float opacity)
        {
            modelOpacity = opacity;
            for (int i = 0; i < modelMats.Count; i++)
            {
                var m = modelMats[i];
                if (m == null) continue;
                var id = m.HasProperty(BaseColor) ? BaseColor : m.HasProperty(MainColor) ? MainColor : -1;
                if (id < 0) continue;
                var c = m.GetColor(id);
                c.a = modelAlpha[i] * opacity;
                m.SetColor(id, c);
            }
        }

        internal void DestroyModel()
        {
            if (model != null) UnityEngine.Object.Destroy(model);
            model = null;
            modelFor = null;
            modelOpacity = -1f;
            foreach (var m in modelMats)
                if (m != null) UnityEngine.Object.Destroy(m);
            foreach (var m in modelMeshes)
                if (m != null) UnityEngine.Object.Destroy(m);
            modelMats.Clear();
            modelAlpha.Clear();
            modelMeshes.Clear();
        }

        internal void Pause()
        {
            hasPrev = false;
        }

        internal void OnSled()
        {
            DestroyModel();
            failedFor = null;
            hasPrev = false;
            Running = false;
            Scouting = false;
        }

        internal void OnScene()
        {
            Clear();
            DestroyModel();
            failedFor = null;
            listDirty = true;
        }

        internal void Clear()
        {
            Running = false;
            Scouting = false;
            Route = null;
            Building = false;
            bestCount = 0;
            hasPrev = false;
            resultAt = -10f;
            LastRun = -1f;
            if (model != null) model.SetActive(false);
        }

        internal void StopRun()
        {
            Running = false;
            Scouting = false;
        }

        internal bool ResetBest()
        {
            if (Route == null || Building || string.IsNullOrEmpty(Route.File)) return false;
            Running = false;
            Scouting = false;
            Route.Best = -1f;
            Route.Length = 0f;
            bestCount = 0;
            LastRun = -1f;
            if (Save(Route)) listDirty = true;
            return true;
        }

        internal void BackToStart()
        {
            if (Route == null)
            {
                Toasts.Show("No route yet. Set a start first", Toasts.Kind.Error);
                return;
            }
            if (!Game.HasSled)
            {
                Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                return;
            }
            Running = false;
            Scouting = false;
            hasPrev = false;
            Game.TeleportTo(Route.Start - gateFwd * 15f, Quaternion.LookRotation(gateFwd, Vector3.up), Building ? "the start" : Route.Name);
        }

        internal void Select(RideRoute r)
        {
            Running = false;
            Scouting = false;
            if (!Load(r))
            {
                Clear();
                Toasts.Show("You can't ride this route, the file is broken: " + r.Name, Toasts.Kind.Error);
                return;
            }
            Route = r;
            Building = false;
            Gate();
            Prepare();
            hasPrev = false;
            resultAt = -10f;
            LastRun = -1f;
            BackToStart();
        }

        internal bool IsActive(RideRoute r)
        {
            return Route != null && !Building && r != null && string.Equals(Route.File, r.File, StringComparison.OrdinalIgnoreCase);
        }

        internal void Delete(RideRoute r)
        {
            try
            {
                if (File.Exists(r.File)) File.Delete(r.File);
            }
            catch (Exception e)
            {
                Toasts.Show("You can't delete " + r.Name, Toasts.Kind.Error);
                Log.Warn("Ride", "Delete failed: " + e.Message);
                return;
            }
            if (IsActive(r)) Clear();
            listDirty = true;
            Toasts.Show("Deleted " + r.Name);
        }

        internal bool Rename(RideRoute r, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return false;
            if (name == r.Name) return true;
            var target = FileFor(r.Level, name);
            var same = string.Equals(Path.GetFullPath(target), Path.GetFullPath(r.File), StringComparison.OrdinalIgnoreCase);
            if (File.Exists(target) && !same)
            {
                Toasts.Show("There is already a route called " + name, Toasts.Kind.Error);
                return false;
            }
            try
            {
                var bytes = File.ReadAllBytes(r.File);
                RideRoute head;
                int rest;
                using (var ms = new MemoryStream(bytes))
                using (var rd = new BinaryReader(ms))
                {
                    head = ReadHeader(rd, r.File);
                    rest = (int)ms.Position;
                }
                if (head == null) throw new IOException("not a ghost file");
                head.Name = name;
                var tmp = target + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var w = new BinaryWriter(fs))
                {
                    WriteHeader(w, head, head.Samples);
                    w.Write(bytes, rest, bytes.Length - rest);
                }
                File.Delete(r.File);
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
            }
            catch (Exception e)
            {
                Toasts.Show("You can't rename " + r.Name, Toasts.Kind.Error);
                Log.Warn("Ride", "Rename failed: " + e.Message);
                return false;
            }
            if (IsActive(r))
            {
                Route.Name = name;
                Route.File = target;
            }
            r.Name = name;
            r.File = target;
            listDirty = true;
            return true;
        }

        internal List<RideRoute> Routes()
        {
            return Routes(Level());
        }

        private List<RideRoute> Routes(string level)
        {
            if (!listDirty && listLevel == level) return routes;
            listDirty = false;
            listLevel = level;
            routes.Clear();
            try
            {
                if (!Directory.Exists(Dir)) return routes;
                var prefix = Prefs.Sanitize(level) + "-";
                foreach (var file in Directory.GetFiles(Dir, "*.ghost"))
                {
                    if (!Path.GetFileName(file).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        using (var fs = File.OpenRead(file))
                        using (var rd = new BinaryReader(fs))
                        {
                            var r = ReadHeader(rd, file);
                            if (r != null && r.Level == level) routes.Add(r);
                        }
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Ride", "Skipped " + Path.GetFileName(file) + ": " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warn("Ride", "Couldn't list routes: " + e.Message);
            }
            routes.Sort((a, b) => Natural(a.Name, b.Name));
            return routes;
        }

        private static int Natural(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    long x = 0, y = 0;
                    while (i < a.Length && char.IsDigit(a[i]) && x < long.MaxValue / 20) x = x * 10 + (a[i++] - '0');
                    while (j < b.Length && char.IsDigit(b[j]) && y < long.MaxValue / 20) y = y * 10 + (b[j++] - '0');
                    if (x != y) return x.CompareTo(y);
                    continue;
                }
                var c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (c != 0) return c;
                i++;
                j++;
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        private bool Load(RideRoute r)
        {
            Ensure();
            try
            {
                using (var fs = File.OpenRead(r.File))
                using (var rd = new BinaryReader(fs))
                {
                    var head = ReadHeader(rd, r.File);
                    if (head == null) return false;
                    var count = Mathf.Min(head.Samples, Max);
                    for (int i = 0; i < count; i++)
                    {
                        bestT[i] = rd.ReadSingle();
                        bestPos[i] = ReadV(rd);
                        bestRot[i] = new Quaternion(rd.ReadSingle(), rd.ReadSingle(), rd.ReadSingle(), rd.ReadSingle());
                    }
                    bestCount = count;
                }
                return true;
            }
            catch (Exception e)
            {
                bestCount = 0;
                Log.Warn("Ride", "Couldn't read " + r.File + ": " + e.Message);
                return false;
            }
        }

        private bool Save(RideRoute r)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var path = FileFor(r.Level, r.Name);
                var tmp = path + ".tmp";
                var count = r.Best > 0f ? bestCount : 0;
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var w = new BinaryWriter(fs))
                {
                    WriteHeader(w, r, count);
                    for (int i = 0; i < count; i++)
                    {
                        w.Write(bestT[i]);
                        WriteV(w, bestPos[i]);
                        w.Write(bestRot[i].x);
                        w.Write(bestRot[i].y);
                        w.Write(bestRot[i].z);
                        w.Write(bestRot[i].w);
                    }
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                r.File = path;
                r.Samples = count;
                return true;
            }
            catch (Exception e)
            {
                Toasts.Show("You can't save " + r.Name, Toasts.Kind.Error);
                Log.Warn("Ride", "Couldn't save ghost: " + e.Message);
                return false;
            }
        }

        private static void WriteHeader(BinaryWriter w, RideRoute r, int count)
        {
            w.Write(Magic);
            w.Write(Version);
            w.Write(r.Name ?? "");
            w.Write(r.Level ?? "");
            w.Write(r.Sled ?? "");
            WriteV(w, r.Start);
            w.Write(r.Yaw);
            WriteV(w, r.Finish);
            w.Write(r.Best);
            w.Write(r.Length);
            w.Write(r.When);
            w.Write(count);
        }

        private static RideRoute ReadHeader(BinaryReader rd, string file)
        {
            if (rd.ReadString() != Magic) return null;
            if (rd.ReadInt32() != Version) return null;
            var r = new RideRoute { File = file, HasFinish = true };
            r.Name = rd.ReadString();
            r.Level = rd.ReadString();
            r.Sled = rd.ReadString();
            r.Start = ReadV(rd);
            r.Yaw = rd.ReadSingle();
            r.Finish = ReadV(rd);
            r.Best = rd.ReadSingle();
            r.Length = rd.ReadSingle();
            r.When = rd.ReadInt64();
            r.Samples = rd.ReadInt32();
            return r;
        }

        private static void WriteV(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        private static Vector3 ReadV(BinaryReader rd)
        {
            return new Vector3(rd.ReadSingle(), rd.ReadSingle(), rd.ReadSingle());
        }

        internal void OnHud(Hud hud)
        {
            if (Route == null) return;
            if (mod.RaceTags.Value) DrawTag();
            if (Running) hud.Panel(HudSpot.TopRight, Draw.S(420f), Draw.S(hasSplit ? 124f : 84f), DrawRun);
            else if (Time.unscaledTime - resultAt < 6f && resultClock != null) hud.Panel(HudSpot.TopRight, Draw.S(420f), Draw.S(resultDeltaText != null ? 124f : 84f), DrawResult);
        }

        private void DrawRun(Rect r)
        {
            var t = Time.time - runStart;
            var tenths = Mathf.FloorToInt(t * 10f);
            if (tenths != clockValue || clockText == null)
            {
                clockValue = tenths;
                clockText = RideHud.Clock(t, false);
            }
            var y = r.y;
            RideHud.Big(new Rect(r.x, y, r.width, Draw.S(60f)), clockText, 56f, Color.white);
            y += Draw.S(60f);
            if (hasSplit)
            {
                var age = Time.unscaledTime - splitAt;
                var c = splitDelta <= 0f ? Theme.Good : Theme.Danger;
                RideHud.Big(new Rect(r.x, y, r.width, Draw.S(40f)), splitText, Mathf.Lerp(42f, 32f, Mathf.Clamp01(age * 5f)), Theme.Fade(c, age < 3f ? 1f : 0.7f));
                y += Draw.S(40f);
            }
            RideHud.Line(new Rect(r.x, y, r.width, Draw.S(24f)), subText, 16f, Theme.Fade(Color.white, 0.85f));
        }

        private void DrawResult(Rect r)
        {
            var a = Mathf.Clamp01((6f - (Time.unscaledTime - resultAt)) * 1.5f);
            var y = r.y;
            RideHud.Big(new Rect(r.x, y, r.width, Draw.S(60f)), resultClock, 56f, Theme.Fade(resultBest ? Theme.Accent : Color.white, a));
            y += Draw.S(60f);
            if (resultDeltaText != null)
            {
                RideHud.Big(new Rect(r.x, y, r.width, Draw.S(40f)), resultDeltaText, 32f, Theme.Fade(resultDelta <= 0f ? Theme.Good : Theme.Danger, a));
                y += Draw.S(40f);
            }
            RideHud.Line(new Rect(r.x, y, r.width, Draw.S(24f)), resultSub, 16f, Theme.Fade(Color.white, 0.85f * a));
        }

        private void DrawTag()
        {
            if (Running && Scouting) return;
            var cam = Camera.main;
            if (cam == null || !Game.HasSled) return;
            var finish = Running;
            var at = finish ? Route.Finish : Route.Start;
            var sp = cam.WorldToScreenPoint(at + Vector3.up * 3f);
            if (sp.z <= 0.5f) return;
            var meters = Mathf.RoundToInt(Vector3.Distance(Game.Position, at));
            if (meters >= 100) meters = meters / 10 * 10;
            if (meters != tagMeters || finish != tagFinish || tagText == null)
            {
                tagMeters = meters;
                tagFinish = finish;
                tagText = (finish ? "Finish  " : "Start  ") + Game.Distance(meters);
            }
            var x = sp.x * Screen.width / Mathf.Max(cam.pixelWidth, 1);
            var y = Screen.height - sp.y * Screen.height / Mathf.Max(cam.pixelHeight, 1);
            RideHud.Line(new Rect(x - Draw.S(160f), y - Draw.S(14f), Draw.S(320f), Draw.S(28f)), tagText, 17f, Color.white, Anchor.Center);
        }
    }
}
