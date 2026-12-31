using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MoreSledders
{
    public static class Fonts
    {
        private static readonly string[] preferred = { "Barlow", "Rubik", "Montserrat", "Nunito", "Poppins", "Roboto", "Lato", "OpenSans", "Open Sans", "SourceSans", "Noto" };
        private static readonly Dictionary<string, Font> found = new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);
        private static float nextScan;
        private static string appliedName;
        private static int appliedCount = -1;
        private static Font builtin;
        private static string[] names;
        private static int namesCount = -1;

        private static readonly List<string> gone = new List<string>();

        private static void Scan()
        {
            if (Time.unscaledTime < nextScan && (ReferenceEquals(Draw.Font, null) || Draw.Font)) return;
            nextScan = Time.unscaledTime + (Named("Jura-SemiBold") == null ? 3f : 30f);
            try
            {
                gone.Clear();
                foreach (var pair in found)
                    if (!pair.Value) gone.Add(pair.Key);
                foreach (var key in gone) found.Remove(key);
                if (gone.Count > 0)
                {
                    appliedName = null;
                    names = null;
                }
                foreach (var font in Resources.FindObjectsOfTypeAll<Font>())
                {
                    if (font == null || string.IsNullOrEmpty(font.name) || !font.dynamic) continue;
                    if (found.ContainsKey(font.name)) continue;
                    found[font.name] = font;
                    Log.Debug("Fonts", "Found font " + font.name);
                }
            }
            catch (Exception ex)
            {
                Log.Debug("Fonts", "Font scan failed: " + ex.Message);
            }
        }

        public static string[] Names()
        {
            Scan();
            if (names != null && namesCount == found.Count) return names;
            var list = new List<string> { "Auto", "Default" };
            var game = new List<string>(found.Keys);
            game.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var name in game)
                if (!list.Contains(name)) list.Add(name);
            names = list.ToArray();
            namesCount = found.Count;
            return names;
        }

        private static Font Builtin()
        {
            if (builtin != null) return builtin;
            try { builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (Exception e) { Log.Once("Menu", "loading Unity's own font", e); }
            return builtin;
        }

        private static Font Named(string name)
        {
            Font f;
            return found.TryGetValue(name, out f) && f ? f : null;
        }

        public static void Apply(string name)
        {
            Scan();
            if (appliedName == name && appliedCount == found.Count && Draw.Font) return;
            appliedName = name;
            appliedCount = found.Count;
            Draw.DisplayFont = Named("FiraSansCondensed-Black");
            Draw.LogoFont = Named("ST-SimpleSquare-Italic");
            Draw.BoldFont = null;
            Font font = null;
            if (name == "Auto")
            {
                font = Named("Jura-SemiBold") ?? Named("Jura-Medium") ?? Named("Jura-Regular");
                Draw.BoldFont = Named("Jura-Bold");
                if (font == null)
                {
                    foreach (var want in preferred)
                    {
                        foreach (var f in found.Values)
                            if (f.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                font = f;
                                break;
                            }
                        if (font != null) break;
                    }
                }
            }
            else if (name != "Default") font = Named(name);
            Draw.Font = font ?? Builtin();
        }
    }

    internal static class GameArt
    {
        private const string PlateName = "Title_screen_button_background_set to 80_ opacity";
        private const string Assets = "sharedassets0.assets";
        private static Texture2D plate;
        private static volatile byte[] raw;
        private static int rawW;
        private static int rawH;
        private static int started;

        private static Texture2D edge;
        private static Texture2D tip;
        private static float nextLook;

        internal static Texture2D Plate { get { return plate; } }

        internal static Texture2D Edge
        {
            get
            {
                Look();
                return edge;
            }
        }

        internal static Texture2D Tip
        {
            get
            {
                Look();
                return tip;
            }
        }

        private static void Look()
        {
            if (edge != null && tip != null || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 3f;
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (texture.name == "infoboxedge_skewed") edge = texture;
                else if (texture.name == "tooltip_box") tip = texture;
            }
        }

        internal static void Load()
        {
            if (Interlocked.Exchange(ref started, 1) == 1) return;
            var data = Application.dataPath;
            ThreadPool.QueueUserWorkItem(_ => Read(data));
        }

        internal static void Tick()
        {
            var bytes = raw;
            if (bytes == null || plate != null) return;
            raw = null;
            try
            {
                var tex = new Texture2D(rawW, rawH, TextureFormat.RGBA32, false);
                tex.name = "moresledders-plate";
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.LoadRawTextureData(bytes);
                tex.Apply(false, true);
                plate = tex;
            }
            catch (Exception e)
            {
                Log.Debug("Menu", "Button plate texture failed: " + e.Message);
            }
        }

        private static void Read(string data)
        {
            try
            {
                var assets = File.ReadAllBytes(Path.Combine(data, Assets));
                var name = Encoding.ASCII.GetBytes(PlateName);
                var at = Find(assets, name, 0, assets.Length);
                if (at < 4 || BitConverter.ToInt32(assets, at - 4) != name.Length) throw new Exception("texture not in " + Assets);
                var p = (at + name.Length + 3) & ~3;
                int w = 0, h = 0;
                for (int k = p; k < p + 64 && k + 20 <= assets.Length; k += 4)
                {
                    var a = BitConverter.ToInt32(assets, k);
                    var b = BitConverter.ToInt32(assets, k + 4);
                    if (a <= 0 || b <= 0 || a > 4096 || b > 4096) continue;
                    if (BitConverter.ToInt32(assets, k + 8) != a * b * 4 || BitConverter.ToInt32(assets, k + 16) != 4) continue;
                    w = a;
                    h = b;
                    break;
                }
                if (w == 0) throw new Exception("texture is not RGBA32");
                var res = Encoding.ASCII.GetBytes(Assets + ".resS");
                var r = Find(assets, res, p, Math.Min(assets.Length, p + 512));
                if (r < p + 16 || BitConverter.ToInt32(assets, r - 4) != res.Length) throw new Exception("no stream data");
                var offset = BitConverter.ToInt64(assets, r - 16);
                var size = BitConverter.ToInt32(assets, r - 8);
                if (size != w * h * 4) throw new Exception("stream size mismatch");
                var bytes = new byte[size];
                using (var f = File.OpenRead(Path.Combine(data, Assets + ".resS")))
                {
                    f.Seek(offset, SeekOrigin.Begin);
                    var read = 0;
                    while (read < size)
                    {
                        var n = f.Read(bytes, read, size - read);
                        if (n <= 0) throw new Exception("stream ended early");
                        read += n;
                    }
                }
                for (int i = 0; i < size; i += 4)
                {
                    bytes[i] = 255;
                    bytes[i + 1] = 255;
                    bytes[i + 2] = 255;
                }
                rawW = w;
                rawH = h;
                raw = bytes;
            }
            catch (Exception e)
            {
                Log.Debug("Menu", "Using flat focus plates, the game's button art did not load: " + e.Message);
            }
        }

        private static int Find(byte[] hay, byte[] needle, int from, int to)
        {
            var last = to - needle.Length;
            for (int i = Math.Max(0, from); i <= last; i++)
            {
                if (hay[i] != needle[0]) continue;
                var j = 1;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }
    }
}
