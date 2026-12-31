using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace MoreSledders
{
    internal sealed class Prop
    {
        public string Name;
        public string Group;
        public Texture2D Photo;
        public Vector3 Turn;
        public Vector3 Stretch = Vector3.one;
        public GameObject Model;
        public bool Loading;
        internal AssetReference Asset;
        internal Action<Prop> Waiting;
    }

    internal static class PropCatalog
    {
        internal static readonly List<Prop> All = new List<Prop>();
        internal static readonly List<string> Groups = new List<string>();
        private static float triedAt = -100f;

        internal static bool Read()
        {
            if (All.Count > 0) return true;
            if (Time.unscaledTime - triedAt < 2f) return false;
            triedAt = Time.unscaledTime;
            var container = R.Instance("GameDataContainer");
            if (container == null) return false;
            var categories = R.Get(R.Get(R.Get(container, "gameData"), "levelProps"), "categories") as IEnumerable;
            if (!Compat.Need(categories != null, "Sandbox", "the prop list", "only things standing on the map can be spawned")) return false;
            foreach (var category in categories)
            {
                if (!R.Alive(category) || R.Get<bool>(category, "isInUseCategory")) continue;
                var group = R.Get<string>(category, "displayName") ?? "";
                var props = R.Get(category, "props") as IEnumerable;
                if (props == null) continue;
                foreach (var entry in props)
                {
                    if (!R.Alive(entry) || R.Get<bool>(entry, "IsSplineTool")) continue;
                    var asset = R.Get(entry, "asset") as AssetReference;
                    var name = R.Get<string>(entry, "displayName");
                    if (asset == null || !asset.RuntimeKeyIsValid() || string.IsNullOrEmpty(name)) continue;
                    All.Add(new Prop
                    {
                        Name = char.ToUpperInvariant(name[0]) + name.Substring(1),
                        Group = group,
                        Photo = R.Get(entry, "icon") as Texture2D,
                        Turn = R.Get<Vector3>(entry, "compensationRotationEuler"),
                        Stretch = R.Get(entry, "compensationScale", Vector3.one),
                        Asset = asset
                    });
                    if (!Groups.Contains(group)) Groups.Add(group);
                }
            }
            Log.Info("Sandbox", All.Count + " props in " + Groups.Count + " groups from the game's level editor");
            return All.Count > 0;
        }

        internal static void Load(Prop prop, Action<Prop> ready)
        {
            if (prop.Model != null)
            {
                ready(prop);
                return;
            }
            prop.Waiting += ready;
            if (prop.Loading) return;
            prop.Loading = true;
            var job = Addressables.LoadAssetAsync<GameObject>(prop.Asset.RuntimeKey);
            job.Completed += done =>
            {
                prop.Loading = false;
                if (done.Status == AsyncOperationStatus.Succeeded) prop.Model = done.Result;
                else Log.Warn("Sandbox", "The game could not load " + prop.Name + ": " + (done.OperationException == null ? "no reason given" : done.OperationException.Message));
                var waiting = prop.Waiting;
                prop.Waiting = null;
                waiting(prop);
            };
        }

        internal static Prop Find(string text)
        {
            if (!Read() || string.IsNullOrEmpty(text)) return null;
            Prop starts = null, holds = null;
            foreach (var prop in All)
            {
                if (string.Equals(prop.Name, text, StringComparison.OrdinalIgnoreCase)) return prop;
                if (starts == null && prop.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)) starts = prop;
                if (holds == null && Matches(prop.Name + " " + prop.Group, text)) holds = prop;
            }
            return starts ?? holds;
        }

        internal static bool Matches(string name, string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            foreach (var word in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }
    }
}
