using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MoreSledders
{
    internal sealed class VisualCheats : SleddersMod
    {
        public override string MenuTitle { get { return "Visuals"; } }
        public override int MenuOrder { get { return 25; } }

        private Pref<string> sky;
        private Pref<bool> customFov, noShake, noMotionBlur, noDof, noVignette, noGrain, noChromatic, matchFog;
        private Pref<float> fov, exposure, contrast, saturation, hue, temperature, bloom, skyBrightness, skySpin;

        private sealed class Painting
        {
            public string Theme;
            public Color32[] Pixels;
            public string Error;
            public volatile bool Done;
        }

        internal static string ShownSky { get; private set; }

        private Material skyMaterial;
        private Texture2D skyTexture;
        private Material originalSkybox;
        private bool skyActive;
        private const string GameSky = "Game sky";

        private string paintedTheme;
        private volatile Painting painting;
        private GameObject dome;
        private Material domeMaterial;
        private bool usingDome;
        private Color originalFog;
        private bool fogSaved;
        private float spin;
        private float lastEnvUpdate = -10f;

        private GameObject volumeObject;
        private VolumeProfile profile;
        private ColorAdjustments colorAdjust;
        private WhiteBalance whiteBalance;
        private Vignette vignette;
        private MotionBlur motionBlur;
        private DepthOfField dof;
        private FilmGrain grain;
        private ChromaticAberration chromatic;
        private Bloom bloomFx;
        private float nextShake;
        private readonly List<Behaviour> shakes = new List<Behaviour>();

        public override void OnLoad()
        {
            sky = Prefs.Choice("sky", "Game sky", SkyPainter.Themes, "Sky", "A painted sky also moves the clock to the hour its light belongs to, unless you hold the time yourself");
            skyBrightness = Prefs.Slider("sky_brightness", 1f, 0.2f, 2.5f, "Sky brightness", "0.00");
            skySpin = Prefs.Slider("sky_spin", 0f, 0f, 3f, "Sky rotation speed", "0.0", "Degrees per second");
            matchFog = Prefs.Toggle("match_fog", true, "Blend distant fog into the sky");
            customFov = Prefs.Toggle("custom_fov", false, "Custom field of view");
            fov = Prefs.Slider("fov", 70f, 40f, 120f, "Field of view", "0");
            noShake = Prefs.Toggle("no_shake", false, "No camera shake");
            noMotionBlur = Prefs.Toggle("no_motion_blur", false, "No motion blur");
            noDof = Prefs.Toggle("no_dof", false, "No depth of field");
            noVignette = Prefs.Toggle("no_vignette", false, "No vignette");
            noGrain = Prefs.Toggle("no_grain", false, "No film grain");
            noChromatic = Prefs.Toggle("no_chromatic", false, "No colour fringing");
            exposure = Prefs.Slider("exposure", 0f, -2f, 2f, "Exposure", "0.00");
            contrast = Prefs.Slider("contrast", 0f, -60f, 60f, "Contrast", "0");
            saturation = Prefs.Slider("saturation", 0f, -100f, 80f, "Saturation", "0");
            hue = Prefs.Slider("hue", 0f, -180f, 180f, "Hue shift", "0");
            temperature = Prefs.Slider("temperature", 0f, -60f, 60f, "Temperature", "0", "Negative is colder, positive warmer");
            bloom = Prefs.GameSlider("bloom", -1f, 0f, 3f, "Bloom", "0.00", "All the way left leaves it to the game");
        }

        public override void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        public override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RestoreSky();
            ShownSky = null;
            if (volumeObject != null) UnityEngine.Object.Destroy(volumeObject);
            volumeObject = null;
            profile = null;
            foreach (var b in shakes) if (b != null) b.enabled = true;
            shakes.Clear();
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera cam)
        {
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (customFov.Value && cam == Camera.main) cam.fieldOfView = fov.Value;
            if (usingDome && dome != null && cam == Camera.main)
            {
                dome.transform.position = cam.transform.position;
                var radius = Mathf.Max(100f, cam.farClipPlane * 0.9f);
                dome.transform.localScale = Vector3.one * radius;
            }
        }

        public override void OnUpdate()
        {
            UpdateSky();
            UpdateVolume();
            if (Time.unscaledTime >= nextShake)
            {
                nextShake = Time.unscaledTime + 1f;
                UpdateShake();
            }
        }

        private void UpdateShake()
        {
            var type = R.T("CameraShake");
            if (noShake.Value && type != null)
            {
                foreach (var o in UnityEngine.Object.FindObjectsByType(type, FindObjectsSortMode.None))
                {
                    var b = o as Behaviour;
                    if (b != null && b.enabled)
                    {
                        b.enabled = false;
                        if (!shakes.Contains(b)) shakes.Add(b);
                    }
                }
            }
            else if (!noShake.Value && shakes.Count > 0)
            {
                foreach (var b in shakes) if (b != null) b.enabled = true;
                shakes.Clear();
            }
        }

        private void UpdateSky()
        {
            var theme = sky.Value;
            if (theme == GameSky)
            {
                ShownSky = null;
                if (skyActive) RestoreSky();
                return;
            }
            var job = painting;
            if (job != null && job.Done)
            {
                painting = null;
                if (job.Error != null)
                {
                    Log.Error("Could not paint " + job.Theme + ": " + job.Error);
                    if (job.Theme == theme)
                    {
                        Toasts.Show("The " + theme + " sky could not be painted", Toasts.Kind.Error);
                        sky.Value = paintedTheme ?? GameSky;
                        return;
                    }
                }
                else if (job.Theme == theme) Upload(theme, job.Pixels);
            }
            if (paintedTheme != theme && painting == null)
            {
                if (SkyPhotos.Has(theme)) ShowPhoto(theme);
                else StartPaint(theme);
            }
            if (paintedTheme == null || (skyMaterial == null && domeMaterial == null)) return;
            ShownSky = paintedTheme;
            if (!skyActive)
            {
                originalSkybox = RenderSettings.skybox;
                skyActive = true;
            }
            spin = Mathf.Repeat(spin + skySpin.Value * Time.deltaTime, 360f);
            if (!usingDome)
            {
                if (RenderSettings.skybox != skyMaterial)
                {
                    if (RenderSettings.skybox != null && RenderSettings.skybox != skyMaterial) originalSkybox = RenderSettings.skybox;
                    RenderSettings.skybox = skyMaterial;
                    if (Time.unscaledTime - lastEnvUpdate > 5f)
                    {
                        lastEnvUpdate = Time.unscaledTime;
                        DynamicGI.UpdateEnvironment();
                    }
                }
                skyMaterial.SetFloat("_Exposure", skyBrightness.Value);
                skyMaterial.SetFloat("_Rotation", spin);
            }
            else
            {
                if (RenderSettings.skybox != null)
                {
                    originalSkybox = RenderSettings.skybox;
                    RenderSettings.skybox = null;
                }
                EnsureDome();
                var tint = new Color(skyBrightness.Value, skyBrightness.Value, skyBrightness.Value, 1f);
                domeMaterial.SetColor("_BaseColor", tint);
                domeMaterial.SetColor("_Color", tint);
                if (dome != null) dome.transform.rotation = Quaternion.Euler(0f, spin, 0f);
            }
            if (matchFog.Value)
            {
                if (!fogSaved)
                {
                    originalFog = RenderSettings.fogColor;
                    fogSaved = true;
                }
                RenderSettings.fogColor = SkyPainter.FogColor(paintedTheme) * Mathf.Min(1.2f, skyBrightness.Value);
            }
            else if (fogSaved)
            {
                RenderSettings.fogColor = originalFog;
                fogSaved = false;
            }
        }

        private void StartPaint(string theme)
        {
            var job = new Painting { Theme = theme };
            painting = job;
            var t = new Thread(() =>
            {
                try { job.Pixels = SkyPainter.Paint(theme, 2048, 1024); }
                catch (Exception e) { job.Error = e.ToString(); }
                job.Done = true;
            });
            t.IsBackground = true;
            t.Start();
        }

        private void ShowPhoto(string theme)
        {
            try { Show(theme, SkyPhotos.Load(theme)); }
            catch (Exception e)
            {
                Log.Error("Could not load " + theme + ": " + e);
                Toasts.Show("The " + theme + " sky could not be loaded", Toasts.Kind.Error);
                sky.Value = paintedTheme ?? GameSky;
            }
        }

        private void Upload(string theme, Color32[] pixels)
        {
            var texture = new Texture2D(2048, 1024, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Show(theme, texture);
        }

        private void Show(string theme, Texture2D texture)
        {
            texture.wrapModeU = TextureWrapMode.Repeat;
            texture.wrapModeV = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;
            if (skyTexture != null) UnityEngine.Object.Destroy(skyTexture);
            skyTexture = texture;
            paintedTheme = theme;
            if (skyMaterial == null && domeMaterial == null) BuildMaterial();
            if (skyMaterial != null) skyMaterial.SetTexture("_MainTex", skyTexture);
            if (domeMaterial != null)
            {
                domeMaterial.SetTexture("_BaseMap", skyTexture);
                domeMaterial.SetTexture("_MainTex", skyTexture);
            }
            if (!usingDome && skyActive) DynamicGI.UpdateEnvironment();
        }

        private void BuildMaterial()
        {
            var pano = Shader.Find("Skybox/Panoramic");
            if (pano != null)
            {
                skyMaterial = new Material(pano) { hideFlags = HideFlags.HideAndDontSave };
                skyMaterial.SetFloat("_Mapping", 1f);
                skyMaterial.SetFloat("_ImageType", 0f);
                skyMaterial.SetFloat("_Layout", 0f);
                usingDome = false;
                Log.Info("Sky uses Skybox/Panoramic");
                return;
            }
            foreach (var name in new[] { "Universal Render Pipeline/Unlit", "Unlit/Texture", "Sprites/Default", "UI/Default" })
            {
                var shader = Shader.Find(name);
                if (shader == null) continue;
                domeMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                domeMaterial.renderQueue = 1000;
                if (domeMaterial.HasProperty("_Cull")) domeMaterial.SetFloat("_Cull", 0f);
                if (domeMaterial.HasProperty("_ZWrite")) domeMaterial.SetFloat("_ZWrite", 0f);
                usingDome = true;
                Log.Info("Sky uses a dome with " + name);
                return;
            }
            Log.Warn("No shader available for custom skies");
            Toasts.Show("Custom skies are not supported in this build", Toasts.Kind.Error);
        }

        private void EnsureDome()
        {
            if (dome != null) return;
            dome = new GameObject("More Sledders Sky");
            UnityEngine.Object.DontDestroyOnLoad(dome);
            dome.hideFlags = HideFlags.HideAndDontSave;
            var filter = dome.AddComponent<MeshFilter>();
            filter.sharedMesh = SphereMesh();
            var renderer = dome.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = domeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Mesh SphereMesh()
        {
            const int lat = 48, lon = 96;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= lat; i++)
            {
                var v = (float)i / lat;
                var elev = (v - 0.5f) * Mathf.PI;
                for (int j = 0; j <= lon; j++)
                {
                    var u = (float)j / lon;
                    var az = u * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(az) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Sin(az) * Mathf.Cos(elev)));
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = i * (lon + 1) + j, b = a + lon + 1;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b);
                    tris.Add(b); tris.Add(a + 1); tris.Add(b + 1);
                }
            var mesh = new Mesh { name = "More Sledders Sky" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return mesh;
        }

        private void RestoreSky()
        {
            if (originalSkybox != null) RenderSettings.skybox = originalSkybox;
            if (dome != null) UnityEngine.Object.Destroy(dome);
            dome = null;
            if (fogSaved)
            {
                RenderSettings.fogColor = originalFog;
                fogSaved = false;
            }
            skyActive = false;
            DynamicGI.UpdateEnvironment();
        }

        private bool NeedsVolume()
        {
            return noMotionBlur.Value || noDof.Value || noVignette.Value || noGrain.Value || noChromatic.Value
                || Math.Abs(exposure.Value) > 0.001f || Math.Abs(contrast.Value) > 0.01f || Math.Abs(saturation.Value) > 0.01f
                || Math.Abs(hue.Value) > 0.01f || Math.Abs(temperature.Value) > 0.01f || bloom.Value >= 0f;
        }

        private void UpdateVolume()
        {
            if (!NeedsVolume())
            {
                if (volumeObject != null) volumeObject.SetActive(false);
                return;
            }
            if (volumeObject == null)
            {
                volumeObject = new GameObject("More Sledders Look");
                UnityEngine.Object.DontDestroyOnLoad(volumeObject);
                volumeObject.hideFlags = HideFlags.HideAndDontSave;
                var volume = volumeObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 10000f;
                volume.weight = 1f;
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.hideFlags = HideFlags.HideAndDontSave;
                volume.sharedProfile = profile;
                colorAdjust = profile.Add<ColorAdjustments>(false);
                whiteBalance = profile.Add<WhiteBalance>(false);
                vignette = profile.Add<Vignette>(false);
                motionBlur = profile.Add<MotionBlur>(false);
                dof = profile.Add<DepthOfField>(false);
                grain = profile.Add<FilmGrain>(false);
                chromatic = profile.Add<ChromaticAberration>(false);
                bloomFx = profile.Add<Bloom>(false);
            }
            volumeObject.SetActive(true);
            Set(colorAdjust.postExposure, exposure.Value, Math.Abs(exposure.Value) > 0.001f);
            Set(colorAdjust.contrast, contrast.Value, Math.Abs(contrast.Value) > 0.01f);
            Set(colorAdjust.saturation, saturation.Value, Math.Abs(saturation.Value) > 0.01f);
            Set(colorAdjust.hueShift, hue.Value, Math.Abs(hue.Value) > 0.01f);
            Set(whiteBalance.temperature, temperature.Value, Math.Abs(temperature.Value) > 0.01f);
            Set(vignette.intensity, 0f, noVignette.Value);
            Set(motionBlur.intensity, 0f, noMotionBlur.Value);
            Set(grain.intensity, 0f, noGrain.Value);
            Set(chromatic.intensity, 0f, noChromatic.Value);
            dof.mode.overrideState = noDof.Value;
            dof.mode.value = DepthOfFieldMode.Off;
            Set(bloomFx.intensity, Mathf.Max(0f, bloom.Value), bloom.Value >= 0f);
            colorAdjust.active = whiteBalance.active = vignette.active = motionBlur.active = dof.active = grain.active = chromatic.active = bloomFx.active = true;
        }

        private static void Set(VolumeParameter<float> p, float value, bool on)
        {
            p.overrideState = on;
            if (on) p.value = value;
        }

        public override void OnMenu(Page p)
        {
            p.Section("Sky", painting != null ? "painting " + painting.Theme : null);
            p.Choice(sky);
            if (sky.Value == "Galaxy") p.Note("Photo: ESO/S. Brunier, CC BY 4.0, turned, and faded at the horizon.");
            p.Slider(skyBrightness, "x");
            p.Slider(skySpin, "°/s");
            p.Toggle(matchFog);

            p.Section("View");
            p.Toggle(customFov);
            p.Slider(fov, "°");
            p.Toggle(noShake);

            p.Section("Blur and grain");
            p.Toggle(noMotionBlur);
            p.Toggle(noDof);
            p.Toggle(noVignette);
            p.Toggle(noGrain);
            p.Toggle(noChromatic);
            p.Slider(bloom);

            p.Section("Colours");
            var look = p.Buttons("Game", "Vivid", "Cinematic", "Frozen", "Golden", "Noir");
            if (look >= 0) ApplyLook(look);
            p.Slider(exposure);
            p.Slider(contrast);
            p.Slider(saturation);
            p.Slider(hue, "°");
            p.Slider(temperature);
        }

        private void ApplyLook(int look)
        {
            float e = 0f, c = 0f, s = 0f, h = 0f, t = 0f;
            switch (look)
            {
                case 1: c = 12f; s = 28f; break;
                case 2: e = -0.15f; c = 22f; s = -12f; t = 6f; break;
                case 3: c = 10f; s = -10f; t = -35f; break;
                case 4: e = 0.1f; c = 8f; s = 12f; t = 32f; break;
                case 5: c = 30f; s = -100f; break;
            }
            exposure.Value = e;
            contrast.Value = c;
            saturation.Value = s;
            hue.Value = h;
            temperature.Value = t;
        }
    }
}
