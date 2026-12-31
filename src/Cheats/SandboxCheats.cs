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

        private sealed class Spawnable
        {
            public string Name;
            public GameObject Source;
            public int Count;
            public bool Prefab;
        }

        private Pref<bool> physics, grabLoose;
        private Pref<float> reach, throwPower;
        private Pref<Key> grabKey, removeKey, undoKey;

        private readonly List<Spawnable> catalog = new List<Spawnable>();
        private readonly List<GameObject> spawned = new List<GameObject>();
        private readonly HashSet<GameObject> ours = new HashSet<GameObject>();
        private readonly List<Rigidbody> frozenLoose = new List<Rigidbody>();
        private string query = "";
        private bool scanned;
        private GameObject clipboard;
        private string clipboardName;

        private Rigidbody held;
        private float heldDistance;
        private Vector3 heldOffset;
        private Quaternion heldRotation;
        private bool heldWasKinematic, heldWasGravity, heldIsOurs;

        public override void OnLoad()
        {
            physics = Prefs.Toggle("physics", true, "Physics on spawned props", "Off spawns them frozen in place");
            grabLoose = Prefs.Toggle("grab_loose", true, "Physgun grabs loose game objects", "Anything with its own rigidbody that is not a sled");
            reach = Prefs.Slider("reach", 60f, 10f, 300f, "Reach", "0", "How far the spawn and physgun rays go");
            throwPower = Prefs.Slider("throw", 1f, 0f, 4f, "Throw strength", "0.0", "Multiplies the speed a prop keeps when you let go");
            grabKey = Prefs.Keybind("key_grab", Key.F4, "Physgun (hold)");
            removeKey = Prefs.Keybind("key_remove", Key.Delete, "Remove prop under crosshair");
            undoKey = Prefs.Keybind("key_undo", Key.Backspace, "Undo last spawn");

            ConCommands.Add("ent_create", "ent_create <name>: spawn the first prop whose name matches", a => CreateByName(string.Join(" ", a).Trim()));
            ConCommands.Add("ent_remove", "Remove the spawned prop under the crosshair", a => RemoveAimed());
            ConCommands.Add("ent_remove_all", "Remove every prop you spawned", a => CleanUp());
            ConCommands.Add("undo", "Remove the last prop you spawned", a => Undo());
            ConCommands.Add("ent_list", "ent_list [filter]: lists spawnable props in the console", a => ListAll(string.Join(" ", a).Trim()));
        }

        public override void OnDisable()
        {
            Drop(false);
            held = null;
            foreach (var go in spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            spawned.Clear();
            ours.Clear();
            UnfreezeLoose();
        }

        public override void OnSceneLoaded(string scene, int index)
        {
            Drop(false);
            held = null;
            scanned = false;
            catalog.Clear();
            Prune();
            UnfreezeLoose();
        }

        private void Prune()
        {
            spawned.RemoveAll(g => g == null);
            ours.RemoveWhere(g => g == null);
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

        private void Scan()
        {
            scanned = true;
            catalog.Clear();
            GameObject[] all;
            try
            {
                all = Resources.FindObjectsOfTypeAll<GameObject>();
            }
            catch
            {
                return;
            }
            var skip = Excluded();
            var byName = new Dictionary<string, Spawnable>(StringComparer.OrdinalIgnoreCase);
            foreach (var go in all)
            {
                try
                {
                    if (go == null || ours.Contains(go) || go == clipboard) continue;
                    if ((go.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave) continue;
                    var prefab = !go.scene.IsValid();
                    if (prefab)
                    {
                        if (go.transform.parent != null) continue;
                    }
                    else
                    {
                        if (!go.activeInHierarchy) continue;
                        if (skip.Contains(go.transform.root)) continue;
                        if (ours.Contains(go.transform.root.gameObject)) continue;
                        var lod = go.GetComponent<LODGroup>() != null;
                        var mesh = go.GetComponent<MeshFilter>() != null && go.GetComponentInParent<LODGroup>() == null;
                        if (!lod && !mesh) continue;
                        if (go.GetComponent<Terrain>() != null) continue;
                        Spawnable seen;
                        if (byName.TryGetValue(Clean(go.name), out seen))
                        {
                            seen.Count++;
                            continue;
                        }
                    }
                    if (go.GetComponentInChildren<Camera>(true) != null || go.GetComponentInChildren<Canvas>(true) != null) continue;
                    if (!HasMesh(go)) continue;
                    if (!prefab && !Sized(go)) continue;
                    var name = Clean(go.name);
                    if (name.Length < 2) continue;
                    Spawnable e;
                    if (!byName.TryGetValue(name, out e))
                    {
                        e = new Spawnable { Name = name, Source = go, Prefab = prefab };
                        byName[name] = e;
                    }
                    else if (prefab && !e.Prefab)
                    {
                        e.Source = go;
                        e.Prefab = true;
                    }
                    e.Count++;
                }
                catch
                {
                }
            }
            catalog.AddRange(byName.Values.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase));
            Log.Info("Sandbox found " + catalog.Count + " spawnable props");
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

        private void Physicalize(GameObject go, bool simulate)
        {
            if (go.GetComponentInChildren<Collider>() == null)
            {
                foreach (var f in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (f.sharedMesh == null) continue;
                    if (f.sharedMesh.isReadable)
                    {
                        var mc = f.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = f.sharedMesh;
                        mc.convex = true;
                    }
                    else
                    {
                        var bc = f.gameObject.AddComponent<BoxCollider>();
                        bc.center = f.sharedMesh.bounds.center;
                        bc.size = f.sharedMesh.bounds.size;
                    }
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
            hit = new RaycastHit();
            RaycastHit[] hits;
            try
            {
                hits = Physics.RaycastAll(cam.transform.position, cam.transform.forward, reach.Value, ~0, QueryTriggerInteraction.Ignore);
            }
            catch
            {
                return false;
            }
            if (hits == null || hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (Mine(h.collider)) continue;
                hit = h;
                return true;
            }
            return false;
        }

        private GameObject OwnedRoot(Collider c)
        {
            if (c == null) return null;
            var t = c.transform;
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
            return OwnedRoot(hit.collider);
        }

        private GameObject Place(GameObject template, string label)
        {
            Camera cam;
            if (!Ready(out cam)) return null;
            GameObject go;
            try
            {
                go = ours.Contains(template) || template == clipboard ? UnityEngine.Object.Instantiate(template) : VisualCopy(template);
            }
            catch (Exception e)
            {
                Log.Warn("Spawn failed for " + label + ": " + e.Message);
                Toasts.Show("Could not spawn " + label, Toasts.Kind.Error);
                return null;
            }
            go.name = label;
            go.SetActive(true);
            RaycastHit hit;
            var point = Aim(cam, out hit) ? hit.point : cam.transform.position + cam.transform.forward * Mathf.Min(12f, reach.Value);
            var yaw = cam.transform.eulerAngles.y + 180f;
            go.transform.position = point;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * (template == clipboard ? template.transform.rotation : Quaternion.identity);
            Vector3 ground;
            if (Game.GroundAt(new Vector2(point.x, point.z), out ground) && ground.y > point.y - 50f && ground.y < point.y + 50f) point.y = Mathf.Max(point.y, ground.y);
            go.transform.position = point;
            var b = WorldBounds(go);
            go.transform.position += Vector3.up * (point.y - b.min.y + 0.02f);
            var back = cam.transform.position - go.transform.position;
            back.y = 0f;
            if (back.sqrMagnitude > 0.01f && b.extents.magnitude * 2f > back.magnitude) go.transform.position -= back.normalized * (b.extents.magnitude - back.magnitude * 0.5f);
            Physicalize(go, physics.Value);
            spawned.Add(go);
            ours.Add(go);
            return go;
        }

        private void Spawn(Spawnable e)
        {
            if (e == null || e.Source == null)
            {
                Toasts.Show("That prop is gone, rescan", Toasts.Kind.Error);
                return;
            }
            if (Place(e.Source, e.Name) != null) Toasts.Show("Spawned " + e.Name);
        }

        private void CreateByName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                Toasts.Show("ent_create needs a name", Toasts.Kind.Error);
                return;
            }
            if (!scanned) Scan();
            var e = catalog.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? catalog.FirstOrDefault(c => c.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
            if (e == null)
            {
                Toasts.Show("No prop matches " + name, Toasts.Kind.Error);
                return;
            }
            Spawn(e);
        }

        private void ListAll(string filter)
        {
            if (!scanned) Scan();
            var list = Filtered(filter).Select(e => e.Name).ToList();
            if (list.Count == 0) ConCommands.Print(catalog.Count == 0 ? "Nothing spawnable found. Load into a map first" : "No prop matches " + filter);
            else ConCommands.Print(list.Count + " props: " + string.Join(", ", list.ToArray()));
        }

        private void Remove(GameObject go)
        {
            if (go == null) return;
            if (held != null && held.gameObject == go) held = null;
            spawned.Remove(go);
            ours.Remove(go);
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
            var go = Place(clipboard, clipboardName);
            if (go != null) Toasts.Show("Pasted " + clipboardName);
        }

        private void Grab()
        {
            Camera cam;
            cam = Camera.main;
            if (cam == null || !Game.HasSled) return;
            RaycastHit hit;
            if (!Aim(cam, out hit)) return;
            var owned = OwnedRoot(hit.collider);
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
            rb.isKinematic = false;
            rb.useGravity = false;
            rb.WakeUp();
        }

        private void Drop(bool freeze)
        {
            if (held == null) return;
            var rb = held;
            held = null;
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
            if (held == null) return;
            var cam = Camera.main;
            if (cam == null || held.isKinematic)
            {
                held = null;
                return;
            }
            var yaw = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
            var wantRot = yaw * heldRotation;
            var target = cam.transform.position + cam.transform.forward * heldDistance;
            var grip = held.position + wantRot * Vector3.Scale(heldOffset, held.transform.lossyScale);
            var v = (target - grip) / Time.fixedDeltaTime * 0.35f;
            held.linearVelocity = Vector3.ClampMagnitude(v, 120f);
            var delta = wantRot * Quaternion.Inverse(held.rotation);
            float angle;
            Vector3 axis;
            delta.ToAngleAxis(out angle, out axis);
            if (angle > 180f) angle -= 360f;
            held.angularVelocity = Mathf.Abs(angle) > 0.1f && !float.IsNaN(axis.x) ? axis * (angle * Mathf.Deg2Rad / Time.fixedDeltaTime * 0.35f) : Vector3.zero;
        }

        private IEnumerable<Spawnable> Filtered(string filter)
        {
            if (string.IsNullOrEmpty(filter)) return catalog;
            var words = filter.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return catalog.Where(e => words.All(w => e.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static string Bind(Pref<Key> k)
        {
            return k.Value == Key.None ? "unbound" : Keys.Name(k.Value);
        }

        public override void OnMenu(Page p)
        {
            Prune();
            p.Note("Spawned props, the physgun and frozen objects only exist on your screen. Other riders do not see them, and a map change clears them.");

            p.Section("Spawn", scanned ? catalog.Count + " props found" : null);
            if (!scanned && Game.HasSled && !p.Searching) Scan();
            if (!Game.HasSled)
            {
                p.Note("Load into a map and the props from it show up here.");
            }
            query = p.TextField("Search", query, "rock, tree, cabin, sign");
            p.Toggle(physics);
            var act = p.Buttons("Rescan", "Undo", "Clean up");
            if (act == 0) { Scan(); Toasts.Show(catalog.Count + " props found"); }
            else if (act == 1) Undo();
            else if (act == 2) CleanUp();
            var list = Filtered(query).ToList();
            var shown = 0;
            foreach (var e in list)
            {
                if (shown >= 60) break;
                shown++;
                var sub = e.Prefab ? "Loaded prefab" : e.Count == 1 ? "1 in this map" : e.Count + " in this map";
                if (p.Item(e.Name, sub, "Spawn") == 0) Spawn(e);
            }
            if (list.Count > shown) p.Note((list.Count - shown) + " more, narrow the search.");
            if (scanned && list.Count == 0) p.Note(catalog.Count == 0 ? "Nothing spawnable found yet. Rescan once the map has loaded." : "Nothing matches that search.");

            p.Section("Tools", spawned.Count > 0 ? spawned.Count + " out" : null);
            p.Note("Hold " + Bind(grabKey) + " on a prop to carry it. Scroll pulls it closer or pushes it away, right click freezes it in place, letting go throws it. Works on your props and loose game objects, never on sleds.");
            var c = GameBinds.Conflict(grabKey.Value);
            if (c != null) p.Note("Physgun key: " + c + ". Pick another key below.", true);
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
