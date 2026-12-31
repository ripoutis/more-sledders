using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MoreSledders
{
    internal static class SkyPhotos
    {
        private static readonly Dictionary<string, int> horizons = new Dictionary<string, int>
        {
            { "Galaxy", 0x0a1c32 }
        };

        public static bool Has(string theme) { return horizons.ContainsKey(theme); }

        public static Color Horizon(string theme) { return Theme.Hex(horizons[theme], 1f); }

        public static Texture2D Load(string theme)
        {
            byte[] data;
            using (var stream = typeof(SkyPhotos).Assembly.GetManifestResourceStream(theme + ".jpg"))
            {
                if (stream == null) throw new FileNotFoundException("The mod has no picture called " + theme);
                data = new byte[stream.Length];
                var read = 0;
                while (read < data.Length)
                {
                    var n = stream.Read(data, read, data.Length - read);
                    if (n == 0) throw new EndOfStreamException("The picture of " + theme + " is cut short");
                    read += n;
                }
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (texture.LoadImage(data, true)) return texture;
            UnityEngine.Object.Destroy(texture);
            throw new InvalidDataException("Unity could not read the picture of " + theme);
        }
    }
}
