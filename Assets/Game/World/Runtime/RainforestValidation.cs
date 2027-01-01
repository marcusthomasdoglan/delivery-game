using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DeliveryGame.World
{
    public sealed class RainforestValidationResult
    {
        public bool Passed { get; private set; } = true;
        public readonly List<string> Checks = new List<string>();
        public void Check(string name, bool pass, string values)
        { Passed &= pass; Checks.Add((pass ? "PASS " : "FAIL ") + name + ": " + values); }
        public override string ToString() => string.Join("\n", Checks);
    }
    public static class RainforestValidation
    {
        public static RainforestValidationResult Check(RainforestMapGenerator generator)
        {
            var result = new RainforestValidationResult(); var d = generator.LayoutData; var p = generator.Plan; var s = generator.Settings;
            if (d == null || p == null) { result.Check("generated", false, "No layout"); return result; }
            var layout = generator.CurrentLayout;
            result.Check("seed", layout.Seed == d.Seed, layout.Seed.ToString(CultureInfo.InvariantCulture));
            result.Check("houses", d.HousePads.Count == s.HouseCount, d.HousePads.Count.ToString());
            float length = 0, grade = 0, cross = 0, width = float.MaxValue, step = 0;
            foreach (var line in d.Tracks)
            {
                length += LayoutGeometry.Length(line); width = Mathf.Min(width, line.Width);
                Measure(p, line, out var g, out var c, out var bump); grade = Mathf.Max(grade, g); cross = Mathf.Max(cross, c); step = Mathf.Max(step, bump);
            }
            result.Check("track length", length >= s.TrackLengthRange.x && length <= s.TrackLengthRange.y, F(length) + " m");
            result.Check("track width", width >= 2 && width <= 3, F(width) + " m");
            result.Check("track grade / cross-slope / sample bump", grade <= s.MaxGrade + .1f && cross <= s.TrackCrossSlope + .1f, $"{F(grade)} / {F(cross)} degrees, {F(step)} m second difference (2 m samples)");
            int quadrants = 0; var labels = new HashSet<string>(StringComparer.Ordinal); float spacing = float.MaxValue;
            bool houseRules = true, wild = d.Approaches.Count == 0;
            var orderedLabels = new List<string>();
            var expectedYaw = new LayoutRandom(d.Seed, 62); bool doorsIndependent = true;
            foreach (var h in d.HousePads)
            {
                foreach (var line in d.Tracks) wild &= LayoutGeometry.WildSite(h, line);
                houseRules &= LayoutGeometry.Distance(h.Center, d.StartCenter) >= s.HouseStartDistance;
                houseRules &= p.Edge(h.Center) >= s.BoundaryBand + s.HouseBoundaryMargin + h.Size * .7072f;
                foreach (var river in d.Rivers) houseRules &= LayoutGeometry.Distance(h.Center, river.Centerline, out _) >= river.Centerline.Width / 2 + s.HouseWaterClearance + h.Size * .7072f;
                int quadrant = (h.Center.x >= s.MapSize.x / 2 ? 1 : 0) + (h.Center.z >= s.MapSize.y / 2 ? 2 : 0); quadrants |= 1 << quadrant;
                labels.Add(h.Label);
                orderedLabels.Add(h.Label);
                doorsIndependent &= Mathf.Abs(Mathf.DeltaAngle(h.Yaw, expectedYaw.Range(0f, 360f))) < .001f;
            }
            for (int i = 0; i < d.HousePads.Count; i++) for (int j = i + 1; j < d.HousePads.Count; j++) spacing = Mathf.Min(spacing, LayoutGeometry.Distance(d.HousePads[i].Center, d.HousePads[j].Center));
            int quadrantCount = 0; for (int i = 0; i < 4; i++) if ((quadrants & (1 << i)) != 0) quadrantCount++;
            result.Check("house distances / quadrants", houseRules && spacing >= s.HouseSpacing && (s.HouseCount < 5 || quadrantCount >= 3), $"min spacing {F(spacing)} m; quadrants {quadrantCount}");
            result.Check("labels", labels.Count == d.HousePads.Count && !labels.Contains("") && !labels.Contains(null), string.Join(", ", orderedLabels));
            result.Check("track setbacks and dead-end direction", wild,
                $"approaches={d.Approaches.Count}, minimum 25 m beyond footprint, terminal cone 15 degrees");
            result.Check("door yaw independent stream", doorsIndependent, "matches seeded yaw stream 62");
            float routeGrade = 0, routeCross = 0; bool reachable = d.VanRoutes.Count == d.HousePads.Count;
            var grid = new RouteGrid(p);
            for (int i = 0; i < d.VanRoutes.Count; i++)
            {
                var line = d.VanRoutes[i]; Measure(p, line, out var g, out var c, out _); routeGrade = Mathf.Max(routeGrade, g); routeCross = Mathf.Max(routeCross, c);
                reachable &= line.Width >= 2 && LayoutGeometry.Distance(line.Points[0], d.StartCenter) < 1 && LayoutGeometry.Distance(line.Points[line.Points.Count - 1], d.HousePads[i].Parking) < 1;
                foreach (var q in LayoutGeometry.Resample(line.Points, s.SampleSpacing)) reachable &= grid.Clear(q, i, line.Width / 2);
            }
            result.Check("foot routes", reachable && routeGrade <= s.MaxGrade + .1f && routeCross <= s.RouteCrossSlope + .1f, $"{d.VanRoutes.Count}/{d.HousePads.Count} routes; grade {F(routeGrade)}, cross-slope {F(routeCross)} degrees");
            float maxStep = 0; Vector3 worst = default;
            void MeasureSteps(LayoutPolyline line)
            {
                var points = LayoutGeometry.Resample(line.Points, .25f);
                float previous = p.Surface(points[0]);
                for (int i = 1; i < points.Count; i++)
                {
                    float current = p.Surface(points[i]);
                    if (Mathf.Abs(current - previous) > maxStep) { maxStep = Mathf.Abs(current - previous); worst = points[i]; }
                    previous = current;
                }
            }
            foreach (var line in d.Tracks) MeasureSteps(line);
            foreach (var line in d.VanRoutes) MeasureSteps(line);
            result.Check("trail and route steps", maxStep <= s.SurfaceStepLimit, $"max {F(maxStep)} m per 0.25 m at {F(worst.x)}, {F(worst.z)}");
            bool riverWidths = true; int main = 0; var riverText = new List<string>();
            foreach (var river in d.Rivers)
            {
                var range = river.Main ? s.MainRiverWidth : s.TributaryWidth; if (river.Main) main++;
                float least = float.MaxValue; for (int i = 0; i < river.Centerline.Points.Count; i++) least = Mathf.Min(least, river.Centerline.HalfAt(i) * 2);
                riverWidths &= least >= range.x - .01f && river.Centerline.Width <= range.y + .01f && (!river.Main || river.Centerline.Width > least * 1.3f);
                riverText.Add($"{(river.Main ? "main" : "tributary")} {F(least)} to {F(river.Centerline.Width)} m wide, depth {F(river.Depth)} m");
            }
            result.Check("rivers", main == 1 && riverWidths, string.Join("; ", riverText));
            CheckBoatWay(result, p, layout);
            CheckBanks(result, p);
            int bridges = 0, fords = 0; bool crossingValid = true; float fordDepth = 0;
            foreach (var c in d.Crossings)
            {
                crossingValid &= c.Width >= 6;
                if (c.Type == CrossingType.Bridge) { bridges++; crossingValid &= d.Rivers[c.RiverIndex].Main; }
                else { fords++; float depth = d.Rivers[c.RiverIndex].WaterLevel - p.Height(c.Center); fordDepth = Mathf.Max(fordDepth, depth); crossingValid &= depth <= s.MaxFordDepth + .005f && !d.Rivers[c.RiverIndex].Main; }
            }
            result.Check("crossings", crossingValid, $"bridges={bridges}, fords={fords}, max ford water={F(fordDepth)} m");
            float spawnDistance = LayoutGeometry.Distance(layout.PlayerSpawn.position, layout.VehicleSpawn.position);
            bool flat = true;
            foreach (var center in new[] { layout.PlayerSpawn.position, layout.VehicleSpawn.position })
                for (int a = 0; a < 16; a++)
                { Vector3 q = center + new Vector3(Mathf.Cos(a * Mathf.PI / 8), 0, Mathf.Sin(a * Mathf.PI / 8)) * s.PlayerClearRadius; flat &= Mathf.Abs(p.Height(q) - p.Start.y) < .03f; }
            float waterDistance = float.MaxValue;
            foreach (var river in d.Rivers) waterDistance = Mathf.Min(waterDistance, LayoutGeometry.Distance(d.StartCenter, river.Centerline, out _) - river.Centerline.Width / 2 - s.StartRadius);
            result.Check("spawn clearances", flat && spawnDistance >= 6 && waterDistance >= s.StartWaterClearance, $"separation={F(spawnDistance)} m, flat 4 m radius={flat}, clearing-to-water={F(waterDistance)} m");
            bool monsterValid = true; float minMonsterSpacing = float.MaxValue;
            for (int i = 0; i < d.MonsterSpawns.Count; i++)
            {
                var q = d.MonsterSpawns[i].position;
                monsterValid &= LayoutGeometry.Distance(q, d.StartCenter) >= s.MonsterStartDistance && grid.Clear(q, -1, s.MonsterClearRadius);
                monsterValid &= LayoutGeometry.Distance(q, p.Tracks, out _) >= s.TrackWidth / 2 + s.MonsterClearRadius;
                float routeDistance = Mathf.Min(LayoutGeometry.Distance(q, d.Tracks, out _), LayoutGeometry.Distance(q, d.VanRoutes, out _));
                monsterValid &= routeDistance >= s.MonsterRouteDistance.x && routeDistance <= s.MonsterRouteDistance.y;
                foreach (var housePad in d.HousePads) monsterValid &= LayoutGeometry.PadDistance(q, housePad) >= s.MonsterClearRadius;
                for (int j = i + 1; j < d.MonsterSpawns.Count; j++) minMonsterSpacing = Mathf.Min(minMonsterSpacing, LayoutGeometry.Distance(q, d.MonsterSpawns[j].position));
            }
            result.Check("monster sites", monsterValid && minMonsterSpacing >= s.MonsterSpacing, $"count={d.MonsterSpawns.Count}/{s.MonsterCount}, spacing={F(minMonsterSpacing)} m");
            bool paint = true; var terrainData = d.Terrain.terrainData; int resolution = terrainData.alphamapResolution; var alpha = terrainData.GetAlphamaps(0, 0, resolution, resolution);
            for (int z = 0; z < resolution; z++) for (int x = 0; x < resolution; x++)
            {
                if (alpha[z, x, 1] <= 0) continue;
                var point = new Vector3(x / (float)(resolution - 1) * s.MapSize.x, 0, z / (float)(resolution - 1) * s.MapSize.y);
                paint &= (d.MaskAt(point) & LayoutMask.Track) != 0;
                foreach (var h in d.HousePads) paint &= LayoutGeometry.PadDistance(point, h) >= LayoutGeometry.WildMargin;
            }
            result.Check("track paint confined to distant tracks", paint, "no track alpha within 25 m of house footprints");
            bool ground = d.Terrain.GetComponent<TerrainCollider>() != null, bridgeColliders = true, houseColliders = true, foot = true;
            Transform root = d.Terrain.transform.parent;
            for (int i = 0; i < d.HousePads.Count; i++)
            {
                var house = root.Find("House_" + i);
                bool markers = house != null && RainforestMapGenerator.FindMarker(house, "DeliveryPoint") != null && RainforestMapGenerator.FindMarker(house, "HouseSign") != null;
                bool colliders = house != null && house.GetComponentsInChildren<Collider>().Length > 0;
                bool walk = reachable && colliders && FootReachability.Check(p, d.HousePads[i], house);
                houseColliders &= colliders; foot &= walk;
                result.Check("house " + i + " markers / foot access", markers && walk, $"DeliveryPoint+HouseSign={markers}, foot-grid={walk}, collider count={(house == null ? 0 : house.GetComponentsInChildren<Collider>().Length)}");
            }
            foreach (Transform child in root)
                if (child.name.Contains("Bridge")) bridgeColliders &= child.GetComponentsInChildren<Collider>().Length > 0;
            result.Check("navigation colliders", ground && bridgeColliders && houseColliders && foot, $"terrain/ford={ground}, bridge={bridgeColliders}, houses={houseColliders}, foot={foot}");
            bool boundary = true;
            for (int i = 0; i < 4; i++)
            {
                var wall = root.Find("MapBoundaryWall_" + i);
                boundary &= wall != null && wall.GetComponent<BoxCollider>() != null && wall.GetComponent<BoxCollider>().enabled;
            }
            result.Check("boundary walls", boundary, "four enabled perimeter box colliders");
            RainforestMapGenerator.CheckBorder(result, p, root);
            result.Check("generation budget", generator.LastGenerationMilliseconds <= 25000, generator.LastGenerationMilliseconds.ToString("F1", CultureInfo.InvariantCulture) + " ms (includes runtime object construction)");
            return result;
        }
        // The main river must snake, and a boat must be able to follow it from the arrival point to the far side.
        private static void CheckBoatWay(RainforestValidationResult result, LayoutPlan p, DeliveryGame.Shared.MapLayout layout)
        {
            var points = p.Rivers[0].Centerline.Points;
            float winding = LayoutGeometry.Length(p.Rivers[0].Centerline) / LayoutGeometry.Distance(points[0], points[points.Count - 1]);
            int bends = 0; float turned = 0;
            for (int i = 2; i < points.Count; i++)
            {
                float angle = Vector3.SignedAngle(points[i - 1] - points[i - 2], points[i] - points[i - 1], Vector3.up);
                if (angle * turned < 0) { if (Mathf.Abs(turned) > 60) bends++; turned = 0; }
                turned += angle;
            }
            if (Mathf.Abs(turned) > 60) bends++;
            result.Check("snaking river", winding >= 1.5f && bends >= 4, $"{F(winding)} times the straight distance, {bends} bends");
            float shallowest = float.MaxValue, headroom = float.MaxValue, level = layout.BoatSpawn.position.y;
            var samples = LayoutGeometry.Resample(points, 1);
            for (int i = 1; i < samples.Count; i++)
            {
                if (p.Edge(samples[i]) < 8) continue;
                var across = Vector3.Cross(Vector3.up, (samples[i] - samples[i - 1]).normalized) * 2;
                for (int side = -1; side <= 1; side++) shallowest = Mathf.Min(shallowest, level - p.Height(samples[i] + across * side));
                foreach (var c in p.Crossings)
                    if (c.Type == CrossingType.Bridge && LayoutGeometry.Distance(samples[i], c.Center) < c.Width) headroom = Mathf.Min(headroom, c.Center.y - .3f - level);
            }
            result.Check("boat way", layout.ArrivesByRiver && shallowest >= .7f && headroom >= 2, $"shallowest {F(shallowest)} m, bridge headroom {F(headroom)} m, arrival {F(p.Edge(layout.BoatSpawn.position))} m from the edge");
        }
        // Players get in and out of the boat anywhere, so every bank must be easy to walk up. The gorges at the map edge don't count.
        private static void CheckBanks(RainforestValidationResult result, LayoutPlan p)
        {
            var river = p.Rivers[0]; float steepest = 0, lowest = float.MaxValue; Vector3 worst = default; int count = 0;
            var line = LayoutGeometry.Resample(river.Centerline.Points, 2);
            for (int i = 1; i < line.Count; i++)
            for (int side = -1; side <= 1; side += 2)
            {
                var out_ = Vector3.Cross(Vector3.up, (line[i] - line[i - 1]).normalized) * side; LayoutGeometry.Distance(line[i], river.Centerline, out _, out float half);
                for (float t = 0; t < 8; t += .5f)
                {
                    var a = line[i] + out_ * (half + t); var b = a + out_;
                    if (p.Edge(a) < p.Settings.BoundaryBand + 17 || LayoutGeometry.Distance(a, river.Centerline, out _) - river.Centerline.Width / 2 < t - .3f) break;
                    bool other = p.Rivers.Count > 1 && LayoutGeometry.Distance(a, p.Rivers[1].Centerline, out _) < p.Rivers[1].Centerline.Width / 2 + 2;
                    foreach (var c in p.Crossings) other |= LayoutGeometry.Distance(a, c.Center) < c.Length / 2 + 8;
                    if (other) continue;
                    float angle = Mathf.Atan(Mathf.Abs(p.Height(b) - p.Height(a))) * Mathf.Rad2Deg; count++;
                    if (angle > steepest) { steepest = angle; worst = a; }
                    if (t >= 1) lowest = Mathf.Min(lowest, p.Height(a) - river.WaterLevel);
                }
            }
            result.Check("walkable riverbanks", steepest <= 32 && lowest >= 0, $"steepest {F(steepest)} degrees at {F(worst.x)}, {F(worst.z)}, lowest {F(lowest)} m above the water, {count} places");
        }
        private static void Measure(LayoutPlan p, LayoutPolyline line, out float grade, out float cross, out float bump)
        {
            grade = cross = bump = 0;
            var samples = LayoutGeometry.Resample(line.Points, p.Settings.SampleSpacing); float before = p.Surface(samples[0]), older = before;
            for (int i = 1; i < samples.Count; i++)
            {
                var a = samples[i - 1]; var b = samples[i]; float y = p.Surface(b), distance = LayoutGeometry.Distance(a, b);
                if (distance < .01f) continue;
                grade = Mathf.Max(grade, Mathf.Atan(Mathf.Abs(y - before) / distance) * Mathf.Rad2Deg);
                var normal = Vector3.Cross(Vector3.up, (b - a).normalized) * (line.Width / 2);
                cross = Mathf.Max(cross, Mathf.Atan(Mathf.Abs(p.Surface(b + normal) - p.Surface(b - normal)) / line.Width) * Mathf.Rad2Deg);
                if (i > 1) bump = Mathf.Max(bump, Mathf.Abs(y - 2 * before + older)); older = before; before = y;
            }
        }
        private static string F(float n) => n.ToString("F2", CultureInfo.InvariantCulture);
    }
    internal static class FootReachability
    {
        // Small local grid around each hut. Collider geometry is sampled analytically;
        // no Physics queries, NavMesh, or nondeterministic contact state is used.
        public static bool Check(LayoutPlan plan, HousePad pad, Transform house)
        {
            const float cell = .25f, half = 14; const int n = 113;
            var colliders = house.GetComponentsInChildren<BoxCollider>();
            if (colliders.Length == 0) return false; // Unsupported collision geometry is a visible validation failure.
            var heights = new float[n * n]; var valid = new bool[n * n];
            Vector3 origin = pad.Center - new Vector3(half, 0, half);
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                Vector3 point = origin + new Vector3(x * cell, 0, z * cell); float top = plan.Height(point); bool blocked = false;
                foreach (var box in colliders)
                {
                    if (!box.enabled || box.isTrigger) continue;
                    Vector3 local = box.transform.InverseTransformPoint(new Vector3(point.x, box.bounds.center.y, point.z)) - box.center;
                    if (Mathf.Abs(local.x) > box.size.x / 2 || Mathf.Abs(local.z) > box.size.z / 2) continue;
                    float y = box.transform.TransformPoint(box.center + Vector3.up * box.size.y / 2).y;
                    if (y <= pad.DropOff.position.y + .25f) top = Mathf.Max(top, y);
                }
                foreach (var box in colliders)
                {
                    if (!box.enabled || box.isTrigger) continue;
                    Vector3 local = box.transform.InverseTransformPoint(new Vector3(point.x, box.bounds.center.y, point.z)) - box.center;
                    if (Mathf.Abs(local.x) > box.size.x / 2 || Mathf.Abs(local.z) > box.size.z / 2) continue;
                    if (box.bounds.min.y < top + 2f && box.bounds.max.y > top + .05f) blocked = true;
                }
                heights[z * n + x] = top; valid[z * n + x] = !blocked;
            }
            int Index(Vector3 point) => Mathf.Clamp(Mathf.RoundToInt((point.z - origin.z) / cell), 0, n - 1) * n + Mathf.Clamp(Mathf.RoundToInt((point.x - origin.x) / cell), 0, n - 1);
            int start = Index(pad.Parking), goal = Index(pad.DropOff.position); var seen = new bool[n * n]; var queue = new Queue<int>(); queue.Enqueue(start); seen[start] = true;
            int[] dx = { 1, 0, -1, 0 }, dz = { 0, 1, 0, -1 };
            while (queue.Count > 0)
            {
                int at = queue.Dequeue(); if (at == goal) return Mathf.Abs(heights[at] - pad.DropOff.position.y) < .25f;
                for (int i = 0; i < 4; i++)
                {
                    int x = at % n + dx[i], z = at / n + dz[i]; if (x < 0 || z < 0 || x >= n || z >= n) continue;
                    int next = z * n + x; if (seen[next] || !valid[next] || Mathf.Abs(heights[next] - heights[at]) > .26f) continue;
                    seen[next] = true; queue.Enqueue(next);
                }
            }
            return false;
        }
    }
}
