using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace MoreSledders
{
    internal sealed class PerfCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Performance"; } }
        public override int MenuOrder { get { return 30; } }

        private sealed class Knob
        {
            public string Label;
            public string Hint;
            public Pref<float> Pref;
            public float Min, Max;
            public string Format;
            public string Suffix = "";
            public Func<float> Get;
            public Action<float> Set;
            public float Original = float.NaN;
            public bool Applied;
        }

        private readonly List<Knob> knobs = new List<Knob>();
        private Pref<string> upscaler, reflections;
        private Pref<bool> hud, unlockVsync;
        private Pref<float> fpsCap;
        private string upscalerOriginal;
        private bool upscalerApplied;
        private float nextApply;
        private readonly Dictionary<Terrain, float[]> terrainOriginal = new Dictionary<Terrain, float[]>();
        private readonly Dictionary<ReflectionProbe, object[]> probeOriginal = new Dictionary<ReflectionProbe, object[]>();
        private int vsyncOriginal = -1;
        private int fpsOriginal = int.MinValue;
        private readonly float[] frames = new float[240];
        private readonly float[] sorted = new float[240];
        private float hudAt = -10f;
        private float hudAvg;
        private string hudText = "";
        private string hudSub = "";
        private int frameIndex;
        private int frameCount;

        private static object Urp { get { return GraphicsSettings.currentRenderPipeline; } }

        private static float UrpGet(string name)
        {
            var v = R.Get(Urp, name);
            if (v is float) return (float)v;
            if (v is int) return (int)v;
            return float.NaN;
        }

        private static void UrpSet(string name, float value)
        {
            var urp = Urp;
            if (urp == null) return;
            var prop = urp.GetType().GetProperty(name);
            if (prop == null || !prop.CanWrite) return;
            object converted = value;
            if (prop.PropertyType == typeof(int)) converted = Mathf.RoundToInt(value);
            else if (prop.PropertyType == typeof(bool)) converted = value > 0f;
            try
            {
                prop.SetValue(urp, converted, null);
            }
            catch (Exception e)
            {
                MoreSledders.Log.Once("Performance", "changing a render setting", e);
            }
        }

        private Knob Add(string key, string label, float min, float max, string format, Func<float> get, Action<float> set, string hint = null, string suffix = "")
        {
            var k = new Knob
            {
                Label = label,
                Hint = hint,
                Min = min,
                Max = max,
                Format = format,
                Suffix = suffix,
                Get = get,
                Set = set,
                Pref = Prefs.Slider(key, -1f, -1f, max, label, format)
            };
            knobs.Add(k);
            return k;
        }

        public override void OnLoad()
        {
            Add("render_scale", "Render resolution", 0.4f, 1.5f, "0.00", () => UrpGet("renderScale"), v => UrpSet("renderScale", v), "Go below 1 for more fps. It gets blurrier", "x");
            upscaler = Prefs.Choice("upscaler", "Game", new[] { "Game", "Bilinear", "FSR", "STP" }, "Upscaler", "Use FSR if you turned the resolution down, it stays sharper");
            Add("fsr_sharpness", "FSR sharpness", 0f, 1f, "0.00", () => UrpGet("fsrSharpness"), v => { UrpSet("fsrOverrideSharpness", 1f); UrpSet("fsrSharpness", v); });
            Add("shadow_distance", "Shadow distance", 0f, 600f, "0", () => UrpGet("shadowDistance"), v => UrpSet("shadowDistance", v), null, " m");
            Add("shadow_cascades", "Shadow cascades", 1f, 4f, "0", () => UrpGet("shadowCascadeCount"), v => UrpSet("shadowCascadeCount", v));
            Add("msaa", "Anti-aliasing (MSAA)", 1f, 8f, "0", () => UrpGet("msaaSampleCount"), v => UrpSet("msaaSampleCount", v <= 1.5f ? 1 : v <= 3f ? 2 : v <= 6f ? 4 : 8), "1 is off", "x");
            Add("draw_distance", "Draw distance", 300f, 20000f, "0", () => Camera.main != null ? Camera.main.farClipPlane : float.NaN, v => farOverride = v, null, " m");
            Add("lod_bias", "Detail level (LOD bias)", 0.2f, 4f, "0.00", () => QualitySettings.lodBias, v => QualitySettings.lodBias = v, "Lower is faster, but things turn blocky sooner");
            Add("grass_distance", "Grass distance", 0f, 250f, "0", () => TerrainValue(t => t.detailObjectDistance), v => TerrainSet(0, v), null, " m");
            Add("grass_density", "Grass density", 0f, 1f, "0.00", () => TerrainValue(t => t.detailObjectDensity), v => TerrainSet(1, v));
            Add("tree_distance", "Terrain tree distance", 0f, 5000f, "0", () => TerrainValue(t => t.treeDistance), v => TerrainSet(2, v), null, " m");
            Add("terrain_error", "Terrain mesh error", 1f, 50f, "0", () => TerrainValue(t => t.heightmapPixelError), v => TerrainSet(3, v), "Higher is faster, but hills far away get blocky");
            reflections = Prefs.Choice("reflections", "Game", new[] { "Game", "Cheap", "Off" }, "Reflections", "Cheap updates the sky reflections slower and at low resolution");
            fpsCap = Prefs.GameSlider("fps_cap", 0f, 30f, 360f, "Frame rate cap", "0", "All the way left leaves it to the game");
            unlockVsync = Prefs.Toggle("vsync_off", false, "Force V-Sync off");
            hud = Prefs.Toggle("fps_hud", false, "Show FPS and frame time");
        }

        private float farOverride = float.NaN;

        public override void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        public override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RestoreAll();
        }

        private void BeforeCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != Camera.main || float.IsNaN(farOverride)) return;
            cam.farClipPlane = farOverride;
        }

        private float TerrainValue(Func<Terrain, float> read)
        {
            var t = Terrain.activeTerrains.FirstOrDefault(x => x != null);
            return t == null ? float.NaN : read(t);
        }

        private void TerrainSet(int index, float value)
        {
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null) continue;
                float[] orig;
                if (!terrainOriginal.TryGetValue(t, out orig))
                    terrainOriginal[t] = orig = new[] { t.detailObjectDistance, t.detailObjectDensity, t.treeDistance, t.heightmapPixelError };
                if (float.IsNaN(value)) value = orig[index];
                switch (index)
                {
                    case 0: if (Math.Abs(t.detailObjectDistance - value) > 0.01f) t.detailObjectDistance = value; break;
                    case 1: if (Math.Abs(t.detailObjectDensity - value) > 0.001f) t.detailObjectDensity = value; break;
                    case 2: if (Math.Abs(t.treeDistance - value) > 0.01f) t.treeDistance = value; break;
                    case 3: if (Math.Abs(t.heightmapPixelError - value) > 0.01f) t.heightmapPixelError = value; break;
                }
            }
        }

        public override void OnUpdate()
        {
            frames[frameIndex] = Time.unscaledDeltaTime;
            frameIndex = (frameIndex + 1) % frames.Length;
            frameCount = Math.Min(frameCount + 1, frames.Length);
            if (Time.unscaledTime < nextApply) return;
            nextApply = Time.unscaledTime + 1f;
            ApplyAll();
        }

        private void ApplyAll()
        {
            foreach (var k in knobs)
            {
                var want = k.Pref.Value;
                if (want >= 0f)
                {
                    if (float.IsNaN(k.Original))
                    {
                        var g = k.Get();
                        if (float.IsNaN(g)) continue;
                        k.Original = g;
                    }
                    k.Set(Mathf.Clamp(want, k.Min, k.Max));
                    k.Applied = true;
                }
                else if (k.Applied)
                {
                    if (k.Label == "Draw distance")
                    {
                        farOverride = float.NaN;
                        if (Camera.main != null && !float.IsNaN(k.Original)) Camera.main.farClipPlane = k.Original;
                    }
                    else if (k.Label.StartsWith("Grass") || k.Label.StartsWith("Terrain")) k.Set(float.NaN);
                    else if (!float.IsNaN(k.Original)) k.Set(k.Original);
                    k.Applied = false;
                    k.Original = float.NaN;
                }
            }
            ApplyUpscaler();
            ApplyReflections();
            if (fpsCap.Value > 0.5f)
            {
                if (fpsOriginal == int.MinValue) fpsOriginal = Application.targetFrameRate;
                Application.targetFrameRate = Mathf.RoundToInt(fpsCap.Value);
            }
            else if (fpsOriginal != int.MinValue)
            {
                Application.targetFrameRate = fpsOriginal;
                fpsOriginal = int.MinValue;
            }
            if (unlockVsync.Value)
            {
                if (vsyncOriginal < 0) vsyncOriginal = QualitySettings.vSyncCount;
                QualitySettings.vSyncCount = 0;
            }
            else if (vsyncOriginal >= 0)
            {
                QualitySettings.vSyncCount = vsyncOriginal;
                vsyncOriginal = -1;
            }
        }

        private void ApplyUpscaler()
        {
            var urp = Urp;
            var prop = urp == null ? null : urp.GetType().GetProperty("upscalingFilter");
            if (prop == null || !prop.CanWrite) return;
            if (upscaler.Value == "Game")
            {
                if (upscalerApplied && upscalerOriginal != null)
                {
                    try { prop.SetValue(urp, Enum.Parse(prop.PropertyType, upscalerOriginal), null); }
                    catch (Exception e) { MoreSledders.Log.Once("Performance", "going back to the game's upscaler", e); }
                }
                upscalerApplied = false;
                return;
            }
            if (!upscalerApplied) upscalerOriginal = prop.GetValue(urp, null).ToString();
            var name = upscaler.Value == "Bilinear" ? "Linear" : upscaler.Value;
            try
            {
                var value = Enum.Parse(prop.PropertyType, name, true);
                if (!Equals(prop.GetValue(urp, null), value)) prop.SetValue(urp, value, null);
                upscalerApplied = true;
            }
            catch (Exception e)
            {
                MoreSledders.Log.Once("Performance", "changing the upscaler", e);
            }
        }

        private void ApplyReflections()
        {
            var mode = reflections.Value;
            foreach (var probe in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None))
            {
                if (probe == null || probe.mode != UnityEngine.Rendering.ReflectionProbeMode.Realtime) continue;
                object[] orig;
                if (!probeOriginal.TryGetValue(probe, out orig))
                {
                    if (mode == "Game") continue;
                    probeOriginal[probe] = orig = new object[] { probe.resolution, probe.timeSlicingMode, probe.enabled };
                }
                if (mode == "Cheap")
                {
                    probe.enabled = (bool)orig[2];
                    if (probe.resolution > 64) probe.resolution = 64;
                    probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                }
                else if (mode == "Off") probe.enabled = false;
                else
                {
                    probe.resolution = (int)orig[0];
                    probe.timeSlicingMode = (ReflectionProbeTimeSlicingMode)orig[1];
                    probe.enabled = (bool)orig[2];
                    probeOriginal.Remove(probe);
                }
            }
        }

        private void RestoreAll()
        {
            var saved = knobs.Select(k => k.Pref.Value).ToArray();
            var savedUp = upscaler.Value;
            var savedRefl = reflections.Value;
            var savedFps = fpsCap.Value;
            var savedVsync = unlockVsync.Value;
            foreach (var k in knobs) k.Pref.SetSilently(-1f);
            upscaler.SetSilently("Game");
            reflections.SetSilently("Game");
            fpsCap.SetSilently(0f);
            unlockVsync.SetSilently(false);
            ApplyAll();
            for (int i = 0; i < knobs.Count; i++) knobs[i].Pref.SetSilently(saved[i]);
            upscaler.SetSilently(savedUp);
            reflections.SetSilently(savedRefl);
            fpsCap.SetSilently(savedFps);
            unlockVsync.SetSilently(savedVsync);
            farOverride = float.NaN;
        }

        public override void OnHud(Hud hud)
        {
            if (!this.hud.Value || frameCount < 10) return;
            if (Time.unscaledTime - hudAt > 0.25f) HudStats();
            hud.Readout("fps", "Frame rate", hudText);
            hud.Readout("ms", "Frame time", hudSub);
            hud.Graph(DrawFrames);
        }

        private void DrawFrames(Rect r)
        {
            var n = Mathf.Min(frameCount, 90);
            var bar = r.width / n;
            var floor = r.yMax - Draw.S(4);
            var tall = r.height - Draw.S(8);
            for (int i = 0; i < n; i++)
            {
                var f = frames[(frameIndex - n + i + frames.Length * 2) % frames.Length];
                var h = Mathf.Max(1f, Mathf.Clamp01(f / 0.05f) * tall);
                Draw.Round(new Rect(r.x + i * bar, floor - h, Mathf.Max(1f, bar - 0.5f), h), f > hudAvg * 1.8f ? Theme.Danger : Theme.Soft, 0f);
            }
        }

        private void HudStats()
        {
            hudAt = Time.unscaledTime;
            var n = frameCount;
            var sum = 0f;
            for (int i = 0; i < n; i++)
            {
                sorted[i] = frames[i];
                sum += frames[i];
            }
            Array.Sort(sorted, 0, n);
            hudAvg = sum / n;
            var from = Mathf.FloorToInt(n * 0.99f);
            var worstSum = 0f;
            for (int i = from; i < n; i++) worstSum += sorted[i];
            var worst = from < n ? worstSum / (n - from) : sorted[n - 1];
            hudText = Mathf.RoundToInt(1f / Mathf.Max(hudAvg, 0.0001f)) + " fps";
            hudSub = (hudAvg * 1000f).ToString("0.0") + " ms, slowest 1% at " + Mathf.RoundToInt(1f / Mathf.Max(worst, 0.0001f)) + " fps";
        }

        public override void OnMenu(Page p)
        {
            p.Section("Presets");
            var preset = p.ButtonGrid(5, new[] { "Game", "Quality", "Balanced", "Fast", "Potato" },
                new[] { "no changes", "sharper, heavier", "light gains", "big gains", "max fps" });
            if (preset >= 0) ApplyPreset(preset);
            p.Toggle(hud);

            p.Section("Resolution");
            DrawKnob(p, knobs[0]);
            p.Choice(upscaler);
            DrawKnob(p, knobs[1]);

            p.Section("Shadows and AA");
            DrawKnob(p, knobs[2]);
            DrawKnob(p, knobs[3]);
            DrawKnob(p, knobs[4]);

            p.Section("World detail");
            for (int i = 5; i < knobs.Count; i++) DrawKnob(p, knobs[i]);
            p.Choice(reflections);

            p.Section("Frame rate");
            p.Slider(fpsCap, " fps");
            p.Toggle(unlockVsync);
        }

        private void DrawKnob(Page p, Knob k)
        {
            var overridden = k.Pref.Value >= 0f;
            var game = !float.IsNaN(k.Original) ? k.Original : k.Get();
            var shown = overridden ? k.Pref.Value : (float.IsNaN(game) ? k.Min : game);
            var hint = k.Hint;
            if (!float.IsNaN(game)) hint = (overridden ? "The game uses " + game.ToString(k.Format) + k.Suffix + "." : "That's what the game uses.") + (k.Hint != null ? " " + k.Hint + "." : "");
            var next = p.Slider(k.Label, Mathf.Clamp(shown, k.Min, k.Max), k.Min, k.Max, k.Format, float.IsNaN(game) ? float.NaN : game, hint, k.Suffix);
            if (Math.Abs(next - shown) > 0.00001f)
            {
                if (!float.IsNaN(game) && Math.Abs(next - game) < 0.00001f) k.Pref.Value = -1f;
                else k.Pref.Value = next;
                nextApply = 0f;
            }
        }

        private void ApplyPreset(int preset)
        {
            float[] v;
            string up = "Game", refl = "Game";
            switch (preset)
            {
                case 1: v = new[] { 1.2f, -1f, 300f, 4f, -1f, -1f, 2f, 150f, 1f, -1f, 3f }; refl = "Game"; break;
                case 2: v = new[] { 0.85f, 0.8f, 150f, 2f, -1f, -1f, -1f, 80f, 0.75f, -1f, -1f }; up = "FSR"; break;
                case 3: v = new[] { 0.72f, 0.85f, 90f, 2f, 1f, -1f, 0.8f, 55f, 0.5f, -1f, 10f }; up = "FSR"; refl = "Cheap"; break;
                case 4: v = new[] { 0.5f, 0.9f, 40f, 1f, 1f, 2500f, 0.5f, 20f, 0.2f, 800f, 25f }; up = "FSR"; refl = "Off"; break;
                default: v = Enumerable.Repeat(-1f, knobs.Count).ToArray(); break;
            }
            for (int i = 0; i < knobs.Count && i < v.Length; i++) knobs[i].Pref.Value = v[i];
            upscaler.Value = up;
            reflections.Value = refl;
            nextApply = 0f;
            Toasts.Show(new[] { "Game graphics", "Quality preset", "Balanced preset", "Fast preset", "Potato preset" }[preset], Toasts.Kind.Good);
        }
    }
}
