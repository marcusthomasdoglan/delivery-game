using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Shared
{
    // A river the game can float things on: a centerline with a constant width and water level.
    [Serializable]
    public sealed class Waterway
    {
        public Vector3[] Points;
        // Beside each point, the way that is free of trunks and fallen trees. Without one it is the centerline.
        public Vector3[] Lane;
        public float Width; // At the widest place.
        private readonly float[] halves;
        public float Level;
        // halfWidth: half the width at each point.
        public Waterway(IList<Vector3> points, System.Func<int, float> halfWidth, float level)
        {
            Points = new Vector3[points.Count]; points.CopyTo(Points, 0); Lane = Points;
            halves = new float[Points.Length]; Level = level;
            for (int i = 0; i < halves.Length; i++) { halves[i] = halfWidth(i); Width = Mathf.Max(Width, halves[i] * 2); }
        }
        // Horizontal distance, with the closest point on the centerline and the flow direction there.
        // The width changes along the river: taking off Width / 2 always gives the distance to the bank.
        public float Distance(Vector3 p, out Vector3 closest, out Vector3 along) => Distance(p, out closest, out along, out _);
        public float HalfWidth(Vector3 p) { Distance(p, out _, out _, out float half); return half; }
        private float Distance(Vector3 p, out Vector3 closest, out Vector3 along, out float half)
        {
            float best = float.MaxValue; half = Width / 2; closest = p; along = Vector3.forward; p.y = Level;
            for (int i = 1; i < Points.Length; i++)
            {
                Vector3 a = Points[i - 1], d = Points[i] - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
                float wide = halves[i - 1] + (halves[i] - halves[i - 1]) * t, distance = (p - a - d * t).magnitude + Width / 2 - wide;
                if (distance >= best) continue;
                best = distance; half = wide; closest = a + d * t; along = d;
            }
            along.y = 0; along.Normalize();
            return best;
        }
    }
}
