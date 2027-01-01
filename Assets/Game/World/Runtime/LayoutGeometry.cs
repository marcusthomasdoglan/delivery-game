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
        // Minus Width / 2 this is the distance to the edge, also where the width changes along the line.
        public static float Distance(Vector3 p, LayoutPolyline line, out Vector3 closest) => Distance(p, line, out closest, out _);
        public static float Distance(Vector3 p, LayoutPolyline line, out Vector3 closest, out float half)
        {
            // Plain numbers: this runs for a whole river at a time, millions of times per map.
            var points = line.Points; var a = points[0]; float best = float.MaxValue, at = 0; int end = 1;
            for (int i = 1; i < points.Count; i++)
            {
                var b = points[i]; float dx = b.x - a.x, dz = b.z - a.z, px = p.x - a.x, pz = p.z - a.z, length = dx * dx + dz * dz;
                float t = length < .000001f ? 0 : Mathf.Clamp01((px * dx + pz * dz) / length); px -= dx * t; pz -= dz * t;
                float slack = line.Slack(i, t), most = best - slack, d = px * px + pz * pz;
                if (most > 0 && (best == float.MaxValue || d < most * most)) { best = Mathf.Sqrt(d) + slack; end = i; at = t; }
                a = b;
            }
            closest = points.Count > 1 ? Vector3.Lerp(points[end - 1], points[end], at) : a; half = points.Count > 1 ? line.HalfAt(end, at) : line.HalfAt(0);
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
        public const float WildMargin = 25;
        public static bool WildSite(HousePad h, LayoutPolyline line)
        {
            // Allow for shoulders, raster rounding and foliage overhanging the track.
            float radius = h.Size * .7072f;
            if (Distance(h.Center, line, out _) < radius + WildMargin + line.Width / 2 + 9) return false;
            var points = line.Points;
            var end = points[points.Count - 1];
            var direction = end - points[points.Count - 2];
            var offset = h.Center - end;
            direction.y = offset.y = 0;
            return Vector3.Angle(direction, offset) > 15 &&
                SegmentDistance(h.Center, end, end + direction.normalized * 600, out _) > radius;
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
