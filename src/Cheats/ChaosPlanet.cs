using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace MoreSledders
{
    internal sealed class ChaosPlanet
    {
        internal static readonly string[] Names = { "Earth", "Moon", "Mars", "Jupiter", "Zero-G" };
        internal static readonly string[] Blurbs =
        {
            "Normal gravity, normal air.",
            "Moon gravity, no air. You'll be in the air for a while.",
            "Mars gravity, thin air. Bigger jumps, but you still come down.",
            "Jupiter gravity, thick air. You'll barely get off the ground.",
            "No gravity, no air. Hit one bump and you're gone."
        };
        private static readonly float[] gravity = { 9.81f, 1.62f, 3.71f, 24.79f, 0f };
        private static readonly float[] air = { 1f, 0f, 0.1f, 2.5f, 0f };

        private sealed class Swamp
        {
            public Array Pairs;
            public float[] Drag;
            public float[] Spin;
        }

        private readonly Vector3 stock;
        private readonly List<Swamp> swamps = new List<Swamp>();
        private string applied = "Earth";
        private bool moved;
        private Component swampSled;
        private float airNow = 1f;
        private Type pairType;
        private FieldInfo first, second;

        internal ChaosPlanet()
        {
            stock = Physics.gravity;
        }

        internal static int Index(string name)
        {
            var i = Array.IndexOf(Names, name);
            return i < 0 ? 0 : i;
        }

        internal static string Match(string text)
        {
            var want = Letters(text);
            if (want.Length == 0) return null;
            foreach (var n in Names)
                if (Letters(n) == want) return n;
            foreach (var n in Names)
                if (Letters(n).StartsWith(want)) return n;
            return null;
        }

        private static string Letters(string s)
        {
            var chars = new List<char>();
            foreach (var c in s ?? "")
                if (char.IsLetterOrDigit(c)) chars.Add(char.ToLowerInvariant(c));
            return new string(chars.ToArray());
        }

        internal void Tick(string planet)
        {
            var i = Index(planet);
            if (planet != applied)
            {
                applied = planet;
                if (i == 0)
                {
                    if (moved) Physics.gravity = stock;
                    moved = false;
                }
                else
                {
                    Physics.gravity = (stock.sqrMagnitude > 0.01f ? stock.normalized : Vector3.down) * gravity[i];
                    moved = true;
                }
            }
            var sled = Game.Sled;
            if (!ReferenceEquals(sled, swampSled))
            {
                SetAir(1f);
                Capture(sled);
            }
            if (Mathf.Abs(airNow - air[i]) > 0.0001f) SetAir(air[i]);
        }

        internal void Restore()
        {
            if (moved) Physics.gravity = stock;
            moved = false;
            applied = "Earth";
            SetAir(1f);
            swamps.Clear();
            swampSled = null;
        }

        private void Capture(Component sled)
        {
            swamps.Clear();
            swampSled = sled;
            airNow = 1f;
            if (sled == null) return;
            var type = R.T("AntiSwamp");
            if (type == null) return;
            FieldInfo field = null;
            foreach (var f in type.GetFields(R.All))
            {
                var t = f.FieldType;
                if (!t.IsArray) continue;
                var e = t.GetElementType();
                if (e != null && e.IsGenericType && e.GetGenericTypeDefinition().FullName == "System.ValueTuple`2")
                {
                    field = f;
                    pairType = e;
                    first = e.GetField("Item1");
                    second = e.GetField("Item2");
                    break;
                }
            }
            if (field == null || first == null || second == null) return;
            foreach (var c in sled.transform.root.GetComponentsInChildren(type, true))
            {
                var pairs = field.GetValue(c) as Array;
                if (pairs == null || pairs.Length == 0) continue;
                var s = new Swamp { Pairs = pairs, Drag = new float[pairs.Length], Spin = new float[pairs.Length] };
                for (int i = 0; i < pairs.Length; i++)
                {
                    var pair = pairs.GetValue(i);
                    s.Drag[i] = (float)first.GetValue(pair);
                    s.Spin[i] = (float)second.GetValue(pair);
                }
                swamps.Add(s);
            }
        }

        private void SetAir(float factor)
        {
            if (Mathf.Abs(airNow - factor) < 0.0001f) return;
            airNow = factor;
            foreach (var s in swamps)
                for (int i = 0; i < s.Pairs.Length; i++)
                {
                    try { s.Pairs.SetValue(Activator.CreateInstance(pairType, s.Drag[i] * factor, s.Spin[i]), i); }
                    catch (Exception e)
                    {
                        MoreSledders.Log.Once("Planet", "changing air drag", e);
                        return;
                    }
                }
        }

        internal string Readout()
        {
            var g = "Gravity is " + Physics.gravity.magnitude.ToString("0.00") + " m/s²";
            if (!Game.HasSled) return g + ".";
            if (swamps.Count == 0) return g + ". Air drag can't be changed on this sled.";
            var d = swamps[0].Drag[0];
            if (Mathf.Abs(airNow - 1f) < 0.0001f) return g + ", sled air drag " + d.ToString("0.00") + ".";
            return g + ", sled air drag " + (d * airNow).ToString("0.00") + " (stock " + d.ToString("0.00") + ").";
        }
    }
}
