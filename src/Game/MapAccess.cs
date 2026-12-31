using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace MoreSledders
{
    public struct MapPoint
    {
        public string Name;
        public string Kind;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Exact;
    }

    public static class MapAccess
    {
        private static readonly string[] cursorFieldNames = { "FHJHDIABGPF" };
        private static FieldInfo cursorField;
        private static bool cursorResolved;

        public static Behaviour View
        {
            get
            {
                var controller = Game.Controller;
                var view = R.Get(controller, "MapController") as Behaviour;
                if (view == null)
                {
                    var type = R.T("MapViewController");
                    if (type != null) view = UnityEngine.Object.FindAnyObjectByType(type) as Behaviour;
                }
                return view;
            }
        }

        public static bool IsOpen
        {
            get
            {
                var view = View;
                return view != null && view.isActiveAndEnabled;
            }
        }

        private static bool Dimensions(object view, out Vector2 size, out Vector2 offset, out float scale)
        {
            size = offset = Vector2.zero;
            scale = 0f;
            var dims = R.Get(view, "mapDimensions");
            if (dims == null) return false;
            var fields = dims.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var vectors = fields.Where(f => f.FieldType == typeof(Vector2)).ToArray();
            var floats = fields.Where(f => f.FieldType == typeof(float)).ToArray();
            if (vectors.Length < 2 || floats.Length < 1) return false;
            size = (Vector2)vectors[0].GetValue(dims);
            offset = (Vector2)vectors[1].GetValue(dims);
            scale = (float)floats[0].GetValue(dims);
            return scale > 0f;
        }

        public static Vector2 WorldToMap(Vector3 world)
        {
            Vector2 size, offset;
            float scale;
            var view = View;
            if (view == null || !Dimensions(view, out size, out offset, out scale)) return Vector2.zero;
            var m = (new Vector2(world.x, world.z) + offset) * scale;
            m.y = size.y - m.y;
            return m;
        }

        public static bool MapToWorld(Vector2 map, out Vector2 xz)
        {
            xz = Vector2.zero;
            Vector2 size, offset;
            float scale;
            var view = View;
            if (view == null || !Dimensions(view, out size, out offset, out scale)) return false;
            xz = new Vector2(map.x / scale - offset.x, (size.y - map.y) / scale - offset.y);
            return true;
        }

        public static bool WorldBounds(out Rect bounds)
        {
            bounds = new Rect();
            Vector2 size, offset;
            float scale;
            var view = View;
            if (view == null || !Dimensions(view, out size, out offset, out scale)) return false;
            Vector2 a, b;
            MapToWorld(Vector2.zero, out a);
            MapToWorld(size, out b);
            bounds = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            return bounds.width > 1f && bounds.height > 1f;
        }

        private static FieldInfo CursorField(Type type)
        {
            if (cursorResolved) return cursorField;
            cursorResolved = true;
            foreach (var name in cursorFieldNames)
            {
                var f = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null && f.FieldType == typeof(Vector2))
                {
                    cursorField = f;
                    return f;
                }
            }
            Log.Warn("Map", "Map cursor field not found in this game version");
            return null;
        }

        public static bool CursorWorld(out Vector2 xz)
        {
            xz = Vector2.zero;
            var view = View;
            if (view == null) return false;
            var f = CursorField(view.GetType());
            if (f == null) return false;
            var map = (Vector2)f.GetValue(view);
            return MapToWorld(map, out xz);
        }

        public static List<MapPoint> Markers()
        {
            var list = new List<MapPoint>();
            var manager = R.Instance("MapPlayerMarkerManager");
            if (manager == null) return list;
            var markers = R.Call(manager, "GetMarkers", Type.EmptyTypes) as IList;
            if (markers == null) return list;
            int i = 0;
            foreach (var marker in markers)
            {
                i++;
                var pos = R.Get(marker, "positionWorld");
                if (!(pos is Vector3)) continue;
                var kind = R.Get(marker, "type");
                list.Add(new MapPoint { Name = "Marker " + i, Kind = kind == null ? "Marker" : kind.ToString(), Position = (Vector3)pos, Rotation = Quaternion.identity });
            }
            return list;
        }

        public static List<MapPoint> DiscoveryPoints()
        {
            var list = new List<MapPoint>();
            var manager = R.Instance("DiscoveryPointManager");
            var points = R.Call(manager, "get_discoveryPoints", Type.EmptyTypes) as IEnumerable;
            if (points == null) return list;
            foreach (var o in points)
            {
                var dp = o as Component;
                if (dp == null) continue;
                var kind = PlaceKind(dp);
                var name = R.Get<string>(dp, "customDisplayName");
                if (string.IsNullOrEmpty(name)) name = R.Get<string>(dp, "activatedNotificationSubText");
                if (string.IsNullOrEmpty(name)) name = kind;
                var spot = R.Get(dp, "spawnSpotRoot") as Transform;
                var t = spot != null ? spot : dp.transform;
                var state = R.ObservableGet(R.Get(dp, "State"));
                var kindText = name == kind ? "" : kind;
                if (state != null && state.ToString() != "Activated") kindText += (kindText == "" ? "" : ", ") + "not found yet";
                list.Add(new MapPoint { Name = name, Kind = kindText, Position = t.position, Rotation = t.rotation, Exact = spot != null });
            }
            return list;
        }

        private static readonly string[] placeKinds = { "FuelStation", "Fuel station", "RestPoint", "Rest point", "WatchTower", "Watchtower", "HubPoint", "Hub" };

        private static string PlaceKind(Component point)
        {
            for (int i = 0; i < placeKinds.Length; i += 2)
            {
                var type = R.T(placeKinds[i]);
                if (type != null && point.GetComponentInChildren(type, true) != null) return placeKinds[i + 1];
            }
            return "Place";
        }

        public static List<MapPoint> SpawnPoints()
        {
            var list = new List<MapPoint>();
            var manager = R.Instance("SpawnPointManager");
            var points = R.Call(manager, "get_AllSpawnPoints", Type.EmptyTypes) as IEnumerable;
            if (points == null) return list;
            var def = R.Get(manager, "DefaultSpawn");
            var last = R.Get(manager, "LastSpawn");
            int i = 0;
            foreach (var sp in points)
            {
                if (sp == null) continue;
                i++;
                var pos = R.Get(sp, "Position");
                var rot = R.Get(sp, "Rotation");
                if (!(pos is Vector3)) continue;
                var name = ReferenceEquals(sp, def) ? "Default spawn" : ReferenceEquals(sp, last) ? "Last spawn" : "Spawn point " + i;
                var euler = rot is Vector3 ? (Vector3)rot : Vector3.zero;
                list.Add(new MapPoint { Name = name, Kind = "Spawn point", Position = (Vector3)pos, Rotation = Quaternion.Euler(0f, euler.y, 0f), Exact = true });
            }
            return list;
        }

        public static string Pretty(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            var s = raw.Replace("_", " ").Replace("(Clone)", "").Trim();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1])) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
