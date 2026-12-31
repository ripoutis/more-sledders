using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MoreSledders
{
    internal sealed class Flight
    {
        internal float Cruise;
        internal bool AlongView;
        internal bool Ghost;
        internal float LookSpeed = 1f;

        internal bool On { get; private set; }
        internal float Speed { get { return velocity.magnitude; } }
        internal bool Boosting { get; private set; }

        private const float Clearance = 1.1f;
        private static readonly RaycastHit[] hits = new RaycastHit[24];
        private readonly Dictionary<Rigidbody, bool> gravity = new Dictionary<Rigidbody, bool>();
        private readonly Dictionary<Collider, bool> colliders = new Dictionary<Collider, bool>();
        private Component sled;
        private Vector3 velocity;
        private Vector3 move;
        private float level = float.NaN;
        private float yaw, pitch, facing, bank, distance;
        private Component view;
        private Component director;
        private CursorLockMode cursorLock;
        private bool cursorVisible;
        private bool cursorHeld;

        internal bool Begin(float cruise)
        {
            var main = Game.Body;
            if (On || main == null) return On;
            if (Rider.Off) Rider.Remount();
            Rider.Hold("fly", true);
            sled = Game.Sled;
            On = true;
            Cruise = cruise;
            velocity = main.isKinematic ? Vector3.zero : main.linearVelocity;
            move = Vector3.zero;
            bank = 0f;
            foreach (var body in Game.Bodies)
            {
                if (body == null) continue;
                gravity[body] = body.useGravity;
                body.useGravity = false;
            }
            facing = Heading(main.rotation, yaw);
            yaw = facing;
            pitch = 0f;
            Lift(main);
            TakeCamera(main);
            InputBlock.SetDriving("fly", true);
            cursorLock = Cursor.lockState;
            cursorVisible = Cursor.visible;
            Motion.Carried();
            return true;
        }

        private static float Heading(Quaternion rotation, float fallback)
        {
            var forward = rotation * Vector3.forward;
            forward.y = 0f;
            return forward.sqrMagnitude < 0.01f ? fallback : Quaternion.LookRotation(forward).eulerAngles.y;
        }

        private void Lift(Rigidbody main)
        {
            float height;
            Vector3 normal;
            if (Under(main.position, out height, out normal) && height < Clearance + 0.6f) velocity.y = Mathf.Max(velocity.y, 4f);
        }

        internal void End(bool keepSpeed)
        {
            if (!On) return;
            On = false;
            Boosting = false;
            foreach (var pair in gravity)
                if (pair.Key != null) pair.Key.useGravity = pair.Value;
            gravity.Clear();
            RestoreColliders();
            InputBlock.SetDriving("fly", false);
            ReleaseCamera();
            ReleaseCursor();
            Motion.Carried();
            if (sled != null && ReferenceEquals(sled, Game.Sled))
            {
                var main = Game.Body;
                if (main != null && !main.isKinematic)
                {
                    main.angularVelocity = Vector3.zero;
                    Motion.Carry(main, keepSpeed ? velocity : Vector3.ClampMagnitude(velocity, 5f));
                    Unbury(main);
                }
            }
            Rider.Hold("fly", false);
            sled = null;
        }

        private static void Unbury(Rigidbody main)
        {
            Vector3 ground;
            if (!Game.GroundAt(new Vector2(main.position.x, main.position.z), out ground) || main.position.y > ground.y - 0.5f) return;
            Game.TeleportExact(ground + Vector3.up * 1.4f, main.rotation);
        }

        private void RestoreColliders()
        {
            foreach (var pair in colliders)
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            colliders.Clear();
        }

        private void ApplyGhost()
        {
            if (Ghost == colliders.Count > 0) return;
            if (!Ghost)
            {
                RestoreColliders();
                return;
            }
            foreach (var c in sled.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.isTrigger) continue;
                colliders[c] = c.enabled;
                c.enabled = false;
            }
        }

        private void TakeCamera(Rigidbody main)
        {
            var camera = Camera.main;
            if (camera == null) return;
            distance = Mathf.Clamp(Vector3.Distance(camera.transform.position, main.position), 5f, 9f);
            var viewType = R.T("VirtualCamera");
            var directorType = R.T("VirtualCameraManager");
            var follow = R.Method(directorType, "Follow", viewType, typeof(float), typeof(bool));
            director = directorType == null ? null : camera.GetComponent(directorType);
            if (!Compat.Need(viewType != null && follow != null && director != null, "Fly", "VirtualCameraManager.Follow", "Fly keeps the normal chase camera and steers by the sled's own heading"))
            {
                director = null;
                return;
            }
            if (view == null)
            {
                var holder = new GameObject("More Sledders fly camera");
                UnityEngine.Object.DontDestroyOnLoad(holder);
                view = holder.AddComponent(viewType);
            }
            R.Set(view, "zoom", 1f);
            R.Set(view, "fieldOfView", camera.fieldOfView);
            PlaceCamera(main);
            follow.Invoke(director, new object[] { view, 0.35f, false });
        }

        private void ReleaseCamera()
        {
            if (view == null) return;
            if (director != null)
            {
                var unfollow = R.Method(director.GetType(), "Unfollow", view.GetType(), typeof(float), typeof(bool));
                if (Compat.Need(unfollow != null, "Fly", "VirtualCameraManager.Unfollow", "the camera stays where Fly left it")) unfollow.Invoke(director, new object[] { view, 0.4f, false });
            }
            UnityEngine.Object.Destroy(view.gameObject, 1f);
            view = null;
            director = null;
        }

        private void HoldCursor(bool on)
        {
            if (on)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                cursorHeld = true;
            }
            else ReleaseCursor();
        }

        private void ReleaseCursor()
        {
            if (!cursorHeld) return;
            cursorHeld = false;
            if (Menu.IsOpen) return;
            Cursor.lockState = cursorLock;
            Cursor.visible = cursorVisible;
        }

        internal void Update(bool steering)
        {
            move = Vector3.zero;
            Boosting = false;
            if (!On) return;
            HoldCursor(steering && view != null);
            if (!steering) return;
            if (view != null) Look();
            if (Keys.Held(Key.W)) move.z += 1f;
            if (Keys.Held(Key.S)) move.z -= 1f;
            if (Keys.Held(Key.D)) move.x += 1f;
            if (Keys.Held(Key.A)) move.x -= 1f;
            if (Keys.Held(Key.Space)) move.y += 1f;
            if (Keys.Held(Key.LeftCtrl)) move.y -= 1f;
            Boosting = Keys.Held(Key.LeftShift);
            var pad = Pad.Current;
            if (pad != null)
            {
                var stick = pad.leftStick.ReadValue();
                move.x += stick.x;
                move.z += stick.y;
                move.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                Boosting |= pad.leftStickButton.isPressed;
            }
            move = Vector3.ClampMagnitude(move, 1f);
        }

        private void Look()
        {
            var look = Vector2.zero;
            var mouse = Mouse.current;
            if (mouse != null) look = mouse.delta.ReadValue() * 0.09f;
            var pad = Pad.Current;
            if (pad != null) look += pad.rightStick.ReadValue() * (150f * Time.unscaledDeltaTime);
            yaw = Mathf.Repeat(yaw + look.x * LookSpeed, 360f);
            pitch = Mathf.Clamp(pitch - look.y * LookSpeed, -80f, 80f);
        }

        internal bool Scroll(float min, float max)
        {
            var mouse = Mouse.current;
            var wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (Math.Abs(wheel) < 0.01f) return false;
            Cruise = Mathf.Clamp(Mathf.Round(Cruise * (wheel > 0f ? 1.2f : 1f / 1.2f)), min, max);
            return true;
        }

        internal void LateUpdate()
        {
            var main = Game.Body;
            if (On && view != null && main != null) PlaceCamera(main);
        }

        private void PlaceCamera(Rigidbody main)
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var pivot = main.transform.position + Vector3.up * 1.7f;
            var back = rotation * Vector3.back;
            var reach = distance + Mathf.Clamp01(velocity.magnitude / 80f) * 2f;
            RaycastHit hit;
            if (Ground(pivot, back, reach + 0.5f, true, out hit)) reach = Mathf.Max(1.5f, hit.distance - 0.5f);
            view.transform.SetPositionAndRotation(pivot + back * reach, rotation);
        }

        private static bool Ground(Vector3 from, Vector3 direction, float reach, bool terrainOnly, out RaycastHit best)
        {
            best = default(RaycastHit);
            var count = Physics.RaycastNonAlloc(from, direction, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            var nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= nearest || hits[i].collider.attachedRigidbody != null) continue;
                if (terrainOnly && !(hits[i].collider is TerrainCollider)) continue;
                nearest = hits[i].distance;
                best = hits[i];
            }
            return nearest < float.MaxValue;
        }

        private static bool Under(Vector3 position, out float height, out Vector3 normal)
        {
            RaycastHit hit;
            height = float.MaxValue;
            normal = Vector3.up;
            if (!Ground(position + Vector3.up * 3f, Vector3.down, 60f, false, out hit)) return false;
            var snow = hit.collider is TerrainCollider ? Game.SnowTop(position.x, position.z) : float.NaN;
            height = position.y - (float.IsNaN(snow) ? hit.point.y : Mathf.Max(hit.point.y, snow));
            normal = hit.normal;
            return true;
        }

        internal void Step(float dt)
        {
            if (!On) return;
            if (!ReferenceEquals(sled, Game.Sled))
            {
                End(true);
                return;
            }
            var main = Game.Body;
            if (main == null || main.isKinematic) return;
            Motion.Carried();
            ApplyGhost();
            if (view == null) yaw = Heading(main.rotation, yaw);
            var heading = Quaternion.Euler(0f, yaw, 0f);
            var forward = AlongView && view != null ? Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward : heading * Vector3.forward;
            var wish = Vector3.ClampMagnitude(forward * move.z + heading * Vector3.right * move.x + Vector3.up * move.y, 1f);
            var top = Cruise * (Boosting ? 2.5f : 1f);
            var target = wish * top;
            var idle = wish.sqrMagnitude < 0.0001f;
            velocity = Vector3.MoveTowards(velocity, target, Mathf.Max(top * (idle ? 2.4f : 1.6f), 20f) * dt);
            if (!Ghost) StayUp(main, dt);

            if (Mathf.Abs(move.z) > 0.1f || Mathf.Abs(move.x) > 0.1f) facing = Mathf.MoveTowardsAngle(facing, yaw, 220f * dt);
            bank = Mathf.Lerp(bank, -move.x * 20f, 1f - Mathf.Exp(-6f * dt));
            var tilt = Mathf.Clamp(-velocity.y / Mathf.Max(top, 1f) * 20f, -20f, 20f) + move.z * 4f;
            Motion.Turn(main, Quaternion.Euler(tilt, facing, bank), 8f, 12f);
            foreach (var body in Game.Bodies)
                if (body != null) body.useGravity = false;
            var going = velocity;
            if (Mathf.Abs(target.y) > 0.05f || Mathf.Abs(velocity.y) > 0.05f) level = float.NaN;
            else
            {
                if (float.IsNaN(level)) level = main.position.y;
                going.y += Mathf.Clamp((level - main.position.y) * 4f, -1.5f, 1.5f);
            }
            Motion.Carry(main, going);
        }

        private void StayUp(Rigidbody main, float dt)
        {
            float height;
            Vector3 normal;
            if (!Under(main.position, out height, out normal)) return;
            var room = move.y < -0.1f ? 0.45f : Clearance;
            var into = Vector3.Dot(velocity, normal);
            var soon = height + Mathf.Min(into, 0f) * 0.15f;
            if (soon >= room) return;
            if (into < 0f) velocity -= normal * into;
            if (height < room) velocity.y = Mathf.Max(velocity.y, Mathf.Min((room - height) * 6f, 12f));
        }
    }
}
