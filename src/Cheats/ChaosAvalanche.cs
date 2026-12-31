using System;
using System.Collections.Generic;
using UnityEngine;
using Rng = UnityEngine.Random;

namespace MoreSledders
{
    internal sealed class ChaosAvalanche
    {
        internal const int Cap = 300;

        private sealed class Shape
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Vector3 Center;
            public float Radius;
            public float Size;
            public bool Snow;
        }

        private sealed class Piece
        {
            public GameObject Go;
            public Transform T;
            public Rigidbody Body;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public SphereCollider Collider;
            public float Scale;
            public SnowPatch Snow;
            public float DieAt;
            public bool Ignoring;
        }

        private readonly ChaosCheats mod;
        private readonly List<Shape> rocks = new List<Shape>();
        private readonly List<Shape> snow = new List<Shape>();
        private readonly List<Piece> live = new List<Piece>();
        private readonly Stack<Piece> idle = new Stack<Piece>();
        private readonly List<Collider> sledColliders = new List<Collider>();
        private Component collidersFor;
        private bool hitsApplied = true;
        private int queued, perStep;
        private bool rain;
        private Vector3 origin, uphill, across;

        private const int Enough = 6;
        private HashSet<Mesh> seen = new HashSet<Mesh>();
        private int loading;
        private int wanted;

        internal bool Scanned { get; private set; }
        internal bool Loading { get { return loading > 0; } }
        internal bool Available { get { return rocks.Count + snow.Count > 0; } }
        internal int Live { get { return live.Count; } }
        internal int RockShapes { get { return rocks.Count; } }
        internal int SnowShapes { get { return snow.Count; } }

        internal ChaosAvalanche(ChaosCheats mod)
        {
            this.mod = mod;
        }

        private static UnityEngine.Object[] Find(string type)
        {
            var found = R.T(type);
            return found == null ? new UnityEngine.Object[0] : Resources.FindObjectsOfTypeAll(found);
        }

        internal void Scan()
        {
            Scanned = true;
            rocks.Clear();
            snow.Clear();
            seen = new HashSet<Mesh>();
            foreach (var o in Find("RockController"))
            {
                var c = o as Component;
                if (c != null) Collect(c.gameObject, false);
            }
            foreach (var o in Find("TreesSnowDropper")) CollectSnow(o);
            foreach (var o in Find("SnowMeshParticleAntiSwamp"))
            {
                var c = o as Component;
                if (c != null) Collect(c.gameObject, true);
            }
            if (rocks.Count < Enough) ScanNames();
            if (!PropCatalog.Read()) return;
            if (rocks.Count < Enough)
                foreach (var prop in PropCatalog.All)
                    if (prop.Group == "Rocks" && (prop.Name.StartsWith("Medium Rock") || prop.Name.StartsWith("Snowy Rock "))) Fetch(prop, model => Collect(model, false));
            if (snow.Count > 0) return;
            foreach (var prop in PropCatalog.All)
                if (prop.Name == "Snowman")
                    Fetch(prop, model =>
                    {
                        foreach (var ball in model.GetComponentsInChildren<MeshFilter>(true))
                            if (ball.name.StartsWith("Sphere")) Collect(ball.gameObject, true);
                    });
        }

        private void Fetch(Prop prop, Action<GameObject> use)
        {
            loading++;
            var mine = seen;
            PropCatalog.Load(prop, done =>
            {
                loading--;
                if (mine != seen) return;
                if (done.Model != null) use(done.Model);
                if (loading > 0 || wanted <= 0) return;
                var count = wanted;
                wanted = 0;
                string message;
                var started = Start(count, out message);
                Toasts.Show(message, started ? Toasts.Kind.Info : Toasts.Kind.Error);
            });
        }

        private void CollectSnow(object dropper)
        {
            var go = R.Get(dropper, "fallingSnowMesh") as GameObject;
            if (go != null) Collect(go, true);
        }

        private void Collect(GameObject root, bool isSnow)
        {
            if (root == null || root.name.StartsWith("Chaos ")) return;
            var lod = root.GetComponentInChildren<LODGroup>(true);
            var lods = lod == null ? null : lod.GetLODs();
            if (lods != null && lods.Length > 0 && lods[0].renderers != null)
            {
                foreach (var r in lods[0].renderers)
                {
                    var mr = r as MeshRenderer;
                    var mf = mr == null ? null : mr.GetComponent<MeshFilter>();
                    if (mf != null) Add(mf.sharedMesh, mr.sharedMaterials, isSnow);
                }
                return;
            }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null) Add(mf.sharedMesh, mr.sharedMaterials, isSnow);
            }
        }

        private void ScanNames()
        {
            foreach (var mf in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                if (rocks.Count >= 32) return;
                if (mf == null || mf.sharedMesh == null) continue;
                var name = mf.gameObject.name;
                if (name.StartsWith("Chaos ")) continue;
                if (!Rocky(name) && !Rocky(mf.sharedMesh.name)) continue;
                if (LowDetail(name) || LowDetail(mf.sharedMesh.name)) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null) Add(mf.sharedMesh, mr.sharedMaterials, false);
            }
        }

        private static bool Rocky(string n)
        {
            return n.IndexOf("rock", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("boulder", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("stone", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LowDetail(string n)
        {
            var i = n.IndexOf("LOD", StringComparison.OrdinalIgnoreCase);
            return i >= 0 && i + 3 < n.Length && char.IsDigit(n[i + 3]) && n[i + 3] != '0';
        }

        private void Add(Mesh mesh, Material[] mats, bool isSnow)
        {
            if (mesh == null || mats == null || mats.Length == 0 || mats[0] == null || !seen.Add(mesh)) return;
            var list = isSnow ? snow : rocks;
            if (list.Count >= 32) return;
            var b = mesh.bounds;
            var s = b.size;
            var max = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            var min = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
            if (max < 0.05f || min < max * 0.15f) return;
            list.Add(new Shape { Mesh = mesh, Materials = mats, Center = b.center, Radius = (s.x + s.y + s.z) / 6f * 0.95f, Size = max, Snow = isSnow });
        }

        internal bool Start(int count, out string message)
        {
            var sled = Game.Sled;
            if (sled == null)
            {
                message = "Load into a map first";
                return false;
            }
            if (!Scanned) Scan();
            if (Loading)
            {
                wanted = count;
                message = null;
                return true;
            }
            if (Pool().Count == 0)
            {
                var m = mod.mix.Value;
                message = m == "Snow" ? "There is no snow to use here" : m == "Rocks" ? "There are no rocks to use here" : "There are no rocks or snow to use here";
                return false;
            }
            var me = Game.Position;
            rain = mod.style.Value == "Rain";
            var best = float.MinValue;
            uphill = Vector3.forward;
            if (!rain)
            {
                for (int k = 0; k < 12; k++)
                {
                    var dir = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                    Vector3 ground;
                    if (!Game.GroundAt(new Vector2(me.x + dir.x * 40f, me.z + dir.z * 40f), out ground)) continue;
                    if (ground.y - me.y > best)
                    {
                        best = ground.y - me.y;
                        uphill = dir;
                    }
                }
            }
            if (rain || best < 4f)
            {
                var cam = Camera.main;
                var look = cam != null ? cam.transform.forward : Game.Rotation * Vector3.forward;
                look.y = 0f;
                if (look.sqrMagnitude > 0.001f) uphill = look.normalized;
            }
            across = Vector3.Cross(Vector3.up, uphill).normalized;
            origin = me + uphill * (rain ? 0f : 30f + mod.spread.Value * 0.5f);
            queued = Mathf.Clamp(count, 1, Cap);
            perStep = Mathf.Max(2, Mathf.CeilToInt(queued * Time.fixedDeltaTime / 1.4f));
            if (rain) message = queued + " pieces coming down around you";
            else if (best < 4f) message = "No slope here, dropping " + queued + " pieces ahead of you";
            else message = "Avalanche from the " + Game.Heading(me, origin) + ", " + queued + " pieces";
            return true;
        }

        private List<Shape> Pool()
        {
            var m = mod.mix.Value;
            if (m == "Snow") return snow;
            if (m == "Rocks" || snow.Count == 0) return rocks;
            if (rocks.Count == 0) return snow;
            return Rng.value < 0.35f ? snow : rocks;
        }

        internal void FixedTick()
        {
            foreach (var p in live)
                if (p.Go != null && !p.Body.IsSleeping()) SnowBed.Roll(p.Body, ref p.Snow, p.T.TransformPoint(p.Collider.center), p.Collider.radius * p.Scale);
            if (queued <= 0) return;
            if (!Game.HasSled)
            {
                queued = 0;
                return;
            }
            var n = Mathf.Min(queued, perStep);
            queued -= n;
            for (int i = 0; i < n; i++) SpawnOne();
        }

        private static float Surface(RaycastHit hit)
        {
            var top = Game.SnowTop(hit.point.x, hit.point.z);
            return float.IsNaN(top) ? hit.point.y : Mathf.Max(top, hit.point.y);
        }

        private void SpawnOne()
        {
            var list = Pool();
            if (list.Count == 0) return;
            var shape = list[Rng.Range(0, list.Count)];
            var p = Take();
            if (p == null) return;
            var me = Game.Position;
            var spread = mod.spread.Value;
            Vector3 pos;
            RaycastHit hit;
            if (rain)
            {
                var flat = Rng.insideUnitCircle * spread * 0.5f;
                pos = me + new Vector3(flat.x, 0f, flat.y) + uphill * spread * 0.15f;
                var sky = me.y + Rng.Range(30f, 60f);
                if (Physics.Raycast(new Vector3(pos.x, me.y + 600f, pos.z), Vector3.down, out hit, 1500f, ~0, QueryTriggerInteraction.Ignore)) sky = Mathf.Max(sky, hit.point.y + 25f);
                pos.y = sky;
            }
            else
            {
                pos = origin + across * (Rng.value - 0.5f) * spread + uphill * Rng.value * spread * 0.5f;
                if (Physics.Raycast(new Vector3(pos.x, origin.y + 600f, pos.z), Vector3.down, out hit, 1500f, ~0, QueryTriggerInteraction.Ignore)) pos.y = Surface(hit) + Rng.Range(1f, 5f);
                else pos.y = origin.y + 3f;
            }
            var size = (shape.Snow ? Rng.Range(0.5f, 1.4f) : Rng.Range(0.7f, 2.2f)) * mod.size.Value;
            var push = mod.push.Value;
            Vector3 v;
            if (mod.aim.Value) v = (me + Vector3.up - pos).normalized * Mathf.Max(push, rain ? 6f : 10f);
            else if (rain) v = Vector3.down * push * 0.5f;
            else v = -uphill * push;
            v += Rng.insideUnitSphere * 2f;
            Launch(p, shape, pos, size, v);
        }

        private Piece Take()
        {
            while (idle.Count > 0)
            {
                var p = idle.Pop();
                if (p.Go != null) return p;
            }
            if (live.Count + idle.Count < Cap) return Create();
            if (live.Count == 0) return null;
            var oldest = live[0];
            live.RemoveAt(0);
            if (oldest.Go != null) oldest.Go.SetActive(false);
            return oldest.Go != null ? oldest : Create();
        }

        private static Piece Create()
        {
            var go = new GameObject("Chaos piece");
            go.SetActive(false);
            var p = new Piece { Go = go, T = go.transform };
            p.Filter = go.AddComponent<MeshFilter>();
            p.Renderer = go.AddComponent<MeshRenderer>();
            p.Collider = go.AddComponent<SphereCollider>();
            p.Body = go.AddComponent<Rigidbody>();
            p.Body.interpolation = RigidbodyInterpolation.Interpolate;
            p.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            p.Body.angularDamping = 0.6f;
            p.Body.linearDamping = 0.05f;
            return p;
        }

        private void Launch(Piece p, Shape s, Vector3 pos, float size, Vector3 velocity)
        {
            var rot = Rng.rotationUniform;
            p.Filter.sharedMesh = s.Mesh;
            p.Renderer.sharedMaterials = s.Materials;
            p.Collider.center = s.Center;
            p.Collider.radius = s.Radius;
            p.Scale = size / s.Size;
            p.T.localScale = Vector3.one * p.Scale;
            p.T.SetPositionAndRotation(pos, rot);
            p.Go.name = s.Snow ? "Chaos snow" : "Chaos rock";
            p.Go.SetActive(true);
            p.Body.position = pos;
            p.Body.rotation = rot;
            p.Body.mass = Mathf.Clamp(size * size * size * (s.Snow ? 250f : 900f), 3f, 2500f);
            p.Body.linearVelocity = velocity;
            p.Body.angularVelocity = Rng.insideUnitSphere * 4f;
            p.Body.WakeUp();
            p.Snow = new SnowPatch();
            Ignore(p, !mod.hitsMe.Value);
            p.DieAt = Time.time + mod.life.Value;
            live.Add(p);
        }

        private void Ignore(Piece p, bool ignore)
        {
            var sled = Game.Sled;
            if (!ReferenceEquals(sled, collidersFor))
            {
                collidersFor = sled;
                sledColliders.Clear();
                if (sled != null) sled.transform.root.GetComponentsInChildren(true, sledColliders);
            }
            if (!ignore && !p.Ignoring) return;
            foreach (var c in sledColliders)
                if (c != null && !c.isTrigger) Physics.IgnoreCollision(p.Collider, c, ignore);
            p.Ignoring = ignore;
        }

        internal void Tick()
        {
            if (live.Count == 0) return;
            var hits = mod.hitsMe.Value;
            if (hits != hitsApplied)
            {
                hitsApplied = hits;
                foreach (var p in live)
                    if (p.Go != null) Ignore(p, !hits);
            }
            var now = Time.time;
            var keep = 0;
            for (int i = 0; i < live.Count; i++)
            {
                var p = live[i];
                if (p.Go == null) continue;
                var left = p.DieAt - now;
                if (left <= 0f || p.T.position.y < -5000f)
                {
                    p.Go.SetActive(false);
                    idle.Push(p);
                    continue;
                }
                if (left < 0.6f) p.T.localScale = Vector3.one * (p.Scale * left / 0.6f);
                live[keep++] = p;
            }
            live.RemoveRange(keep, live.Count - keep);
        }

        internal int Clear()
        {
            queued = 0;
            wanted = 0;
            var n = live.Count;
            foreach (var p in live)
            {
                if (p.Go == null) continue;
                p.Go.SetActive(false);
                idle.Push(p);
            }
            live.Clear();
            return n;
        }

        internal void Prune()
        {
            live.RemoveAll(p => p.Go == null);
            if (idle.Count > 0)
            {
                var keep = new List<Piece>(idle);
                idle.Clear();
                foreach (var p in keep)
                    if (p.Go != null) idle.Push(p);
            }
            collidersFor = null;
            sledColliders.Clear();
            rocks.RemoveAll(x => x.Mesh == null || x.Materials[0] == null);
            snow.RemoveAll(x => x.Mesh == null || x.Materials[0] == null);
            Scanned = false;
            wanted = 0;
            seen = new HashSet<Mesh>();
        }

        internal void Destroy()
        {
            queued = 0;
            foreach (var p in live)
                if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
            foreach (var p in idle)
                if (p.Go != null) UnityEngine.Object.Destroy(p.Go);
            live.Clear();
            idle.Clear();
            sledColliders.Clear();
            collidersFor = null;
        }
    }
}
