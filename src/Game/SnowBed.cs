using System.Collections.Generic;
using UnityEngine;

namespace MoreSledders
{
    internal struct SnowPatch
    {
        private Vector3 at;
        private Vector3 slope;
        private float top;
        private bool known;

        internal bool Follow(Vector3 point, float reach)
        {
            var x = point.x - at.x;
            var z = point.z - at.z;
            if (!known || x * x + z * z > reach * reach)
            {
                known = true;
                at = point;
                top = Game.SnowTop(at.x, at.z);
                slope = new Vector3(Game.SnowTop(at.x + 1f, at.z) - top, 0f, Game.SnowTop(at.x, at.z + 1f) - top);
            }
            return !float.IsNaN(top + slope.x + slope.z);
        }

        internal float Depth(Vector3 point)
        {
            return top + Vector3.Dot(slope, point - at) - point.y;
        }

        internal Vector3 Up { get { return new Vector3(-slope.x, 1f, -slope.z).normalized; } }
    }

    internal sealed class SnowBed
    {
        private sealed class Load
        {
            public Rigidbody Body;
            public Vector3[] Corners;
            public SnowPatch Snow;
            public float Still;
        }

        private const float Rest = 0.15f;
        private readonly List<Load> loads = new List<Load>();

        internal void Add(Rigidbody body, Vector3[] corners)
        {
            loads.Add(new Load { Body = body, Corners = corners });
        }

        internal void Clear()
        {
            loads.Clear();
        }

        internal void Step(float dt)
        {
            for (int i = loads.Count - 1; i >= 0; i--)
            {
                var load = loads[i];
                if (load.Body == null) loads.RemoveAt(i);
                else if (!load.Body.isKinematic && !load.Body.IsSleeping()) Carry(load, dt);
            }
        }

        private static float Damping(float rest)
        {
            return 2f * Mathf.Sqrt(Mathf.Abs(Physics.gravity.y) / rest);
        }

        private static void Carry(Load load, float dt)
        {
            var body = load.Body;
            if (!load.Snow.Follow(body.worldCenterOfMass, 0.25f)) return;
            var lift = body.mass * Mathf.Abs(Physics.gravity.y) / 4f;
            var drag = body.mass * Damping(Rest) / 4f;
            var touching = false;
            foreach (var corner in load.Corners)
            {
                var point = body.transform.TransformPoint(corner);
                var sink = load.Snow.Depth(point);
                if (sink <= 0f) continue;
                touching = true;
                body.AddForceAtPosition(Vector3.up * (lift * Mathf.Min(sink / Rest, 3f)) - body.GetPointVelocity(point) * drag, point);
            }
            load.Still = touching && body.linearVelocity.sqrMagnitude < 0.01f && body.angularVelocity.sqrMagnitude < 0.01f ? load.Still + dt : 0f;
            if (load.Still > 0.7f) body.Sleep();
        }

        internal static void Roll(Rigidbody body, ref SnowPatch snow, Vector3 center, float radius)
        {
            if (!snow.Follow(center, 0.3f + radius * 0.5f)) return;
            var sink = snow.Depth(center) + radius;
            if (sink <= 0f) return;
            var rest = radius * 0.3f;
            var up = snow.Up;
            var speed = body.linearVelocity;
            var rise = Vector3.Dot(speed, up);
            var along = speed - up * rise;
            body.AddForce(up * (Mathf.Abs(Physics.gravity.y) * Mathf.Min(sink / rest, 4f) - rise * Damping(rest) * 0.7f) - along * 0.06f, ForceMode.Acceleration);
            body.angularVelocity = Vector3.Lerp(body.angularVelocity, Vector3.Cross(up, along) / radius, 0.12f);
        }
    }
}
