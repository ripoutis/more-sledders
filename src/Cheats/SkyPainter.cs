using System;
using System.Threading.Tasks;
using UnityEngine;

namespace MoreSledders
{
    internal static class SkyPainter
    {
        public static readonly string[] Themes = { "Game sky", "Galaxy", "Aurora", "Blood Moon", "Candy Sunset", "Arctic Noon", "Void", "Toxic", "Deep Dusk" };

        private struct Palette
        {
            public Color Zenith, Horizon, Ground, Glow;
            public float Stars, StarSize;
            public int Feature;
            public Color FeatureColor, FeatureColor2;
            public float SunY, SunX, SunSize;
            public Color Sun;
        }

        public static float Hour(string theme)
        {
            switch (theme)
            {
                case "Galaxy": case "Aurora": case "Blood Moon": case "Void": case "Toxic": return 23f;
                case "Candy Sunset": return 18.4f;
                case "Deep Dusk": return 19f;
                case "Arctic Noon": return 12f;
                default: return float.NaN;
            }
        }

        public static Color FogColor(string theme)
        {
            if (SkyPhotos.Has(theme)) return SkyPhotos.Horizon(theme);
            var p = Get(theme);
            return Color.Lerp(p.Horizon, p.Ground, 0.35f);
        }

        private static Palette Get(string theme)
        {
            var p = new Palette { Stars = 0f, StarSize = 1f, SunY = -1f };
            switch (theme)
            {
                case "Galaxy":
                    p.Zenith = C(0x05060f); p.Horizon = C(0x121632); p.Ground = C(0x0a0b18); p.Glow = C(0x2a2358);
                    p.Stars = 0.9f; p.Feature = 1; p.FeatureColor = C(0xb9a4ff); p.FeatureColor2 = C(0xff8fb8);
                    break;
                case "Aurora":
                    p.Zenith = C(0x040b18); p.Horizon = C(0x0d2436); p.Ground = C(0x0a1622); p.Glow = C(0x123a44);
                    p.Stars = 0.6f; p.Feature = 2; p.FeatureColor = C(0x38f2a0); p.FeatureColor2 = C(0x7a5cff);
                    break;
                case "Blood Moon":
                    p.Zenith = C(0x12030a); p.Horizon = C(0x5a0f12); p.Ground = C(0x220608); p.Glow = C(0x8a1e14);
                    p.Stars = 0.35f; p.Feature = 3; p.FeatureColor = C(0xff4a2a); p.SunY = 0.32f; p.SunX = 0.62f; p.SunSize = 0.06f; p.Sun = C(0xd83a22);
                    break;
                case "Candy Sunset":
                    p.Zenith = C(0x3a2c7a); p.Horizon = C(0xff9a76); p.Ground = C(0x8a4a6a); p.Glow = C(0xffd08a);
                    p.Feature = 4; p.FeatureColor = C(0xff6fa8); p.SunY = 0.04f; p.SunX = 0.5f; p.SunSize = 0.05f; p.Sun = C(0xfff0c0);
                    break;
                case "Arctic Noon":
                    p.Zenith = C(0x2f6fd8); p.Horizon = C(0xcfe6ff); p.Ground = C(0xe8f2ff); p.Glow = C(0xffffff);
                    p.Feature = 5; p.FeatureColor = C(0xffffff); p.SunY = 0.62f; p.SunX = 0.3f; p.SunSize = 0.025f; p.Sun = C(0xfffbe8);
                    break;
                case "Void":
                    p.Zenith = C(0x000000); p.Horizon = C(0x050505); p.Ground = C(0x000000); p.Glow = C(0x0a0a0a);
                    p.Stars = 0.15f;
                    break;
                case "Toxic":
                    p.Zenith = C(0x0b1a08); p.Horizon = C(0x7ccf2a); p.Ground = C(0x233a10); p.Glow = C(0xd8ff5a);
                    p.Feature = 4; p.FeatureColor = C(0xa8ff3a); p.Stars = 0.1f;
                    break;
                case "Deep Dusk":
                    p.Zenith = C(0x0b1030); p.Horizon = C(0xe0703a); p.Ground = C(0x301a2a); p.Glow = C(0xff9a4a);
                    p.Stars = 0.5f; p.SunY = -0.02f; p.SunX = 0.35f; p.SunSize = 0.04f; p.Sun = C(0xffb870);
                    break;
                default:
                    p.Zenith = C(0x3070d0); p.Horizon = C(0xb0d0f0); p.Ground = C(0x708090); p.Glow = C(0xffffff);
                    break;
            }
            return p;
        }

        private static Color C(int rgb) { return Theme.Hex(rgb, 1f); }

        public static Color32[] Paint(string theme, int w, int h)
        {
            var p = Get(theme);
            var pixels = new Color32[w * h];
            var rng = new System.Random(theme.GetHashCode());
            Parallel.For(0, h, y =>
            {
                var v = (y + 0.5f) / h;
                var elev = (v - 0.5f) * 2f;
                for (int x = 0; x < w; x++)
                {
                    var u = (x + 0.5f) / w;
                    Color c;
                    if (elev < 0f)
                    {
                        c = Color.Lerp(p.Horizon, p.Ground, Mathf.Pow(Mathf.Clamp01(-elev * 4f), 0.6f));
                    }
                    else
                    {
                        var t = Mathf.Pow(Mathf.Clamp01(elev), 0.45f);
                        c = Color.Lerp(p.Horizon, p.Zenith, t);
                        var glow = Mathf.Exp(-elev * 9f) * 0.35f;
                        c = Color.Lerp(c, p.Glow, glow);
                    }
                    var az = u * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(elev * Mathf.PI / 2f), Mathf.Sin(elev * Mathf.PI / 2f), Mathf.Sin(az) * Mathf.Cos(elev * Mathf.PI / 2f));
                    switch (p.Feature)
                    {
                        case 1:
                        {
                            var band = Vector3.Dot(dir, new Vector3(0.35f, 0.55f, 0.76f).normalized);
                            var core = Mathf.Exp(-band * band * 18f);
                            var n = Fbm(dir * 3.2f, 5);
                            var dust = Fbm(dir * 9f + new Vector3(4, 1, 7), 4);
                            var neb = core * Mathf.Clamp01(n * 1.6f - 0.25f);
                            c += Color.Lerp(p.FeatureColor, p.FeatureColor2, Mathf.Clamp01(dust * 1.4f - 0.2f)) * neb * 0.9f;
                            c *= 1f - core * Mathf.Clamp01(dust * 1.8f - 0.9f) * 0.8f;
                            break;
                        }
                        case 2:
                        {
                            if (elev > 0.02f)
                            {
                                var wave = Mathf.Sin(az * 3f + Fbm(new Vector3(az * 0.8f, 0f, 1.3f), 3) * 6f);
                                var height = 0.22f + wave * 0.08f;
                                var curtain = Mathf.Exp(-Mathf.Pow((elev - height) / 0.1f, 2f));
                                var rays = Mathf.Clamp01(Fbm(new Vector3(az * 14f, elev * 2f, 3f), 3) * 1.8f - 0.3f);
                                var top = Mathf.Clamp01((elev - height) / 0.25f);
                                c += Color.Lerp(p.FeatureColor, p.FeatureColor2, top) * curtain * rays * 1.1f;
                                c += p.FeatureColor2 * Mathf.Exp(-Mathf.Pow((elev - height - 0.18f) / 0.12f, 2f)) * rays * 0.35f;
                            }
                            break;
                        }
                        case 3:
                            c += p.FeatureColor * Mathf.Clamp01(Fbm(dir * 2.5f, 4) - 0.35f) * 0.25f * Mathf.Clamp01(1f - Mathf.Abs(elev) * 2f);
                            break;
                        case 4:
                        {
                            if (elev > -0.05f)
                            {
                                var cloud = Mathf.Clamp01(Fbm(new Vector3(dir.x * 2f / Mathf.Max(0.12f, dir.y + 0.15f), 0f, dir.z * 2f / Mathf.Max(0.12f, dir.y + 0.15f)), 5) * 1.6f - 0.55f);
                                c = Color.Lerp(c, Color.Lerp(p.FeatureColor, p.Glow, Mathf.Clamp01(1f - elev * 3f)), cloud * 0.7f * Mathf.Clamp01(1f - elev * 1.4f));
                            }
                            break;
                        }
                        case 5:
                        {
                            if (elev > 0.01f)
                            {
                                var scale = 1.5f / Mathf.Max(0.08f, dir.y);
                                var cloud = Mathf.Clamp01(Fbm(new Vector3(dir.x * scale, 0f, dir.z * scale), 5) * 1.7f - 0.75f);
                                c = Color.Lerp(c, p.FeatureColor, cloud * 0.85f * Mathf.Clamp01(elev * 6f));
                            }
                            break;
                        }
                    }
                    if (p.SunY > -0.5f)
                    {
                        var sd = new Vector2(Mathf.DeltaAngle(u * 360f, p.SunX * 360f) / 360f * 2f, elev - p.SunY);
                        var d = sd.magnitude;
                        c += p.Sun * (d < p.SunSize ? 1.2f : Mathf.Exp(-(d - p.SunSize) * 18f) * 0.45f);
                    }
                    pixels[y * w + x] = c;
                }
            });
            if (p.Stars > 0f)
            {
                var count = (int)(w * h * 0.0035f * p.Stars);
                for (int i = 0; i < count; i++)
                {
                    var x = rng.Next(w);
                    var y = h / 2 + rng.Next(h / 2);
                    var b = (float)Math.Pow(rng.NextDouble(), 3.0);
                    var tint = Color.Lerp(new Color(0.8f, 0.85f, 1f), new Color(1f, 0.9f, 0.75f), (float)rng.NextDouble());
                    Add(pixels, w, h, x, y, tint * (0.35f + b * 1.1f));
                    if (b > 0.75f)
                    {
                        var soft = tint * (b * 0.35f);
                        Add(pixels, w, h, x + 1, y, soft);
                        Add(pixels, w, h, x - 1, y, soft);
                        Add(pixels, w, h, x, y + 1, soft);
                        Add(pixels, w, h, x, y - 1, soft);
                    }
                }
            }
            return pixels;
        }

        private static void Add(Color32[] px, int w, int h, int x, int y, Color c)
        {
            x = (x % w + w) % w;
            if (y < 0 || y >= h) return;
            var i = y * w + x;
            Color o = px[i];
            px[i] = new Color(Mathf.Min(1f, o.r + c.r), Mathf.Min(1f, o.g + c.g), Mathf.Min(1f, o.b + c.b), 1f);
        }

        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                var n = x * 374761393 + y * 668265263 + z * 1274126177;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0xffffff) / 16777215f;
            }
        }

        private static float Noise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            fz = fz * fz * (3f - 2f * fz);
            var a = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z), Hash(x + 1, y, z), fx), Mathf.Lerp(Hash(x, y + 1, z), Hash(x + 1, y + 1, z), fx), fy);
            var b = Mathf.Lerp(Mathf.Lerp(Hash(x, y, z + 1), Hash(x + 1, y, z + 1), fx), Mathf.Lerp(Hash(x, y + 1, z + 1), Hash(x + 1, y + 1, z + 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }

        private static float Fbm(Vector3 p, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(p) * amp;
                norm += amp;
                amp *= 0.5f;
                p = p * 2.03f + new Vector3(1.7f, 9.2f, 3.4f);
            }
            return sum / norm;
        }
    }
}
