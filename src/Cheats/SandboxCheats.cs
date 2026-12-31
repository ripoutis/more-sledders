using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class SandboxCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Sandbox"; } }
        public override int MenuOrder { get { return 24; } }

        private const string OnMap = "On this map";
        private const float LooseLimit = 6f;
        private static readonly string[] internals = { "editor", "picker", "gizmo", "debug", "helper", "trigger", "collider", "marker", "decal", "shadow", "proxy", "preview", "placeholder", "blocker", "volume", "beam", "particle", "waypoint", "checkpoint", "spawn", "panels", "sticker", "terrain", "ghost", "indicator" };

        private sealed class Spawnable
        {
            public string Name;
            public GameObject Source;
            public int Count;
        }

        private Pref<bool> physics, grabLoose;
        private Pref<float> reach, throwPower;
        private Pref<Key> grabKey, removeKey, undoKey;

        private readonly List<Spawnable> catalog = new List<Spawnable>();
        private readonly List<GameObject> spawned = new List<GameObject>();
        private readonly HashSet<GameObject> ours = new HashSet<GameObject>();
        private readonly List<Rigidbody> frozenLoose = new List<Rigidbody>();
        private readonly HashSet<GameObject> still = new HashSet<GameObject>();
        private readonly SnowBed snow = new SnowBed();
        private Pref<string> group;
        private string[] groups = { OnMap };
        private Prop waiting;
        private string query = "";
        private bool scanned;
        private GameObject clipboard;
        private string clipboardName;
        private bool clipboardStill;

        private Rigidbody held;
        private float heldDistance;
        private Vector3 heldOffset;
        private Quaternion heldRotation;
        private bool heldWasKinematic, heldWasGravity, heldIsOurs;

        public override void OnLoad()
        {
            physics = Prefs.Toggle("physics", true, "Loose props", "Small props fall, roll and can be thrown. Buildings, ramps and trees always stand where you put them");
            grabLoose = Prefs.Toggle("grab_loose", true, "Physgun grabs loose game objects", "Anything with its own rigidbody that is not a sled");
            group = Prefs.Text("group", "Foliage", "Group");
            reach = Prefs.Slider("reach", 60f, 10f, 300f, "Reach", "0", "How far the spawn and physgun rays go");
            throwPower = Prefs.Slider("throw", 1f, 0f, 4f, "Throw strength", "0.0", "Multiplies the speed a prop keeps when you let go");
            grabKey = Prefs.Keybind("key_grab", Key.F4, "Physgun (hold)");
            removeKey = Prefs.Keybind("key_remove", Key.Delete, "Remove prop under crosshair");
            undoKey = Prefs.Keybind("key_undo", Key.Backspace, "Undo last spawn");

            ConCommands.Add("ent_create", "ent_create <name>: spawn the first prop whose name matches", a => CreateByName(string.Join(" ", a).Trim()));
            ConCommands.Add("ent_remove", "Remove the spawned prop under the crosshair", a => RemoveAimed());
            ConCommands.Add("ent_remove_all", "Remove every prop you spawned", a => CleanUp());
            ConCommands.Add("undo", "Remove the last prop you spawned", a => Undo());
            ConCommands.Add("ent_list", "ent_list [filter]: lists the props you can spawn", a => ListAll(string.Join(" ", a).Trim()));
        }

        public override void OnDisable()
        {
            Drop(false);
            held = null;
            foreach (var go in spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            spawned.Clear();
            ours.Clear();
            still.Clear();
            snow.Clear();
            waiting = null;
            UnfreezeLoose();
        }

        public override void OnSceneLoaded(string scene, int index)
        {
            Drop(false);
            held = null;
            scanned = false;
            waiting = null;
            catalog.Clear();
            Prune();
            UnfreezeLoose();
        }

        private void Prune()
        {
            spawned.RemoveAll(g => g == null);
            ours.RemoveWhere(g => g == null);
            still.RemoveWhere(g => g == null);
        }

        private static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var n = name.Replace("(Clone)", "").Trim();
            var paren = n.LastIndexOf(" (", StringComparison.Ordinal);
            if (paren > 0 && n.EndsWith(")")) n = n.Substring(0, paren).Trim();
            while (n.Length > 0 && (char.IsDigit(n[n.Length - 1]) || n[n.Length - 1] == '_' || n[n.Length - 1] == '.')) n = n.Substring(0, n.Length - 1);
            return n.Trim();
        }

        private HashSet<Transform> Excluded()
        {
            var set = new HashSet<Transform>();
            var sled = Game.Sled;
            if (sled != null) set.Add(sled.transform.root);
            foreach (var rb in Game.Bodies)
                if (rb != null) set.Add(rb.transform.root);
            foreach (var p in Game.Players)
            {
                if (p.Body != null) set.Add(p.Body.transform.root);
                if (p.Component != null) set.Add(p.Component.transform.root);
            }
            return set;
        }

        private static bool HasMesh(GameObject go)
        {
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
                if (f != null && f.sharedMesh != null) return true;
            foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s != null && s.sharedMesh != null) return true;
            return false;
        }

        private static bool Sized(GameObject go)
        {
            var any = false;
            var b = new Bounds();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!any) return true;
            var m = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            return m < 60f;
        }

        private static bool Internal(string name)
        {
            foreach (var word in internals)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string Tidy(string name)
        {
            var n = Clean(name);
            var lod = n.IndexOf("LOD", StringComparison.Ordinal);
            if (lod > 1) n = n.Substring(0, lod);
            if (n.StartsWith("Prop", StringComparison.Ordinal) && n.Length > 4 && char.IsUpper(n[4])) n = n.Substring(4);
            n = MapAccess.Pretty(n).Replace('.', ' ').Trim(' ', '_', '-');
            while (n.Contains("  ")) n = n.Replace("  ", " ");
            return n.Length == 0 ? n : char.ToUpperInvariant(n[0]) + n.Substring(1);
        }

        private void Scan()
        {
            scanned = true;
            catalog.Clear();
            var skip = Excluded();
            var byName = new Dictionary<string, Spawnable>(StringComparer.OrdinalIgnoreCase);
            foreach (var filter in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (filter == null || filter.sharedMesh == null) continue;
                var whole = filter.GetComponentInParent<LODGroup>();
                var go = whole != null ? whole.gameObject : filter.gameObject;
                if (go.hideFlags != HideFlags.None || skip.Contains(go.transform.root) || OwnedRoot(go.transform) != null) continue;
                if (Internal(go.name) || go.GetComponentInParent<Canvas>() != null) continue;
                var name = Tidy(go.name);
                if (name.Length < 3) continue;
                Spawnable seen;
                if (byName.TryGetValue(name, out seen))
                {
                    if (seen.Source != go) seen.Count++;
                    continue;
                }
                if (go.GetComponentInChildren<Collider>() == null || !HasMesh(go) || !Sized(go)) continue;
                byName[name] = new Spawnable { Name = name, Source = go, Count = 1 };
            }
            catalog.AddRange(byName.Values.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase));
        }

        private static bool Needed(Component component)
        {
            foreach (var other in component.GetComponents<Component>())
            {
                if (other == null || other == component) continue;
                foreach (RequireComponent rule in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                    foreach (var type in new[] { rule.m_Type0, rule.m_Type1, rule.m_Type2 })
                        if (type != null && type.IsInstanceOfType(component)) return true;
            }
            return false;
        }

        private static GameObject Bare(Prop prop)
        {
            var shelf = new GameObject("More Sledders shelf");
            shelf.SetActive(false);
            var go = UnityEngine.Object.Instantiate(prop.Model, shelf.transform);
            for (int pass = 0; pass < 4; pass++)
            {
                var left = false;
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (!(c is MonoBehaviour || c is Joint || c is Rigidbody || c is AudioSource || c is Camera)) continue;
                    if (Needed(c)) left = true;
                    else UnityEngine.Object.DestroyImmediate(c);
                }
                if (!left) break;
            }
            go.transform.SetParent(null, false);
            if (prop.Stretch != Vector3.one) go.transform.localScale = prop.Stretch;
            UnityEngine.Object.Destroy(shelf);
            return go;
        }

        private static GameObject VisualCopy(GameObject source)
        {
            var keep = new HashSet<Renderer>();
            var lod = source.GetComponent<LODGroup>();
            if (lod != null)
            {
                var lods = lod.GetLODs();
                if (lods != null && lods.Length > 0 && lods[0].renderers != null)
                    foreach (var r in lods[0].renderers)
                        if (r != null) keep.Add(r);
            }
            var root = new GameObject(Clean(source.name));
            Copy(source.transform, root.transform, keep, true);
            return root;
        }

        private static void Copy(Transform from, Transform to, HashSet<Renderer> keep, bool isRoot)
        {
            if (!isRoot)
            {
                to.localPosition = from.localPosition;
                to.localRotation = from.localRotation;
            }
            to.localScale = from.localScale;
            var mr = from.GetComponent<MeshRenderer>();
            var mf = from.GetComponent<MeshFilter>();
            var sk = from.GetComponent<SkinnedMeshRenderer>();
            Renderer src = mr != null ? (Renderer)mr : sk;
            var allowed = src != null && src.enabled && (keep.Count == 0 || keep.Contains(src));
            Mesh mesh = null;
            if (mf != null && mr != null) mesh = mf.sharedMesh;
            else if (sk != null) mesh = sk.sharedMesh;
            if (allowed && mesh != null)
            {
                to.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var nr = to.gameObject.AddComponent<MeshRenderer>();
                nr.sharedMaterials = src.sharedMaterials;
                nr.shadowCastingMode = src.shadowCastingMode;
                nr.receiveShadows = src.receiveShadows;
            }
            foreach (var c in from.GetComponents<Collider>())
            {
                if (c == null || c.isTrigger) continue;
                var box = c as BoxCollider;
                var sphere = c as SphereCollider;
                var capsule = c as CapsuleCollider;
                var meshCol = c as MeshCollider;
                if (box != null)
                {
                    var n = to.gameObject.AddComponent<BoxCollider>();
                    n.center = box.center;
                    n.size = box.size;
                }
                else if (sphere != null)
                {
                    var n = to.gameObject.AddComponent<SphereCollider>();
                    n.center = sphere.center;
                    n.radius = sphere.radius;
                }
                else if (capsule != null)
                {
                    var n = to.gameObject.AddComponent<CapsuleCollider>();
                    n.center = capsule.center;
                    n.radius = capsule.radius;
                    n.height = capsule.height;
                    n.direction = capsule.direction;
                }
                else if (meshCol != null && meshCol.sharedMesh != null)
                {
                    var n = to.gameObject.AddComponent<BoxCollider>();
                    n.center = meshCol.sharedMesh.bounds.center;
                    n.size = meshCol.sharedMesh.bounds.size;
                }
            }
            foreach (Transform child in from)
            {
                if (child == null || !child.gameObject.activeSelf) continue;
                if (child.GetComponentInChildren<Renderer>(true) == null && child.GetComponentInChildren<Collider>(true) == null) continue;
                var go = new GameObject(child.name);
                go.transform.SetParent(to, false);
                Copy(child, go.transform, keep, false);
            }
        }

        private static Bounds WorldBounds(GameObject go)
        {
            var any = false;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static void Box(GameObject on, Mesh mesh)
        {
            var box = on.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;
        }

        private void Physicalize(GameObject go, bool simulate)
        {
            if (go.GetComponentInChildren<Collider>() == null)
            {
                foreach (var f in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (f.sharedMesh == null) continue;
                    if (f.sharedMesh.isReadable) f.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                    else Box(f.gameObject, f.sharedMesh);
                }
            }
            if (simulate)
                foreach (var shell in go.GetComponentsInChildren<MeshCollider>())
                {
                    if (shell.convex || shell.sharedMesh == null) continue;
                    if (shell.sharedMesh.isReadable) shell.convex = true;
                    else
                    {
                        Box(shell.gameObject, shell.sharedMesh);
                        UnityEngine.Object.Destroy(shell);
                        shell.enabled = false;
                    }
                }
            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            var size = WorldBounds(go).size;
            rb.mass = Mathf.Clamp(size.x * size.y * size.z * 60f, 5f, 3000f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.isKinematic = !simulate;
            if (simulate)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        private bool Ready(out Camera cam)
        {
            cam = Camera.main;
            if (cam == null || !Game.HasSled)
            {
                Toasts.Show("Load into a map first", Toasts.Kind.Error);
                return false;
            }
            return true;
        }

        private bool Mine(Collider c)
        {
            if (c == null) return false;
            var sled = Game.Sled;
            if (sled != null && c.transform.root == sled.transform.root) return true;
            foreach (var rb in Game.Bodies)
                if (rb != null && c.transform.IsChildOf(rb.transform.root)) return true;
            return false;
        }

        private bool Aim(Camera cam, out RaycastHit hit)
        {
            bool covered;
            return Aim(cam, out hit, out covered);
        }

        private bool Aim(Camera cam, out RaycastHit hit, out bool covered)
        {
            covered = false;
            hit = new RaycastHit();
            RaycastHit[] hits;
            hits = Physics.RaycastAll(cam.transform.position, cam.transform.forward, reach.Value, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (Mine(h.collider))
                {
                    covered = true;
                    continue;
                }
                hit = h;
                return true;
            }
            return false;
        }

        private GameObject OwnedRoot(Transform t)
        {
            while (t != null)
            {
                if (ours.Contains(t.gameObject)) return t.gameObject;
                t = t.parent;
            }
            return null;
        }

        private GameObject Aimed()
        {
            Camera cam;
            if (!Ready(out cam)) return null;
            RaycastHit hit;
            if (!Aim(cam, out hit)) return null;
            return OwnedRoot(hit.collider.transform);
        }

        private GameObject Place(GameObject template, Prop prop, string label)
        {
            Camera cam;
            if (!Ready(out cam)) return null;
            GameObject go;
            try
            {
                go = prop != null ? Bare(prop) : template == clipboard ? UnityEngine.Object.Instantiate(template) : VisualCopy(template);
            }
            catch (Exception e)
            {
                Log.Warn("Could not spawn " + label + ": " + e);
                Toasts.Show("Could not spawn " + label, Toasts.Kind.Error);
                return null;
            }
            go.name = label;
            go.SetActive(true);
            RaycastHit hit;
            bool covered;
            var point = Aim(cam, out hit, out covered) ? hit.point : cam.transform.position + cam.transform.forward * Mathf.Min(12f, reach.Value);
            var pasted = prop == null && template == clipboard;
            var facing = Quaternion.Euler(0f, cam.transform.eulerAngles.y + (prop != null && prop.Group == "Ramps" ? 0f : 180f), 0f);
            var upright = pasted ? template.transform.rotation : prop != null ? Quaternion.Euler(prop.Turn) * prop.Model.transform.rotation : Quaternion.identity;
            go.transform.rotation = upright;
            var corners = Corners(go);
            go.transform.rotation = facing * upright;
            go.transform.position = point;
            var b = WorldBounds(go);
            var ahead = Flat(cam.transform.forward);
            var radius = new Vector2(b.extents.x, b.extents.z).magnitude;
            var target = point;
            if (covered && radius < 2f) target += Flat(cam.transform.right) * (radius + 1.5f);
            var gap = Vector3.Dot(Flat(target - Game.Position, false), ahead);
            if (gap < radius + 3f) target += ahead * (radius + 3f - gap);
            var stands = pasted ? clipboardStill : prop != null && (prop.Group == "Buildings" || prop.Group == "Ramps" || prop.Group == "Foliage") || Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > LooseLimit;
            Physicalize(go, physics.Value && !stands);
            if (stands) still.Add(go);
            else snow.Add(go.GetComponent<Rigidbody>(), corners);
            Settle(go, b, target, stands, hit.collider != null && Mathf.Abs(target.x - point.x) + Mathf.Abs(target.z - point.z) < 0.01f ? hit.point.y : float.NaN);
            spawned.Add(go);
            ours.Add(go);
            return go;
        }

        private static Vector3[] Corners(GameObject go)
        {
            var b = WorldBounds(go);
            var list = new Vector3[8];
            for (int i = 0; i < 8; i++)
                list[i] = go.transform.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
            return list;
        }

        private static Vector3 Flat(Vector3 v, bool unit = true)
        {
            v.y = 0f;
            return !unit ? v : v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        private static void Settle(GameObject go, Bounds b, Vector3 target, bool stands, float surface)
        {
            var from = go.transform.position;
            var low = float.MaxValue;
            var high = float.MinValue;
            for (int i = 0; i < 5; i++)
            {
                var x = i == 4 ? 0f : (i % 2 == 0 ? -0.8f : 0.8f) * b.extents.x;
                var z = i == 4 ? 0f : (i < 2 ? -0.8f : 0.8f) * b.extents.z;
                var at = new Vector2(target.x + b.center.x - from.x + x, target.z + b.center.z - from.z + z);
                Vector3 ground;
                if (!Game.GroundAt(at, out ground)) continue;
                var snow = Game.SnowTop(at.x, at.y);
                var top = float.IsNaN(snow) ? ground.y : Mathf.Max(ground.y, snow);
                low = Mathf.Min(low, top);
                high = stands ? Mathf.Max(high, top) : top;
            }
            if (low == float.MaxValue) low = high = target.y;
            var y = stands ? Mathf.Max(low, high - b.size.y * 0.3f) : high;
            if (!float.IsNaN(surface) && surface > high + 0.5f) y = surface + 0.02f;
            go.transform.position = new Vector3(target.x, y + from.y - b.min.y, target.z);
            var rb = go.GetComponent<Rigidbody>();
            rb.maxDepenetrationVelocity = 2f;
            rb.position = go.transform.position;
        }

        private void Spawn(Spawnable e)
        {
            if (e.Source == null)
            {
                Scan();
                Toasts.Show(e.Name + " is not on the map any more", Toasts.Kind.Error);
                return;
            }
            Place(e.Source, null, e.Name);
        }

        private void Spawn(Prop prop)
        {
            Camera cam;
            if (!Ready(out cam)) return;
            waiting = prop;
            PropCatalog.Load(prop, done =>
            {
                if (waiting != done) return;
                waiting = null;
                if (done.Model == null) Toasts.Show("The game could not load " + done.Name, Toasts.Kind.Error);
                else Place(null, done, done.Name);
            });
        }

        private void CreateByName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                ConCommands.Warn("ent_create needs a name, ent_list shows them");
                return;
            }
            var prop = PropCatalog.Find(name);
            if (prop != null)
            {
                Spawn(prop);
                return;
            }
            if (!scanned) Scan();
            var e = catalog.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) ?? catalog.FirstOrDefault(c => PropCatalog.Matches(c.Name, name));
            if (e == null) ConCommands.Warn("No prop matches " + name + ", ent_list shows them");
            else Spawn(e);
        }

        private void ListAll(string filter)
        {
            PropCatalog.Read();
            if (!scanned && Game.HasSled) Scan();
            var found = 0;
            foreach (var g in PropCatalog.Groups)
            {
                var names = PropCatalog.All.Where(p => p.Group == g && PropCatalog.Matches(p.Name + " " + g, filter)).Select(p => p.Name).ToArray();
                if (names.Length > 0) ConCommands.Print(g + ": " + string.Join(", ", names));
                found += names.Length;
            }
            var here = catalog.Where(e => PropCatalog.Matches(e.Name, filter)).Select(e => e.Name).ToArray();
            if (here.Length > 0) ConCommands.Print(OnMap + ": " + string.Join(", ", here));
            if (found + here.Length == 0) ConCommands.Print(string.IsNullOrEmpty(filter) ? "Load into a map first" : "No prop matches " + filter);
        }

        private void Remove(GameObject go)
        {
            if (go == null) return;
            if (held != null && held.gameObject == go) held = null;
            spawned.Remove(go);
            ours.Remove(go);
            still.Remove(go);
            UnityEngine.Object.Destroy(go);
        }

        private void RemoveAimed()
        {
            var go = Aimed();
            if (go == null)
            {
                Toasts.Show("Aim at something you spawned", Toasts.Kind.Error);
                return;
            }
            Remove(go);
            Toasts.Show("Removed " + go.name);
        }

        private void Undo()
        {
            Prune();
            if (spawned.Count == 0)
            {
                Toasts.Show("Nothing to undo");
                return;
            }
            var go = spawned[spawned.Count - 1];
            var name = go.name;
            Remove(go);
            Toasts.Show("Undone " + name);
        }

        private void CleanUp()
        {
            Drop(false);
            Prune();
            var n = spawned.Count;
            foreach (var go in spawned.ToList()) Remove(go);
            UnfreezeLoose();
            Toasts.Show(n == 0 ? "Nothing to clean up" : "Removed " + n + (n == 1 ? " prop" : " props"));
        }

        private void UnfreezeLoose()
        {
            foreach (var rb in frozenLoose)
                if (rb != null) rb.isKinematic = false;
            frozenLoose.Clear();
        }

        private void CopyAimed()
        {
            var go = Aimed();
            if (go == null)
            {
                Toasts.Show("Aim at something you spawned", Toasts.Kind.Error);
                return;
            }
            if (clipboard != null) UnityEngine.Object.Destroy(clipboard);
            clipboard = UnityEngine.Object.Instantiate(go);
            clipboard.SetActive(false);
            var cam = Camera.main;
            var yaw = cam != null ? cam.transform.eulerAngles.y : 0f;
            clipboard.transform.rotation = Quaternion.Inverse(Quaternion.Euler(0f, yaw + 180f, 0f)) * go.transform.rotation;
            clipboardName = go.name;
            clipboardStill = still.Contains(go);
            UnityEngine.Object.DontDestroyOnLoad(clipboard);
            Toasts.Show("Copied " + clipboardName);
        }

        private void Paste()
        {
            if (clipboard == null)
            {
                Toasts.Show("Copy a prop first", Toasts.Kind.Error);
                return;
            }
            var go = Place(clipboard, null, clipboardName);
            if (go != null) Toasts.Show("Pasted " + clipboardName);
        }

        private void Grab()
        {
            Camera cam;
            cam = Camera.main;
            if (cam == null || !Game.HasSled) return;
            RaycastHit hit;
            if (!Aim(cam, out hit)) return;
            var owned = OwnedRoot(hit.collider.transform);
            Rigidbody rb = owned != null ? owned.GetComponent<Rigidbody>() : hit.rigidbody;
            if (rb == null) return;
            if (owned == null)
            {
                if (!grabLoose.Value) return;
                if (rb.isKinematic && !frozenLoose.Contains(rb)) return;
                if (Game.Bodies.Contains(rb)) return;
                foreach (var p in Game.Players)
                    if (p.Body != null && rb.transform.root == p.Body.transform.root) return;
            }
            held = rb;
            heldIsOurs = owned != null;
            heldDistance = hit.distance;
            heldOffset = rb.transform.InverseTransformPoint(hit.point);
            heldRotation = Quaternion.Inverse(Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f)) * rb.rotation;
            heldWasKinematic = rb.isKinematic;
            heldWasGravity = rb.useGravity;
            frozenLoose.Remove(rb);
            if (owned != null && still.Contains(owned)) return;
            rb.isKinematic = false;
            rb.useGravity = false;
            rb.WakeUp();
        }

        private void Drop(bool freeze)
        {
            if (held == null) return;
            var rb = held;
            held = null;
            if (heldIsOurs && still.Contains(rb.gameObject)) return;
            rb.useGravity = heldWasGravity;
            if (freeze)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                if (!heldIsOurs) frozenLoose.Add(rb);
                Toasts.Show("Frozen");
                return;
            }
            if (heldWasKinematic && heldIsOurs && !physics.Value)
            {
                rb.isKinematic = true;
                return;
            }
            rb.linearVelocity *= throwPower.Value;
        }

        public override void OnUpdate()
        {
            if (held == null && spawned.Count == 0 && !Keys.Held(grabKey.Value) && !Keys.Pressed(undoKey.Value) && !Keys.Pressed(removeKey.Value)) return;
            if (Menu.InputTaken || !Game.HasSled)
            {
                Drop(false);
                return;
            }
            if (held != null)
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    var wheel = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(wheel) > 0.01f) heldDistance = Mathf.Clamp(heldDistance + Mathf.Sign(wheel) * Mathf.Max(0.5f, heldDistance * 0.1f), 1.5f, reach.Value);
                    if (mouse.rightButton.wasPressedThisFrame)
                    {
                        Drop(true);
                        return;
                    }
                }
                if (!Keys.Held(grabKey.Value)) Drop(false);
            }
            else if (Keys.Pressed(grabKey.Value)) Grab();
            if (Keys.Pressed(removeKey.Value) && spawned.Count > 0) RemoveAimed();
            if (Keys.Pressed(undoKey.Value) && spawned.Count > 0) Undo();
        }

        public override void OnFixedUpdate()
        {
            snow.Step(Time.fixedDeltaTime);
            if (held == null) return;
            var cam = Camera.main;
            if (cam == null || (held.isKinematic && !still.Contains(held.gameObject)))
            {
                held = null;
                return;
            }
            var yaw = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
            var wantRot = yaw * heldRotation;
            var target = cam.transform.position + cam.transform.forward * heldDistance;
            var grip = held.position + wantRot * Vector3.Scale(heldOffset, held.transform.lossyScale);
            if (held.isKinematic)
            {
                held.MovePosition(held.position + (target - grip) * 0.35f);
                held.MoveRotation(Quaternion.Slerp(held.rotation, wantRot, 0.35f));
                return;
            }
            var v = (target - grip) / Time.fixedDeltaTime * 0.35f;
            held.linearVelocity = Vector3.ClampMagnitude(v, 120f);
            var delta = wantRot * Quaternion.Inverse(held.rotation);
            float angle;
            Vector3 axis;
            delta.ToAngleAxis(out angle, out axis);
            if (angle > 180f) angle -= 360f;
            held.angularVelocity = Mathf.Abs(angle) > 0.1f && !float.IsNaN(axis.x) ? axis * (angle * Mathf.Deg2Rad / Time.fixedDeltaTime * 0.35f) : Vector3.zero;
        }

        private static string Bind(Pref<Key> k)
        {
            return k.Value == Key.None ? "unbound" : Keys.Name(k.Value);
        }

        public override void OnMenu(Page p)
        {
            Prune();
            p.Section("Props", spawned.Count > 0 ? spawned.Count + " out" : null);
            if (!Game.HasSled) p.Note("Load into a map to spawn props.");
            var act = p.Buttons("Undo", "Clean up");
            if (act == 0) Undo();
            else if (act == 1) CleanUp();
            p.Toggle(physics);
            query = p.TextField("Search", query, "rock, ramp, truck").Trim();
            var listed = PropCatalog.Read();
            if (!scanned && Game.HasSled && !p.Searching) Scan();
            if (groups.Length != PropCatalog.Groups.Count + 1) groups = PropCatalog.Groups.Concat(new[] { OnMap }).ToArray();
            if (Array.IndexOf(groups, group.Value) < 0 && listed) group.Value = groups[0];
            if (query.Length == 0) group.Value = p.Choice("Group", group.Value, groups);
            var shown = PropCatalog.All.Where(e => query.Length == 0 ? e.Group == group.Value : PropCatalog.Matches(e.Name + " " + e.Group, query)).ToList();
            var tile = p.Tiles(3, shown.Count, i => shown[i].Name, i => shown[i].Photo, i => shown[i].Loading);
            if (tile >= 0) Spawn(shown[tile]);
            var here = query.Length > 0 || group.Value == OnMap ? catalog.Where(e => PropCatalog.Matches(e.Name, query)).ToList() : new List<Spawnable>();
            foreach (var e in here)
                if (p.Item(e.Name, null, "Spawn") == 0) Spawn(e);
            if (query.Length > 0 && shown.Count + here.Count == 0) p.Note("No prop matches " + query + ".");
            if (query.Length == 0 && group.Value == OnMap && scanned && here.Count == 0) p.Note("Nothing here can be copied.");

            p.Section("Physgun");
            p.Note("Hold " + Bind(grabKey) + " on a prop to carry it. Scroll pulls it closer or pushes it away, right click freezes it in place, letting go throws it. Only you see your props.");
            var c = GameBinds.Conflict(grabKey.Value);
            if (c != null) p.Note("Physgun key: " + c + ". Pick another one in Setup, Keys and buttons.", true);
            p.Keybind(grabKey);
            p.Keybind(removeKey);
            p.Keybind(undoKey);
            p.Toggle(grabLoose);
            p.Slider(reach, " m");
            p.Slider(throwPower, "x");

            p.Section("Duplicator", clipboard != null ? clipboardName : null);
            var dup = p.Buttons("Copy aimed prop", "Paste");
            if (dup == 0) CopyAimed();
            else if (dup == 1) Paste();
            if (frozenLoose.Count > 0 && p.Button("Unfreeze " + frozenLoose.Count + " game objects")) UnfreezeLoose();
        }
    }
}
