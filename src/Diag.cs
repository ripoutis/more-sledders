using System;
using System.Collections;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace MoreSledders
{
    internal static class Diag
    {
        private static bool done;

        internal static void Tick()
        {
            if (done || !Game.HasSled) return;
            done = true;
            if (Environment.GetEnvironmentVariable("MORESLEDDERS_DIAG") != "1") return;
            try { Dump(); }
            catch (Exception e) { Log.Warn("Diag", e.ToString()); }
        }

        private static void Dump()
        {
            var sb = new StringBuilder();
            var rp = GraphicsSettings.currentRenderPipeline;
            sb.AppendLine("pipeline " + (rp == null ? "null" : rp.GetType().FullName + " " + rp.name));
            if (rp != null)
                foreach (var p in rp.GetType().GetProperties().Where(p => p.GetIndexParameters().Length == 0))
                {
                    object v;
                    try { v = p.GetValue(rp, null); }
                    catch (Exception e)
                    {
                        sb.AppendLine("  " + p.Name + " can't be read: " + (e.InnerException ?? e).Message);
                        continue;
                    }
                    if (v is float || v is int || v is bool || v is Enum) sb.AppendLine("  " + p.Name + " = " + v + (p.CanWrite ? " (rw)" : ""));
                }
            sb.AppendLine("quality " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " lodBias " + QualitySettings.lodBias + " maxLOD " + QualitySettings.maximumLODLevel + " vsync " + QualitySettings.vSyncCount + " fps " + Application.targetFrameRate);
            var cam = Camera.main;
            if (cam != null) sb.AppendLine("camera " + cam.name + " far " + cam.farClipPlane + " fov " + cam.fieldOfView + " clear " + cam.clearFlags);
            sb.AppendLine("skybox " + (RenderSettings.skybox == null ? "null" : RenderSettings.skybox.name + " / " + RenderSettings.skybox.shader.name) + " fog " + RenderSettings.fog + " " + RenderSettings.fogMode + " " + RenderSettings.fogDensity);
            foreach (var n in new[] { "Skybox/Procedural", "Skybox/Cubemap", "Skybox/Panoramic", "Skybox/6 Sided", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Lit", "Unlit/Color", "Sprites/Default", "Hidden/Internal-Colored", "UI/Default" })
                sb.AppendLine("  shader " + n + " " + (Shader.Find(n) != null));
            var shaders = Resources.FindObjectsOfTypeAll<Shader>().Select(s => s.name).Where(n => n.IndexOf("sky", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("azure", StringComparison.OrdinalIgnoreCase) >= 0).Distinct().OrderBy(n => n);
            sb.AppendLine("sky shaders: " + string.Join(", ", shaders.ToArray()));
            if (RenderSettings.skybox != null)
            {
                var m = RenderSettings.skybox;
                var s = m.shader;
                for (int i = 0; i < s.GetPropertyCount(); i++) sb.AppendLine("  skyprop " + s.GetPropertyName(i) + " " + s.GetPropertyType(i));
            }
            var azure = R.Instance("UnityEngine.AzureSky.AzureCoreSystem");
            var ws = R.Call(azure, "get_weatherSystem", Type.EmptyTypes);
            var groups = R.Call(ws, "get_weatherPropertyGroupList", Type.EmptyTypes) as IList;
            if (groups != null)
                foreach (var g in groups)
                {
                    sb.AppendLine("azure group " + R.Call(g, "get_name", Type.EmptyTypes));
                    var props = R.Call(g, "get_weatherPropertyList", Type.EmptyTypes) as IList;
                    if (props == null) continue;
                    foreach (var p in props)
                        sb.AppendLine("   " + R.Call(p, "get_name", Type.EmptyTypes) + " type=" + R.Call(p, "get_propertyType", Type.EmptyTypes) + " target=" + R.Call(p, "get_targetType", Type.EmptyTypes) + " name=" + R.Call(p, "get_targetPropertyName", Type.EmptyTypes));
                }
            foreach (var v in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                var prof = v.sharedProfile;
                sb.AppendLine("volume " + v.name + " global " + v.isGlobal + " prio " + v.priority + " w " + v.weight + " " + (prof == null ? "" : string.Join(",", prof.components.Select(c => c.GetType().Name + (c.active ? "" : "(off)")).ToArray())));
            }
            foreach (var t in Terrain.activeTerrains)
                sb.AppendLine("terrain " + t.name + " pixelErr " + t.heightmapPixelError + " basemap " + t.basemapDistance + " detailDist " + t.detailObjectDistance + " detailDens " + t.detailObjectDensity + " treeDist " + t.treeDistance + " billboard " + t.treeBillboardDistance + " drawInstanced " + t.drawInstanced);
            var probes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None);
            foreach (var p in probes) sb.AppendLine("probe " + p.name + " mode " + p.mode + " refresh " + p.refreshMode + " slicing " + p.timeSlicingMode + " res " + p.resolution);
            sb.AppendLine("azure refreshRate " + R.Call(azure, "get_refreshRate", Type.EmptyTypes) + " mode " + R.Call(azure, "get_coreUpdateMode", Type.EmptyTypes));
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            sb.AppendLine("lights " + lights.Length + " shadowed " + lights.Count(l => l.shadows != LightShadows.None));
            var gpui = R.T("GPUInstancer.GPUInstancerManager");
            if (gpui != null) sb.AppendLine("gpui managers " + UnityEngine.Object.FindObjectsByType(gpui, FindObjectsSortMode.None).Length);
            sb.AppendLine("screen " + Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode + " gfx " + SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName);
            foreach (var line in sb.ToString().Split('\n')) if (line.Trim().Length > 0) Log.Info("Diag", line.TrimEnd());
        }
    }
}
