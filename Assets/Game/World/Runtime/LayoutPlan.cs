using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    internal sealed class LayoutPlan
    {
        public readonly RainforestMapSettings Settings;
        public readonly int Seed;
        public readonly List<RiverLayout> Rivers = new List<RiverLayout>();
        public readonly List<CrossingLayout> Crossings = new List<CrossingLayout>();
        public readonly List<HousePad> Houses = new List<HousePad>();
        public readonly List<LayoutPolyline> Tracks = new List<LayoutPolyline>(), Routes = new List<LayoutPolyline>(), Approaches = new List<LayoutPolyline>();
        public readonly List<Pose> Monsters = new List<Pose>();
        public readonly List<string> Warnings = new List<string>();
        public Vector3 Start;
        public Pose Player, Vehicle;
        public float[,] Heights;
        public LayoutMask[] Masks;
        private readonly int turn;
        private readonly float offsetX, offsetZ;
        private float riverX;
        private LayoutRandom houseStream;
        private const float CrossingZ = 252;
        public LayoutPlan(int seed, RainforestMapSettings settings)
        {
            Seed = seed; Settings = settings;
            var rng = new LayoutRandom(seed, 1);
            turn = rng.Range(0, 4); offsetX = rng.Range(-1000, 1000); offsetZ = rng.Range(-1000, 1000);
        }
        public Vector3 Orient(float x, float z)
        {
            // Quarter turns keep route grid/crossing alignment exact on the default square map.
            float size = Settings.MapSize.x;
            switch (turn) { case 1: return new Vector3(size - z, 0, x); case 2: return new Vector3(size - x, 0, size - z); case 3: return new Vector3(z, 0, size - x); default: return new Vector3(x, 0, z); }
        }
        public Vector3 Ground(Vector3 p) { p.y = BaseHeight(p); return p; }
        public float BaseHeight(Vector3 p)
        {
            float sum = 0, weight = 1, total = 0, frequency = 1 / Settings.HillWavelength;
            for (int o = 0; o < Settings.NoiseOctaves; o++)
            {
                sum += Noise((p.x + offsetX) * frequency, (p.z + offsetZ) * frequency, (uint)(Seed + o * 137)) * weight;
                total += weight; frequency *= 2; weight *= .3f;
            }
            return Settings.LowlandHeight + Settings.HillAmplitude * sum / total;
        }
        private static float Noise(float x, float z, uint salt)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            float tx = LayoutGeometry.Smooth(x - ix), tz = LayoutGeometry.Smooth(z - iz);
            float Cell(int a, int b) => (LayoutRandom.Mix(unchecked((uint)a * 73856093u ^ (uint)b * 19349663u ^ salt)) >> 8) / 8388608f - 1;
            return Mathf.Lerp(Mathf.Lerp(Cell(ix, iz), Cell(ix + 1, iz), tx), Mathf.Lerp(Cell(ix, iz + 1), Cell(ix + 1, iz + 1), tx), tz);
        }
        public void Build()
        {
            CheckSettings();
            PlanStart(); PlanRivers(); PlanTracks();
            houseStream = new LayoutRandom(Seed, 6);
            RouteGrid grid = null;
            bool connected = false;
            for (int attempt = 0; attempt <= Settings.AttemptLimit; attempt++)
            {
                if (attempt == Settings.AttemptLimit)
                {
                    Warnings.Add($"Seed {Seed}: route attempts exhausted; falling back to main river only.");
                    if (Rivers.Count > 1) Rivers.RemoveRange(1, Rivers.Count - 1);
                    if (Crossings.Count > 1) Crossings.RemoveRange(1, Crossings.Count - 1);
                }
                Houses.Clear(); Routes.Clear(); Approaches.Clear(); PlanHouses(); ShapeTerrain(); grid = new RouteGrid(this); connected = true;
                for (int i = 0; i < Houses.Count; i++)
                {
                    Vector3 end = Houses[i].Parking;
                    LayoutGeometry.Distance(end, Tracks, out Vector3 track);
                    var approach = grid.Find(track, end, i);
                    if (approach == null) { connected = false; break; }
                    Approaches.Add(new LayoutPolyline(approach, Settings.RouteWidth));
                    var route = TrackPrefix(track); route.AddRange(approach);
                    Routes.Add(new LayoutPolyline(route, Settings.RouteWidth));
                }
                if (connected) break;
                Warnings.Add($"Seed {Seed}: route trial {attempt + 1} rejected; retrying house sites with the house stage stream.");
            }
            if (!connected) throw new InvalidOperationException($"Seed {Seed}: no valid connected layout for these settings, including simplified fallback.");
            BuildMasks(); PlanMonsters(grid);
        }
        private List<Vector3> TrackPrefix(Vector3 destination)
        {
            int selected = 0; float best = float.MaxValue;
            for (int i = 0; i < Tracks.Count; i++) { float d = LayoutGeometry.Distance(destination, Tracks[i], out _); if (d < best) { best = d; selected = i; } }
            var result = new List<Vector3>();
            void Append(LayoutPolyline line, Vector3 end)
            {
                float nearest = float.MaxValue; int segment = 1;
                for (int i = 1; i < line.Points.Count; i++) { float d = LayoutGeometry.SegmentDistance(end, line.Points[i - 1], line.Points[i], out _); if (d < nearest) { nearest = d; segment = i; } }
                for (int i = 0; i < segment; i++) { var q = line.Points[i]; q.y = Surface(q); result.Add(q); }
                end.y = Surface(end); result.Add(end);
            }
            if (selected != 0) Append(Tracks[0], Tracks[selected].Points[0]);
            Append(Tracks[selected], destination); return result;
        }
        private void CheckSettings()
        {
            if (Settings.MapSize.x != Settings.MapSize.y || Settings.MapSize.x != 500)
                throw new ArgumentException("World 01a supports a 500 x 500 m map; scale changes require layout guide retuning.");
            if (Settings.HouseCount < 4 || Settings.HouseCount > 6 || Settings.HouseLabels == null || Settings.HouseLabels.Length < Settings.HouseCount)
                throw new ArgumentException("Provide 4-6 houses and at least that many distinct, non-empty labels.");
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (string label in Settings.HouseLabels)
                if (string.IsNullOrWhiteSpace(label) || !labels.Add(label)) throw new ArgumentException("House labels must be non-empty and distinct.");
            if (Settings.TrackWidth < 6 || Settings.RouteWidth < 6 || Settings.BridgeWidth < 6 || Settings.GridCellSize <= 0 || Settings.SampleSpacing <= 0 || Settings.AttemptLimit < 1)
                throw new ArgumentException("Invalid widths, grid/sample spacing, or attempt limit.");
            if (Settings.HeightmapResolution < 129 || Settings.HeightmapResolution > 1025 || ((Settings.HeightmapResolution - 1) & (Settings.HeightmapResolution - 2)) != 0)
                throw new ArgumentException("Heightmap resolution must be 2^n+1, between 129 and 1025.");
            if (Settings.FordDepth > Settings.MaxFordDepth || Settings.BridgeModuleLength != 4 || Settings.BridgeRampDrop != .8f)
                throw new ArgumentException("Ford depth or bridge module dimensions violate the shared prefab contract.");
        }
        private void PlanStart()
        {
            var r = new LayoutRandom(Seed, 4);
            float x = r.Range(86f, 98f), z = r.Range(80f, 100f);
            Start = Ground(Orient(x, z));
            Quaternion facing = Quaternion.Euler(0, -turn * 90, 0);
            // Orient's rotations are clockwise in XZ, i.e. negative Unity yaw.
            Vector3 right = facing * Vector3.right;
            Player = new Pose(Start - right * (Settings.SpawnSeparation / 2) + Vector3.up * .05f, facing);
            Vehicle = new Pose(Start + right * (Settings.SpawnSeparation / 2) + Vector3.up * .05f, facing);
        }
        private void PlanRivers()
        {
            var r = new LayoutRandom(Seed, 5);
            riverX = Mathf.Round(r.Range(296f, 312f) / Settings.GridCellSize) * Settings.GridCellSize;
            float amplitude = r.Range(7f, 14f), phase = r.Range(0f, 6.28f);
            var main = new List<Vector3>();
            for (int z = 0; z <= 500; z += 4)
            {
                float envelope = LayoutGeometry.Smooth((Mathf.Abs(z - CrossingZ) - 24) / 50);
                Vector3 p = Orient(riverX + amplitude * Mathf.Sin(z / 57f + phase) * envelope, z);
                p.y = Settings.WaterLevel; main.Add(p);
            }
            Rivers.Add(new RiverLayout(new LayoutPolyline(main, r.Range(Settings.MainRiverWidth.x, Settings.MainRiverWidth.y)), true, Settings.WaterLevel, r.Range(Settings.MainDepth.x, Settings.MainDepth.y)));
            Vector3 center = Orient(riverX, CrossingZ); center.y = Settings.LowlandHeight;
            float deckLength = Mathf.Ceil((Rivers[0].Centerline.Width + Settings.BankWidth * 2 + 4) / 4) * 4;
            Crossings.Add(new CrossingLayout(CrossingType.Bridge, center, Quaternion.Euler(0, 90 - turn * 90, 0), Settings.BridgeWidth, deckLength + 8, 0));
            int count = r.Range(0, Mathf.Clamp(Settings.MaxTributaries, 0, 2) + 1);
            for (int i = 0; i < count; i++)
            {
                float z0 = i == 0 ? 160 : 348;
                var points = new List<Vector3>();
                for (int x = 284; x <= 500; x += 4)
                {
                    float envelope = LayoutGeometry.Smooth((Mathf.Abs(x - 396) - 16) / 40);
                    var p = Orient(x, z0 + Mathf.Sin((x - 284) / 40f) * rWidth(i) * envelope);
                    p.y = Settings.WaterLevel; points.Add(p);
                }
                Rivers.Add(new RiverLayout(new LayoutPolyline(points, r.Range(Settings.TributaryWidth.x, Settings.TributaryWidth.y)), false, Settings.WaterLevel, r.Range(Settings.TributaryDepth.x, Settings.TributaryDepth.y)));
                var c = Orient(396, z0); c.y = Settings.WaterLevel - Settings.FordDepth;
                Crossings.Add(new CrossingLayout(CrossingType.Ford, c, Quaternion.Euler(0, -turn * 90, 0), Settings.RouteWidth, Settings.FordLength, Rivers.Count - 1));
            }
            float rWidth(int i) => 5 + ((LayoutRandom.Mix(unchecked((uint)Seed) + (uint)i) >> 16) % 4);
        }
        private void PlanTracks()
        {
            var r = new LayoutRandom(Seed, 7);
            Vector3 canonical = Unorient(Start);
            float x = canonical.x, z0 = canonical.z, spacing = r.Range(64f, 69f), top = r.Range(374f, 390f), bottom = r.Range(136f, 150f);
            float amplitude = r.Range(2f, 5f);
            var points = new List<Vector3>();
            void Line(float xx, float a, float b)
            {
                int n = Mathf.CeilToInt(Mathf.Abs(b - a) / 4);
                for (int j = 0; j <= n; j++)
                {
                    float t = j / (float)n;
                    points.Add(Ground(Orient(xx + amplitude * Mathf.Sin(t * Mathf.PI * 2) * Mathf.Sin(t * Mathf.PI), Mathf.Lerp(a, b, t))));
                }
            }
            void Arc(float cx, float cz, bool upper)
            {
                for (int j = 1; j <= 28; j++)
                { float a = Mathf.PI - j * Mathf.PI / 28; points.Add(Ground(Orient(cx + spacing / 2 * Mathf.Cos(a), cz + (upper ? 1 : -1) * spacing / 2 * Mathf.Sin(a)))); }
            }
            Line(x, z0, top); Arc(x + spacing / 2, top, true); Line(x + spacing, top, bottom);
            Arc(x + spacing * 1.5f, bottom, false); Line(x + spacing * 2, bottom, top + 4);
            Tracks.Add(new LayoutPolyline(points, Settings.TrackWidth));
            Vector3 junction = points[points.Count - 20];
            Vector3 q = Unorient(junction);
            var branch = new List<Vector3>();
            for (int j = 0; j <= 10; j++) branch.Add(Ground(Orient(q.x + j * 3, q.z + Mathf.Sin(j / 10f * Mathf.PI) * 5)));
            Tracks.Add(new LayoutPolyline(branch, Settings.TrackWidth));
        }
        private Vector3 Unorient(Vector3 p)
        {
            switch (turn) { case 1: return new Vector3(p.z, 0, 500 - p.x); case 2: return new Vector3(500 - p.x, 0, 500 - p.z); case 3: return new Vector3(500 - p.z, 0, p.x); default: return p; }
        }
        private void PlanHouses()
        {
            var r = houseStream; var labelRng = new LayoutRandom(Seed, 61); var yawRng = new LayoutRandom(Seed, 62);
            var labels = (string[])Settings.HouseLabels.Clone();
            for (int i = labels.Length - 1; i > 0; i--) { int j = labelRng.Range(0, i + 1); string tmp = labels[i]; labels[i] = labels[j]; labels[j] = tmp; }
            int nearCount = Settings.HouseCount / 2;
            for (int i = 0; i < Settings.HouseCount; i++)
            {
                float yaw = yawRng.Range(0f, 360f); int slot = Settings.Houses.Length == 0 ? -1 : r.Range(0, Settings.Houses.Length);
                HousePad chosen = null;
                // Two left-hand bands guarantee quadrant coverage; the remaining sites are across the main river.
                for (int attempt = 0; attempt < Settings.AttemptLimit; attempt++)
                {
                    float x = i < nearCount ? r.Range(55f, 64f) : r.Range(354f, 438f);
                    float z = i == 0 ? r.Range(186f, 224f) : i == 1 ? r.Range(292f, 350f) : r.Range(65f, 435f);
                    var h = new HousePad(Ground(Orient(x, z)), yaw, Settings.HousePadSize, slot, labels[i]);
                    if (ValidHouse(h, i < nearCount)) { chosen = h; break; }
                }
                if (chosen == null)
                {
                    Warnings.Add($"Seed {Seed}: house {i} exhausted {Settings.AttemptLimit} samples; using deterministic coarse-site fallback.");
                    for (int z = 60; z <= 440 && chosen == null; z += 8)
                        for (int x = i < nearCount ? 55 : 352; x <= (i < nearCount ? 65 : 440); x += 4)
                        {
                            if (i == 0 && (z < 184 || z > 232) || i == 1 && (z < 280 || z > 352)) continue;
                            var h = new HousePad(Ground(Orient(x, z)), yaw, Settings.HousePadSize, slot, labels[i]);
                            if (ValidHouse(h, i < nearCount)) { chosen = h; break; }
                        }
                }
                if (chosen == null) throw new InvalidOperationException($"Seed {Seed}: house site constraints are infeasible with these settings.");
                Houses.Add(chosen);
            }
        }
        private bool ValidHouse(HousePad h, bool near)
        {
            Vector3 p = h.Center;
            if (LayoutGeometry.Distance(p, Start) < Settings.HouseStartDistance || Edge(p) < Settings.BoundaryBand + Settings.HouseBoundaryMargin + h.Size * .7072f) return false;
            foreach (var other in Houses) if (LayoutGeometry.Distance(p, other.Center) < Settings.HouseSpacing) return false;
            foreach (var river in Rivers) if (LayoutGeometry.Distance(p, river.Centerline, out _) < river.Centerline.Width / 2 + Settings.HouseWaterClearance + h.Size * .7072f) return false;
            foreach (var crossing in Crossings)
            {
                Vector3 q = Quaternion.Inverse(crossing.Rotation) * (p - crossing.Center);
                float reserve = h.Size * .7072f + Settings.PadBlend;
                if (Mathf.Abs(q.x) < crossing.Width / 2 + 5 + reserve && Mathf.Abs(q.z) < crossing.Length / 2 + 30 + reserve) return false;
            }
            float track = float.MaxValue;
            foreach (var line in Tracks) foreach (var t in line.Points) track = Mathf.Min(track, LayoutGeometry.PadDistance(t, h));
            if (near != (track <= Settings.TrackNearPadDistance) || track < Settings.TrackWidth / 2 + Settings.TrackShoulder) return false;
            foreach (var line in Tracks) if (LayoutGeometry.PadDistance(line.Points[line.Points.Count - 1], h) < Settings.DeadEndHouseDistance) return false;
            float dx = (BaseHeight(p + Vector3.right) - BaseHeight(p - Vector3.right)) / 2;
            float dz = (BaseHeight(p + Vector3.forward) - BaseHeight(p - Vector3.forward)) / 2;
            return Mathf.Atan(new Vector2(dx, dz).magnitude) * Mathf.Rad2Deg <= Settings.HouseMaxOriginalSlope;
        }
        public float Edge(Vector3 p) => Mathf.Min(p.x, p.z, Settings.MapSize.x - p.x, Settings.MapSize.y - p.z);
        public float Height(Vector3 p)
        {
            int n = Heights.GetLength(0); float x = Mathf.Clamp(p.x / Settings.MapSize.x * (n - 1), 0, n - 1), z = Mathf.Clamp(p.z / Settings.MapSize.y * (n - 1), 0, n - 1);
            int x0 = Mathf.FloorToInt(x), z0 = Mathf.FloorToInt(z), x1 = Mathf.Min(x0 + 1, n - 1), z1 = Mathf.Min(z0 + 1, n - 1);
            return Mathf.Lerp(Mathf.Lerp(Heights[z0, x0], Heights[z0, x1], x - x0), Mathf.Lerp(Heights[z1, x0], Heights[z1, x1], x - x0), z - z0);
        }
        public float Surface(Vector3 p)
        {
            foreach (var c in Crossings)
            {
                if (c.Type != CrossingType.Bridge) continue;
                var q = Quaternion.Inverse(c.Rotation) * (p - c.Center);
                if (Mathf.Abs(q.x) <= c.Width / 2 + .01f && Mathf.Abs(q.z) <= c.Length / 2 + .01f)
                    return c.Center.y - Mathf.Clamp01((Mathf.Abs(q.z) - (c.Length / 2 - 4)) / 4) * Settings.BridgeRampDrop;
            }
            return Height(p);
        }
        private void ShapeTerrain() => TerrainShaper.Build(this);
        private void BuildMasks() => TerrainShaper.Masks(this);
        private void PlanMonsters(RouteGrid grid)
        {
            var r = new LayoutRandom(Seed, 14);
            var candidates = new List<LayoutPolyline>(Tracks); candidates.AddRange(Routes);
            for (int i = 0; i < Settings.MonsterCount; i++)
            {
                bool placed = false;
                for (int a = 0; a < Settings.AttemptLimit; a++)
                {
                    var line = candidates[r.Range(0, candidates.Count)]; var p = line.Points[r.Range(0, line.Points.Count)];
                    float angle = r.Range(0f, Mathf.PI * 2), distance = r.Range(Settings.MonsterRouteDistance.x + Settings.TrackWidth / 2, Settings.MonsterRouteDistance.y);
                    p += new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance; p.y = Height(p);
                    if (LayoutGeometry.Distance(p, Start) < Settings.MonsterStartDistance || !grid.Clear(p, -1, Settings.MonsterClearRadius)) continue;
                    if (LayoutGeometry.Distance(p, Tracks, out _) < Settings.TrackWidth / 2 + Settings.MonsterClearRadius) continue;
                    bool valid = true;
                    foreach (var h in Houses) if (LayoutGeometry.PadDistance(p, h) < Settings.MonsterClearRadius) valid = false;
                    foreach (var m in Monsters) if (LayoutGeometry.Distance(p, m.position) < Settings.MonsterSpacing) valid = false;
                    float d = LayoutGeometry.Distance(p, candidates, out var closest);
                    if (!valid || d < Settings.MonsterRouteDistance.x || d > Settings.MonsterRouteDistance.y) continue;
                    Vector3 direction = closest - p; direction.y = 0;
                    Monsters.Add(new Pose(p, Quaternion.LookRotation(direction))); placed = true; break;
                }
                if (!placed) { Warnings.Add($"Seed {Seed}: only {Monsters.Count}/{Settings.MonsterCount} clear monster sites found."); break; }
            }
        }
    }
}
