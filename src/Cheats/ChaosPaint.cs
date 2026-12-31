using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MoreSledders
{
    internal sealed class ChaosPaint
    {
        internal static readonly string[] Finishes = { "Stock", "Matte", "Satin", "Gloss", "Metal" };
        internal static readonly string[] Parts = { "Body", "Body and trim", "Whole sled" };
        private static readonly float[] smoothness = { -1f, 0.08f, 0.45f, 0.92f, 0.8f };

        private static readonly string[][] groups =
        {
            new[] { "hoodParts", "hoodExtraParts", "tunnelParts", "bumberParts", "underParts" },
            new[] { "lightFrameParts", "railParts", "handlebarParts", "skiParts" },
            new[] { "seatParts", "gripParts", "metalParts", "logoParts", "spindleCustomParts", "railCustomParts", "handlebarCustomParts" }
        };

        private sealed class Slot
        {
            public Renderer Renderer;
            public Material Material;
            public MaterialPropertyBlock Original;
            public MaterialPropertyBlock Painted;
            public bool HadBlock;
            public Color Expect;
            public int ColorId;
            public int SmoothId;
            public int MetalId;
        }

        private sealed class ShaderIds
        {
            public int Smooth = -1;
            public int Metal = -1;
        }

        private readonly List<Slot> slots = new List<Slot>();
        private readonly Dictionary<Renderer, Slot> previous = new Dictionary<Renderer, Slot>();
        private readonly Dictionary<Shader, ShaderIds> shaders = new Dictionary<Shader, ShaderIds>();
        private readonly MaterialPropertyBlock probe = new MaterialPropertyBlock();
        private readonly int color1, baseColor, plainColor;
        private Component sled;
        private int partsFor = -1;
        private bool painted;
        private Color lastColor;
        private int lastFinish = -1;
        private float nextCheck;

        internal int Count { get { return painted ? slots.Count : 0; } }
        internal bool HasGloss { get; private set; }
        internal bool UsesWrap { get; private set; }

        internal ChaosPaint()
        {
            color1 = Shader.PropertyToID("_Color1");
            baseColor = Shader.PropertyToID("_BaseColor");
            plainColor = Shader.PropertyToID("_Color");
        }

        internal void Tick(bool on, Color color, int finish, int parts)
        {
            var current = Game.Sled;
            if (!ReferenceEquals(current, sled) || parts != partsFor)
            {
                Restore();
                sled = current;
                partsFor = parts;
            }
            if (!on || sled == null)
            {
                if (painted || previous.Count > 0) Restore();
                return;
            }
            if (slots.Count == 0)
            {
                Capture(parts);
                if (slots.Count == 0) return;
                lastFinish = -1;
            }
            if (!painted || color != lastColor || finish != lastFinish) Apply(color, finish);
            if (Time.unscaledTime >= nextCheck) Check();
        }

        internal void Restore()
        {
            if (painted)
                foreach (var s in slots) Put(s);
            foreach (var pair in previous) Put(pair.Value);
            painted = false;
            slots.Clear();
            previous.Clear();
            HasGloss = false;
            UsesWrap = false;
        }

        private void Capture(int parts)
        {
            slots.Clear();
            HasGloss = false;
            UsesWrap = false;
            var seen = new HashSet<Renderer>();
            var type = R.T("SnowmobileStructure");
            var structure = type == null ? null : sled.transform.root.GetComponentInChildren(type, true);
            if (structure != null)
            {
                for (int g = 0; g <= parts && g < groups.Length; g++)
                    foreach (var name in groups[g])
                    {
                        var list = R.Get(structure, name) as Renderer[];
                        if (list == null) continue;
                        foreach (var r in list)
                            if (r != null && seen.Add(r)) Add(r);
                    }
            }
            else
            {
                foreach (var r in sled.transform.root.GetComponentsInChildren<MeshRenderer>(true))
                    if (r != null && seen.Add(r)) Add(r);
            }
            previous.Clear();
            nextCheck = Time.unscaledTime + 1.5f;
        }

        private void Put(Slot s)
        {
            var r = s.Renderer;
            if (r == null || s.ColorId < 0) return;
            r.GetPropertyBlock(probe);
            if (Same(probe.GetColor(s.ColorId), s.Expect)) r.SetPropertyBlock(s.HadBlock ? s.Original : null);
        }

        private static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
        }

        private void Add(Renderer r)
        {
            var mats = r.sharedMaterials;
            var s = new Slot { Renderer = r, Material = r.sharedMaterial, Painted = new MaterialPropertyBlock(), ColorId = -1, SmoothId = -1, MetalId = -1 };
            Slot old;
            if (previous.TryGetValue(r, out old) && old.ColorId >= 0 && r.HasPropertyBlock())
            {
                r.GetPropertyBlock(probe);
                if (Same(probe.GetColor(old.ColorId), old.Expect))
                {
                    s.Original = old.Original;
                    s.HadBlock = old.HadBlock;
                }
            }
            if (s.Original == null)
            {
                s.Original = new MaterialPropertyBlock();
                s.HadBlock = r.HasPropertyBlock();
                r.GetPropertyBlock(s.Original);
            }
            foreach (var m in mats)
            {
                if (m == null) continue;
                if (s.ColorId < 0 || s.ColorId == plainColor || s.ColorId == baseColor)
                {
                    if (m.HasProperty(color1)) s.ColorId = color1;
                    else if (s.ColorId < 0 && m.HasProperty(baseColor)) s.ColorId = baseColor;
                    else if (s.ColorId < 0 && m.HasProperty(plainColor)) s.ColorId = plainColor;
                }
                var ids = Ids(m.shader);
                if (s.SmoothId < 0) s.SmoothId = ids.Smooth;
                if (s.MetalId < 0) s.MetalId = ids.Metal;
            }
            if (s.ColorId < 0) return;
            if (s.ColorId == color1) UsesWrap = true;
            if (s.SmoothId >= 0) HasGloss = true;
            slots.Add(s);
        }

        private ShaderIds Ids(Shader shader)
        {
            ShaderIds ids;
            if (shader == null) return new ShaderIds();
            if (shaders.TryGetValue(shader, out ids)) return ids;
            ids = new ShaderIds();
            try
            {
                var n = shader.GetPropertyCount();
                int smoothRank = 0, metalRank = 0;
                for (int i = 0; i < n; i++)
                {
                    var type = shader.GetPropertyType(i);
                    if (type != ShaderPropertyType.Float && type != ShaderPropertyType.Range) continue;
                    var name = shader.GetPropertyName(i);
                    var rank = Rank(name, "_Smoothness", "_Glossiness", "Smooth", "Gloss");
                    if (rank > smoothRank) { smoothRank = rank; ids.Smooth = shader.GetPropertyNameId(i); }
                    rank = Rank(name, "_Metallic", "_Metalness", "Metallic", "Metal");
                    if (rank > metalRank) { metalRank = rank; ids.Metal = shader.GetPropertyNameId(i); }
                }
            }
            catch (Exception e)
            {
                Log.Once("Chaos", "reading a paint shader", e);
            }
            shaders[shader] = ids;
            return ids;
        }

        private static int Rank(string name, string exact, string exact2, string part, string part2)
        {
            if (name == exact || name == exact2) return 3;
            if (name.IndexOf("Snow", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Channel", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Remap", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Map", System.StringComparison.Ordinal) >= 0) return 0;
            if (name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(part2, System.StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 0;
        }

        private void Apply(Color color, int finish)
        {
            foreach (var s in slots)
            {
                var r = s.Renderer;
                if (r == null) continue;
                s.Painted.Clear();
                r.SetPropertyBlock(s.HadBlock ? s.Original : null);
                r.GetPropertyBlock(s.Painted);
                s.Painted.SetColor(s.ColorId, color);
                if (finish > 0 && s.SmoothId >= 0) s.Painted.SetFloat(s.SmoothId, smoothness[finish]);
                if (finish > 0 && s.MetalId >= 0) s.Painted.SetFloat(s.MetalId, finish == 4 ? 1f : 0f);
                r.SetPropertyBlock(s.Painted);
                r.GetPropertyBlock(probe);
                s.Expect = probe.GetColor(s.ColorId);
            }
            painted = true;
            lastColor = color;
            lastFinish = finish;
        }

        private void Check()
        {
            nextCheck = Time.unscaledTime + 1.5f;
            foreach (var s in slots)
            {
                var r = s.Renderer;
                if (r == null || r.sharedMaterial != s.Material) { Recapture(); return; }
                r.GetPropertyBlock(probe);
                if (!Same(probe.GetColor(s.ColorId), s.Expect)) { Recapture(); return; }
            }
        }

        private void Recapture()
        {
            previous.Clear();
            foreach (var s in slots)
                if (s.Renderer != null) previous[s.Renderer] = s;
            slots.Clear();
            painted = false;
        }
    }
}
