using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MoreSledders
{
    public sealed class RemotePlayer
    {
        public string Name;
        public ulong ClientId;
        public Component Component;
        public Rigidbody Body;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Distance;
    }

    public static class Game
    {
        private static int frame = -1;
        private static Component sled;
        private static object physicsBase;
        private static Rigidbody body;
        private static object respawnable;
        private static readonly List<Rigidbody> bodies = new List<Rigidbody>();
        private static readonly List<RemotePlayer> players = new List<RemotePlayer>();
        private static float nextPlayerScan;
        private static Pending pending;
        private static readonly List<Rigidbody> frozen = new List<Rigidbody>();

        public static Pref<string> TeleportMode;


        public static bool LivePose(RemotePlayer p, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (p == null || p.Component == null || !p.Component.gameObject.activeInHierarchy) return false;
            if (p.Body != null)
            {
                position = p.Body.position;
                rotation = p.Body.rotation;
                return true;
            }
            position = p.Component.transform.position;
            rotation = p.Component.transform.rotation;
            return true;
        }

        public static event Action<Component> SledChanged;

        private sealed class Pending
        {
            public Vector2 XZ;
            public Quaternion Rotation;
            public float Deadline;
            public bool Parked;
            public string Label;
            public float Lift;
        }

        public static object Controller { get { return R.Instance("Controller"); } }

        public static Component Sled
        {
            get
            {
                Refresh();
                return sled;
            }
        }

        public static object PhysicsBase { get { Refresh(); return physicsBase; } }
        public static Rigidbody Body { get { Refresh(); return body; } }
        public static List<Rigidbody> Bodies { get { Refresh(); return bodies; } }
        public static bool HasSled { get { return Sled != null; } }
        public static bool TeleportPending { get { return pending != null; } }

        public static string SledName
        {
            get
            {
                var s = Sled;
                if (s == null) return "";
                var vehicle = R.Get(s, "Vehicle") as UnityEngine.Object;
                if (vehicle == null) return s.name;
                var title = R.Get<string>(vehicle, "displayName");
                return string.IsNullOrEmpty(title) ? vehicle.name : title;
            }
        }

        internal static string SledAsset
        {
            get
            {
                var s = Sled;
                var vehicle = s == null ? null : R.Get(s, "Vehicle") as UnityEngine.Object;
                return vehicle != null ? vehicle.name : "";
            }
        }

        public static Vector3 Position
        {
            get
            {
                var b = Body;
                if (b != null) return b.position;
                var s = Sled;
                return s != null ? s.transform.position : Vector3.zero;
            }
        }

        public static Quaternion Rotation
        {
            get
            {
                var b = Body;
                if (b != null) return b.rotation;
                var s = Sled;
                return s != null ? s.transform.rotation : Quaternion.identity;
            }
        }

        private static void Refresh()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            Component current = null;
            current = R.Get(Controller, "SnowmobileController") as Component;
            if (current == null)
            {
                if (!ReferenceEquals(sled, null))
                {
                    sled = null;
                    physicsBase = null;
                    body = null;
                    respawnable = null;
                    bodies.Clear();
                    Fire(null);
                }
                return;
            }
            var currentBase = R.Get(current, "controllerBase");
            var currentBody = currentBase == null ? null : R.Get(currentBase, "mainBody") as Rigidbody;
            if (ReferenceEquals(current, sled) && ReferenceEquals(currentBase, physicsBase) && ReferenceEquals(currentBody, body) && body != null) return;
            sled = current;
            physicsBase = currentBase;
            body = currentBody;
            respawnable = currentBase == null ? null : R.Get(currentBase, "respawnable");
            bodies.Clear();
            bodies.AddRange(current.GetComponentsInChildren<Rigidbody>(true));
            if (body != null && !bodies.Contains(body)) bodies.Add(body);
            Fire(current);
        }

        internal static void Invalidate()
        {
            frame = -1;
            sled = null;
        }

        private static void Fire(Component value)
        {
            var handler = SledChanged;
            if (handler == null) return;
            foreach (Action<Component> h in handler.GetInvocationList())
            {
                try { h(value); }
                catch (Exception e) { Log.Error("Game", "SledChanged handler failed: " + e); }
            }
        }

        public static List<RemotePlayer> Players
        {
            get
            {
                if (Time.unscaledTime >= nextPlayerScan) ScanPlayers();
                return players;
            }
        }

        private static void ScanPlayers()
        {
            nextPlayerScan = Time.unscaledTime + 0.5f;
            players.Clear();
            var type = R.T("SnowmobileControllerRemote");
            if (type == null) return;
            UnityEngine.Object[] found;
            try
            {
                found = UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None);
            }
            catch (Exception e)
            {
                Log.Once("Game", "listing players", e);
                return;
            }
            var me = HasSled ? Position : Vector3.zero;
            foreach (var o in found)
            {
                var c = o as Component;
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                var p = new RemotePlayer { Component = c };
                var display = R.Get(c, "playerOverheadDisplay");
                p.Name = display == null ? null : R.Call(display, "get_Text", Type.EmptyTypes) as string;
                if (string.IsNullOrEmpty(p.Name)) p.Name = c.name;
                var id = R.Call(c, "get_clientId", Type.EmptyTypes);
                if (id is ulong) p.ClientId = (ulong)id;
                var rb = R.Get(R.Call(c, "get_ControllerBase", Type.EmptyTypes), "mainBody") as Rigidbody;
                p.Body = rb;
                if (rb != null)
                {
                    p.Position = rb.position;
                    p.Rotation = rb.rotation;
                }
                else
                {
                    p.Position = c.transform.position;
                    p.Rotation = c.transform.rotation;
                }
                p.Distance = HasSled ? Vector3.Distance(me, p.Position) : 0f;
                players.Add(p);
            }
            players.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }

        public static bool GroundAt(Vector2 xz, out Vector3 point)
        {
            point = Vector3.zero;
            var origin = new Vector3(xz.x, 6000f, xz.y);
            RaycastHit[] hits;
            hits = Physics.RaycastAll(origin, Vector3.down, 12000f, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return TerrainAt(xz, out point);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            RaycastHit? first = null;
            RaycastHit? terrain = null;
            foreach (var hit in hits)
            {
                var rb = hit.collider.attachedRigidbody;
                if (rb != null && (!rb.isKinematic || bodies.Contains(rb))) continue;
                if (hit.collider is TerrainCollider)
                {
                    if (terrain == null) terrain = hit;
                }
                if (first == null) first = hit;
            }
            if (first == null) return TerrainAt(xz, out point);
            var pick = first.Value;
            if (terrain != null && !(pick.collider is TerrainCollider))
            {
                var size = pick.collider.bounds.size;
                if (Mathf.Max(size.x, size.z) < 25f) pick = terrain.Value;
            }
            point = pick.point;
            return true;
        }

        private static Terrain TileAt(float x, float z)
        {
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue;
                var p = t.transform.position;
                var s = t.terrainData.size;
                if (x >= p.x && z >= p.z && x <= p.x + s.x && z <= p.z + s.z) return t;
            }
            return null;
        }

        private static bool TerrainAt(Vector2 xz, out Vector3 point)
        {
            point = Vector3.zero;
            var t = TileAt(xz.x, xz.y);
            if (t == null) return false;
            point = new Vector3(xz.x, t.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + t.transform.position.y, xz.y);
            return true;
        }

        internal static float SnowTop(float x, float z)
        {
            var t = TileAt(x, z);
            var helper = R.Instance("TerrainHelper");
            if (t == null || helper == null) return float.NaN;
            var data = t.terrainData;
            var p = t.transform.position;
            var u = (x - p.x) / data.size.x;
            var v = (z - p.z) / data.size.z;
            var snow = data.alphamapLayers == 0 ? 0f : data.GetAlphamaps(Mathf.RoundToInt(u * (data.alphamapWidth - 1)), Mathf.RoundToInt(v * (data.alphamapHeight - 1)), 1, 1)[0, 0, 0];
            if (snow < R.Get<float>(helper, "snowSplatmapThreshold")) snow = 0f;
            snow = Mathf.Max(snow, R.Get<float>(helper, "snowSplatmapMin"));
            return p.y + data.GetInterpolatedHeight(u, v) + snow * R.Get<float>(helper, "snowMaxDepth");
        }

        public static bool TeleportTo(Vector3 position, Quaternion rotation, string label = null, float lift = 1.4f)
        {
            if (!HasSled)
            {
                Toasts.Show("Get on a sled first", Toasts.Kind.Error);
                return false;
            }
            Release();
            pending = new Pending
            {
                XZ = new Vector2(position.x, position.z),
                Rotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f),
                Deadline = Time.unscaledTime + 6f,
                Label = label,
                Lift = lift
            };
            Step();
            return true;
        }

        public static bool TeleportExact(Vector3 position, Quaternion rotation)
        {
            if (!HasSled) return false;
            Release();
            pending = null;
            return Place(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
        }

        internal static void FixedTick()
        {
            if (pending != null) Step();
        }

        private static void Step()
        {
            var p = pending;
            if (p == null) return;
            if (!HasSled)
            {
                pending = null;
                Release();
                return;
            }
            Vector3 ground;
            if (GroundAt(p.XZ, out ground))
            {
                pending = null;
                Release();
                if (Place(ground + Vector3.up * p.Lift, p.Rotation))
                    Toasts.Show(string.IsNullOrEmpty(p.Label) ? "Teleported" : "Teleported to " + p.Label, Toasts.Kind.Good);
                else
                    Toasts.Show("You can't teleport this sled", Toasts.Kind.Error);
                return;
            }
            if (!p.Parked)
            {
                p.Parked = true;
                var y = Mathf.Max(Position.y, 400f) + 50f;
                Place(new Vector3(p.XZ.x, y, p.XZ.y), p.Rotation);
                Freeze();
                return;
            }
            if (Time.unscaledTime > p.Deadline)
            {
                pending = null;
                Release();
                Toasts.Show("You can't go there, there's no ground", Toasts.Kind.Error);
            }
        }

        private static void Freeze()
        {
            frozen.Clear();
            foreach (var rb in Bodies)
            {
                if (rb == null || rb.isKinematic) continue;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                frozen.Add(rb);
            }
        }

        private static void Release()
        {
            foreach (var rb in frozen)
                if (rb != null) rb.isKinematic = false;
            frozen.Clear();
        }

        private static bool Place(Vector3 position, Quaternion rotation)
        {
            Motion.Placed();
            var mode = TeleportMode != null ? TeleportMode.Value : "Instant";
            if (mode == "Game spawn")
            {
                var controller = Controller;
                var m = controller == null ? null : R.Method(controller.GetType(), "TrySpawnPlayer", typeof(Vector3), typeof(Quaternion), typeof(bool));
                if (m != null)
                {
                    try
                    {
                        m.Invoke(controller, new object[] { position, rotation, false });
                        Invalidate();
                        return true;
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Teleport", "Game spawn failed, using instant: " + (e.InnerException ?? e).Message);
                    }
                }
            }
            if (respawnable != null)
            {
                var m = R.Method(respawnable.GetType(), "Respawn", typeof(Vector3), typeof(Quaternion), typeof(bool));
                if (m != null)
                {
                    try
                    {
                        m.Invoke(respawnable, new object[] { position, rotation, false });
                        return true;
                    }
                    catch (Exception e)
                    {
                        Log.Warn("Teleport", "Respawn failed: " + (e.InnerException ?? e).Message);
                    }
                }
            }
            var b = Body;
            if (b == null) return false;
            var offset = position - b.position;
            foreach (var rb in Bodies)
            {
                if (rb == null) continue;
                rb.position += offset;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            return true;
        }

        public static string Heading(Vector3 from, Vector3 to)
        {
            var d = to - from;
            var angle = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;
            string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            return names[Mathf.RoundToInt(angle / 45f) % 8];
        }

        public static string Distance(float meters)
        {
            if (meters >= 1000f) return (meters / 1000f).ToString("0.0") + " km";
            return Mathf.RoundToInt(meters) + " m";
        }
    }
}
