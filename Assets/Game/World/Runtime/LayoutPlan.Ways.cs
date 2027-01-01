using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DeliveryGame.World
{
    // The forest should feel like a labyrinth without being one. People can go almost anywhere, but they never see far: the
    // easy ground winds and forks between hummocks and tall brush, and every bend looks like the last one. This plans those
    // ways. Nothing marks them. They only decide where the ground rises, where things grow and where monsters wait.
    internal sealed partial class LayoutPlan
    {
        internal sealed class MazeWay { public int A, B; public Vector3[] Points; public float Half; }
        public readonly List<Vector3> Nodes = new List<Vector3>();
        public readonly List<MazeWay> Ways = new List<MazeWay>();
        private readonly List<List<int>> links = new List<List<int>>(); // Ways at each node.
        private readonly List<Vector4> rooms = new List<Vector4>();
        // Metres to the nearest way: below zero on a way, above zero beside it.
        public float[,] Open { get; private set; }
        private float[,] ways, shore;
        internal const float BankOpen = 11;
        private const float Far = 30;

        private float Sample(float[,] field, Vector3 p)
        {
            int n = field.GetLength(0); float x = Mathf.Clamp(p.x / Settings.MapSize.x * (n - 1), 0, n - 1.001f), z = Mathf.Clamp(p.z / Settings.MapSize.y * (n - 1), 0, n - 1.001f);
            int i = (int)x, j = (int)z; x -= i; z -= j;
            return (field[j, i] * (1 - x) + field[j, i + 1] * x) * (1 - z) + (field[j + 1, i] * (1 - x) + field[j + 1, i + 1] * x) * z;
        }
        public float OpenAt(Vector3 p) => Sample(Open, p);
        // Metres from the water, up to Far.
        public float ShoreAt(Vector3 p) => Sample(shore, p);
        // How much brush stands along the ways at a point, from 0 to 1. Thickest where no hummock blocks the view.
        public float Brush(Vector3 p) => Mathf.Clamp01(1.15f - .75f * Hummock(p) + .5f * Noise(p.x / 19, p.z / 19, (uint)Seed + 746));
        private float Hummock(Vector3 p) => LayoutGeometry.Smooth((Noise(p.x / 34, p.z / 34, (uint)Seed + 741) + .5f) / .55f);
        // The rise beside the ways: mostly slopes one can walk up, gone in some places, steep in a few.
        public float Rise(Vector3 p, float open)
        {
            if (open <= 0) return 0;
            float steep = LayoutGeometry.Smooth((Noise(p.x / 21, p.z / 21, (uint)Seed + 745) - .4f) / .2f);
            return Settings.HummockHeight * (1 + .25f * Noise(p.x / 13, p.z / 13, (uint)Seed + 747)) * Hummock(p) * Mathf.Lerp(LayoutGeometry.Smooth(open / 10), LayoutGeometry.Smooth(open / 4.5f), steep);
        }

        private float ToWater(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var river in Rivers) best = Mathf.Min(best, LayoutGeometry.Distance(p, river.Centerline, out _) - river.Centerline.Width / 2);
            return best;
        }
        private Vector3[] Curve(Vector3 a, Vector3 b, float aside)
        {
            var side = Vector3.Cross(Vector3.up, (b - a).normalized) * aside; var middle = (a + b) / 2 + side; int steps = Mathf.Max(3, Mathf.CeilToInt(LayoutGeometry.Distance(a, b) / 5));
            var points = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++) { float t = i / (float)steps; points[i] = (1 - t) * (1 - t) * a + 2 * t * (1 - t) * middle + t * t * b; }
            return points;
        }
        private int Node(Vector3 p) { p.y = 0; Nodes.Add(p); links.Add(new List<int>()); return Nodes.Count - 1; }
        private void Way(int a, int b, Vector3[] points, float half)
        {
            Ways.Add(new MazeWay { A = a, B = b, Points = points, Half = half }); links[a].Add(Ways.Count - 1); if (b != a) links[b].Add(Ways.Count - 1);
        }

        private void PlanMaze()
        {
            var r = new LayoutRandom(Seed, 70); float size = Settings.MapSize.x, step = Settings.MazeStep, first = Settings.BoundaryBand + 17;
            int across = Mathf.FloorToInt((size - 2 * first) / step) + 1; first = (size - (across - 1) * step) / 2;
            int home = Node(Start); var ends = new List<(int A, int B)>();
            foreach (var c in Crossings)
            {
                var along = c.Rotation * Vector3.forward * (c.Length / 2 + 33);
                ends.Add((Node(c.Center - along), Node(c.Center + along)));
            }
            int special = Nodes.Count; var grid = new int[across, across];
            for (int z = 0; z < across; z++) for (int x = 0; x < across; x++)
            {
                var p = new Vector3(first + x * step + r.Range(-.4f, .4f) * step, 0, first + z * step + r.Range(-.4f, .4f) * step); grid[z, x] = -1;
                if (r.Unit() < .1f) continue; // Gaps, so that no two parts have the same rhythm.
                if (ToWater(p) < BankOpen) continue;
                bool free = true; for (int i = 0; i < special; i++) free &= LayoutGeometry.Distance(p, Nodes[i]) > step * .62f;
                // The straight ways over the bridge and the ford stay as they are.
                foreach (var c in Crossings) { var q = Quaternion.Inverse(c.Rotation) * (p - c.Center); free &= Mathf.Abs(q.x) > step * .5f || Mathf.Abs(q.z) > c.Length / 2 + 33; }
                if (free) grid[z, x] = Node(p);
            }
            // Everything that could become a way.
            var options = new List<MazeWay>(); var around = new List<List<int>>(); for (int i = 0; i < Nodes.Count; i++) around.Add(new List<int>());
            void Option(int a, int b)
            {
                if (a < 0 || b < 0) return;
                var points = Curve(Nodes[a], Nodes[b], r.Range(-.5f, .5f) * step); float half = r.Range(Settings.WayHalfWidth.x, Settings.WayHalfWidth.y);
                foreach (var p in points) if (ToWater(p) < 5) return;
                around[a].Add(options.Count); around[b].Add(options.Count); options.Add(new MazeWay { A = a, B = b, Points = points, Half = half });
            }
            for (int z = 0; z < across; z++) for (int x = 0; x < across; x++)
            {
                if (x + 1 < across) Option(grid[z, x], grid[z, x + 1]);
                if (z + 1 < across) Option(grid[z, x], grid[z + 1, x]);
                // A few slanted ones break up the square pattern.
                if (x + 1 < across && z + 1 < across && r.Unit() < .4f) { if (r.Unit() < .5f) Option(grid[z, x], grid[z + 1, x + 1]); else Option(grid[z, x + 1], grid[z + 1, x]); }
            }
            for (int i = 0; i < special; i++)
            {
                var near = new List<int>(); for (int k = special; k < Nodes.Count; k++) near.Add(k);
                near.Sort((a, b) => { int by = LayoutGeometry.Distance(Nodes[a], Nodes[i]).CompareTo(LayoutGeometry.Distance(Nodes[b], Nodes[i])); return by != 0 ? by : a.CompareTo(b); });
                int before = around[i].Count; for (int k = 0; k < 8 && k < near.Count && around[i].Count < before + 3; k++) if (LayoutGeometry.Distance(Nodes[near[k]], Nodes[i]) < step * 2.2f) Option(i, near[k]);
            }
            var part = new int[Nodes.Count]; var used = new HashSet<int>(); int parts = 0;
            void Use(int option) { used.Add(option); var o = options[option]; Way(o.A, o.B, o.Points, o.Half); }
            for (int i = 0; i < ends.Count; i++) Way(ends[i].A, ends[i].B, new[] { Nodes[ends[i].A], Nodes[ends[i].B] }, 6);
            for (int root = 0; root < Nodes.Count; root++)
            {
                if (part[root] != 0) continue;
                part[root] = ++parts; var active = new List<int> { root };
                while (active.Count > 0)
                {
                    // Mostly on from the newest place, which makes long winding ways. Sometimes from an old one, which makes forks.
                    int pick = r.Unit() < .7f ? active.Count - 1 : r.Range(0, active.Count), at = active[pick]; var free = new List<int>();
                    foreach (int o in around[at]) if (part[options[o].A == at ? options[o].B : options[o].A] == 0) free.Add(o);
                    foreach (var (a, b) in ends) if (a == at && part[b] == 0 || b == at && part[a] == 0) { int over = a == at ? b : a; part[over] = parts; active.Add(over); }
                    if (free.Count == 0) { active.RemoveAt(pick); continue; }
                    int chosen = free[r.Range(0, free.Count)], next = options[chosen].A == at ? options[chosen].B : options[chosen].A;
                    part[next] = parts; Use(chosen); active.Add(next);
                }
            }
            for (int i = special; i < Nodes.Count; i++)
            {
                if (links[i].Count != 1 || r.Unit() > Settings.OpenedDeadEnds) continue;
                var free = new List<int>(); foreach (int o in around[i]) if (!used.Contains(o)) free.Add(o);
                if (free.Count > 0) Use(free[r.Range(0, free.Count)]);
            }
            for (int o = 0; o < options.Count; o++) if (!used.Contains(o) && r.Unit() < Settings.ExtraWays) Use(o);
            // Down to the water. Every part of the forest gets at least one such way, so none is cut off.
            var down = new int[parts + 1]; var closest = new int[parts + 1]; var distance = new float[parts + 1]; for (int i = 0; i <= parts; i++) distance[i] = float.MaxValue;
            void Down(int i)
            {
                float best = float.MaxValue; Vector3 to = default; float half = 0;
                foreach (var river in Rivers) { float d = LayoutGeometry.Distance(Nodes[i], river.Centerline, out var q, out float wide) - river.Centerline.Width / 2; if (d < best) { best = d; to = q; half = wide; } }
                to.y = 0; to += (Nodes[i] - to).normalized * (half + 6); Way(i, i, new[] { Nodes[i], (Nodes[i] + to) / 2, to }, 5.6f); down[part[i]]++;
            }
            for (int i = special; i < Nodes.Count; i++)
            {
                float d = ToWater(Nodes[i]); if (d < distance[part[i]]) { distance[part[i]] = d; closest[part[i]] = i; }
                if (d < step * .95f && r.Unit() < Settings.WaysToWater) Down(i);
            }
            for (int i = 1; i <= parts; i++) if (down[i] == 0 && distance[i] < 70) Down(closest[i]);
            // Some places are wider.
            for (int i = special; i < Nodes.Count; i++) if (links[i].Count > 0 && r.Unit() < .2f) rooms.Add(new Vector4(Nodes[i].x, 0, Nodes[i].z, r.Range(8.5f, 13f)));
        }

        // The ways alone. Houses are placed afterwards and open up the ground around them.
        private void MeasureWays()
        {
            int n = Settings.HeightmapResolution; float cell = Settings.MapSize.x / (n - 1); ways = new float[n, n]; shore = new float[n, n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) ways[z, x] = shore[z, x] = Far;
            void Line(float[,] field, IReadOnlyList<Vector3> points, float half, float most, LayoutPolyline varying = null)
            {
                float radius = half + most;
                for (int i = 1; i < points.Count; i++)
                {
                    Vector3 a = points[i - 1], b = points[i];
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - radius) / cell)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + radius) / cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - radius) / cell)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + radius) / cell));
                    float dx = b.x - a.x, dz = b.z - a.z, length = Mathf.Max(1e-6f, dx * dx + dz * dz);
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float px = x * cell - a.x, pz = z * cell - a.z, t = Mathf.Clamp01((px * dx + pz * dz) / length); px -= dx * t; pz -= dz * t;
                        float d = Mathf.Sqrt(px * px + pz * pz) - half; if (varying != null) d += varying.Slack(i, t); if (d < field[z, x]) field[z, x] = d;
                    }
                }
            }
            foreach (var way in Ways) Line(ways, way.Points, way.Half, 16);
            foreach (var room in rooms) { var p = new Vector3(room.x, 0, room.z); Line(ways, new[] { p, p }, room.w, 12); }
            foreach (var river in Rivers) Line(shore, river.Centerline.Points, river.Centerline.Width / 2, Far, river.Centerline);
            // Ragged banks, but always enough room on the trails, at the start and on the way to the bridge.
            Parallel.For(0, n, z => { for (int x = 0; x < n; x++) ways[z, x] += Noise(x * cell / 7, z * cell / 7, (uint)Seed + 742) * .9f + Noise(x * cell / 2.6f, z * cell / 2.6f, (uint)Seed + 743) * .35f; });
            foreach (var line in Tracks) Line(ways, line.Points, line.Width / 2 + Settings.TrackShoulder + 2.6f, 14);
            Line(ways, new[] { Start, Start }, Settings.StartRadius + 5, 14);
            foreach (var c in Crossings) { var along = c.Rotation * Vector3.forward * (c.Length / 2 + 33); Line(ways, new[] { c.Center - along, c.Center + along }, c.Width / 2 + 3, 14); }
        }
        private void OpenHouses()
        {
            int n = Settings.HeightmapResolution; float cell = Settings.MapSize.x / (n - 1); Open = (float[,])ways.Clone();
            Parallel.For(0, n, z =>
            {
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector3(x * cell, 0, z * cell); float open = Mathf.Min(Open[z, x], shore[z, x] - BankOpen - 1.5f * Noise(p.x / 13, p.z / 13, (uint)Seed + 744));
                    foreach (var h in Houses) { float dx = p.x - h.Center.x, dz = p.z - h.Center.z; if (dx * dx + dz * dz < 1600) open = Mathf.Min(open, Mathf.Sqrt(dx * dx + dz * dz) - HouseRoom(h)); }
                    Open[z, x] = open;
                }
            });
        }
        // Places in the brush at the edge of the ways, a few steps from whoever walks there.
        public List<Pose> Lairs()
        {
            var r = new LayoutRandom(Seed, 74); var found = new List<Pose>();
            foreach (var way in Ways)
                for (int k = 1; k < way.Points.Length - 1; k += 2)
                {
                    var ahead = (way.Points[k + 1] - way.Points[k - 1]).normalized; var side = Vector3.Cross(Vector3.up, ahead) * (r.Unit() < .5f ? -1 : 1);
                    var p = way.Points[k] + side * (way.Half + r.Range(-.2f, .7f)); float open = OpenAt(p);
                    if (open < -1.2f || open > 1.6f || ShoreAt(p) < 6 || InHole(p, 2) || InPool(p, 1) || LayoutGeometry.Distance(p, Start) < Settings.StartRadius + 25) continue;
                    bool free = true; foreach (var h in Houses) free &= LayoutGeometry.Distance(p, h.Center) > HouseRoom(h) + 6;
                    if (!free) continue;
                    p.y = Height(p); found.Add(new Pose(p, Quaternion.LookRotation(-side)));
                }
            return found;
        }
        private static float HouseRoom(HousePad h) => h.Size * .7072f + 5.5f;

        // The trails follow some of the ways: one long one from the start, and two that branch off it.
        private void PlanTracks()
        {
            var r = new LayoutRandom(Seed, 7); var taken = new HashSet<int>();
            bool Good(int node) => ToWater(Nodes[node]) > 33;
            List<int> Best(int from, float least, float most, HashSet<int> avoid)
            {
                var distance = new Dictionary<int, float> { [from] = 0 }; var parent = new Dictionary<int, int>(); var open = new List<int> { from }; var found = new List<int>();
                while (open.Count > 0)
                {
                    int best = 0; for (int i = 1; i < open.Count; i++) if (distance[open[i]] < distance[open[best]]) best = i;
                    int at = open[best]; open.RemoveAt(best); if (distance[at] >= least && distance[at] <= most) found.Add(at);
                    foreach (int w in links[at])
                    {
                        var way = Ways[w]; int next = way.A == at ? way.B : way.A; if (next == at || avoid.Contains(next) || !Good(next)) continue;
                        float d = distance[at]; for (int i = 1; i < way.Points.Length; i++) d += LayoutGeometry.Distance(way.Points[i - 1], way.Points[i]);
                        if (d > most || distance.TryGetValue(next, out float old) && old <= d) continue;
                        distance[next] = d; parent[next] = w; if (!open.Contains(next)) open.Add(next);
                    }
                }
                if (found.Count == 0) return null;
                var chain = new List<int>(); int end = found[r.Range(0, found.Count)];
                while (end != from) { chain.Add(end); var way = Ways[parent[end]]; end = way.A == end ? way.B : way.A; }
                chain.Add(from); chain.Reverse(); return chain;
            }
            void Trail(List<int> chain)
            {
                var points = new List<Vector3> { Nodes[chain[0]] };
                for (int i = 1; i < chain.Count; i++)
                {
                    int w = links[chain[i - 1]].Find(k => Ways[k].A == chain[i] || Ways[k].B == chain[i]); var way = Ways[w];
                    if (way.A == chain[i - 1]) for (int k = 1; k < way.Points.Length; k++) points.Add(way.Points[k]); else for (int k = way.Points.Length - 2; k >= 0; k--) points.Add(way.Points[k]);
                }
                // Round the corners.
                for (int pass = 0; pass < 3; pass++)
                {
                    var round = new List<Vector3> { points[0] };
                    for (int i = 1; i < points.Count; i++) { round.Add(Vector3.Lerp(points[i - 1], points[i], .25f)); round.Add(Vector3.Lerp(points[i - 1], points[i], .75f)); }
                    round.Add(points[points.Count - 1]); points = LayoutGeometry.Resample(round, 3);
                    var even = new List<Vector3> { points[0] }; foreach (var p in points) if (LayoutGeometry.Distance(p, even[even.Count - 1]) > 2) even.Add(p);
                    points = even;
                }
                for (int i = 0; i < points.Count; i++) points[i] = Ground(points[i]);
                Tracks.Add(new LayoutPolyline(points, Settings.TrackWidth)); foreach (int node in chain) taken.Add(node);
            }
            var main = Best(0, 330, 440, taken) ?? Best(0, 150, 440, taken); if (main == null) throw new System.InvalidOperationException($"Seed {Seed}: no room for a trail.");
            Trail(main);
            foreach (float at in new[] { .35f, .7f })
                for (int k = 0; k < main.Count - 2; k++)
                {
                    int from = main[1 + (Mathf.RoundToInt(at * (main.Count - 2)) + k) % (main.Count - 2)]; var side = Best(from, 90, 230, taken); if (side == null) continue;
                    Trail(side); break;
                }
        }
    }
}
