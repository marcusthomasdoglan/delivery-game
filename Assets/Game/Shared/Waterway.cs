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
        public float Width;
        public float Level;
        public Waterway(IList<Vector3> points, float width, float level)
        {
            Points = new Vector3[points.Count]; points.CopyTo(Points, 0);
            Width = width; Level = level;
        }
        // Horizontal distance from the centerline, with the closest point and the flow direction there.
        public float Distance(Vector3 p, out Vector3 closest, out Vector3 along)
        {
            float best = float.MaxValue; closest = p; along = Vector3.forward; p.y = Level;
            for (int i = 1; i < Points.Length; i++)
            {
                Vector3 a = Points[i - 1], d = Points[i] - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
                float distance = (p - a - d * t).sqrMagnitude;
                if (distance >= best) continue;
                best = distance; closest = a + d * t; along = d;
            }
            along.y = 0; along.Normalize();
            return Mathf.Sqrt(best);
        }
    }
}
