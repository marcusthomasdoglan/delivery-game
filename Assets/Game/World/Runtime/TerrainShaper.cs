using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    internal static class TerrainShaper
    {
        // Rasterize only the bounding box of each short segment, rather than scanning every
        // polyline for every height sample. All writes have a fixed order.
        private static void Stroke(LayoutPlan p, LayoutPolyline line, float radius, Action<int, int, float, float> visit)
        {
            int n = p.Settings.HeightmapResolution; float sx = p.Settings.MapSize.x / (n - 1), sz = p.Settings.MapSize.y / (n - 1);
            var best = new Dictionary<int, Vector2>(); // Lookup only; iteration never determines generation order.
            var indices = new List<int>();
            for (int i = 1; i < line.Points.Count; i++)
            {
                var a = line.Points[i - 1]; var b = line.Points[i];
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - radius) / sx)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + radius) / sx));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - radius) / sz)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + radius) / sz));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    float d = LayoutGeometry.SegmentDistance(new Vector3(x * sx, 0, z * sz), a, b, out float t);
                    if (d > radius) continue;
                    int key = z * n + x;
                    if (!best.TryGetValue(key, out var old)) { indices.Add(key); best.Add(key, new Vector2(d, Mathf.Lerp(a.y, b.y, t))); }
                    else if (d < old.x) best[key] = new Vector2(d, Mathf.Lerp(a.y, b.y, t));
                }
            }
            for (int i = 0; i < indices.Count; i++)
            { int key = indices[i]; var hit = best[key]; visit(key % n, key / n, hit.x, hit.y); }
        }
        public static void Build(LayoutPlan p)
        {
            var s = p.Settings; int n = s.HeightmapResolution; p.Heights = new float[n, n];
            float cell = s.MapSize.x / (n - 1); var rng = new LayoutRandom(p.Seed, 3); float rise = rng.Range(s.BoundaryRise.x, s.BoundaryRise.y);
            // Same result as BaseHeight everywhere, without measuring the distance to the river for every sample.
            var land = new float[n, n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) land[z, x] = p.Natural(new Vector3(x * cell, 0, z * cell));
            foreach (var r in p.Rivers)
                Stroke(p, r.Centerline, r.Centerline.Width / 2 + LayoutPlan.ValleyReach, (x, z, d, y) =>
                    land[z, x] = p.Valley(land[z, x], d - r.Centerline.Width / 2, p.Edge(new Vector3(x * cell, 0, z * cell)), r.WaterLevel));
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                var point = new Vector3(x * cell, 0, z * cell);
                // A narrow inner ridge face is deliberately steeper than 35 degrees.
                float ridge = LayoutGeometry.Smooth((s.BoundaryBand - p.Edge(point)) / 9);
                p.Heights[z, x] = land[z, x] + rise * ridge;
            }
            foreach (var r in p.Rivers)
                Stroke(p, r.Centerline, r.Centerline.Width / 2 + s.BankWidth + 5, (x, z, d, y) =>
                {
                    float edge = p.Edge(new Vector3(x * cell, 0, z * cell));
                    // Close the last 4 m of each bed against the perimeter ridge.
                    float close = LayoutGeometry.Smooth(edge / 4);
                    float shore = d - r.Centerline.Width / 2;
                    // The bed comes up gradually and breaks the surface just inside the water's edge.
                    float shallows = Mathf.Min(s.Shallows, r.Centerline.Width * .3f);
                    float shelf = LayoutGeometry.Smooth((shore + shallows) / shallows);
                    float bank = LayoutGeometry.Smooth(shore / (s.BankWidth + 5));
                    float bed = Mathf.Lerp(r.WaterLevel - Mathf.Lerp(r.Depth, -.03f, shelf), p.Heights[z, x], bank);
                    // A side stream must not fill in the main channel where they meet.
                    if (!r.Main && LayoutGeometry.Distance(new Vector3(x * cell, 0, z * cell), p.Rivers[0].Centerline, out _) < p.Rivers[0].Centerline.Width / 2 + 1) bed = Mathf.Min(bed, p.Heights[z, x]);
                    p.Heights[z, x] = Mathf.Lerp(p.Heights[z, x], bed, close);
                });
            Disc(p, p.Start, s.StartRadius, 5);
            foreach (var h in p.Houses)
            {
                float radius = h.Size * .7072f + 4;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((h.Center.x - radius) / cell)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt((h.Center.x + radius) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((h.Center.z - radius) / cell)), z1 = Mathf.Min(n - 1, Mathf.CeilToInt((h.Center.z + radius) / cell));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    var point = new Vector3(x * cell, 0, z * cell);
                    var local = Quaternion.Euler(0, -h.Yaw, 0) * (point - h.Center);
                    // Keep the landing level through the last interpolated height sample.
                    float landing = Mathf.Max(Mathf.Abs(local.x) - 1.8f, Mathf.Abs(local.z - 5) - 2.3f);
                    float d = Mathf.Min(LayoutGeometry.PadDistance(point, h), Mathf.Max(0, landing));
                    float pad = h.Center.y;
                    if (h.Kind == HouseKind.Hobbit)
                    {
                        const float scale = 1.35f;
                        float rim = LayoutGeometry.Distance(point, h.Center) / scale;
                        float back = LayoutGeometry.Smooth((1.35f - local.z / scale) / 4);
                        pad += 1.35f * scale * back * (1 - LayoutGeometry.Smooth((rim - 3.2f) / 4.6f));
                    }
                    p.Heights[z, x] = Mathf.Lerp(pad, p.Heights[z, x], LayoutGeometry.Smooth(d / 2.5f));
                }
            }
            foreach (var line in p.Tracks)
                Stroke(p, line, line.Width / 2 + s.TrackShoulder + 2, (x, z, d, y) =>
                {
                    var point = new Vector3(x * cell, 0, z * cell);
                    // The first 18 m of the departure remain exactly at clearing level.
                    float startBlend = LayoutGeometry.Smooth((LayoutGeometry.Distance(point, p.Start) - s.StartRadius) / 12);
                    y = Mathf.Lerp(p.Start.y, y, startBlend);
                    float blend = LayoutGeometry.Smooth((d - line.Width / 2 - .75f) / (s.TrackShoulder + 1.25f));
                    p.Heights[z, x] = Mathf.Lerp(y, p.Heights[z, x], blend);
                });
            foreach (var c in p.Crossings) ShapeCrossing(p, c);
        }
        // Apply relief before solving foot routes. Only physical features affect it.
        public static void AddRelief(LayoutPlan p)
        {
            var s = p.Settings;
            int n = s.HeightmapResolution;
            float cell = s.MapSize.x / (n - 1);
            var relief = new float[n, n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                var q = new Vector3(x * cell, 0, z * cell);
                float clear = Mathf.Min(p.Edge(q) - s.BoundaryBand, LayoutGeometry.Distance(q, p.Start) - s.StartRadius);
                float houseBlend = 1;
                foreach (var h in p.Houses)
                {
                    if ((q - h.Center).sqrMagnitude > 900) continue;
                    float landing = LayoutGeometry.Distance(q, h.Center + h.Forward * 5) - 2.6f;
                    houseBlend = Mathf.Min(houseBlend, LayoutGeometry.Smooth(Mathf.Min(landing, LayoutGeometry.PadDistance(q,h)) / 7));
                }
                float knoll = LayoutPlan.Noise(q.x / 27, q.z / 27, (uint)p.Seed + 701);
                float swell = LayoutPlan.Noise(q.x / 10, q.z / 10, (uint)p.Seed + 702);
                float root = LayoutPlan.Noise(q.x / 4, q.z / 4, (uint)p.Seed + 703);
                relief[z,x] = (2.25f * knoll + .55f * swell + .13f * root) * houseBlend * LayoutGeometry.Smooth(clear / 14);
            }
            void Protect(LayoutPolyline line, float border)
            {
                float radius = line.Width / 2 + border;
                Stroke(p, line, radius + 14, (x,z,d,y) =>
                    relief[z,x] *= LayoutGeometry.Smooth((d - radius) / 14));
            }
            foreach (var line in p.Tracks) Protect(line, 2);
            foreach (var river in p.Rivers) Protect(river.Centerline, s.BankWidth + 5);
            // Bumps may not dig hollows below the water beside the river.
            foreach (var river in p.Rivers)
                Stroke(p, river.Centerline, river.Centerline.Width / 2 + LayoutPlan.ValleyReach, (x, z, d, y) =>
                {
                    float shore = d - river.Centerline.Width / 2, room = Mathf.Min(0, river.WaterLevel + .35f - p.Heights[z, x]);
                    if (relief[z, x] < room) relief[z, x] = Mathf.Lerp(room, relief[z, x], LayoutGeometry.Smooth((shore - 15) / 17));
                });
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) p.Heights[z,x] += relief[z,x];
        }

        private static void Disc(LayoutPlan p, Vector3 center, float radius, float blend)
        {
            int n = p.Settings.HeightmapResolution; float cell = p.Settings.MapSize.x / (n - 1);
            for (int z = Mathf.Max(0, Mathf.FloorToInt((center.z - radius - blend) / cell)); z <= Mathf.Min(n - 1, Mathf.CeilToInt((center.z + radius + blend) / cell)); z++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt((center.x - radius - blend) / cell)); x <= Mathf.Min(n - 1, Mathf.CeilToInt((center.x + radius + blend) / cell)); x++)
                {
                    float d = LayoutGeometry.Distance(new Vector3(x * cell, 0, z * cell), center);
                    p.Heights[z, x] = Mathf.Lerp(center.y, p.Heights[z, x], LayoutGeometry.Smooth((d - radius) / blend));
                }
        }
        private static void ShapeCrossing(LayoutPlan p, CrossingLayout c)
        {
            int n = p.Settings.HeightmapResolution; float cell = p.Settings.MapSize.x / (n - 1);
            float extent = c.Length / 2 + 30;
            Quaternion inverse = Quaternion.Inverse(c.Rotation);
            for (int z = Mathf.Max(0, Mathf.FloorToInt((c.Center.z - extent) / cell)); z <= Mathf.Min(n - 1, Mathf.CeilToInt((c.Center.z + extent) / cell)); z++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt((c.Center.x - extent) / cell)); x <= Mathf.Min(n - 1, Mathf.CeilToInt((c.Center.x + extent) / cell)); x++)
                {
                    var point = new Vector3(x * cell, 0, z * cell); var q = inverse * (point - c.Center);
                    float lateral = Mathf.Abs(q.x), along = Mathf.Abs(q.z);
                    if (lateral > c.Width / 2 + 5 || along > extent) continue;
                    float blendSide = LayoutGeometry.Smooth((lateral - c.Width / 2 - 1) / 4);
                    if (c.Type == CrossingType.Bridge)
                    {
                        float lowEnd = c.Length / 2;
                        if (along < lowEnd - 1) continue; // Preserve the channel under the deck.
                        float blendEnd = LayoutGeometry.Smooth((along - lowEnd - 2) / 24);
                        float target = Mathf.Lerp(c.Center.y - p.Settings.BridgeRampDrop, p.BaseHeight(point), blendEnd);
                        p.Heights[z, x] = Mathf.Lerp(target, p.Heights[z, x], blendSide);
                    }
                    else
                    {
                        float bankStart = p.Rivers[c.RiverIndex].Centerline.Width / 2 + 1;
                        float blendEnd = LayoutGeometry.Smooth((along - bankStart) / 28);
                        float target = Mathf.Lerp(c.Center.y, p.BaseHeight(point), blendEnd);
                        p.Heights[z, x] = Mathf.Lerp(target, p.Heights[z, x], blendSide);
                    }
                }
        }
        public static void Masks(LayoutPlan p)
        {
            var s = p.Settings; int n = s.HeightmapResolution; float cell = s.MapSize.x / (n - 1);
            p.Masks = new LayoutMask[n * n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                Vector3 q = new Vector3(x * cell, 0, z * cell); LayoutMask mask = LayoutMask.None;
                if (p.Edge(q) <= s.BoundaryBand) mask |= LayoutMask.Boundary;
                if (LayoutGeometry.Distance(q, p.Start) <= s.StartRadius) mask |= LayoutMask.Start;
                foreach (var h in p.Houses) if (LayoutGeometry.PadDistance(q, h) <= .01f) mask |= LayoutMask.HousePad;
                p.Masks[z * n + x] = mask;
            }
            foreach (var r in p.Rivers)
                Stroke(p, r.Centerline, r.Centerline.Width / 2 + s.BankWidth + 2, (x, z, d, y) =>
                {
                    p.Masks[z * n + x] |= d <= r.Centerline.Width / 2 && p.Heights[z, x] < r.WaterLevel ? LayoutMask.Water : LayoutMask.Riverbank;
                });
            foreach (var t in p.Tracks) Stroke(p, t, t.Width / 2 + s.TrackShoulder, (x, z, d, y) => p.Masks[z * n + x] |= LayoutMask.Track);
            foreach (var t in p.Routes) Stroke(p, t, t.Width / 2, (x, z, d, y) => p.Masks[z * n + x] |= LayoutMask.VanRoute);
        }
    }
}
