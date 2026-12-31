using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MoreSledders
{
    internal sealed class RidePhoto
    {
        private static readonly string[,] keyRows =
        {
            { "Mouse", "look" },
            { "WASD", "move" },
            { "Space, Ctrl", "up, down" },
            { "Shift", "faster" },
            { "Q, E", "roll" },
            { "Wheel", "zoom" },
            { "-, =", "exposure" },
            { "F", "depth of field" },
            { "R", "level the camera" },
            { "Click, Enter", "save shot" },
            { "Tab", "hide this" },
            { "Esc", "leave" }
        };

        private static readonly string[,] padRows =
        {
            { "Sticks", "move, look" },
            { "R2, L2", "up, down" },
            { "L3", "faster" },
            { "L1, R1", "roll" },
            { "D-pad up, down", "zoom" },
            { "D-pad left, right", "exposure" },
            { "Square", "depth of field" },
            { "Triangle", "level the camera" },
            { "Cross", "save shot" },
            { "Options", "hide this" },
            { "Circle", "leave" }
        };

        private readonly RideCheats mod;
        internal bool Active;
        private int enteredFrame = -1;

        private Camera cam;
        private Behaviour brain;
        private bool brainWas;
        private Vector3 savedCamPos;
        private Quaternion savedCamRot;
        private float savedFov;
        private bool froze;
        private CursorLockMode savedLock;
        private bool savedVisible, savedMuted;

        private Vector3 pos, wantPos;
        private float yaw, pitch, roll, wantYaw, wantPitch, wantRoll, fov, wantFov;
        private float focus = 10f;
        private bool hints = true;

        private bool blockHeld;
        private float unblockAt;

        private bool shotWanted;
        private float shotNotBefore;
        private int shotFrame = -10;
        private float flashAt = -10f, savedAt = -10f;
        internal string LastShot;
        private string savedText;

        private readonly object hudToken = new object();
        private object hud;
        private readonly List<object> roots = new List<object>();
        private readonly List<Canvas> canvases = new List<Canvas>();
        private static PropertyInfo visibleProp;

        private GameObject volumeObject;
        private VolumeProfile profile;
        private DepthOfField dof;
        private ColorAdjustments color;

        private static MethodInfo capture;
        private static bool captureLooked;

        private string status;
        private int statusKey = int.MinValue;

        internal RidePhoto(RideCheats mod)
        {
            this.mod = mod;
        }

        internal static string ShotsDir { get { return Path.Combine(Boot.Root, "Shots"); } }

        private static float Wrap(float a)
        {
            return a > 180f ? a - 360f : a;
        }

        private Quaternion Rotation { get { return Quaternion.Euler(pitch, yaw, roll); } }

        internal void Toggle()
        {
            if (Active) Exit();
            else Enter();
        }

        internal void Enter()
        {
            if (Active) return;
            cam = Camera.main;
            if (cam == null)
            {
                Toasts.Show("No camera yet", Toasts.Kind.Error);
                return;
            }
            brain = FindBrain(cam);
            brainWas = brain != null && brain.enabled;
            if (brain != null) brain.enabled = false;
            var t = cam.transform;
            savedCamPos = t.position;
            savedCamRot = t.rotation;
            savedFov = cam.fieldOfView;
            pos = wantPos = savedCamPos;
            var e = savedCamRot.eulerAngles;
            yaw = wantYaw = e.y;
            pitch = wantPitch = Wrap(e.x);
            roll = wantRoll = Wrap(e.z);
            fov = wantFov = savedFov;
            froze = mod.PhotoFreeze.Value;
            if (froze)
            {
                Timescale.Frozen = true;
                Timescale.Tick();
            }
            savedLock = Cursor.lockState;
            savedVisible = Cursor.visible;
            savedMuted = Toasts.Muted;
            InputBlock.Set("photo", true);
            blockHeld = true;
            if (mod.PhotoHideHud.Value) HideHud();
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            Active = true;
            enteredFrame = Time.frameCount;
            shotWanted = false;
            hints = true;
            focus = mod.PhotoFocus.Value;
            float d;
            if (AutoFocus(out d)) focus = d;
        }

        internal void Exit()
        {
            if (!Active) return;
            Active = false;
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            if (froze)
            {
                Timescale.Frozen = false;
                Timescale.Tick();
                froze = false;
            }
            if (cam != null)
            {
                cam.fieldOfView = savedFov;
                cam.transform.SetPositionAndRotation(savedCamPos, savedCamRot);
            }
            if (brain != null) brain.enabled = brainWas;
            brain = null;
            cam = null;
            ShowHud();
            if (volumeObject != null) volumeObject.SetActive(false);
            if (!Menu.IsOpen)
            {
                Cursor.lockState = savedLock;
                Cursor.visible = savedVisible;
            }
            Toasts.Muted = savedMuted;
            shotWanted = false;
            unblockAt = Time.unscaledTime + 0.25f;
        }

        internal void Shutdown()
        {
            Exit();
            if (blockHeld) InputBlock.Set("photo", false);
            blockHeld = false;
            if (volumeObject != null) UnityEngine.Object.Destroy(volumeObject);
            if (profile != null) UnityEngine.Object.Destroy(profile);
            volumeObject = null;
            profile = null;
        }

        internal void Shoot()
        {
            if (!Active) return;
            shotWanted = true;
            if (Menu.IsOpen)
            {
                Menu.SetOpen(false);
                shotNotBefore = Time.unscaledTime + 0.3f;
            }
        }

        private bool ExitPressed()
        {
            return Keys.Pressed(Key.Escape) || Keys.Pressed(mod.PhotoKey.Value) || Pad.Pressed(PadButton.Circle) || Pad.Pressed(mod.PhotoPad.Value);
        }

        private bool ExitHeld()
        {
            return Keys.Held(Key.Escape) || Keys.Held(mod.PhotoKey.Value) || Pad.Held(PadButton.Circle) || Pad.Held(mod.PhotoPad.Value);
        }

        internal void Tick()
        {
            if (!Active)
            {
                if (blockHeld && Time.unscaledTime >= unblockAt && !ExitHeld())
                {
                    InputBlock.Set("photo", false);
                    blockHeld = false;
                }
                return;
            }
            if (cam == null || !cam.isActiveAndEnabled)
            {
                Exit();
                return;
            }
            if (brain != null && brain.enabled) brain.enabled = false;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (!Menu.IsOpen && !DevConsole.Visible && !Wheel.Showing)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                if (Time.frameCount != enteredFrame)
                {
                    if (ExitPressed())
                    {
                        Exit();
                        return;
                    }
                    Controls(dt);
                }
            }
            var k = 1f - Mathf.Exp(-14f * dt);
            pos = Vector3.Lerp(pos, wantPos, k);
            yaw = Mathf.Lerp(yaw, wantYaw, k);
            pitch = Mathf.Lerp(pitch, wantPitch, k);
            roll = Mathf.Lerp(roll, wantRoll, k);
            fov = Mathf.Lerp(fov, wantFov, k);
            float d;
            if (mod.PhotoDof.Value && mod.PhotoAutofocus.Value)
            {
                if (AutoFocus(out d)) focus = Mathf.Lerp(focus, d, 1f - Mathf.Exp(-10f * dt));
            }
            else focus = mod.PhotoFocus.Value;
            UpdateVolume();
            if (shotWanted && !Menu.IsOpen && !DevConsole.Visible && Time.unscaledTime >= shotNotBefore) Capture();
        }

        private void Controls(float dt)
        {
            var look = Vector2.zero;
            var move = Vector3.zero;
            var fast = false;
            var rollIn = 0f;
            var zoom = 0f;
            var expo = 0f;
            try
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    look += mouse.delta.ReadValue() * 0.09f;
                    var wheel = mouse.scroll.ReadValue().y;
                    if (Math.Abs(wheel) > 0.01f) wantFov = Mathf.Clamp(wantFov * (wheel > 0f ? 1f / 1.1f : 1.1f), 4f, 120f);
                    if (mouse.leftButton.wasPressedThisFrame) shotWanted = true;
                }
            }
            catch
            {
            }
            if (Keys.Held(Key.W)) move.z += 1f;
            if (Keys.Held(Key.S)) move.z -= 1f;
            if (Keys.Held(Key.D)) move.x += 1f;
            if (Keys.Held(Key.A)) move.x -= 1f;
            if (Keys.Held(Key.Space)) move.y += 1f;
            if (Keys.Held(Key.LeftCtrl)) move.y -= 1f;
            if (Keys.Held(Key.Q)) rollIn += 1f;
            if (Keys.Held(Key.E)) rollIn -= 1f;
            if (Keys.Held(Key.Minus)) expo -= 1f;
            if (Keys.Held(Key.Equals)) expo += 1f;
            fast = Keys.Held(Key.LeftShift);
            if (Keys.Pressed(Key.Enter)) shotWanted = true;
            if (Keys.Pressed(Key.F)) mod.PhotoDof.Value = !mod.PhotoDof.Value;
            if (Keys.Pressed(Key.Tab)) hints = !hints;
            if (Keys.Pressed(Key.R)) Level();
            var pad = Pad.Current;
            if (pad != null)
            {
                try
                {
                    var ls = pad.leftStick.ReadValue();
                    var rs = pad.rightStick.ReadValue();
                    if (ls.sqrMagnitude > 0.02f) move += new Vector3(ls.x, 0f, ls.y);
                    if (rs.sqrMagnitude > 0.02f) look += rs * 150f * dt;
                    move.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                    if (pad.leftStickButton.isPressed) fast = true;
                    if (pad.leftShoulder.isPressed) rollIn += 1f;
                    if (pad.rightShoulder.isPressed) rollIn -= 1f;
                    if (pad.dpad.up.isPressed) zoom -= 1f;
                    if (pad.dpad.down.isPressed) zoom += 1f;
                    if (pad.dpad.left.isPressed) expo -= 1f;
                    if (pad.dpad.right.isPressed) expo += 1f;
                }
                catch
                {
                }
                if (Pad.Pressed(PadButton.Cross)) shotWanted = true;
                if (Pad.Pressed(PadButton.Square)) mod.PhotoDof.Value = !mod.PhotoDof.Value;
                if (Pad.Pressed(PadButton.Options)) hints = !hints;
                if (Pad.Pressed(PadButton.Triangle)) Level();
            }
            var sens = mod.PhotoLook.Value * Mathf.Clamp(wantFov / 60f, 0.1f, 1.5f);
            wantYaw += look.x * sens;
            wantPitch = Mathf.Clamp(wantPitch - look.y * sens, -89f, 89f);
            wantRoll += rollIn * 45f * dt;
            if (zoom != 0f) wantFov = Mathf.Clamp(wantFov * Mathf.Pow(1.8f, zoom * dt), 4f, 120f);
            if (expo != 0f)
            {
                var e = mod.PhotoExposure;
                e.Value = Mathf.Clamp(Mathf.Round((e.Value + expo * 1.5f * dt) * 100f) / 100f, e.Min, e.Max);
            }
            if (move.sqrMagnitude > 1f) move.Normalize();
            var basis = Quaternion.Euler(wantPitch, wantYaw, 0f);
            wantPos += (basis * new Vector3(move.x, 0f, move.z) + Vector3.up * move.y) * mod.PhotoSpeed.Value * (fast ? 4f : 1f) * dt;
        }

        private void Level()
        {
            wantRoll = 0f;
            wantFov = savedFov;
        }

        private bool AutoFocus(out float distance)
        {
            distance = 0f;
            RaycastHit hit;
            try
            {
                if (!Physics.Raycast(pos, Rotation * Vector3.forward, out hit, 3000f, ~0, QueryTriggerInteraction.Ignore)) return false;
            }
            catch
            {
                return false;
            }
            distance = Mathf.Max(0.3f, hit.distance);
            return true;
        }

        private static float Focal(float verticalFov)
        {
            return Mathf.Clamp(18f / Mathf.Tan(Mathf.Clamp(verticalFov, 1f, 170f) * 0.5f * Mathf.Deg2Rad), 10f, 300f);
        }

        private void UpdateVolume()
        {
            var dofOn = mod.PhotoDof.Value;
            var exposure = mod.PhotoExposure.Value;
            if (!dofOn && Math.Abs(exposure) <= 0.001f)
            {
                if (volumeObject != null && volumeObject.activeSelf) volumeObject.SetActive(false);
                return;
            }
            if (volumeObject == null)
            {
                volumeObject = new GameObject("More Sledders photo");
                UnityEngine.Object.DontDestroyOnLoad(volumeObject);
                volumeObject.hideFlags = HideFlags.HideAndDontSave;
                var volume = volumeObject.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 20000f;
                volume.weight = 1f;
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.hideFlags = HideFlags.HideAndDontSave;
                volume.sharedProfile = profile;
                dof = profile.Add<DepthOfField>(false);
                color = profile.Add<ColorAdjustments>(false);
            }
            if (!volumeObject.activeSelf) volumeObject.SetActive(true);
            dof.active = dofOn;
            dof.mode.overrideState = dofOn;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.overrideState = dofOn;
            dof.focusDistance.value = focus;
            dof.aperture.overrideState = dofOn;
            dof.aperture.value = mod.PhotoAperture.Value;
            dof.focalLength.overrideState = dofOn;
            dof.focalLength.value = Focal(fov);
            color.active = true;
            color.postExposure.overrideState = Math.Abs(exposure) > 0.001f;
            color.postExposure.value = exposure;
        }

        private static MethodInfo CaptureMethod()
        {
            if (captureLooked) return capture;
            captureLooked = true;
            try
            {
                var type = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule") ?? R.T("UnityEngine.ScreenCapture");
                if (type != null) capture = type.GetMethod("CaptureScreenshot", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(int) }, null);
            }
            catch (Exception e)
            {
                Log.Warn("Ride", "ScreenCapture lookup failed: " + e.Message);
            }
            return capture;
        }

        private void Capture()
        {
            shotWanted = false;
            var m = CaptureMethod();
            if (m == null)
            {
                savedText = "This game build cannot save screenshots";
                savedAt = Time.unscaledTime;
                return;
            }
            try
            {
                var dir = ShotsDir;
                Directory.CreateDirectory(dir);
                var name = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
                var path = Path.Combine(dir, name + ".png");
                for (int n = 2; File.Exists(path); n++) path = Path.Combine(dir, name + "-" + n + ".png");
                var size = mod.PhotoShotSize.Value == "2x" ? 2 : 1;
                m.Invoke(null, new object[] { path, size });
                shotFrame = Time.frameCount;
                flashAt = Time.unscaledTime;
                savedAt = Time.unscaledTime;
                LastShot = Path.GetFileName(path);
                savedText = "Saved " + LastShot;
                Log.Info("Ride", "Saved shot " + path + (size > 1 ? " at 2x" : ""));
            }
            catch (Exception e)
            {
                savedText = "Could not save the shot";
                savedAt = Time.unscaledTime;
                Log.Warn("Ride", "Screenshot failed: " + (e.InnerException ?? e).Message);
            }
        }

        private static Behaviour FindBrain(Camera c)
        {
            foreach (var b in c.GetComponents<Behaviour>())
                if (b != null && b.GetType().Name == "CinemachineBrain") return b;
            return null;
        }

        private static object Singleton(Type type)
        {
            foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.FieldType != type) continue;
                var v = f.GetValue(null);
                if (R.Alive(v)) return v;
            }
            return null;
        }

        private void HideHud()
        {
            try
            {
                var type = R.T("HudVisibilityController");
                hud = type == null ? null : Singleton(type);
                var request = type == null ? null : R.Method(type, "RequestHideHud", typeof(object));
                if (hud != null && request != null) request.Invoke(hud, new[] { hudToken });
                else hud = null;
            }
            catch (Exception e)
            {
                hud = null;
                Log.Warn("Ride", "Game HUD hide failed: " + (e.InnerException ?? e).Message);
            }
            try
            {
                var docType = R.T("UnityEngine.UIElements.UIDocument");
                var docs = docType == null ? null : UnityEngine.Object.FindObjectsByType(docType, FindObjectsSortMode.None);
                if (docs != null)
                    foreach (var o in docs)
                    {
                        var b = o as Behaviour;
                        if (b == null || !b.isActiveAndEnabled) continue;
                        var root = R.Get(o, "rootVisualElement");
                        if (root == null) continue;
                        if (visibleProp == null) visibleProp = root.GetType().GetProperty("visible", BindingFlags.Public | BindingFlags.Instance);
                        if (visibleProp == null) break;
                        if (!(bool)visibleProp.GetValue(root, null)) continue;
                        visibleProp.SetValue(root, false, null);
                        roots.Add(root);
                    }
            }
            catch (Exception e)
            {
                Log.Warn("Ride", "UI hide failed: " + e.Message);
            }
            try
            {
                foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (canvas == null || !canvas.enabled || !canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
                    canvas.enabled = false;
                    canvases.Add(canvas);
                }
            }
            catch
            {
            }
        }

        private void ShowHud()
        {
            if (hud != null && R.Alive(hud))
            {
                try
                {
                    var release = R.Method(hud.GetType(), "ReleaseHideRequest", typeof(object));
                    if (release != null) release.Invoke(hud, new[] { hudToken });
                }
                catch (Exception e)
                {
                    Log.Warn("Ride", "Game HUD show failed: " + (e.InnerException ?? e).Message);
                }
            }
            hud = null;
            foreach (var root in roots)
            {
                try { visibleProp.SetValue(root, true, null); }
                catch { }
            }
            roots.Clear();
            foreach (var canvas in canvases)
                if (canvas != null) canvas.enabled = true;
            canvases.Clear();
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera c)
        {
            if (!Active || c == null || c != cam) return;
            Apply();
        }

        internal void Late()
        {
            if (!Active || cam == null) return;
            Apply();
            Toasts.Muted = true;
        }

        private void Apply()
        {
            cam.transform.SetPositionAndRotation(pos, Rotation);
            cam.fieldOfView = fov;
        }

        private string Status()
        {
            var f = Mathf.RoundToInt(fov);
            var ap = Mathf.RoundToInt(mod.PhotoAperture.Value * 10f);
            var fd = Mathf.RoundToInt(focus * 10f);
            var ex = Mathf.RoundToInt(mod.PhotoExposure.Value * 10f);
            var key = ((f * 397 + (mod.PhotoDof.Value ? ap : -1)) * 397 + (mod.PhotoDof.Value ? fd : -1)) * 397 + ex;
            if (key == statusKey && status != null) return status;
            statusKey = key;
            var s = "FOV " + f;
            if (mod.PhotoDof.Value) s += ", f/" + (ap / 10f).ToString("0.0", CultureInfo.InvariantCulture) + " at " + (focus < 10f ? (fd / 10f).ToString("0.0", CultureInfo.InvariantCulture) : Mathf.RoundToInt(focus).ToString(CultureInfo.InvariantCulture)) + " m";
            if (ex != 0) s += ", exposure " + (ex > 0 ? "+" : "") + (ex / 10f).ToString("0.0", CultureInfo.InvariantCulture);
            status = s;
            return s;
        }

        internal void DrawHud()
        {
            if (!Active || Time.frameCount == shotFrame) return;
            var flash = Time.unscaledTime - flashAt;
            if (flash < 0.3f && Time.frameCount > shotFrame)
                Draw.Box(new Rect(0f, 0f, Screen.width, Screen.height), new Color(1f, 1f, 1f, 0.4f * (1f - flash / 0.3f)), 0f);
            var saved = Time.unscaledTime - savedAt < 3f && savedText != null;
            var m = Draw.S(24f);
            if (!hints)
            {
                if (saved) RideHud.Line(new Rect(m, m, Draw.S(700f), Draw.S(24f)), savedText, 15f, Theme.Good, Anchor.Left);
                return;
            }
            var rows = Pad.Active ? padRows : keyRows;
            var count = rows.GetLength(0);
            var line = Draw.S(23f);
            var inner = Draw.S(14f);
            var keyW = Draw.S(150f);
            var w = Draw.S(330f);
            var h = inner * 2f + Draw.S(52f) + count * line + (saved ? line + Draw.S(6f) : 0f);
            var r = new Rect(m, m, w, h);
            Draw.Box(r, Theme.Fade(Theme.Window, 0.9f), 0f);
            Draw.Bevel(r, Theme.Light, Theme.Dark);
            var x = r.x + inner;
            var y = r.y + inner;
            Draw.Text(new Rect(x, y, w - inner * 2f, Draw.S(22f)), "Photo mode", 15f, Theme.Text, Anchor.Left, true);
            y += Draw.S(24f);
            Draw.Text(new Rect(x, y, w - inner * 2f, Draw.S(20f)), Status(), 15f, Theme.Accent);
            y += Draw.S(28f);
            for (int i = 0; i < count; i++)
            {
                Draw.Text(new Rect(x, y, keyW, line), rows[i, 0], 15f, Theme.Text, Anchor.Left, true);
                Draw.Text(new Rect(x + keyW, y, w - keyW - inner * 2f, line), rows[i, 1], 15f, Theme.Muted);
                y += line;
            }
            if (saved)
            {
                y += Draw.S(6f);
                Draw.Text(new Rect(x, y, w - inner * 2f, line), savedText, 15f, Theme.Good);
            }
        }
    }
}
