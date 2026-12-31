using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    internal sealed class DevTools : SleddersMod
    {
        public override string MenuTitle { get { return "Developer"; } }
        public override int MenuOrder { get { return 40; } }

        private Pref<bool> showPos, netGraph, colliders, triggers, outlinePick;
        private Pref<float> radius, cap;
        private Pref<Key> pickKey;
        private GameObject picked;
        private string rootFilter = "";
        private readonly Collider[] hits = new Collider[512];
        private readonly List<GameObject> roots = new List<GameObject>();
        private readonly List<GameObject> rootScratch = new List<GameObject>();
        private int rootsFrame = -1;
        private Material lineMat;
        private bool matTried;
        private float fpsTimer, fps, frameMs;
        private int fpsFrames;
        private readonly string[] posLines = new string[4];
        private readonly string[] netLines = new string[3];
        private int netCount;
        private bool hasPos;
        private float posAt = -10f, netAt = -10f;
        private object pinged;
        private GameObject boundsFor;
        private Bounds pickBounds;
        private float boundsAt;
        private GameObject confirmDestroy;
        private float confirmUntil;

        public override void OnLoad()
        {
            showPos = Prefs.Toggle("cl_showpos", false, "Show position", "Position, angles and speed in the top left, like cl_showpos");
            netGraph = Prefs.Toggle("net_graph", false, "Frame stats", "Frame rate, frame time and rider count in the bottom right, plus your ping when online");
            pickKey = Prefs.Keybind("key_pick", Key.None, "Pick under crosshair", "Selects the object in the middle of the screen");
            outlinePick = Prefs.Toggle("outline_pick", false, "Outline the picked object", "Draws a white box around it");
            colliders = Prefs.Toggle("show_colliders", false, "Show colliders", "Bounding boxes of colliders around you, solid ones in green");
            triggers = Prefs.Toggle("show_triggers", false, "Include triggers", "Trigger volumes in yellow");
            radius = Prefs.Slider("collider_radius", 40f, 5f, 200f, "Collider radius", "0");
            cap = Prefs.Slider("collider_cap", 128f, 16f, 512f, "Most boxes drawn", "0");
            ConCommands.Add("ent_text", "Print the object under the crosshair", a => EntText());
            ConCommands.Add("ent_fire", "ent_fire <name> <enable|disable|destroy>", EntFire);
            ConCommands.Add("report_entities", "Count loaded components by type", a => ReportEntities());
        }

        public override void OnDisable()
        {
            ReleasePing();
        }

        public override void OnUpdate()
        {
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.5f)
            {
                fps = fpsFrames / fpsTimer;
                frameMs = fpsTimer * 1000f / fpsFrames;
                fpsFrames = 0;
                fpsTimer = 0f;
                SyncPing();
            }
            if (!Menu.InputTaken && Keys.Pressed(pickKey.Value)) DoPick();
        }

        private void SyncPing()
        {
            var want = netGraph.Value && ServerNet.InSession ? ServerNet.Client : null;
            if (ReferenceEquals(want, pinged)) return;
            ReleasePing();
            if (want == null) return;
            ServerNet.PingUsers(want, 1);
            pinged = want;
        }

        private void ReleasePing()
        {
            if (pinged != null) ServerNet.PingUsers(pinged, -1);
            pinged = null;
        }

        private void DoPick()
        {
            picked = Pick();
            if (picked != null) Toasts.Show("Picked " + picked.name);
            else Toasts.Show("Nothing under the crosshair", Toasts.Kind.Error);
        }

        private static GameObject Pick()
        {
            var cam = Camera.main;
            if (cam == null) return null;
            var all = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), 5000f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(all, (x, y) => x.distance.CompareTo(y.distance));
            var sled = Game.Sled;
            var bodies = Game.Bodies;
            foreach (var h in all)
            {
                if (h.collider == null) continue;
                if (sled != null && h.collider.transform.IsChildOf(sled.transform)) continue;
                if (h.rigidbody != null && bodies.Contains(h.rigidbody)) continue;
                return h.collider.gameObject;
            }
            return null;
        }

        public override void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || RideCheats.PhotoOpen) return;
            if (colliders.Value || (outlinePick.Value && picked != null)) DrawBoxes();
            if (showPos.Value) DrawShowPos();
            if (netGraph.Value) DrawNetGraph();
        }

        private static void Shadowed(Rect r, string text, Anchor anchor)
        {
            Draw.Text(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, 14, new Color(0f, 0f, 0f, 0.85f), anchor);
            Draw.Text(r, text, 14, Theme.Text, anchor);
        }

        private void DrawShowPos()
        {
            var now = Time.unscaledTime;
            if (now - posAt >= 0.1f)
            {
                posAt = now;
                hasPos = FillPos();
            }
            if (!hasPos) return;
            var lh = Draw.S(18);
            var w = Draw.S(360);
            for (int i = 0; i < posLines.Length; i++)
                Shadowed(new Rect(Draw.S(12), Draw.S(10) + lh * i, w, lh), posLines[i], Anchor.Left);
        }

        private bool FillPos()
        {
            Vector3 pos;
            Quaternion rot;
            float speed = 0f;
            string name;
            if (Game.HasSled)
            {
                pos = Game.Position;
                rot = Game.Rotation;
                var b = Game.Body;
                if (b != null) speed = b.linearVelocity.magnitude;
                name = Game.SledName;
            }
            else
            {
                var cam = Camera.main;
                if (cam == null) return false;
                pos = cam.transform.position;
                rot = cam.transform.rotation;
                name = "camera";
            }
            var e = rot.eulerAngles;
            var fwd = rot * Vector3.forward;
            posLines[0] = "name: " + name;
            posLines[1] = "pos: " + pos.x.ToString("0.00") + " " + pos.y.ToString("0.00") + " " + pos.z.ToString("0.00");
            posLines[2] = "ang: " + e.x.ToString("0") + " " + e.y.ToString("0") + " " + e.z.ToString("0") + " (" + Game.Heading(Vector3.zero, fwd) + ")";
            posLines[3] = "vel: " + (speed * 3.6f).ToString("0") + " km/h";
            return true;
        }

        private void DrawNetGraph()
        {
            var now = Time.unscaledTime;
            if (now - netAt >= 0.25f)
            {
                netAt = now;
                var online = ServerNet.InSession;
                var table = online ? ServerNet.Table : null;
                var riders = table != null ? table.Count + 1 : Game.HasSled ? 1 : 0;
                netLines[0] = "fps: " + fps.ToString("0") + "  " + frameMs.ToString("0.0") + " ms";
                netLines[1] = "riders: " + riders;
                netCount = 2;
                if (online)
                {
                    var ping = ServerNet.Ping;
                    netLines[netCount++] = "ping: " + (ping == null ? "measuring" : ping + " ms");
                }
            }
            var lh = Draw.S(18);
            var w = Draw.S(260);
            var x = Screen.width - w - Draw.S(14);
            var y0 = Screen.height - Draw.S(14) - lh * netCount;
            for (int i = 0; i < netCount; i++)
                Shadowed(new Rect(x, y0 + lh * i, w, lh), netLines[i], Anchor.Right);
        }

        private bool EnsureMat()
        {
            if (lineMat != null) return true;
            if (matTried) return false;
            matTried = true;
            foreach (var n in new[] { "Hidden/Internal-Colored", "Sprites/Default", "UI/Default" })
            {
                var s = Shader.Find(n);
                if (s == null) continue;
                lineMat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                if (lineMat.HasProperty("_ZTest")) lineMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                if (lineMat.HasProperty("_Cull")) lineMat.SetInt("_Cull", 0);
                if (lineMat.HasProperty("_ZWrite")) lineMat.SetInt("_ZWrite", 0);
                return true;
            }
            global::MoreSledders.Log.Warn("Dev", "No line shader found, collider boxes are off");
            return false;
        }

        private void DrawBoxes()
        {
            var cam = Camera.main;
            if (cam == null || !EnsureMat()) return;
            GL.PushMatrix();
            lineMat.SetPass(0);
            GL.LoadPixelMatrix();
            GL.Begin(GL.LINES);
            if (colliders.Value)
            {
                var center = Game.HasSled ? Game.Position : cam.transform.position;
                var q = triggers.Value ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore;
                var n = Physics.OverlapSphereNonAlloc(center, radius.Value, hits, ~0, q);
                var limit = Mathf.Min(n, (int)cap.Value);
                for (int i = 0; i < limit; i++)
                {
                    var c = hits[i];
                    if (c == null) continue;
                    Box(cam, c.bounds, c.isTrigger ? Theme.Warn : Theme.Good);
                }
            }
            if (outlinePick.Value && picked != null)
            {
                var now = Time.unscaledTime;
                if (!ReferenceEquals(boundsFor, picked) || now - boundsAt >= 0.25f)
                {
                    boundsFor = picked;
                    boundsAt = now;
                    pickBounds = BoundsOf(picked);
                }
                Box(cam, pickBounds, Color.white);
            }
            GL.End();
            GL.PopMatrix();
        }

        private static readonly Vector3[] corner = new Vector3[8];
        private static readonly int[] edges = { 0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7 };

        private static void Box(Camera cam, Bounds b, Color color)
        {
            var mn = b.min;
            var mx = b.max;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i & 1) == 0 ? mn.x : mx.x, (i & 2) == 0 ? mn.y : mx.y, (i & 4) == 0 ? mn.z : mx.z);
                var v = cam.WorldToViewportPoint(p);
                if (v.z < 0.05f) return;
                corner[i] = new Vector3(v.x * Screen.width, v.y * Screen.height, 0f);
            }
            GL.Color(color);
            for (int i = 0; i < edges.Length; i += 2)
            {
                GL.Vertex(corner[edges[i]]);
                GL.Vertex(corner[edges[i + 1]]);
            }
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var bounds = new Bounds(go.transform.position, Vector3.one);
            var found = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!found) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                found = true;
            }
            if (found) return bounds;
            foreach (var c in go.GetComponentsInChildren<Collider>())
            {
                if (!found) bounds = c.bounds;
                else bounds.Encapsulate(c.bounds);
                found = true;
            }
            return bounds;
        }

        public override void OnMenu(Page p)
        {
            p.Section("Overlays");
            p.Toggle(showPos);
            p.Toggle(netGraph);

            Inspector(p);
            SceneList(p);

            p.Section("Colliders", "Only drawn on your screen");
            p.Toggle(colliders);
            p.Toggle(triggers);
            p.Slider(radius, " m");
            p.Slider(cap);
            if (matTried && lineMat == null) p.Note("No line shader was found in this build, so boxes cannot be drawn.", true);

            p.Section("Physics");
            p.Note("Gravity for your sled is in the Sled tab. Game speed is in the World tab.");

            p.Section("Console commands");
            p.Note("ent_text prints the object under the crosshair. ent_fire <name> <enable|disable|destroy> acts on the first object with that name. report_entities counts loaded components by type.");
        }

        private void Inspector(Page p)
        {
            p.Section("Entity inspector", "Pick with the crosshair or choose a scene object");
            p.Keybind(pickKey);
            if (p.Button("Pick under crosshair")) DoPick();
            p.Toggle(outlinePick);
            if (picked == null)
            {
                p.Note("Nothing picked.");
                return;
            }
            var go = picked;
            var t = go.transform;
            p.Stat("Name", go.name);
            p.Stat("Path", PathOf(t));
            p.Stat("Scene", go.scene.name);
            p.Stat("Position", Vec(t.position));
            if (Game.HasSled) p.Stat("Distance", Game.Distance(Vector3.Distance(Game.Position, t.position)));
            p.Stat("Layer", go.layer + " " + LayerMask.LayerToName(go.layer));
            p.Stat("Tag", go.tag);
            p.Stat("Children", t.childCount.ToString());
            var active = p.Toggle("Active", go.activeSelf, "Turns the whole object on or off");
            if (active != go.activeSelf) go.SetActive(active);
            p.Note("Everything here only changes your game. Other riders still see the object as it was.");
            if (t.parent != null && p.Button("Select parent", ButtonKind.Normal, t.parent.name)) picked = t.parent.gameObject;
            if (p.Button("Teleport next to it")) TeleportNear(t.position, go.name);
            var armed = ReferenceEquals(confirmDestroy, go) && Time.unscaledTime < confirmUntil;
            var lasting = go.scene.name == "DontDestroyOnLoad";
            if (p.Button(armed ? "Press again to destroy" : "Destroy", ButtonKind.Danger, lasting ? "Gone from your game until you restart it" : "Gone from your game until this scene loads again"))
            {
                if (!armed)
                {
                    confirmDestroy = go;
                    confirmUntil = Time.unscaledTime + 3f;
                }
                else
                {
                    confirmDestroy = null;
                    UnityEngine.Object.Destroy(go);
                    picked = t.parent != null ? t.parent.gameObject : null;
                    Toasts.Show("Destroyed " + go.name);
                    return;
                }
            }

            p.Section("Components", go.name);
            var seen = new Dictionary<string, int>();
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null)
                {
                    p.Stat("Missing script", "");
                    continue;
                }
                if (c is Transform) continue;
                var name = c.GetType().Name;
                int n;
                seen.TryGetValue(name, out n);
                seen[name] = n + 1;
                var label = n > 0 ? name + " " + (n + 1) : name;
                var b = c as Behaviour;
                var r = c as Renderer;
                var col = c as Collider;
                if (b != null)
                {
                    var v = p.Toggle(label, b.enabled);
                    if (v != b.enabled) b.enabled = v;
                }
                else if (r != null)
                {
                    var v = p.Toggle(label, r.enabled);
                    if (v != r.enabled) r.enabled = v;
                }
                else if (col != null)
                {
                    var v = p.Toggle(label, col.enabled);
                    if (v != col.enabled) col.enabled = v;
                }
                else p.Stat(label, "");
            }
            if (t.childCount > 0)
            {
                p.Section("Children", t.childCount + " under " + go.name);
                var shown = Mathf.Min(t.childCount, 20);
                for (int i = 0; i < shown; i++)
                {
                    var ch = t.GetChild(i);
                    if (p.Item(ch.name, (ch.gameObject.activeSelf ? "" : "inactive, ") + ch.childCount + " children", "Select") == 0) picked = ch.gameObject;
                }
                if (t.childCount > shown) p.Note((t.childCount - shown) + " more not listed.");
            }
        }

        private void SceneList(Page p)
        {
            p.Section("Scene objects", "Root objects of every loaded scene");
            rootFilter = p.TextField("Filter", rootFilter, "name");
            if (rootsFrame != Time.frameCount)
            {
                rootsFrame = Time.frameCount;
                roots.Clear();
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (!s.isLoaded) continue;
                    rootScratch.Clear();
                    s.GetRootGameObjects(rootScratch);
                    roots.AddRange(rootScratch);
                }
            }
            int shown = 0, matched = 0;
            foreach (var go in roots)
            {
                if (go == null) continue;
                if (rootFilter.Length > 0 && go.name.IndexOf(rootFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                matched++;
                if (shown >= 40) continue;
                shown++;
                var sub = go.scene.name + ", " + (go.activeSelf ? "" : "inactive, ") + go.transform.childCount + " children";
                if (p.Item(go.name, sub, "Select") == 0) picked = go;
            }
            if (matched > shown) p.Note((matched - shown) + " more. Narrow the filter.");
        }

        private static void TeleportNear(Vector3 target, string label)
        {
            var from = Game.Position;
            var away = from - target;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.back;
            var spot = target + away * 5f;
            var face = target - spot;
            face.y = 0f;
            Game.TeleportTo(spot, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Game.Rotation, label);
        }

        private static string Vec(Vector3 v)
        {
            return v.x.ToString("0.0") + " " + v.y.ToString("0.0") + " " + v.z.ToString("0.0");
        }

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (var c = t; c != null && parts.Count < 6; c = c.parent) parts.Add(c.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        private static string Describe(GameObject go)
        {
            var sb = new StringBuilder();
            sb.Append(PathOf(go.transform)).Append(" at ").Append(Vec(go.transform.position));
            sb.Append(", layer ").Append(LayerMask.LayerToName(go.layer)).Append(", tag ").Append(go.tag);
            sb.Append(go.activeInHierarchy ? ", active" : ", inactive");
            sb.Append(", components: ");
            sb.Append(string.Join(" ", go.GetComponents<Component>().Select(c => c == null ? "(missing)" : c.GetType().Name).ToArray()));
            return sb.ToString();
        }

        private void EntText()
        {
            var go = Pick();
            if (go == null)
            {
                global::MoreSledders.Log.Info("Dev", "ent_text: nothing under the crosshair");
                return;
            }
            picked = go;
            global::MoreSledders.Log.Info("Dev", Describe(go));
        }

        private static GameObject Find(string name)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!s.isLoaded) continue;
                foreach (var root in s.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase)) return t.gameObject;
            }
            return null;
        }

        private void EntFire(string[] a)
        {
            if (a.Length < 2)
            {
                global::MoreSledders.Log.Info("Dev", "usage: ent_fire <name> <enable|disable|destroy>");
                return;
            }
            var action = a[a.Length - 1].ToLowerInvariant();
            var name = string.Join(" ", a.Take(a.Length - 1).ToArray());
            var go = Find(name);
            if (go == null)
            {
                global::MoreSledders.Log.Info("Dev", "ent_fire: no object named " + name);
                return;
            }
            switch (action)
            {
                case "enable":
                    go.SetActive(true);
                    break;
                case "disable":
                    go.SetActive(false);
                    break;
                case "destroy":
                    if (picked == go) picked = null;
                    UnityEngine.Object.Destroy(go);
                    break;
                default:
                    global::MoreSledders.Log.Info("Dev", "ent_fire: unknown action " + action + ", use enable, disable or destroy");
                    return;
            }
            global::MoreSledders.Log.Info("Dev", "ent_fire: " + action + " " + PathOf(go.transform) + " (your game only)");
        }

        private static void ReportEntities()
        {
            UnityEngine.Object[] all;
            try
            {
                all = UnityEngine.Object.FindObjectsByType(typeof(Component), FindObjectsSortMode.None);
            }
            catch (Exception e)
            {
                global::MoreSledders.Log.Info("Dev", "report_entities failed: " + e.Message);
                return;
            }
            var counts = new Dictionary<string, int>();
            foreach (var o in all)
            {
                if (o == null) continue;
                var n = o.GetType().Name;
                int c;
                counts.TryGetValue(n, out c);
                counts[n] = c + 1;
            }
            global::MoreSledders.Log.Info("Dev", all.Length + " components in " + counts.Count + " types");
            foreach (var pair in counts.OrderByDescending(x => x.Value).Take(30))
                global::MoreSledders.Log.Info("Dev", pair.Value.ToString().PadLeft(6) + "  " + pair.Key);
        }
    }
}
