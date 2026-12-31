using System;
using UnityEngine;

namespace MoreSledders
{
    internal static class Motion
    {
        internal static float LastPush { get; private set; } = -100f;
        internal static float LastCarried { get; private set; } = -100f;
        internal static float LastPlaced { get; private set; } = -100f;
        internal static bool Airborne { get; private set; }
        internal static bool Helped { get; private set; }
        private static float lastOddGravity = -100f;
        private static readonly RaycastHit[] below = new RaycastHit[16];
        private static Component checkedSled;
        private static Func<bool> offGround;

        internal static void FixedTick()
        {
            if (!StockGravity) lastOddGravity = Time.time;
            var main = Game.Body;
            Airborne = main != null && InAir(main);
            if (HelpedSince(Time.time - 4f)) Helped = true;
            else if (!Airborne) Helped = false;
        }

        internal static bool HelpedSince(float time)
        {
            return LastPush > time || LastCarried > time || lastOddGravity > time;
        }

        internal static void Pushed()
        {
            LastPush = Time.time;
            Free();
        }

        internal static void Carried()
        {
            LastCarried = Time.time;
            Free();
        }

        internal static void Placed()
        {
            LastPlaced = Time.time;
            Carried();
        }

        private static void Free()
        {
            var sled = Game.Sled;
            if (sled != null && R.Get<bool>(sled, "isStuck")) R.Set(sled, "isStuck", false);
        }

        internal static bool StockGravity
        {
            get
            {
                var sled = SledCheats.Active;
                return (sled == null || !sled.Enabled || sled.StockGravity) && Mathf.Abs(Physics.gravity.y + 9.81f) < 0.1f;
            }
        }

        private static bool InAir(Rigidbody main)
        {
            var sled = Game.Sled;
            if (!ReferenceEquals(checkedSled, sled))
            {
                checkedSled = sled;
                var check = sled == null ? null : sled.GetType().GetMethod("IsInAir", Type.EmptyTypes);
                offGround = check == null || check.ReturnType != typeof(bool) ? null : (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), sled, check);
            }
            try
            {
                if (offGround != null && !offGround()) return false;
            }
            catch (NullReferenceException)
            {
                return false;
            }
            var at = main.position;
            var floor = float.NaN;
            var normal = Vector3.up;
            var count = Physics.RaycastNonAlloc(at + Vector3.up * 0.5f, Vector3.down, below, 3.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var body = below[i].collider.attachedRigidbody;
                if (body != null && Game.Bodies.Contains(body)) continue;
                var top = below[i].point.y;
                var snow = below[i].collider is TerrainCollider ? Game.SnowTop(at.x, at.z) : float.NaN;
                if (snow > top) top = snow;
                if (top <= floor) continue;
                floor = top;
                normal = below[i].normal;
            }
            if (float.IsNaN(floor) || at.y - floor > 0.9f) return true;
            return offGround != null && Mathf.Abs(Vector3.Dot(main.linearVelocity, normal)) > 1f;
        }

        internal static void Turn(Rigidbody main, Quaternion goal, float stiffness, float most)
        {
            var error = goal * Quaternion.Inverse(main.rotation);
            if (error.w < 0f) error = new Quaternion(-error.x, -error.y, -error.z, -error.w);
            float angle;
            Vector3 axis;
            error.ToAngleAxis(out angle, out axis);
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) axis = Vector3.up;
            if (angle > 180f) angle -= 360f;
            var rate = Mathf.Clamp(angle * Mathf.Deg2Rad * stiffness, -most, most);
            main.maxAngularVelocity = Mathf.Max(main.maxAngularVelocity, most);
            main.angularVelocity = Math.Abs(angle) < 0.05f ? Vector3.zero : axis.normalized * rate;
        }

        internal static void Carry(Rigidbody main, Vector3 velocity)
        {
            var spin = main.angularVelocity;
            var center = main.worldCenterOfMass;
            foreach (var body in Game.Bodies)
            {
                if (body == null || body.isKinematic) continue;
                if (body != main) body.angularVelocity = spin;
                body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - center);
            }
        }
    }
}
