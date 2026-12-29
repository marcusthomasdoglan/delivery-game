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
        public Pose Player, Vehicle, Boat;
        public float[,] Heights;
        public LayoutMask[] Masks;
        private readonly int turn;
        private readonly float offsetX, offsetZ;
        private float riverX;
        private LayoutRandom houseStream;
        private const float CrossingZ = 204;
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
        // The land before roads, houses and the channel itself: hills that settle into a valley along each river.
        public float BaseHeight(Vector3 p)
        {
            float land = Natural(p), edge = Edge(p);
            foreach (var river in Rivers)
                land = Valley(land, LayoutGeometry.Distance(p, river.Centerline, out _) - river.Centerline.Width / 2, edge, river.WaterLevel);
            return land;
        }
        // A beach that is almost flat, then a slope anyone can walk up. Hills only start behind it, and hollows are
        // filled so the ground never drops below the water. The gorges at the map edge keep their walls.
        internal const float ValleyReach = 32;
        internal float Valley(float land, float shore, float edge, float level)
        {
            if (shore >= ValleyReach) return land;
            float t = Mathf.Max(0, shore), climb = Mathf.Max(0, t - Settings.BeachWidth);
            float beach = level + Settings.BeachRise * LayoutGeometry.Smooth(t / (Settings.BeachWidth + 1));
            float slope = beach + Mathf.Tan(Settings.ValleySlope * Mathf.Deg2Rad) * climb * climb / (climb + 4) + 3 * LayoutGeometry.Smooth((t - 20) / 12);
            float near = Mathf.Clamp01(.5f + (slope - land) / 2); // Rounded where slope and hill meet.
            float valley = Mathf.Lerp(slope, land, near) - near * (1 - near);
            valley = Mathf.Max(valley, Mathf.Lerp(beach, Mathf.Min(land, beach), LayoutGeometry.Smooth((t - 15) / 17)));
            return Mathf.Lerp(land, valley, LayoutGeometry.Smooth((edge - Settings.BoundaryBand) / 15));
        }
        internal float Natural(Vector3 p)
        {
            float sum = 0, weight = 1, total = 0, frequency = 1 / Settings.HillWavelength;
            for (int o = 0; o < Settings.NoiseOctaves; o++)
            {
                sum += Noise((p.x + offsetX) * frequency, (p.z + offsetZ) * frequency, (uint)(Seed + o * 137)) * weight;
                total += weight; frequency *= 2; weight *= .3f;
            }
            return Settings.LowlandHeight + Settings.HillAmplitude * sum / total;
        }
        internal static float Noise(float x, float z, uint salt)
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
                Houses.Clear(); Routes.Clear(); Approaches.Clear();
                if (!PlanHouses()) continue;
                ShapeTerrain(); TerrainShaper.AddRelief(this); grid = new RouteGrid(this); connected = true;
                for (int i = 0; i < Houses.Count; i++)
                {
                    Vector3 end = Houses[i].Parking;
                    var route = grid.Find(Start, end, i);
                    if (route == null) { connected = false; break; }
                    Routes.Add(new LayoutPolyline(route, Settings.RouteWidth));
                }
                if (connected) break;
                Warnings.Add($"Seed {Seed}: route trial {attempt + 1} rejected; retrying house sites with the house stage stream.");
            }
            if (!connected) throw new InvalidOperationException($"Seed {Seed}: no valid connected layout for these settings, including simplified fallback.");
            BuildMasks(); PlanMonsters(grid);
        }
        private void CheckSettings()
        {
            if (Settings.MapSize.x != Settings.MapSize.y || Settings.MapSize.x != 400)
                throw new ArgumentException("World 01a supports a 400 x 400 m map; scale changes require layout guide retuning.");
            if (Settings.HouseCount < 4 || Settings.HouseCount > 6 || Settings.HouseLabels == null || Settings.HouseLabels.Length < Settings.HouseCount)
                throw new ArgumentException("Provide 4-6 houses and at least that many distinct, non-empty labels.");
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (string label in Settings.HouseLabels)
                if (string.IsNullOrWhiteSpace(label) || !labels.Add(label)) throw new ArgumentException("House labels must be non-empty and distinct.");
            if (Settings.TrackWidth < 2 || Settings.RouteWidth < 2 || Settings.BridgeWidth < 6 || Settings.GridCellSize <= 0 || Settings.SampleSpacing <= 0 || Settings.AttemptLimit < 1)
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
        // The main river snakes across the map: a chain of round bends joined at the bridge, where one bend tops out.
        // Each bend is a sine-generated curve, the shape natural meanders settle into.
        private const float BendSpan = 70, LeftBendLimit = 190;
        private void PlanRivers()
        {
            var r = new LayoutRandom(Seed, 5);
            float cell = Settings.GridCellSize;
            riverX = Mathf.Round(r.Range(292f, 304f) / cell) * cell;
            var bends = new List<Vector2>();
            var up = Meander(r, 1, bends); var down = Meander(r, -1, bends);
            var main = new List<Vector3>();
            for (int i = down.Count - 1; i > 0; i--) main.Add(River(down[i]));
            main.Add(River(new Vector2(riverX, CrossingZ)));
            for (int i = 1; i < up.Count; i++) main.Add(River(up[i]));
            Rivers.Add(new RiverLayout(new LayoutPolyline(main, r.Range(Settings.MainRiverWidth.x, Settings.MainRiverWidth.y)), true, Settings.WaterLevel, r.Range(Settings.MainDepth.x, Settings.MainDepth.y)));
            PlanArrival(main);
            Vector3 center = Orient(riverX, CrossingZ); center.y = Settings.LowlandHeight;
            float deckLength = Mathf.Ceil((Rivers[0].Centerline.Width + Settings.BankWidth * 2 + 4) / 4) * 4;
            Crossings.Add(new CrossingLayout(CrossingType.Bridge, center, Quaternion.Euler(0, 90 - turn * 90, 0), Settings.BridgeWidth, deckLength + 8, 0));
            // A side stream joins at the outside of a left bend. One bend always stays free for houses.
            int count = r.Range(0, Mathf.Clamp(Settings.MaxTributaries, 0, 1) + 1);
            int side = r.Range(0, 2);
            for (int i = 0; i < count; i++)
            {
                Vector2 mouth = bends[side];
                float wave = 5 + ((LayoutRandom.Mix(unchecked((uint)Seed) + (uint)i) >> 16) % 4);
                var points = new List<Vector3>();
                for (float x = mouth.x; x < 404; x += 4)
                {
                    float at = Mathf.Min(x, 400);
                    float envelope = LayoutGeometry.Smooth((Mathf.Abs(at - 316) - 16) / 40);
                    points.Add(River(new Vector2(at, mouth.y + Mathf.Sin((at - mouth.x) / 40f) * wave * envelope)));
                }
                Rivers.Add(new RiverLayout(new LayoutPolyline(points, r.Range(Settings.TributaryWidth.x, Settings.TributaryWidth.y)), false, Settings.WaterLevel, r.Range(Settings.TributaryDepth.x, Settings.TributaryDepth.y)));
                var c = Orient(316, mouth.y); c.y = Settings.WaterLevel - Settings.FordDepth;
                Crossings.Add(new CrossingLayout(CrossingType.Ford, c, Quaternion.Euler(0, -turn * 90, 0), Settings.BridgeWidth, Settings.FordLength, Rivers.Count - 1));
            }
        }
        private Vector3 River(Vector2 canonical)
        { var p = Orient(canonical.x, canonical.y); p.y = Settings.WaterLevel; return p; }
        // Follows the river from the bridge to the map edge. The first bend reached is recorded for side streams.
        private List<Vector2> Meander(LayoutRandom r, int direction, List<Vector2> bends)
        {
            const float step = .25f;
            var points = new List<Vector2> { new Vector2(riverX, CrossingZ) };
            float x = riverX, z = CrossingZ, sinceLast = 0;
            for (int bend = 0; bend < 6; bend++)
            {
                float swing = r.Range(1.36f, 1.52f), span = BendSpan + r.Range(-3f, 3f);
                float forward = 0, sideways = 0;
                for (int i = 0; i < 64; i++)
                {
                    float angle = swing * Mathf.Sin(Mathf.PI * (i + .5f) / 64);
                    forward += Mathf.Cos(angle) / 64; sideways += Mathf.Sin(angle) / 64;
                }
                float length = span / forward;
                // Bends to the left stay clear of the trails.
                if (bend % 2 == 0 && x - length * sideways < LeftBendLimit) length = (x - LeftBendLimit) / sideways;
                int side = bend % 2 == 0 ? -1 : 1, steps = Mathf.RoundToInt(length / step);
                for (int i = 0; i < steps; i++)
                {
                    float angle = swing * Mathf.Sin(Mathf.PI * (i + .5f) / steps);
                    float nextX = x + side * Mathf.Sin(angle) * step, nextZ = z + direction * Mathf.Cos(angle) * step;
                    float edge = direction > 0 ? 400 : 0;
                    if (direction > 0 ? nextZ >= edge : nextZ <= edge)
                    { points.Add(new Vector2(Mathf.Lerp(x, nextX, (edge - z) / (nextZ - z)), edge)); return points; }
                    x = nextX; z = nextZ; sinceLast += step;
                    if (sinceLast >= 4) { points.Add(new Vector2(x, z)); sinceLast = 0; }
                }
                if (bend == 0) bends.Add(new Vector2(x, z));
            }
            throw new InvalidOperationException($"Seed {Seed}: the main river never reached the map edge.");
        }
        // Boats come in where the river cuts through the ridge.
        private void PlanArrival(List<Vector3> main)
        {
            float travelled = 0;
            for (int i = 1; i < main.Count; i++)
            {
                float length = LayoutGeometry.Distance(main[i - 1], main[i]);
                if (travelled + length >= ArrivalDistance)
                {
                    var p = Vector3.Lerp(main[i - 1], main[i], (ArrivalDistance - travelled) / length);
                    Boat = new Pose(p, Quaternion.LookRotation(main[i] - main[i - 1])); return;
                }
                travelled += length;
            }
        }
        private const float ArrivalDistance = 14;
        private void PlanTracks()
        {
            var r = new LayoutRandom(Seed, 7);
            Vector3 canonical = Unorient(Start);
            float drift = r.Range(-5f, 5f);
            Vector3 Guide(float x, float z) => Orient(x + drift, z);
            void Trail(params Vector3[] knots)
            {
                var points = new List<Vector3> { Ground(knots[0]) };
                for (int i = 1; i < knots.Length; i++)
                {
                    var a = knots[Mathf.Max(0, i - 2)];
                    var b = knots[i - 1];
                    var c = knots[i];
                    var d = knots[Mathf.Min(knots.Length - 1, i + 1)];
                    int steps = Mathf.CeilToInt(LayoutGeometry.Distance(b, c) / 3);
                    for (int j = 1; j <= steps; j++)
                    {
                        float t = j / (float)steps;
                        var q = .5f * (2*b + t*((c-a) + t*((2*a-5*b+4*c-d) + t*(3*b-a-3*c+d))));
                        points.Add(Ground(q));
                    }
                }
                Tracks.Add(new LayoutPolyline(points, Settings.TrackWidth));
            }
            var fork = Guide(116, 146);
            var upper = Guide(125, 241);
            Trail(Orient(canonical.x, canonical.z), Guide(93,116), fork, Guide(92,184),
                Guide(101,219), upper, Guide(91,277), Guide(118,316), Guide(157,346));
            Trail(fork, Guide(153,132), Guide(164,96), Guide(144,63), Guide(185,48));
            Trail(upper, Guide(165,224), Guide(181,190), Guide(155,169));
        }
        private Vector3 Unorient(Vector3 p)
        {
            switch (turn) { case 1: return new Vector3(p.z, 0, 400 - p.x); case 2: return new Vector3(400 - p.x, 0, 400 - p.z); case 3: return new Vector3(400 - p.z, 0, p.x); default: return p; }
        }
        private bool PlanHouses()
        {
            var r = houseStream; var labelRng = new LayoutRandom(Seed, 61); var yawRng = new LayoutRandom(Seed, 62);
            var labels = (string[])Settings.HouseLabels.Clone();
            for (int i = labels.Length - 1; i > 0; i--) { int j = labelRng.Range(0, i + 1); string tmp = labels[i]; labels[i] = labels[j]; labels[j] = tmp; }
            var mix = new LayoutRandom(Seed, 63);
            var kinds = new HouseKind[Settings.HouseCount];
            bool hobbits = Settings.HobbitHousePrefabs.Length > 0, trees = Settings.TreehousePrefabs.Length > 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                int j = mix.Range(0, i + 1);
                kinds[i] = kinds[j];
                kinds[j] = hobbits && (!trees || i % 2 == 0) ? HouseKind.Hobbit :
                    trees ? HouseKind.Treehouse : HouseKind.Legacy;
            }
            int burrow = 0, tree = 0, quadrants = 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                float yaw = yawRng.Range(0f, 360f);
                int slot = kinds[i] == HouseKind.Hobbit ? burrow++ % Settings.HobbitHousePrefabs.Length :
                    kinds[i] == HouseKind.Treehouse ? tree++ % Settings.TreehousePrefabs.Length :
                    Settings.Houses.Length == 0 ? -1 : mix.Range(0, Settings.Houses.Length);
                // Rejection sample the entire interior. Reserve three distinct quadrants first.
                for (int attempt = 0; attempt < Settings.AttemptLimit * 20; attempt++)
                {
                    var point = Orient(r.Range(55f, 345f), r.Range(55f, 345f));
                    int quadrant = 1 << ((point.x >= 200 ? 1 : 0) + (point.z >= 200 ? 2 : 0));
                    if (i < 3 && (quadrants & quadrant) != 0) continue;
                    float size = kinds[i] == HouseKind.Hobbit ? 11.34f :
                        kinds[i] == HouseKind.Treehouse ? (slot == 0 ? 8.6f : 8.9f) : Settings.HousePadSize;
                    var h = new HousePad(Ground(point), yaw, size, slot, labels[i]) { Kind = kinds[i] };
                    if (!ValidHouse(h)) continue;
                    Houses.Add(h);
                    quadrants |= quadrant;
                    break;
                }
                if (Houses.Count <= i) return false;
            }
            return true;
        }
        private bool ValidHouse(HousePad h)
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
            foreach (var line in Tracks)
                if (!LayoutGeometry.WildSite(h, line)) return false;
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
