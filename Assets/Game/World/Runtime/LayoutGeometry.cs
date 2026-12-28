using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    internal static class LayoutGeometry
    {
        public static float Distance(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        public static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            p.y = a.y = b.y = 0; Vector3 d = b - a;
            t = d.sqrMagnitude < .000001f ? 0 : Mathf.Clamp01(Vector3.Dot(p - a, d) / d.sqrMagnitude);
            return Vector3.Distance(p, a + d * t);
        }
        public static float Distance(Vector3 p, LayoutPolyline line, out Vector3 closest)
        {
            float best = float.MaxValue; closest = line.Points[0];
            for (int i = 1; i < line.Points.Count; i++)
            {
                float d = SegmentDistance(p, line.Points[i - 1], line.Points[i], out float t);
                if (d < best) { best = d; closest = Vector3.Lerp(line.Points[i - 1], line.Points[i], t); }
            }
            return best;
        }
        public static float Distance(Vector3 p, IList<LayoutPolyline> lines, out Vector3 closest)
        {
            float best = float.MaxValue; closest = p;
            for (int i = 0; i < lines.Count; i++)
            {
                float d = Distance(p, lines[i], out Vector3 q);
                if (d < best) { best = d; closest = q; }
            }
            return best;
        }
        public static float PadDistance(Vector3 p, HousePad h)
        {
            Vector3 q = Quaternion.Inverse(Quaternion.Euler(0, h.Yaw, 0)) * (p - h.Center);
            return new Vector2(Mathf.Max(0, Mathf.Abs(q.x) - h.Size / 2), Mathf.Max(0, Mathf.Abs(q.z) - h.Size / 2)).magnitude;
        }
        public static float Length(LayoutPolyline l)
        { float n = 0; for (int i = 1; i < l.Points.Count; i++) n += Distance(l.Points[i - 1], l.Points[i]); return n; }
        public static List<Vector3> Resample(IList<Vector3> points, float step)
        {
            var result = new List<Vector3> { points[0] };
            for (int i = 1; i < points.Count; i++)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(Distance(points[i - 1], points[i]) / step));
                for (int j = 1; j <= n; j++) result.Add(Vector3.Lerp(points[i - 1], points[i], j / (float)n));
            }
            return result;
        }
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
    }
}
