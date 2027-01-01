using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    internal sealed partial class LayoutPlan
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
        private const float CrossingZ = 408, FordX = 588;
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
            float land = Settings.LowlandHeight + Settings.HillAmplitude * sum / total;
            // Swamps lie low and level.
            return Mathf.Lerp(land, Settings.LowlandHeight - 1.2f + .12f * (land - Settings.LowlandHeight), Weight(Biome.Swamp, p));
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
            PlanStart(); PlanRivers(); PlanBiomes(); PlanMaze(); PlanTracks(); MeasureWays();
            houseStream = new LayoutRandom(Seed, 6);
            RouteGrid grid = null;
            bool connected = false; HousePad[] kept = null;
            for (int attempt = 0; attempt <= Settings.AttemptLimit; attempt++)
            {
                if (attempt == Settings.AttemptLimit)
                {
                    Warnings.Add($"Seed {Seed}: route attempts exhausted; falling back to main river only.");
                    if (Rivers.Count > 1) Rivers.RemoveRange(1, Rivers.Count - 1);
                    if (Crossings.Count > 1) Crossings.RemoveRange(1, Crossings.Count - 1);
                    kept = null;
                }
                Houses.Clear(); Routes.Clear(); Approaches.Clear();
                if (!PlanHouses(kept)) { kept = null; continue; }
                OpenHouses(); ShapeTerrain(); TerrainShaper.AddRelief(this); DigPools(); grid = new RouteGrid(this); connected = true;
                var found = new List<Vector3>[Houses.Count];
                System.Threading.Tasks.Parallel.For(0, found.Length, i => found[i] = grid.Find(Start, Houses[i].Parking, i));
                foreach (var route in found)
                {
                    if (route == null) { connected = false; break; }
                    Routes.Add(new LayoutPolyline(route, Settings.RouteWidth));
                }
                if (connected) break;
                // Only the houses nobody can walk to move somewhere else.
                kept = Houses.ToArray(); for (int i = 0; i < kept.Length; i++) if (found[i] == null) kept[i] = null;
                Warnings.Add($"Seed {Seed}: route trial {attempt + 1} rejected; retrying house sites with the house stage stream.");
            }
            if (!connected) throw new InvalidOperationException($"Seed {Seed}: no valid connected layout for these settings, including simplified fallback.");
            DigHoles(); BuildMasks(); PlanMonsters(grid);
        }
        private void CheckSettings()
        {
            if (Settings.MapSize.x != Settings.MapSize.y || Settings.MapSize.x != 800)
                throw new ArgumentException("The rainforest is an 800 x 800 m map; scale changes require layout guide retuning.");
            if (Settings.HouseCount < 4 || Settings.HouseCount > 16 || Settings.HouseLabels == null || Settings.HouseLabels.Length < Settings.HouseCount)
                throw new ArgumentException("Provide 4-16 houses and at least that many distinct, non-empty labels.");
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
            float x = r.Range(172f, 196f), z = r.Range(160f, 200f);
            Start = Ground(Orient(x, z));
            Quaternion facing = Quaternion.Euler(0, -turn * 90, 0);
            // Orient's rotations are clockwise in XZ, i.e. negative Unity yaw.
            Vector3 right = facing * Vector3.right;
            Player = new Pose(Start - right * (Settings.SpawnSeparation / 2) + Vector3.up * .05f, facing);
            Vehicle = new Pose(Start + right * (Settings.SpawnSeparation / 2) + Vector3.up * .05f, facing);
        }
        // The main river wanders from edge to edge without a rhythm: long and short bends, some that double back,
        // some calm stretches. Courses are drawn until one leaves enough land between its bends to walk and live on.
        private void PlanRivers()
        {
            var r = new LayoutRandom(Seed, 5);
            float cell = Settings.GridCellSize;
            riverX = Mathf.Round(r.Range(528f, 552f) / cell) * cell;
            var shape = new LayoutRandom(Seed, 155);
            List<Vector2> course = null; float[] halves = null; int bridge = 0;
            for (int attempt = 0; attempt < 4000; attempt++)
            {
                var down = Wander(shape, -1); var up = Wander(shape, 1);
                if (down == null || up == null) continue;
                down.Reverse(); bridge = down.Count - 1; down.AddRange(up.GetRange(1, up.Count - 1));
                halves = RiverHalves(down, bridge, unchecked((uint)(Seed + attempt * 7919)) + 156);
                if (halves == null || !RiverFits(down, halves, bridge)) continue;
                course = down; break;
            }
            if (course == null) throw new InvalidOperationException($"Seed {Seed}: no room for the main river.");
            var main = new List<Vector3>(); var widths = new List<float>();
            for (int i = 0; i < course.Count; i++) { main.Add(River(course[i])); widths.Add(halves[i] * 2); }
            Rivers.Add(new RiverLayout(new LayoutPolyline(main, widths), true, Settings.WaterLevel, r.Range(Settings.MainDepth.x, Settings.MainDepth.y)));
            PlanArrival(main);
            Vector3 center = Orient(riverX, CrossingZ); center.y = Settings.LowlandHeight;
            Crossings.Add(new CrossingLayout(CrossingType.Bridge, center, Quaternion.Euler(0, 90 - turn * 90, 0), Settings.BridgeWidth, DeckLength, 0));
            // A side stream may join from the far side, where the main river leaves room for it and its ford.
            int count = r.Range(0, Mathf.Clamp(Settings.MaxTributaries, 0, 1) + 1);
            var mouths = new List<Vector2>();
            for (float z = 178; z <= 638 && count > 0; z += 4)
            {
                if (Mathf.Abs(z - CrossingZ) < 75) continue;
                var mouth = new Vector2(0, z); bool free = true; float near = float.MaxValue;
                for (int i = 0; i < course.Count; i++)
                {
                    float off = Mathf.Abs(course[i].y - z);
                    if (off < 55) free &= course[i].x + halves[i] < FordX - 22;
                    if (off < 3 && course[i].x > mouth.x) { mouth.x = course[i].x; near = off; }
                }
                // Not squeezed into a loop of the main river.
                for (int i = 0; i < course.Count; i++) free &= course[i].x < mouth.x + 30 || Mathf.Abs(course[i].y - z) > halves[i] + 34;
                if (free && near < 3) mouths.Add(mouth);
            }
            if (mouths.Count > 0)
            {
                Vector2 mouth = mouths[r.Range(0, mouths.Count)];
                float wave = 5 + ((LayoutRandom.Mix(unchecked((uint)Seed)) >> 16) % 4);
                var points = new List<Vector3>();
                for (float x = mouth.x; x < 804; x += 4)
                {
                    float at = Mathf.Min(x, 800);
                    float envelope = LayoutGeometry.Smooth((Mathf.Abs(at - FordX) - 16) / 40);
                    points.Add(River(new Vector2(at, mouth.y + Mathf.Sin((at - mouth.x) / 40f) * wave * envelope)));
                }
                Rivers.Add(new RiverLayout(new LayoutPolyline(points, r.Range(Settings.TributaryWidth.x, Settings.TributaryWidth.y)), false, Settings.WaterLevel, r.Range(Settings.TributaryDepth.x, Settings.TributaryDepth.y)));
                var c = Orient(FordX, mouth.y); c.y = Settings.WaterLevel - Settings.FordDepth;
                Crossings.Add(new CrossingLayout(CrossingType.Ford, c, Quaternion.Euler(0, -turn * 90, 0), Settings.BridgeWidth, Settings.FordLength, Rivers.Count - 1));
            }
        }
        private Vector3 River(Vector2 canonical)
        { var p = Orient(canonical.x, canonical.y); p.y = Settings.WaterLevel; return p; }
        // The river keeps this width at the bridge and where it cuts through the ridge at the map edge.
        private float NarrowHalf => Settings.MainRiverWidth.x / 2;
        private float DeckLength => Mathf.Ceil((NarrowHalf * 2 + Settings.BankWidth * 2 + 4) / 4) * 4 + 8;
        private const float CourseStep = 4;

        // One half of a course, from the bridge to the map edge, with a point every four metres.
        private List<Vector2> Wander(LayoutRandom r, int direction)
        {
            const float left = 335, right = 690;
            var start = new Vector2(riverX, CrossingZ);
            var points = new List<Vector2> { start };
            float edge = direction > 0 ? Settings.MapSize.x : 0, remaining = CourseStep;
            int side = r.Unit() < .65f ? -1 : 1;
            for (bool last = false; !last; side = -side)
            {
                float room = Mathf.Abs(edge - start.y); last = room < 145;
                // Any mix of short kinks and wide sweeps, each with its own length and lean.
                float aside = last ? r.Range(5f, 70f) : r.Unit() < .4f ? r.Range(18f, 75f) : r.Range(95f, 270f);
                float span = last ? room : Mathf.Min(r.Range(48f, 135f), room - 72);
                var end = new Vector2(Mathf.Clamp(start.x + side * aside, left, right), start.y + direction * span);
                float width = Mathf.Abs(end.x - start.x), skew = r.Range(-.32f, .32f);
                // Every turn runs along the map, so the pieces join smoothly. Long handles make the river double back.
                bool fold = !last && width > 105 && r.Unit() < .6f;
                float handle = fold ? Mathf.Min(r.Range(1.1f, 1.7f) * span, width * .95f) : Mathf.Clamp(Mathf.Sqrt(width * 24), span * .36f, span * .82f);
                var a = start + Vector2.up * (direction * handle * (1 + skew));
                var b = end - Vector2.up * (direction * handle * (last ? .8f : 1 - skew));
                var previous = start;
                for (int j = 1; j <= 256; j++)
                {
                    float t = j / 256f, u = 1 - t;
                    var next = u * u * u * start + 3 * u * u * t * a + 3 * u * t * t * b + t * t * t * end;
                    float segment = Vector2.Distance(previous, next);
                    if (segment >= remaining) { points.Add(Vector2.Lerp(previous, next, remaining / segment)); remaining += CourseStep; }
                    remaining -= segment; previous = next;
                }
                start = end;
                if (points.Count > 400) return null;
            }
            if (Vector2.Distance(points[points.Count - 1], start) < 1) points.RemoveAt(points.Count - 1);
            points.Add(start);
            return points;
        }
        // Radius of the bend at a point, measured a few steps to either side.
        private static float BendRadius(List<Vector2> course, int i)
        {
            int a = Mathf.Max(0, i - 2), b = Mathf.Min(course.Count - 1, i + 2);
            float turned = Vector2.Angle(course[a + 1] - course[a], course[b] - course[b - 1]) * Mathf.Deg2Rad;
            return (b - a - 1) * CourseStep / Mathf.Max(.001f, turned);
        }
        // Half the width at every point: broad pools and narrows in no fixed order, slimmer in tight bends.
        private float[] RiverHalves(List<Vector2> course, int bridge, uint salt)
        {
            int count = course.Count; float least = NarrowHalf, most = Settings.MainRiverWidth.y / 2;
            var raw = new float[count]; var halves = new float[count];
            for (int i = 0; i < count; i++)
            {
                float at = i * CourseStep, ends = Mathf.Min(i, count - 1 - i) * CourseStep, middle = Mathf.Abs(i - bridge) * CourseStep;
                float wide = Mathf.Clamp01(.5f + .85f * Noise(at / 62, .5f, salt) + .2f * Noise(at / 23, 3.5f, salt));
                float half = Mathf.Min(Mathf.Lerp(least, most, wide), (BendRadius(course, i) - 4) / 1.15f);
                raw[i] = Mathf.Lerp(least, Mathf.Max(least, half), LayoutGeometry.Smooth((middle - 26) / 40) * LayoutGeometry.Smooth((ends - 40) / 40));
            }
            for (int i = 0; i < count; i++)
            {
                float sum = 0, weight = 0;
                for (int k = -4; k <= 4; k++) { float w = 5 - Mathf.Abs(k); sum += raw[Mathf.Clamp(i + k, 0, count - 1)] * w; weight += w; }
                halves[i] = Mathf.Abs(i - bridge) * CourseStep < 12 ? least : sum / weight;
            }
            return halves;
        }
        private bool RiverFits(List<Vector2> course, float[] halves, int bridge)
        {
            const float neck = 42; // Land between two stretches of the river.
            int count = course.Count; float size = Settings.MapSize.x, reach = DeckLength / 2 + 36, widest = 0;
            for (int i = 0; i < count; i++)
            {
                var p = course[i]; widest = Mathf.Max(widest, halves[i]);
                if (i > 1 && i < count - 2 && BendRadius(course, i) < halves[i] * 1.1f + 3) return false;
                // Straight at the edges, and nowhere else near them.
                if (Mathf.Min(p.y, size - p.y) < 66 + halves[i] && Mathf.Min(i, count - 1 - i) * CourseStep > 125) return false;
                float along = Mathf.Abs(i - bridge) * CourseStep;
                if (along <= 8 && Mathf.Abs(p.x - riverX) > 1.2f) return false;
                // Both ends of the bridge need dry land.
                float ramp = new Vector2(Mathf.Max(0, Mathf.Abs(p.x - riverX) - reach), p.y - CrossingZ).magnitude;
                if (along > 24 && ramp < halves[i] + 13) return false;
            }
            if (widest * 2 < Settings.MainRiverWidth.x * 1.5f) return false;
            float length = (count - 1) * CourseStep, straight = Vector2.Distance(course[0], course[count - 1]);
            if (length < straight * 1.55f) return false;
            int bends = 0; float turned = 0;
            for (int i = 2; i < count; i++)
            {
                float angle = Vector2.SignedAngle(course[i - 1] - course[i - 2], course[i] - course[i - 1]);
                if (angle * turned < 0) { if (Mathf.Abs(turned) > 62) bends++; turned = 0; }
                turned += angle;
            }
            if (bends < 5) return false;
            for (int i = 0; i < count; i++) for (int j = i + 12; j < count; j++)
            {
                float need = halves[i] + halves[j] + neck;
                if ((j - i) * CourseStep > need * 1.6f && (course[i] - course[j]).sqrMagnitude < need * need) return false;
            }
            return true;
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
        // How much larger than drawn the burrows are built, and how wide that makes them.
        internal const float HobbitScale = 1.95f, HobbitSpan = 8.4f * HobbitScale;
        private bool PlanHouses(HousePad[] kept)
        {
            var r = houseStream; var labelRng = new LayoutRandom(Seed, 61); var yawRng = new LayoutRandom(Seed, 62);
            var labels = (string[])Settings.HouseLabels.Clone();
            for (int i = labels.Length - 1; i > 0; i--) { int j = labelRng.Range(0, i + 1); string tmp = labels[i]; labels[i] = labels[j]; labels[j] = tmp; }
            var mix = new LayoutRandom(Seed, 63);
            var kinds = new HouseKind[Settings.HouseCount];
            bool hobbits = Settings.HobbitHousePrefabs.Length > 0, trees = Settings.TreehousePrefabs.Length > 0;
            // Every name has its own house, so that "Red House" is the red one.
            bool named = Settings.HouseDesigns.Length == Settings.HouseLabels.Length && Array.TrueForAll(Settings.HouseDesigns, d => d.Prefab != null);
            for (int i = 0; i < kinds.Length; i++)
            {
                int j = mix.Range(0, i + 1);
                kinds[i] = kinds[j];
                kinds[j] = named ? HouseKind.Named : hobbits && (!trees || i % 2 == 0) ? HouseKind.Hobbit :
                    trees ? HouseKind.Treehouse : HouseKind.Legacy;
            }
            int burrow = 0, tree = 0, quadrants = 0;
            int Quarter(Vector3 p) => 1 << ((p.x >= Settings.MapSize.x / 2 ? 1 : 0) + (p.z >= Settings.MapSize.x / 2 ? 2 : 0));
            var pads = new HousePad[kinds.Length];
            if (kept != null) for (int i = 0; i < kept.Length; i++) if ((pads[i] = kept[i]) != null) { Houses.Add(pads[i]); if (i < 3) quadrants |= Quarter(pads[i].Center); }
            for (int i = 0; i < kinds.Length; i++)
            {
                float yaw = yawRng.Range(0f, 360f);
                int slot = named ? Array.IndexOf(Settings.HouseLabels, labels[i]) : kinds[i] == HouseKind.Hobbit ? burrow++ % Settings.HobbitHousePrefabs.Length :
                    kinds[i] == HouseKind.Treehouse ? tree++ % Settings.TreehousePrefabs.Length :
                    Settings.Houses.Length == 0 ? -1 : mix.Range(0, Settings.Houses.Length);
                if (pads[i] != null) continue;
                // Mostly at the end of a way that leads nowhere else. The first three go to different quarters of the map.
                // Named houses get a site that the biggest would fit on, so that a new model does not move them.
                float size = named || kinds[i] == HouseKind.Hobbit ? HobbitSpan : kinds[i] == HouseKind.Treehouse ? (slot == 0 ? 8.6f : 8.9f) : Settings.HousePadSize;
                for (int attempt = 0; attempt < Settings.AttemptLimit * 30; attempt++)
                {
                    int node = r.Range(Crossings.Count * 2 + 1, Nodes.Count), ends = links[node].Count;
                    if (ends == 0 || ends > 1 && attempt < Settings.AttemptLimit * 15) continue;
                    var point = Nodes[node]; int quadrant = Quarter(point);
                    if (i < 3 && (quadrants & quadrant) != 0) continue;
                    var h = new HousePad(Ground(point), yaw, size, slot, labels[i]) { Kind = kinds[i] };
                    if (!ValidHouse(h)) continue;
                    if (named) h = new HousePad(h.Center, yaw, Mathf.Min(HobbitSpan, Settings.HouseDesigns[slot].Ground), slot, labels[i]) { Kind = HouseKind.Named, Door = Settings.HouseDesigns[slot].Door };
                    Houses.Add(pads[i] = h);
                    quadrants |= quadrant;
                    break;
                }
                if (pads[i] == null) return false;
            }
            Houses.Clear(); Houses.AddRange(pads);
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
                if (c.Type != CrossingType.Bridge || (p.x - c.Center.x) * (p.x - c.Center.x) + (p.z - c.Center.z) * (p.z - c.Center.z) > c.Length * c.Length) continue;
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
