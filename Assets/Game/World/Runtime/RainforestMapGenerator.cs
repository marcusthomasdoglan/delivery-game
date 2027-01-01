using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    public sealed partial class RainforestMapGenerator : MonoBehaviour, IMapGenerator, ISkyDisplay
    {
        public const int GeneratorVersion = 14;
        public RainforestMapSettings Settings;
        [Tooltip("Test scene seed only. Gameplay must call Generate with the host's seed.")]
        public int TestSeed = 1;
        public bool GenerateOnPlay = true;
        public bool ShowOverlays = true;
        public bool ShowMasks;
        public MapLayout CurrentLayout { get; private set; }
        public RainforestLayoutData LayoutData { get; private set; }
        public ForestDressing Dressing { get; private set; }
        public string LayoutHash { get; private set; }
        public double LastGenerationMilliseconds { get; private set; }
        internal readonly List<string> Steps = new List<string>(); // How long each part took, for tuning.
        public event Action<MapLayout> MapReady;
        private GameObject generated;
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private bool generating;
        private DayPhase phase;
        private float progress = .25f;
        public void ShowTime(DayPhase newPhase, float newProgress)
        {
            phase = newPhase; progress = newProgress;
            if (Dressing?.Renderer) Dressing.Renderer.ShowTime(phase, progress);
        }
        internal LayoutPlan Plan { get; private set; }
        private void Start() { if (GenerateOnPlay && CurrentLayout == null) Generate(TestSeed); }
        private void OnDestroy() { Clear(); }
        public void Clear()
        {
            if (generated != null) { generated.SetActive(false); Dispose(generated); }
            generated = null; Dressing = null;
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Dispose(owned[i]);
            owned.Clear(); CurrentLayout = null; LayoutData = null; LayoutHash = null; Plan = null;
        }
        private static void Dispose(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        internal T Own<T>(T o) where T : UnityEngine.Object { owned.Add(o); return o; }
        public MapLayout Generate(int seed)
        {
            if (generating) throw new InvalidOperationException("Rainforest Generate is not reentrant.");
            if (Settings == null) throw new InvalidOperationException("Assign RainforestMapSettings (run RainforestSetup.Generate).");
            generating = true;
            var step = System.Diagnostics.Stopwatch.StartNew(); void Step(string name) { Steps.Add($"{name} {step.ElapsedMilliseconds}"); step.Restart(); }
            // This timer is telemetry only: it never feeds random state, decisions, or the hash.
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Clear();
                if (transform.position != Vector3.zero || transform.rotation != Quaternion.identity || transform.lossyScale != Vector3.one)
                    throw new InvalidOperationException("The rainforest generator requires an identity world transform.");
                Steps.Clear(); Plan = new LayoutPlan(seed, Settings); Plan.Build(); Step("plan");
                generated = new GameObject("Rainforest_Generated"); generated.transform.SetParent(transform, false);
                generated.hideFlags = HideFlags.DontSave;
                Material structure = Resolve(Settings.StructureMaterial, "Structure", new Color(.36f, .29f, .23f));
                Material door = Resolve(Settings.DoorMaterial, "Door", new Color(.79f, .59f, .29f));
                Material water = RiverMaterial();
                var terrain = BuildTerrain(); var objects = new List<PlacedLayoutObject>();
                BuildWalls(); BuildBorder(); BuildHouses(objects, structure, door); BuildCrossings(objects, structure); BuildDepot(objects);
                foreach (var river in Plan.Rivers) BuildWater(river, water);
                foreach (string warning in Plan.Warnings) Debug.LogWarning(warning, this);
                Step("objects");
                LayoutData = new RainforestLayoutData(Plan, terrain, objects, Plan.Masks, Settings.HeightmapResolution);
                Dressing = new ForestDressing(this);
                Dressing.Dress(LayoutData); ShowTime(phase, progress); Step("dressing");
                if (Settings.DressingStage is IMapDressingStage assigned) assigned.Dress(LayoutData);
                foreach (var component in GetComponents<MonoBehaviour>())
                    if (component != this && component is IMapDressingStage stage) stage.Dress(LayoutData);
                var output = new MapLayout { Seed = seed, PlayerSpawn = Plan.Player, VehicleSpawn = Plan.Vehicle };
                for (int i = 0; i < Plan.Houses.Count; i++)
                    output.DeliveryPoints.Add(new DeliveryPoint { Id = i, DropOff = Plan.Houses[i].DropOff, HouseLabel = Plan.Houses[i].Label });
                output.MonsterSpawns.AddRange(Plan.Monsters);
                output.Lairs.AddRange(Plan.Lairs());
                output.AmbushSpots.AddRange(Dressing.Groves); output.LowCrowns.AddRange(Dressing.LowCrowns());
                for (int i = 0; i < Plan.Rivers.Count; i++)
                {
                    var river = Plan.Rivers[i]; output.Rivers.Add(new Waterway(river.Centerline.Points, river.Centerline.HalfAt, river.WaterLevel) { Lane = Dressing.Lane(i) });
                }
                output.Pools.AddRange(Plan.Pools); output.Vines = Dressing.Vines(); var plan = Plan;
                output.Climate = p => new Vector3(plan.Weight(Biome.Dark, p), plan.Weight(Biome.Swamp, p), plan.Weight(Biome.Mist, p));
                output.ArrivesByRiver = true; output.BoatSpawn = Plan.Boat; output.GroundAt = Dressing.FootingAt; output.Disturb = Dressing.Disturb;
                CurrentLayout = output; LayoutHash = RainforestHash.Compute(LayoutData, output); Step("rest");
                stopwatch.Stop(); LastGenerationMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
                MapReady?.Invoke(output); return output;
            }
            catch { Clear(); throw; }
            finally { generating = false; }
        }
        private Material Resolve(Material slot, string name, Color color)
        {
            if (slot != null) return slot;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader missing.");
            var m = Own(new Material(shader) { name = name }); m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", .2f); return m;
        }
        // The living river. Without its shader the plain material still works.
        private Material RiverMaterial()
        {
            var shader = Resources.Load<Shader>("ForestRiver"); River = null;
            if (!Settings.LivingRiver || shader == null || !shader.isSupported) return Resolve(Settings.Water, "M_Env_RiverWaterPlaceholder", Settings.WaterColor);
            return River = Own(new Material(shader) { name = "M_River" });
        }
        internal Material River { get; private set; }
        private Terrain BuildTerrain()
        {
            int n = Settings.HeightmapResolution;
            var data = Own(new TerrainData { name = "RainforestTerrain", heightmapResolution = n, size = new Vector3(Settings.MapSize.x, Settings.TerrainHeight, Settings.MapSize.y), alphamapResolution = n - 1, baseMapResolution = n - 1 });
            var normalized = new float[n, n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) normalized[z, x] = Plan.Heights[z, x] / Settings.TerrainHeight;
            data.SetHeights(0, 0, normalized);
            var go = Terrain.CreateTerrainGameObject(data); go.name = "RainforestTerrain"; go.transform.SetParent(generated.transform, false);
            var terrain = go.GetComponent<Terrain>(); var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (Settings.TerrainMaterial != null) terrain.materialTemplate = Own(new Material(Settings.TerrainMaterial));
            else if (shader != null) terrain.materialTemplate = Own(new Material(shader));
            terrain.heightmapPixelError = .5f; terrain.drawInstanced = true; terrain.basemapDistance = 2000; return terrain;
        }
        private void BuildWalls()
        {
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("MapBoundaryWall_" + i); go.transform.SetParent(generated.transform, false);
                bool vertical = i < 2;
                go.transform.position = vertical ? new Vector3(i == 0 ? 0 : Settings.MapSize.x, Settings.BoundaryWallHeight / 2, Settings.MapSize.y / 2) : new Vector3(Settings.MapSize.x / 2, Settings.BoundaryWallHeight / 2, i == 2 ? 0 : Settings.MapSize.y);
                go.AddComponent<BoxCollider>().size = vertical ? new Vector3(Settings.BoundaryWallThickness, Settings.BoundaryWallHeight, Settings.MapSize.y) : new Vector3(Settings.MapSize.x, Settings.BoundaryWallHeight, Settings.BoundaryWallThickness);
            }
        }
        private GameObject Place(GameObject prefab, Func<GameObject> fallback, Vector3 position, Quaternion rotation, LayoutObjectType type, int slot, List<PlacedLayoutObject> records)
        {
            var go = prefab != null ? Instantiate(prefab) : fallback();
            go.transform.SetParent(generated.transform, false); go.transform.SetPositionAndRotation(position, rotation);
            if (prefab == null) foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null && filter.sharedMesh.name == "RainforestRampMesh") Own(filter.sharedMesh);
            records.Add(new PlacedLayoutObject(type, slot, go.transform)); return go;
        }
        public static Transform FindMarker(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++) { var result = FindMarker(root.GetChild(i), name); if (result != null) return result; }
            return null;
        }
        private void BuildHouses(List<PlacedLayoutObject> records, Material body, Material door)
        {
            for (int i = 0; i < Plan.Houses.Count; i++)
            {
                var h = Plan.Houses[i];
                var slots = h.Kind == HouseKind.Hobbit ? Settings.HobbitHousePrefabs :
                    h.Kind == HouseKind.Treehouse ? Settings.TreehousePrefabs : Settings.Houses;
                var prefab = h.SlotIndex < 0 ? null : h.Kind == HouseKind.Named ? Settings.HouseDesigns[h.SlotIndex].Prefab : slots[h.SlotIndex];
                var go = Place(prefab, () => RainforestPlaceholders.House(body, door), h.Center, Quaternion.Euler(0, h.Yaw, 0), LayoutObjectType.House, h.SlotIndex, records);
                go.name = "House_" + i;
                var marker = FindMarker(go.transform, "DeliveryPoint");
                if (marker == null)
                {
                    marker = RainforestPlaceholders.Marker("DeliveryPoint", go.transform, new Vector3(0, 0, Settings.HouseFootprint.y / 2 + 1.5f));
                    Debug.LogWarning($"Seed {Plan.Seed}: house {i} lacks DeliveryPoint; added a pad marker to its instance.", go);
                }
                h.DropOff = new Pose(marker.position, Quaternion.LookRotation(-go.transform.forward, Vector3.up));
                if (FindMarker(go.transform, "HouseSign") == null) Debug.LogWarning($"Seed {Plan.Seed}: house {i} lacks HouseSign.", go);
                if (go.GetComponentsInChildren<Collider>().Length == 0) Debug.LogWarning($"Seed {Plan.Seed}: house {i} has no colliders.", go);
            }
        }
        private void BuildCrossings(List<PlacedLayoutObject> records, Material body)
        {
            foreach (var c in Plan.Crossings)
            {
                if (c.Type == CrossingType.Ford)
                { if (Settings.Ford != null) Place(Settings.Ford, null, c.Center, c.Rotation, LayoutObjectType.Ford, 0, records); continue; }
                float length = c.Length - 8; Vector3 forward = c.Rotation * Vector3.forward;
                int pieces = Mathf.RoundToInt(length / 4);
                float gap = BridgeGap(c);
                for (int i = 0; i < pieces; i++) if (Mathf.Abs(-length / 2 + i * 4 + 2) > gap) Place(Settings.BridgeDeck, () => RainforestPlaceholders.Deck(body), c.Center + forward * (-length / 2 + i * 4), c.Rotation, LayoutObjectType.BridgeDeck, 0, records);
                Place(Settings.BridgeRamp, () => RainforestPlaceholders.Ramp(body), c.Center - forward * length / 2, c.Rotation * Quaternion.Euler(0, 180, 0), LayoutObjectType.BridgeRamp, 0, records);
                Place(Settings.BridgeRamp, () => RainforestPlaceholders.Ramp(body), c.Center + forward * length / 2, c.Rotation, LayoutObjectType.BridgeRamp, 0, records);
            }
        }
        // Half the length of the missing middle of a broken bridge. Two pieces stay on either side.
        internal float BridgeGap(CrossingLayout c)
        {
            if (!Settings.BrokenBridge || c.Type != CrossingType.Bridge) return 0;
            return Mathf.Max(0, Mathf.RoundToInt((c.Length - 8) / 4) - 4) * 2;
        }
        private void BuildDepot(List<PlacedLayoutObject> records)
        {
            Vector3 point = Plan.Start - Plan.Player.rotation * Vector3.forward * 13;
            RainforestPlaceholders.Marker("StartDepotPoint", generated.transform, point);
            if (Settings.StartDepot == null) return;
            var go = Place(Settings.StartDepot, null, point, Plan.Player.rotation, LayoutObjectType.Depot, 0, records);
            foreach (var collider in go.GetComponentsInChildren<Collider>())
            {
                var bounds = collider.bounds;
                if (bounds.SqrDistance(Plan.Player.position) < Settings.PlayerClearRadius * Settings.PlayerClearRadius || bounds.SqrDistance(Plan.Vehicle.position) < 36)
                    throw new InvalidOperationException("StartDepot is too large for the reserved rear slot; it blocks spawn clearance.");
            }
        }
        private void BuildWater(RiverLayout river, Material material)
        {
            var line = river.Centerline; int count = line.Points.Count; var vertices = new Vector3[count * 2]; var uv = new Vector2[count * 2]; var course = new Vector2[count * 2]; float along = 0; var triangles = new int[(count - 1) * 6];
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = line.Points[Mathf.Min(count - 1, i + 1)] - line.Points[Mathf.Max(0, i - 1)]; tangent.y = 0;
                Vector3 right = Vector3.Cross(Vector3.up, tangent.normalized) * line.HalfAt(i);
                vertices[i * 2] = line.Points[i] - right; vertices[i * 2 + 1] = line.Points[i] + right;
                // Metres across and along, and which way the water runs.
                if (i > 0) along += Vector3.Distance(line.Points[i], line.Points[i - 1]);
                uv[i * 2] = new Vector2(-line.HalfAt(i), along); uv[i * 2 + 1] = new Vector2(line.HalfAt(i), along);
                course[i * 2] = course[i * 2 + 1] = new Vector2(tangent.normalized.x, tangent.normalized.z);
                if (i == count - 1) continue;
                int k = i * 6, v = i * 2; triangles[k] = v; triangles[k + 1] = v + 2; triangles[k + 2] = v + 1; triangles[k + 3] = v + 1; triangles[k + 4] = v + 2; triangles[k + 5] = v + 3;
            }
            var mesh = Own(new Mesh { name = "RiverWater", vertices = vertices, uv = uv, uv2 = course, triangles = triangles }); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(river.Main ? "MainRiverWater" : "TributaryWater"); go.transform.SetParent(generated.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
