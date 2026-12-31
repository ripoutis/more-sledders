using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MoreSledders
{
    internal enum Showing
    {
        Garage,
        Riding,
        Paused,
        Map,
        Photo,
        Loading
    }

    internal static class GameScreen
    {
        private static readonly Dictionary<string, UIDocument> documents = new Dictionary<string, UIDocument>();
        private static float scanAt = -100f;
        private static int frame = -1;

        internal static Showing Now { get; private set; }

        internal static bool Riding { get { return Now == Showing.Riding; } }

        internal static void Forget()
        {
            scanAt = -100f;
        }

        internal static UIDocument Document(string name)
        {
            UIDocument found;
            return documents.TryGetValue(name, out found) && found != null ? found : null;
        }

        internal static IEnumerable<UIDocument> Documents
        {
            get
            {
                foreach (var pair in documents)
                    if (pair.Value != null) yield return pair.Value;
            }
        }

        internal static bool Visible(UIDocument document)
        {
            if (document == null || !document.isActiveAndEnabled) return false;
            var root = document.rootVisualElement;
            if (root == null || root.panel == null || root.resolvedStyle.display == DisplayStyle.None) return false;
            for (int i = 0; i < root.childCount; i++)
                if (Visible(root[i])) return true;
            return false;
        }

        internal static bool Visible(VisualElement element)
        {
            if (element == null || element.panel == null) return false;
            for (var e = element; e != null; e = e.parent)
            {
                var style = e.resolvedStyle;
                if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden || style.opacity < 0.02f) return false;
            }
            return true;
        }

        internal static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (Time.unscaledTime - scanAt > 1f || Time.unscaledTime < scanAt)
            {
                scanAt = Time.unscaledTime;
                documents.Clear();
                foreach (var document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    documents[document.name] = document;
            }
            Now = Read();
        }

        private static Showing Read()
        {
            if (RideCheats.PhotoOpen || Visible(Document("PhotoModeUI"))) return Showing.Photo;
            if (Visible(Document("Loading Screen"))) return Showing.Loading;
            if (Game.HasSled && MapAccess.IsOpen) return Showing.Map;
            if (Visible(Document("PauseUI"))) return Showing.Paused;
            return Game.HasSled ? Showing.Riding : Showing.Garage;
        }
    }
}
