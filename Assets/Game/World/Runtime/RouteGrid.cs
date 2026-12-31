using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    internal sealed class RouteGrid
    {
        private readonly LayoutPlan plan;
        private readonly RainforestMapSettings s;
        private readonly int n;
        private readonly float cell;
        private readonly bool[] passable;
        private readonly float[] height;
        private static readonly int[] DX = { 1, 0, -1, 0, 1, -1, -1, 1 }, DZ = { 0, 1, 0, -1, 1, 1, -1, -1 };
        public RouteGrid(LayoutPlan plan)
        {
            this.plan = plan; s = plan.Settings; cell = s.GridCellSize; n = Mathf.RoundToInt(s.MapSize.x / cell) + 1;
            passable = new bool[n * n]; height = new float[n * n];
            System.Threading.Tasks.Parallel.For(0, passable.Length, i => { Vector3 p = Point(i); passable[i] = Clear(p, -1, s.RouteWidth / 2); height[i] = plan.Surface(p); });
        }
        private Vector3 Point(int id) => new Vector3(id % n * cell, 0, id / n * cell);
        private int Index(Vector3 p) => Mathf.Clamp(Mathf.RoundToInt(p.z / cell), 0, n - 1) * n + Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, n - 1);
        public bool Clear(Vector3 p, int destination, float radius)
        {
            if (plan.Edge(p) < s.BoundaryBand + s.BoundaryMargin + radius) return false;
            foreach (var h in plan.Houses)
            {
                if ((p.x - h.Center.x) * (p.x - h.Center.x) + (p.z - h.Center.z) * (p.z - h.Center.z) < 900 && LayoutGeometry.PadDistance(p, h) < radius) return false;
            }
            // Bridges have rails and a drop beside them, ramps included: walk on at the ends, never over the side.
            foreach (var c in plan.Crossings)
            {
                if (c.Type != CrossingType.Bridge || (p.x - c.Center.x) * (p.x - c.Center.x) + (p.z - c.Center.z) * (p.z - c.Center.z) > c.Length * c.Length) continue;
                var q = Quaternion.Inverse(c.Rotation) * (p - c.Center);
                float side = Mathf.Abs(q.x);
                if (Mathf.Abs(q.z) <= c.Length / 2 + .5f && side > c.Width / 2 - radius && side < c.Width / 2 + radius + .3f) return false;
            }
            if (plan.ShoreAt(p) < s.BankWidth + radius + 2.5f) for (int i = 0; i < plan.Rivers.Count; i++)
            {
                var river = plan.Rivers[i]; float distance = LayoutGeometry.Distance(p, river.Centerline, out _);
                if (distance > river.Centerline.Width / 2 + s.BankWidth + radius + 1) continue;
                bool crossing = false;
                foreach (var c in plan.Crossings)
                {
                    if (c.RiverIndex != i) continue;
                    var q = Quaternion.Inverse(c.Rotation) * (p - c.Center);
                    // Allow only lanes that fit the crossing.
                    if (Mathf.Abs(q.x) <= Mathf.Max(.05f, c.Width / 2 - radius) && Mathf.Abs(q.z) <= c.Length / 2 + 32) { crossing = true; break; }
                }
                if (!crossing) return false;
            }
            float y = plan.Surface(p);
            for (int a = 0; a < 4; a++)
            {
                var side = p + new Vector3(DX[a], 0, DZ[a]) * radius;
                float grade = Mathf.Abs(plan.Surface(side) - y) / Mathf.Max(radius, .01f);
                if (grade > Mathf.Tan(s.MaxGrade * Mathf.Deg2Rad)) return false;
            }
            return true;
        }
        private bool Segment(Vector3 a, Vector3 b, int house)
        {
            // Twice as many samples as anyone else takes, and a little stricter, so that nothing steep hides in between.
            float distance = LayoutGeometry.Distance(a, b); int count = Mathf.Max(1, Mathf.CeilToInt(distance / s.SampleSpacing * 2));
            float previous = plan.Surface(a);
            for (int i = 0; i <= count; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)count);
                if (!Clear(p, house, s.RouteWidth / 2 + .05f)) return false;
                Vector3 sideways = Vector3.Cross(Vector3.up, (b - a).normalized) * (s.RouteWidth / 2);
                if (sideways.sqrMagnitude > .01f && Mathf.Abs(plan.Surface(p + sideways) - plan.Surface(p - sideways)) / s.RouteWidth > Mathf.Tan((s.RouteCrossSlope - 2.5f) * Mathf.Deg2Rad)) return false;
                float y = plan.Surface(p);
                if (i > 0 && Mathf.Abs(y - previous) > distance / count * Mathf.Tan((s.MaxGrade - 1.5f) * Mathf.Deg2Rad)) return false;
                previous = y;
            }
            return true;
        }
        public List<Vector3> Find(Vector3 from, Vector3 to, int house)
        {
            int start = Nearest(from), goal = Nearest(to);
            if (start < 0 || goal < 0) return null;
            int count = n * n; var cost = new float[count]; var parent = new int[count]; var closed = new bool[count];
            for (int i = 0; i < count; i++) { cost[i] = float.PositiveInfinity; parent[i] = -1; }
            var open = new Heap(); cost[start] = 0; open.Push(start, LayoutGeometry.Distance(Point(start), Point(goal)));
            int visited = 0;
            while (open.Count > 0 && visited++ < count * 8)
            {
                int id = open.Pop(); if (closed[id]) continue; closed[id] = true;
                if (id == goal) break;
                int x = id % n, z = id / n;
                for (int d = 0; d < 8; d++)
                {
                    int xx = x + DX[d], zz = z + DZ[d]; if (xx < 0 || zz < 0 || xx >= n || zz >= n) continue;
                    int next = zz * n + xx; if (closed[next] || !passable[next]) continue;
                    if (d >= 4 && (!passable[z * n + xx] || !passable[zz * n + x])) continue;
                    float distance = d < 4 ? cell : cell * 1.41421356f;
                    if (Mathf.Abs(height[next] - height[id]) > distance * Mathf.Tan(s.MaxGrade * Mathf.Deg2Rad)) continue;
                    // Along the ways if possible, over a hummock only where that saves a lot.
                    float gradeCost = Mathf.Abs(height[next] - height[id]) * 3 + distance * 2.5f * Mathf.Clamp01(plan.OpenAt(Point(next)) + 1);
                    float g = cost[id] + distance + gradeCost;
                    if (g >= cost[next]) continue;
                    // Short edges are checked against the same analytic clearance rules as smoothing.
                    if (!Segment(Point(id), Point(next), house)) continue;
                    cost[next] = g; parent[next] = id;
                    open.Push(next, g + LayoutGeometry.Distance(Point(next), Point(goal)));
                }
            }
            if (!closed[goal]) return null;
            var reverse = new List<Vector3>();
            for (int i = goal; i != -1; i = parent[i]) reverse.Add(Point(i));
            reverse.Reverse();
            if (Segment(from, reverse[0], house)) reverse.Insert(0, from); else return null;
            if (Segment(reverse[reverse.Count - 1], to, house)) reverse.Add(to); else return null;
            // Bounded line-of-sight pruning retains clearance, then rounded corners are accepted only if valid.
            var simple = new List<Vector3> { reverse[0] };
            int at = 0;
            while (at < reverse.Count - 1)
            {
                int next = Mathf.Min(reverse.Count - 1, at + 16);
                while (next > at + 1 && !Segment(reverse[at], reverse[next], house)) next--;
                simple.Add(reverse[next]); at = next;
            }
            var curved = new List<Vector3> { simple[0] };
            for (int i = 1; i < simple.Count - 1; i++)
            {
                float radius = Mathf.Min(10, LayoutGeometry.Distance(simple[i - 1], simple[i]) / 3, LayoutGeometry.Distance(simple[i], simple[i + 1]) / 3);
                var a = simple[i] + (simple[i - 1] - simple[i]).normalized * radius;
                var b = simple[i] + (simple[i + 1] - simple[i]).normalized * radius;
                var curve = new List<Vector3> { a };
                for (int j = 1; j <= 8; j++) { float t = j / 8f; curve.Add((1 - t) * (1 - t) * a + 2 * t * (1 - t) * simple[i] + t * t * b); }
                bool valid = Segment(curved[curved.Count - 1], a, house);
                for (int j = 1; j < curve.Count; j++) valid &= Segment(curve[j - 1], curve[j], house);
                if (valid) curved.AddRange(curve); else curved.Add(simple[i]);
            }
            curved.Add(simple[simple.Count - 1]);
            var result = LayoutGeometry.Resample(curved, s.SampleSpacing);
            for (int i = 0; i < result.Count; i++) { var p = result[i]; p.y = plan.Surface(p); result[i] = p; }
            return result;
        }
        private int Nearest(Vector3 p)
        {
            int origin = Index(p), best = -1; float distance = float.MaxValue;
            for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++)
            {
                int x = origin % n + dx, z = origin / n + dz; if (x < 0 || z < 0 || x >= n || z >= n) continue;
                int id = z * n + x; float d = LayoutGeometry.Distance(p, Point(id));
                if (passable[id] && d < distance && Segment(p, Point(id), -1)) { best = id; distance = d; }
            }
            return best;
        }
        private sealed class Heap
        {
            private readonly List<KeyValuePair<int, float>> data = new List<KeyValuePair<int, float>>();
            public int Count => data.Count;
            private static bool Less(KeyValuePair<int, float> a, KeyValuePair<int, float> b) => a.Value < b.Value || a.Value == b.Value && a.Key < b.Key;
            public void Push(int id, float f)
            {
                var item = new KeyValuePair<int, float>(id, f); data.Add(item); int i = data.Count - 1;
                while (i > 0) { int parent = (i - 1) / 2; if (!Less(item, data[parent])) break; data[i] = data[parent]; i = parent; } data[i] = item;
            }
            public int Pop()
            {
                int result = data[0].Key; var last = data[data.Count - 1]; data.RemoveAt(data.Count - 1);
                if (data.Count == 0) return result;
                int i = 0;
                while (i * 2 + 1 < data.Count)
                { int child = i * 2 + 1; if (child + 1 < data.Count && Less(data[child + 1], data[child])) child++; if (!Less(data[child], last)) break; data[i] = data[child]; i = child; }
                data[i] = last; return result;
            }
        }
    }
}
