using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    public readonly struct BiomeZone
    {
        public readonly Biome Kind; public readonly Vector3 Center; public readonly float Radius;
        public BiomeZone(Biome kind, Vector3 center, float radius) { Kind = kind; Center = center; Radius = radius; }
    }
    // Where the biomes lie, the pools of the swamps, and the holes in the ground.
    internal sealed partial class LayoutPlan
    {
        public readonly List<BiomeZone> Zones = new List<BiomeZone>();
        // Level in y, radius in w.
        public readonly List<Vector4> Pools = new List<Vector4>();
        public readonly List<Hole> Holes = new List<Hole>();
        internal sealed class Hole
        {
            public Vector3 Middle, Way; // Bottom of the hole, and the direction of the way out.
            public float Reach, Depth, Length, Half; // Length 0: a round pit.
            public Vector3[] Line;
        }

        private void PlanBiomes()
        {
            var r = new LayoutRandom(Seed, 71); float size = Settings.MapSize.x;
            for (int i = 0; i < Settings.ZonesPerBiome * 3; i++)
            {
                var kind = (Biome)(1 + i % 3);
                for (int k = 0; k < 600; k++)
                {
                    // Smaller ones if the big ones do not fit.
                    float radius = r.Range(Settings.ZoneRadius.x, Settings.ZoneRadius.y) * Mathf.Lerp(1, .7f, k / 600f), margin = Settings.BoundaryBand + radius * .7f;
                    var p = new Vector3(r.Range(margin, size - margin), 0, r.Range(margin, size - margin));
                    bool free = LayoutGeometry.Distance(p, Start) > radius + 60 && LayoutGeometry.Distance(p, Boat.position) > radius + 40;
                    foreach (var c in Crossings) free &= LayoutGeometry.Distance(p, c.Center) > radius * .6f + 30;
                    foreach (var other in Zones) free &= LayoutGeometry.Distance(p, other.Center) > radius + other.Radius + 12;
                    if (!free) continue;
                    Zones.Add(new BiomeZone(kind, p, radius)); break;
                }
            }
        }
        // 0 outside, 1 well inside, with a ragged rim. Safe on any thread.
        public float Weight(Biome kind, Vector3 p)
        {
            float best = 0;
            for (int i = 0; i < Zones.Count; i++)
            {
                var zone = Zones[i]; if (zone.Kind != kind) continue;
                float x = p.x - zone.Center.x, z = p.z - zone.Center.z, far = zone.Radius + 34; if (x * x + z * z > far * far) continue;
                float rim = zone.Radius + 13 * Noise(p.x / 41, p.z / 41, (uint)Seed + 711) + 5 * Noise(p.x / 15, p.z / 15, (uint)Seed + 712) - Mathf.Sqrt(x * x + z * z);
                best = Mathf.Max(best, LayoutGeometry.Smooth(rim / 26 + .5f));
            }
            return best;
        }

        // Shallow pools all over the swamps, on the ways as well: one wades or walks round them.
        internal void DigPools()
        {
            Pools.Clear(); var r = new LayoutRandom(Seed, 72); int n = Settings.HeightmapResolution; float cell = Settings.MapSize.x / (n - 1);
            foreach (var zone in Zones)
            {
                if (zone.Kind != Biome.Swamp) continue;
                for (int i = 0; i < 900; i++)
                {
                    float radius = r.Range(1.8f, 5.2f), angle = r.Range(0f, 2 * Mathf.PI), away = zone.Radius * Mathf.Sqrt(r.Unit());
                    var p = zone.Center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * away;
                    if (Weight(Biome.Swamp, p) < .55f || OpenAt(p) > -radius * .75f || ShoreAt(p) < radius * 1.35f + 10 || LayoutGeometry.Distance(p, Start) < Settings.StartRadius + radius + 4) continue;
                    bool free = true;
                    foreach (var line in Tracks) free &= LayoutGeometry.Distance(p, line, out _) > radius + line.Width / 2 + 2;
                    foreach (var h in Houses) free &= LayoutGeometry.Distance(p, h.Center) > radius + h.Size * .7072f + 3;
                    foreach (var c in Crossings) free &= LayoutGeometry.Distance(p, c.Center) > c.Length / 2 + 32 + radius;
                    foreach (var other in Pools) free &= new Vector2(other.x - p.x, other.z - p.z).magnitude > radius + other.w + .7f;
                    if (!free) continue;
                    // The water stands as high as the lowest part of the rim, and nowhere higher than the ground around it.
                    float level = float.MaxValue;
                    for (int k = 0; k < 16; k++) level = Mathf.Min(level, Height(p + new Vector3(Mathf.Cos(k * Mathf.PI / 8), 0, Mathf.Sin(k * Mathf.PI / 8)) * radius));
                    level -= .05f;
                    if (Height(p) - level > .9f || Height(p) - level < -.9f) continue;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((p.x - radius) / cell)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((p.x + radius) / cell));
                    int z0 = Mathf.Max(0, Mathf.FloorToInt((p.z - radius) / cell)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((p.z + radius) / cell));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float t = LayoutGeometry.Distance(new Vector3(x * cell, 0, z * cell), p) / radius + .12f * Noise(x * cell / 1.7f, z * cell / 1.7f, (uint)Seed + 721);
                        if (t < 1) Heights[z, x] = Mathf.Lerp(level - PoolDepth, Heights[z, x], LayoutGeometry.Smooth((t - .45f) / .55f));
                    }
                    Pools.Add(new Vector4(p.x, level, p.z, radius));
                }
            }
        }
        internal const float PoolDepth = .36f;

        // Pits and jagged cracks beside the ways. Everyone who falls in finds a slope at one end that leads out again.
        private void DigHoles()
        {
            Holes.Clear(); var r = new LayoutRandom(Seed, 73);
            for (int i = 0; i < 6000 && Holes.Count < Settings.Cracks + Settings.Pits; i++)
            {
                bool crack = Holes.Count < Settings.Cracks && i < 4000;
                var way = Ways[r.Range(0, Ways.Count)]; int at = r.Range(1, way.Points.Length);
                var ahead = (way.Points[at] - way.Points[at - 1]).normalized; float turn = r.Range(-50f, 50f), aside = r.Range(-1f, 1f);
                var p = Vector3.Lerp(way.Points[at - 1], way.Points[at], r.Unit()) + Vector3.Cross(Vector3.up, ahead) * (aside * way.Half);
                float depth = crack ? r.Range(4.2f, 6.8f) : r.Range(3f, 4.4f), half = crack ? r.Range(1f, 2f) : r.Range(1.3f, 2.4f), length = crack ? r.Range(17f, 30f) : 0;
                float bend = r.Range(-14f, 14f), spin = r.Unit() * 360;
                var hole = crack ? Crack(p, Quaternion.Euler(0, turn, 0) * ahead, bend, length, half, depth) : Pit(p, spin, half, depth);
                if (hole != null && FreeFor(hole)) Dig(hole);
            }
        }
        private Hole Crack(Vector3 p, Vector3 ahead, float bend, float length, float half, float depth)
        {
            var line = new Vector3[9]; line[4] = p;
            for (int k = 1; k <= 4; k++)
            {
                // Zigzag, and a slow curve.
                float jag = k % 2 == 0 ? 17 : -17;
                line[4 + k] = line[3 + k] + Quaternion.Euler(0, bend * k + jag, 0) * ahead * (length / 8);
                line[4 - k] = line[5 - k] - Quaternion.Euler(0, -bend * k + jag, 0) * ahead * (length / 8);
            }
            // Out at the more open end.
            if (OpenAt(line[8]) < OpenAt(line[0])) Array.Reverse(line);
            if (OpenAt(line[0]) > -1.6f || OpenAt(line[2]) > -1) return null;
            return new Hole { Line = line, Length = length, Half = half, Depth = depth, Reach = length / 2 + half + 1.2f, Middle = line[5], Way = (line[0] - line[5]).normalized };
        }
        private Hole Pit(Vector3 p, float spin, float half, float depth)
        {
            float best = float.MaxValue; var way = Vector3.forward; float reach = half + depth * 2.1f;
            for (int k = 0; k < 8; k++)
            {
                var d = Quaternion.Euler(0, spin + k * 45, 0) * Vector3.forward; float open = Mathf.Max(OpenAt(p + d * reach * .6f), OpenAt(p + d * reach));
                if (open < best) { best = open; way = d; }
            }
            return best > -1.2f ? null : new Hole { Middle = p, Way = way, Half = half, Depth = depth, Reach = reach + .5f };
        }
        private bool FreeFor(Hole hole)
        {
            foreach (var other in Holes) if (LayoutGeometry.Distance(other.Middle, hole.Middle) < 38) return false;
            bool Free(Vector3 q, float room)
            {
                if (Edge(q) < Settings.BoundaryBand + room + 4 || ShoreAt(q) < room + 9 || LayoutGeometry.Distance(q, Start) < Settings.StartRadius + room + 12) return false;
                foreach (var h in Houses) if (LayoutGeometry.Distance(q, h.Center) < h.Size * .7072f + room + 7) return false;
                foreach (var pool in Pools) if (new Vector2(q.x - pool.x, q.z - pool.z).magnitude < pool.w + room + 1) return false;
                foreach (var c in Crossings) if (LayoutGeometry.Distance(q, c.Center) < c.Length / 2 + 34 + room) return false;
                return LayoutGeometry.Distance(q, Routes, out _) > room + Settings.RouteWidth / 2 + 1.1f && LayoutGeometry.Distance(q, Tracks, out _) > room + Settings.TrackWidth / 2 + 2.6f;
            }
            if (hole.Line == null) return Free(hole.Middle, hole.Half + 1.3f) && Free(hole.Middle + hole.Way * hole.Reach * .75f, 1.4f);
            foreach (var q in hole.Line) if (!Free(q, hole.Half + 1.1f)) return false;
            return true;
        }
        private void Dig(Hole hole)
        {
            int n = Settings.HeightmapResolution; float cell = Settings.MapSize.x / (n - 1), reach = hole.Reach + 2; var middle = hole.Line == null ? hole.Middle : hole.Line[4];
            int x0 = Mathf.Max(0, Mathf.FloorToInt((middle.x - reach) / cell)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((middle.x + reach) / cell));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((middle.z - reach) / cell)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((middle.z + reach) / cell));
            var before = new float[z1 - z0 + 1, x1 - x0 + 1];
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
            {
                before[z - z0, x - x0] = Heights[z, x]; var q = new Vector3(x * cell, 0, z * cell);
                float rough = .45f * Noise(q.x / 1.9f, q.z / 1.9f, (uint)Seed + 731), down;
                if (hole.Line == null)
                {
                    var d = q - hole.Middle; d.y = 0; float away = d.magnitude;
                    // Steep all round, except for one gentle side.
                    float gentle = away < .01f ? 0 : LayoutGeometry.Smooth((Vector3.Dot(d / away, hole.Way) - .72f) / .16f);
                    down = 1 - LayoutGeometry.Smooth((away + rough * (1 - gentle) - hole.Half) / Mathf.Lerp(1.2f, hole.Depth * 2.1f, gentle));
                }
                else
                {
                    float best = float.MaxValue, along = 0, step = hole.Length / 8;
                    for (int k = 1; k < 9; k++) { float d = LayoutGeometry.SegmentDistance(q, hole.Line[k - 1], hole.Line[k], out float t); if (d < best) { best = d; along = (k - 1 + t) * step; } }
                    float narrow = Mathf.Lerp(.75f, 1, along / 6) * hole.Half;
                    down = (1 - LayoutGeometry.Smooth((best + rough - narrow) / 1.2f)) * Mathf.Min(1, along * .56f / hole.Depth) * (1 - LayoutGeometry.Smooth((along - hole.Length + 1.6f) / 1.6f));
                }
                Heights[z, x] = before[z - z0, x - x0] - hole.Depth * down;
            }
            hole.Middle.y = Height(hole.Middle);
            if (LeadsOut(hole)) { Holes.Add(hole); return; }
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) Heights[z, x] = before[z - z0, x - x0];
        }
        // Whether somebody at the bottom can walk to open ground.
        internal bool LeadsOut(Hole hole)
        {
            int n = Settings.HeightmapResolution; float cell = Settings.MapSize.x / (n - 1), rise = cell * Mathf.Tan(39 * Mathf.Deg2Rad);
            int start = Mathf.RoundToInt(hole.Middle.z / cell) * n + Mathf.RoundToInt(hole.Middle.x / cell); var seen = new HashSet<int> { start }; var queue = new Queue<int>(); queue.Enqueue(start);
            while (queue.Count > 0 && seen.Count < 6000)
            {
                int at = queue.Dequeue(), x = at % n, z = at / n; var q = new Vector3(x * cell, 0, z * cell);
                if (LayoutGeometry.Distance(q, hole.Middle) > hole.Reach + 3 && OpenAt(q) < -2) return true;
                for (int k = 0; k < 4; k++)
                {
                    int a = x + (k == 0 ? 1 : k == 1 ? -1 : 0), b = z + (k == 2 ? 1 : k == 3 ? -1 : 0), next = b * n + a; if (a < 1 || b < 1 || a >= n - 1 || b >= n - 1 || seen.Contains(next)) continue;
                    if (Mathf.Abs(Heights[b, a] - Heights[z, x]) > rise) continue;
                    seen.Add(next); queue.Enqueue(next);
                }
            }
            return false;
        }
        public bool InHole(Vector3 p, float room)
        {
            foreach (var hole in Holes)
            {
                float x = p.x - hole.Middle.x, z = p.z - hole.Middle.z, far = hole.Reach * 2 + room; if (x * x + z * z > far * far) continue;
                if (hole.Line == null) { if (LayoutGeometry.Distance(p, hole.Middle) < hole.Half + 1.2f + room || LayoutGeometry.SegmentDistance(p, hole.Middle, hole.Middle + hole.Way * hole.Reach, out _) < 1.3f + room) return true; }
                else for (int k = 1; k < hole.Line.Length; k++) if (LayoutGeometry.SegmentDistance(p, hole.Line[k - 1], hole.Line[k], out _) < hole.Half + 1.2f + room) return true;
            }
            return false;
        }
        public bool InPool(Vector3 p, float room)
        {
            foreach (var pool in Pools) { float x = pool.x - p.x, z = pool.z - p.z, far = Mathf.Max(0, pool.w + room); if (x * x + z * z < far * far) return true; }
            return false;
        }
    }
}
