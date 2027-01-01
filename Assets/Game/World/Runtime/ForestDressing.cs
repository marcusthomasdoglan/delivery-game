using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    public sealed partial class ForestDressing : IMapDressingStage
    {
        private sealed class Prototype
        {
            public readonly List<ForestRenderer.Part> Parts = new List<ForestRenderer.Part>();
            public float Radius, Height, Foot, Downward, Span, CrownBase = float.MaxValue;
            public Bounds Trunk, Solid;
            public bool LongX;
            public long Triangles;
            public float Drop => Height+Downward;
        }
        private struct Placement
        {
            public int Id;
            // Ground contact, or the top attachment when Hang is set.
            public Vector3 Point;
            public float Scale, Yaw, Pitch, Roll;
            public bool Shore, Hang;
            // Trees only: trunk center on the ground and trunk radius.
            public Vector3 Axis;
            public float Girth;
        }
        private struct Disc
        {
            public Vector3 Root, Center;
            // Clear: rocks and logs keep this far away, to leave the way under the tree open.
            public float Radius, Clear;
            public int Index;
        }
        // Every disc also stands in the list of each square it comes near, so that a plant only looks at its neighbours.
        private sealed class Discs : List<Disc>
        {
            private readonly float Reach;
            public Discs(float reach = 4) { Reach = reach; }
            private const float Side = 8;
            private static readonly List<Disc> none = new List<Disc>();
            private readonly Dictionary<Vector2Int,List<Disc>> squares = new Dictionary<Vector2Int,List<Disc>>();
            public new void Add(Disc disc)
            {
                disc.Index = Count;
                base.Add(disc);
                float far = Mathf.Max(disc.Radius,disc.Clear)+Reach;
                int x1 = Mathf.FloorToInt((disc.Center.x+far)/Side), z1 = Mathf.FloorToInt((disc.Center.z+far)/Side);
                for (int z = Mathf.FloorToInt((disc.Center.z-far)/Side); z <= z1; z++) for (int x = Mathf.FloorToInt((disc.Center.x-far)/Side); x <= x1; x++)
                {
                    var key = new Vector2Int(x,z); if (!squares.TryGetValue(key,out var list)) squares.Add(key,list = new List<Disc>()); list.Add(disc);
                }
            }
            // All that are closer to the point than their own size plus the reach, and some more.
            public List<Disc> Near(Vector3 p, float reach) => reach > Reach ? this : squares.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/Side),Mathf.FloorToInt(p.z/Side)),out var list) ? list : none;
        }
        private readonly Discs axes = new Discs();
        // Wider queries use a separate grid so the millions of small plant checks stay cheap.
        // Both grids retain insertion order, including when choosing random vine endpoints.
        private readonly Discs treeNeighbours = new Discs(16);
        private readonly Discs solids = new Discs();
        private readonly List<Placement> placements = new List<Placement>();
        private readonly List<Placement> trees = new List<Placement>();
        private readonly List<Bounds> houses = new List<Bounds>();
        private readonly Prototype[] kit = new Prototype[ForestKit.Slots.Length];
        private readonly RainforestMapGenerator owner;
        private readonly RainforestMapSettings s;
        private RainforestLayoutData data;
        private float[,] trail, water, route;
        private float cell;
        private int n;
        public ForestRenderer Renderer { get; private set; }
        public Vector3 DarkDirection { get; private set; } = Vector3.forward;
        public Vector3 DarkView { get; private set; }
        public ulong Hash { get; private set; } = 14695981039346656037UL;
        private void Mix(int value) => Hash = unchecked((Hash ^ (uint)value) * 1099511628211UL);
        internal ForestDressing(RainforestMapGenerator generator)
        {
            owner = generator;
            s = owner.Settings;
        }
        public void Dress(RainforestLayoutData layout)
        {
            data = layout;
            var root = data.Terrain.transform.parent;
            var dressing = new GameObject("ForestDressing");
            dressing.transform.SetParent(root,false);
            Renderer = dressing.AddComponent<ForestRenderer>();
            Renderer.River = owner.River; Renderer.SetUpSky(s, owner.Plan.Boat.rotation.eulerAngles.y);
            // Newly placed houses have not had a physics step. Sync for non-box
            // replacements and measure placeholder geometry directly from local space.
            Physics.SyncTransforms();
            for (int i = 0; i < data.HousePads.Count; i++)
            {
                var h = data.HousePads[i];
                Transform house = root.Find("House_" + i);
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                var toHouse = house.worldToLocalMatrix;
                foreach (var mesh in house.GetComponentsInChildren<Renderer>())
                    bounds.Encapsulate(GeometryUtility.CalculateBounds(BoxCorners(mesh.localBounds),toHouse * mesh.transform.localToWorldMatrix));
                foreach (var collider in house.GetComponentsInChildren<Collider>())
                {
                    if (!collider.enabled) continue;
                    if (collider is BoxCollider box)
                        bounds.Encapsulate(GeometryUtility.CalculateBounds(BoxCorners(new Bounds(box.center,box.size)),
                            toHouse * box.transform.localToWorldMatrix));
                    else bounds.Encapsulate(GeometryUtility.CalculateBounds(BoxCorners(collider.bounds),toHouse));
                }
                houses.Add(bounds);
                if (house.GetComponentInChildren<Light>() != null) continue;
                var lamp = new GameObject("Door glow").AddComponent<Light>();
                lamp.transform.SetParent(house, false);
                lamp.transform.position = h.DropOff.position + Vector3.up*2;
                lamp.type = LightType.Point;
                lamp.shadows = LightShadows.None;
                lamp.range = 9;
                lamp.color = s.DoorGlow;
                lamp.intensity = 3;
            }
            ReadRoots();
            ReadKit();
            BuildFields();
            Paint();
            Compose();
        }

        private void ReadKit()
        {
            // Same order as ForestKit.Slots and Env.
            var slots = new[] { s.PF_Env_CanopyTree_A,s.PF_Env_CanopyTree_B,s.PF_Env_Palm_A,
                s.PF_Env_Broadleaf_A,s.PF_Env_Bush_A,s.PF_Env_Fern_A,s.PF_Env_Undergrowth_A,
                s.PF_Env_Rock_L_A,s.PF_Env_Rock_L_B,s.PF_Env_Rock_S_A,
                s.PF_Env_WaterPlant_A,s.PF_Env_FallenLog_A,s.PF_Env_Vine_A,
                s.PF_Env_Tree_Fig_A,s.PF_Env_Tree_Understory_A,s.PF_Env_Bush_B,s.PF_Env_Bush_C,s.PF_Env_Bush_D,
                s.PF_Env_Plant_Heliconia_A,s.PF_Env_Rock_M_A,s.PF_Env_FallenLog_B,s.PF_Env_Vine_B,
                s.PF_Env_Stump_A,s.PF_Env_RootCluster_A };
            var colors = new Dictionary<string,Material>();
            var instanced = new Dictionary<(Material,int),Material>();
            Material ColorMaterial(string hex)
            {
                if (!colors.TryGetValue(hex, out var m))
                {
                    m = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    m.SetColor("_BaseColor", ForestKit.Tint(hex));
                    m.SetFloat("_Smoothness",.05f);
                    m.SetFloat("_Cull",0);
                    m.enableInstancing = true;
                    colors.Add(hex,m);
                }
                return m;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                var prefab = slots[i];
                var kind = ForestKit.Kind(i);
                bool tree = kind == ForestKind.Tree, art = prefab && !ForestKit.Legacy(prefab);
                if (!art)
                {
                    prefab = ForestKit.Make(i,mesh => owner.Own(mesh),ColorMaterial);
                    prefab.SetActive(false);
                    prefab.transform.SetParent(Renderer.transform,false);
                }
                var model = kit[i] = new Prototype();
                bool low = kind == ForestKind.Cover || kind == ForestKind.Pebble;
                float limit = tree || i == Env.RockLA || i == Env.RockLB ? s.TreeDistance :
                    low ? s.CoverDistance : s.PlantDistance;
                float shadow = tree ? 80 : low ? 26 : 42;
                var box = prefab.GetComponent<BoxCollider>();
                if (box) model.Solid = new Bounds(box.center,box.size);
                var group = prefab.GetComponent<LODGroup>();
                var lods = group ? group.GetLODs() : Array.Empty<LOD>();
                var capsule = prefab.GetComponentInChildren<CapsuleCollider>(true);
                if (capsule && (tree || kind == ForestKind.Deadwood))
                {
                    var matrix = prefab.transform.worldToLocalMatrix * capsule.transform.localToWorldMatrix;
                    var size = Vector3.one*(2*capsule.radius);
                    size[capsule.direction] = Mathf.Max(size.x,capsule.height);
                    var shape = GeometryUtility.CalculateBounds(BoxCorners(new Bounds(capsule.center,size)),matrix);
                    if (tree) model.Trunk = shape; else model.Solid = shape;
                }
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (!mesh || !renderer) continue;
                    var local = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    if (art && roots.TryGetValue(i,out var foot)) { mesh = foot.Model; local = Matrix4x4.identity; }
                    var b = GeometryUtility.CalculateBounds(BoxCorners(mesh.bounds),local);
                    var side = new Vector2(Mathf.Abs(b.center.x)+b.extents.x,Mathf.Abs(b.center.z)+b.extents.z);
                    // Crowns are round, so the corners of their bounds are empty.
                    float far = tree && art ? Mathf.Max(side.x,side.y) : side.magnitude;
                    model.Radius = Mathf.Max(model.Radius,far);
                    model.Span = Mathf.Max(model.Span,side.y);
                    model.Height = Mathf.Max(model.Height,b.max.y);
                    model.Downward = Mathf.Max(model.Downward,-b.min.y);
                    if (b.min.y < 3.5f) model.Foot = Mathf.Max(model.Foot,far);
                    else model.CrownBase = Mathf.Min(model.CrownBase,b.min.y);
                    float near = 0, end = limit;
                    for (int l = 0; l < lods.Length; l++)
                    {
                        if (Array.IndexOf(lods[l].renderers,renderer) < 0) continue;
                        near = l == 0 ? 0 : group.size / Mathf.Max(.01f,1.155f*lods[l-1].screenRelativeTransitionHeight);
                        end = Mathf.Min(limit,group.size / Mathf.Max(.01f,1.155f*lods[l].screenRelativeTransitionHeight));
                        break;
                    }
                    var mats = renderer.sharedMaterials;
                    for (int j = 0; j < mesh.subMeshCount && j < mats.Length; j++)
                    {
                        Material m = mats[j];
                        if (!m) continue;
                        if (art)
                        {
                            // One night-graded copy per source material and slot, shared by every instance.
                            bool leafy = kind == ForestKind.Plant || kind == ForestKind.Cover;
                            if (!instanced.TryGetValue((m,i),out var copy))
                            {
                                copy = owner.Own(new Material(m) { enableInstancing = true });
                                if (copy.HasProperty("_BaseColor"))
                                    copy.SetColor("_BaseColor",copy.GetColor("_BaseColor")*s.NightTint);
                                // Low plants stand in the carpet. A faint share of their own
                                // texture keeps them from turning into black cutouts in shade.
                                if (leafy && copy.HasProperty("_EmissionMap") && copy.HasProperty("_BaseMap"))
                                {
                                    copy.SetTexture("_EmissionMap",copy.GetTexture("_BaseMap"));
                                    copy.SetColor("_EmissionColor",new Color(.14f,.2f,.12f));
                                    GroundCoverKit.EnableGlow(copy);
                                }
                                instanced.Add((m,i),copy);
                            }
                            m = copy;
                        }
                        model.Parts.Add(new ForestRenderer.Part { Local = local, Material = m,
                            Mesh = mesh, Submesh = j, Near = near, Far = end, Shadow = shadow, Low = low });
                        model.Triangles += mesh.GetIndexCount(j)/3;
                    }
                }
                if (model.Parts.Count == 0) throw new InvalidOperationException(prefab.name + " needs static mesh renderers.");
                if (tree)
                {
                    if (model.Trunk.size == Vector3.zero)
                        model.Trunk = new Bounds(Vector3.up*model.Height*.32f,new Vector3(1.3f,model.Height*.64f,1.3f));
                    float trunkReach = Mathf.Max(Mathf.Abs(model.Trunk.center.x)+model.Trunk.extents.x,
                        Mathf.Abs(model.Trunk.center.z)+model.Trunk.extents.z);
                    // A one-mesh tree has no separate crown to measure. The artist's trunk
                    // capsule ends where the crown begins and gives its size at foot level.
                    if (model.CrownBase == float.MaxValue)
                    {
                        model.CrownBase = model.Trunk.max.y;
                        model.Foot = trunkReach;
                    }
                    else model.Foot = Mathf.Max(model.Foot,trunkReach);
                }
                if (ForestKit.Solid(i) && model.Solid.size == Vector3.zero)
                {
                    var size = kind == ForestKind.Deadwood ? new Vector3(.66f,.66f,model.Radius*1.8f) :
                        new Vector3(model.Foot,model.Height*.8f,model.Foot);
                    model.Solid = new Bounds(Vector3.up*size.y*.46f,size);
                }
                model.LongX = model.Solid.size.x > model.Solid.size.z;
                foreach (var pair in instanced) if (pair.Key.Item2 == i) Enliven(i,model,pair.Value);
                if (Shrub(i)) Veil(model);
            }
        }
        private static Vector3[] BoxCorners(Bounds b)
        {
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
                corners[i] = new Vector3((i&1)==0 ? b.min.x : b.max.x,(i&2)==0 ? b.min.y : b.max.y,(i&4)==0 ? b.min.z : b.max.z);
            return corners;
        }

        // Signed distances from the edge of each corridor. Rasterize short segments locally.
        private void BuildFields()
        {
            n = data.MaskResolution;
            cell = data.MapSize.x/(n-1);
            trail = new float[n,n];
            water = new float[n,n];
            route = new float[n,n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) trail[z,x] = water[z,x] = route[z,x] = 100;
            void Stroke(LayoutPolyline line, float[,] field)
            {
                float radius = line.Width*.5f+12;
                for (int i = 1; i < line.Points.Count; i++)
                {
                    var a = line.Points[i-1]; var b = line.Points[i];
                    int x0 = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.x,b.x)-radius)/cell));
                    int z0 = Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(a.z,b.z)-radius)/cell));
                    int x1 = Mathf.Min(n-1,Mathf.CeilToInt((Mathf.Max(a.x,b.x)+radius)/cell));
                    int z1 = Mathf.Min(n-1,Mathf.CeilToInt((Mathf.Max(a.z,b.z)+radius)/cell));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float d = LayoutGeometry.SegmentDistance(new Vector3(x*cell,0,z*cell),a,b,out float t)+line.Slack(i,t);
                        field[z,x] = Mathf.Min(field[z,x],d-line.Width*.5f);
                    }
                }
            }
            foreach (var t in data.Tracks) Stroke(t,trail);
            foreach (var r in data.Rivers) Stroke(r.Centerline,water);
            foreach (var r in data.VanRoutes) Stroke(r,route);
        }
        private float Zone(Vector3 p) => Weight(Biome.Dark,p);
        private void Paint()
        {
            var terrain = data.Terrain.terrainData;
            var layers = new[] { s.TL_RainforestLeafLitter,s.TL_RainforestDirtPath,s.TL_RainforestMud,s.TL_RiverbankMud,s.TL_Riverbed };
            for (int i = 0; i < layers.Length; i++)
            {
                // Saved placeholder soils keep their old browns. Swap in the current moss
                // tints. The riverbed and any real art layer stay as assigned.
                if (layers[i] && (i==4 || layers[i].name!=ForestKit.Layers[i]+"Placeholder")) continue;
                layers[i] = ForestKit.Layer(i);
                owner.Own(layers[i].diffuseTexture);
                owner.Own(layers[i]);
            }
            terrain.terrainLayers = layers;
            int size = terrain.alphamapResolution;
            float[,,] paint = new float[size,size,5];
            for (int z = 0; z < size; z++) for (int x = 0; x < size; x++)
            {
                int u = Mathf.RoundToInt(x*(n-1f)/(size-1)), v = Mathf.RoundToInt(z*(n-1f)/(size-1));
                var mask = data.MaskAt(u,v);
                float bank = 1-LayoutGeometry.Smooth((water[v,u]-.6f)/5);
                float bed = (mask & LayoutMask.Water) != 0 ? 1 : 0;
                float patch = Mathf.Sin(u*.049f+data.Seed)+Mathf.Cos(v*.073f-u*.023f);
                float mud = LayoutGeometry.Smooth(.38f+.28f*patch+(s.LowlandHeight-data.HeightAtIndex(u,v))*.12f);
                // Bare earth on the banks, wet earth in the swamps.
                float up = data.HeightAtIndex(Mathf.Min(n-1,u+1),v)-data.HeightAtIndex(Mathf.Max(0,u-1),v), over = data.HeightAtIndex(u,Mathf.Min(n-1,v+1))-data.HeightAtIndex(u,Mathf.Max(0,v-1));
                mud = Mathf.Max(mud,.9f*LayoutGeometry.Smooth((Mathf.Sqrt(up*up+over*over)/(2*cell)-.65f)/.5f));
                if (owner.Plan.Pools.Count > 0) mud = Mathf.Max(mud,.95f*Weight(Biome.Swamp,new Vector3(u*cell,0,v*cell)));
                float wear = .4f+.17f*Mathf.Sin(u*.29f+v*.19f)+.16f*Mathf.Cos(v*.44f-u*.13f);
                float path = (mask & (LayoutMask.Track|LayoutMask.HousePad|LayoutMask.Approach)) == LayoutMask.Track ?
                    .6f*wear*LayoutGeometry.Smooth((.48f-trail[v,u]+.25f*patch)/1.55f) : 0;
                float dry = (1-bed)*(1-bank);
                float gravel = (1-bed)*bank*(.5f+.19f*patch)*(1-LayoutGeometry.Smooth(water[v,u]/2.8f));
                paint[z,x,4] = bed+gravel;
                float soil = (1-bed)*bank-gravel;
                float moss = soil*(.24f+.58f*mud)*LayoutGeometry.Smooth(water[v,u]/2);
                paint[z,x,3] = soil-moss;
                paint[z,x,2] = dry*(1-path)*mud+moss;
                paint[z,x,1] = dry*path;
                paint[z,x,0] = dry*(1-path)*(1-mud);
                Mix(Mathf.RoundToInt(10000*(mud+path*2+bank*4+bed*8)));
            }
            terrain.SetAlphamaps(0,0,paint);
        }
        public float Ground(Vector3 p) => data.Terrain.terrainData.GetInterpolatedHeight(p.x/data.MapSize.x,p.z/data.MapSize.y);
        private float Sample(float[,] field, Vector3 p) =>
            field[Mathf.Clamp(Mathf.RoundToInt(p.z/cell),0,n-1),Mathf.Clamp(Mathf.RoundToInt(p.x/cell),0,n-1)];

        // Horizontal room taken up when a model leans.
        private float Lean(Placement item) => kit[item.Id].Drop*item.Scale*
            Mathf.Abs(Mathf.Sin((Mathf.Abs(item.Pitch)+Mathf.Abs(item.Roll))*Mathf.Deg2Rad));
        private static bool Aquatic(Placement item) => item.Shore &&
            (item.Id == Env.WaterPlant || ForestKit.Kind(item.Id) == ForestKind.Deadwood);
        // High crowns may overhang the edge of the clearing. Trunks and low plants may not.
        private static float StartReach(int id, float radius) => ForestKit.Emergent(id) ? radius*.5f : radius;

        private const float WallMargin = 1.65f;
        private float WallDistance(int i, Vector3 p, out Vector3 local)
        {
            var h = data.HousePads[i];
            local = Quaternion.Euler(0,-h.Yaw,0) * (p-h.Center);
            local.y = houses[i].center.y;
            return Mathf.Sqrt(houses[i].SqrDistance(local));
        }

        // Metres to the open circle around the nearest house, below zero inside, with a soft, uneven rim.
        private float Glade(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < data.HousePads.Count; i++) best = Mathf.Min(best,LayoutGeometry.Distance(p,data.HousePads[i].Center)-Clearing(data.HousePads[i]));
            return best-(best < 6 ? 5*(Mathf.PerlinNoise(p.x/6+41,p.z/6+23)-.5f) : 0);
        }
        // The setting is meant for the big burrows. Smaller houses get a smaller circle.
        private float Clearing(HousePad h) => s.HouseClearing-(h.Kind == HouseKind.Named ? (LayoutPlan.HobbitSpan-h.Size)*.5f : 0);
        private const float GladeHeight = .62f; // Lower than the knees.
        private bool Hides(int id, float scale) => ForestKit.Kind(id) == ForestKind.Tree || ForestKit.Kind(id) == ForestKind.Root || ForestKit.Solid(id) || kit[id].Height*scale > GladeHeight;
        private int[] inGlade = new int[2]; // Things that hide a house, and low plants.

        private bool HouseClear(Vector3 p, int id, float scale, float radius)
        {
            bool tree = ForestKit.Kind(id) == ForestKind.Tree, solid = tree || ForestKit.Solid(id);
            // Tall crowns can overhang the margin, so reserve only the trunk. The low
            // understory crown would cut through walls and needs its full width.
            float reach = !tree ? radius : ForestKit.Emergent(id) ? kit[id].Foot * scale :
                Mathf.Max(kit[id].Foot * scale, radius * (id == Env.Palm ? .6f : 1));
            for (int i = 0; i < houses.Count; i++)
            {
                var h = data.HousePads[i];
                if (LayoutGeometry.Distance(p,h.Center) > 20 + radius) continue;
                float gap = WallDistance(i,p,out var local);
                if (gap <= reach + (solid ? WallMargin : 0)) return false;
                float drop = Vector3.Dot(h.DropOff.position-h.Center,h.Forward);
                if (Mathf.Abs(local.x-h.Door.x) < 1.35f + reach && Mathf.Abs(local.z-drop) < 1.5f + reach) return false;
            }
            return true;
        }
        // Check sightlines to the door and roof from spawn, center and clearing perimeter.
        private int ScreenHouses(bool insert)
        {
            int visible = 0;
            for (int i = 0; i < houses.Count; i++)
            for (int j = -2; j < 8; j++)
            {
                var eye = j == -2 ? data.PlayerSpawn.position : data.StartCenter;
                if (j >= 0) eye += Quaternion.Euler(0,j*45,0)*Vector3.forward*(s.ClearingRadius-1);
                eye.y = Ground(eye)+s.CameraHeight;
                var pad = data.HousePads[i];
                var roof = pad.Center + Quaternion.Euler(0,pad.Yaw,0)*houses[i].center;
                roof.y = pad.Center.y + houses[i].max.y;
                foreach (var target in new[] { data.HousePads[i].DropOff.position+Vector3.up,roof })
                {
                    bool hidden = false;
                    foreach (var t in trees)
                    {
                        float d = LayoutGeometry.SegmentDistance(t.Axis,eye,target,out float fraction);
                        float h = Mathf.Lerp(eye.y,target.y,fraction)-t.Point.y;
                        // One can look through under an open tree.
                        if (d < t.Girth*.72f && h >= (Open(t.Id) ? 1.7f*t.Scale : -.3f) && h < kit[t.Id].Trunk.max.y*t.Scale)
                        { hidden = true; break; }
                    }
                    if (hidden) continue;
                    float distance = LayoutGeometry.Distance(eye,target);
                    for (float step = 2; step < distance-2; step += 1)
                    {
                        var p = Vector3.Lerp(eye,target,step/distance);
                        if (p.y < Ground(p)) { hidden = true; break; }
                    }
                    // Only screen genuinely open rays. Prefer a normal gap before
                    // searching smaller openings between existing trunks.
                    if (insert && !hidden)
                    {
                        // A palm has short roots and fits where the others do not.
                        for (int pass = 0; pass < 3 && !hidden; pass++)
                        {
                            int id = pass < 2 ? Env.CanopyB : Env.Palm;
                            float spacing = pass == 0 ? 8.2f : pass == 1 ? 5.5f : 4;
                            float stride = pass == 0 ? 1f : .25f;
                            for (float step = 2; step < distance-2; step += stride)
                            {
                                var p = Vector3.Lerp(eye,target,step/distance);
                                float height = p.y-Ground(p);
                                if (height < 0 || height >= kit[id].Trunk.max.y*1.1f-.7f) continue;
                                if (!TryPlace(new Placement { Id=id,Point=p,Scale=1.1f,Yaw=step*13%360 },spacing)) continue;
                                hidden = true;
                                break;
                            }
                        }
                    }
                    if (!hidden) visible++;
                }
            }
            return visible;
        }

#if UNITY_EDITOR
        public Vector3 PreviewFront(HousePad pad, float distance)
        {
            Vector3 best = pad.Center + pad.Forward * distance;
            float lowest = float.MaxValue;
            for (int i = -6; i <= 6; i++)
            {
                var eye = pad.Center + Quaternion.Euler(0,i*5,0)*pad.Forward*distance;
                eye.y = Ground(eye)+s.CameraHeight;
                float score = Mathf.Abs(i)*.1f;
                foreach (var item in placements)
                {
                    if (LayoutGeometry.Distance(item.Point,eye) > distance+3) continue;
                    var model = kit[item.Id];
                    var door = pad.DropOff.position + Vector3.up;
                    bool tree = ForestKit.Kind(item.Id) == ForestKind.Tree;
                    var center = tree ? item.Axis : item.Point;
                    float gap = LayoutGeometry.SegmentDistance(center,eye,door,out float t);
                    float radius = tree ? item.Girth : model.Foot*item.Scale;
                    float top = item.Point.y+(item.Hang ? 0 : model.Height*item.Scale);
                    float bottom = item.Point.y-(item.Hang ? model.Drop*item.Scale : 0);
                    float ray = Mathf.Lerp(eye.y,door.y,t);
                    if (gap < radius+.3f && top > ray-.25f && bottom < ray+.25f)
                    {
                        score += 1 + (1-t)*2;
                        if (LayoutGeometry.Distance(center,eye) < radius+.4f) score += 12;
                    }
                }
                if (score >= lowest) continue;
                lowest = score;
                best = eye;
            }
            return best;
        }

        // Select from the actual generated population without moving any props.
        // Favor a readable foreground, a low midground and distant palm crowns.
        public void PreviewView(bool bank, ref Vector3 eye, ref Vector3 direction)
        {
            var subjects = new List<Placement>();
            foreach (var p in placements)
                if (p.Id!=Env.Undergrowth && p.Id!=Env.RockS) subjects.Add(p);
            float best = float.NegativeInfinity;
            Vector3 selectedPoint = eye, selectedDirection = direction;
            void Score(Vector3 point,Vector3 forward)
            {
                if (point.x<12 || point.z<12 || point.x>data.MapSize.x-12 || point.z>data.MapSize.y-12) return;
                point.y = Ground(point)+s.CameraHeight;
                forward.y = 0;
                forward.Normalize();
                int seen = 0;
                float score = 0;
                foreach (var item in subjects)
                {
                    var d = item.Point-point;
                    float sq = d.x*d.x+d.z*d.z;
                    if (sq>36*36) continue;
                    bool soft = item.Id==Env.Fern || item.Hang;
                    float room = item.Girth>0 ? item.Girth+1.2f : 1.5f;
                    if (sq<room*room && !soft) return;
                    float depth = Vector3.Dot(d,forward);
                    if (depth<1 || depth*depth<sq*.41f) continue;
                    if (depth<3 && !soft) score-=4;
                    if (item.Id==Env.Palm ? depth<14 : depth>13) continue;
                    if (Mathf.Abs(d.y)>depth*.52f+1) continue;
                    int bit = 1<<item.Id;
                    if ((seen&bit)!=0) continue;
                    seen |= bit;
                    switch (item.Id)
                    {
                        case Env.Palm: case Env.Broadleaf: case Env.LogA: case Env.LogB:
                        case Env.VineA: case Env.VineB: case Env.Heliconia: score+=4; break;
                        case Env.Fern: case Env.RockLA: case Env.RockLB: case Env.RockM:
                        case Env.WaterPlant: score+=2; break;
                    }
                }
                if (score<=best) return;
                best = score;
                selectedPoint = point;
                selectedDirection = forward+Vector3.up*(bank ? .015f : .1f);
            }
            if (bank)
            {
                foreach (var log in subjects)
                {
                    if (!log.Shore || ForestKit.Kind(log.Id)!=ForestKind.Deadwood) continue;
                    var along = Quaternion.Euler(0,log.Yaw,0)*(kit[log.Id].LongX ? Vector3.right : Vector3.forward);
                    var side = Vector3.Cross(Vector3.up,along);
                    for (int i=-1; i<=1; i+=2)
                    for (int j=-1; j<=1; j+=2)
                    {
                        var p = log.Point+side*(i*2.5f)+along*(j*6);
                        if ((data.MaskAt(p)&(LayoutMask.Water|LayoutMask.Boundary))!=0) continue;
                        Score(p,log.Point-p);
                    }
                }
            }
            else
            {
                foreach (var line in data.Tracks)
                for (int i=0; i+4<line.Points.Count; i+=4)
                    Score(line.Points[i],line.Points[i+4]-line.Points[i]);
            }
            eye = selectedPoint;
            direction = selectedDirection;
        }
#endif

        private void ValidateDistribution(RainforestValidationResult result)
        {
            // Totals alone can pass when only a few dense bands survive rejection.
            const int divisions = 8;
            var regions = new int[divisions*divisions+4];
            float nearestSum = 0, darkSum = 0;
            int darkCount = 0;
            for (int i = 0; i < trees.Count; i++)
            {
                var p = trees[i].Point;
                int x = Mathf.Min(divisions-1,(int)(p.x*divisions/data.MapSize.x));
                int z = Mathf.Min(divisions-1,(int)(p.z*divisions/data.MapSize.y));
                regions[z*divisions+x]++;
                int edge = divisions*divisions;
                if (p.x < data.BoundaryBand) regions[edge]++;
                if (p.x > data.MapSize.x-data.BoundaryBand) regions[edge+1]++;
                if (p.z < data.BoundaryBand) regions[edge+2]++;
                if (p.z > data.MapSize.y-data.BoundaryBand) regions[edge+3]++;

                float nearest = NearestTrunk(i);
                nearestSum += nearest;
                if (Zone(p) >= .5f) { darkSum += nearest; darkCount++; }
            }
            int minimum = Mathf.Min(regions);
            result.Check("forest across 64 tiles and four boundary bands",minimum > 0,
                $"minimum trees={minimum}, west={regions[64]}, east={regions[65]}, south={regions[66]}, north={regions[67]}");
            float mean = nearestSum/Mathf.Max(1,trees.Count);
            float darkMean = darkSum/Mathf.Max(1,darkCount);
            result.Check("mean nearest trunk distance",mean >= 7.5f && mean <= 14 && darkMean >= 6 && darkMean < mean,
                $"overall={mean:F2} m, dark={darkMean:F2} m");
        }

        // Independent flood over the dressed terrain. No trail or route information.
        private void ValidateWalk(RainforestValidationResult result)
        {
            Physics.SyncTransforms();
            var blocked = new bool[n*n];
            var heights = new float[n*n];
            int Index(Vector3 p) => Mathf.RoundToInt(p.z/cell)*n + Mathf.RoundToInt(p.x/cell);
            var player = new GameObject("Player size").AddComponent<CapsuleCollider>(); player.radius = .42f; player.height = 1.4f;
            void Block(Collider collider)
            {
                if (!collider.enabled || collider.isTrigger) return;
                if (collider.name == "Fallen giant") return; // Checked point by point below.
                var b = collider.bounds;
                b.Expand(new Vector3(.84f,0,.84f));
                for (int z = Mathf.Max(0,Mathf.CeilToInt(b.min.z/cell)); z <= Mathf.Min(n-1,Mathf.FloorToInt(b.max.z/cell)); z++)
                for (int x = Mathf.Max(0,Mathf.CeilToInt(b.min.x/cell)); x <= Mathf.Min(n-1,Mathf.FloorToInt(b.max.x/cell)); x++)
                {
                    var point = new Vector3(x*cell,b.center.y,z*cell);
                    // The nearest point of a bent shape cannot be asked for, so try a player there.
                    if (collider is MeshCollider)
                    {
                        point.y = Ground(point)+.3f+.7f;
                        if (Physics.ComputePenetration(player,point,Quaternion.identity,collider,collider.transform.position,collider.transform.rotation,out _,out _)) blocked[z*n+x] = true;
                    }
                    else if (LayoutGeometry.Distance(point,collider.ClosestPoint(point)) <= .42f) blocked[z*n+x] = true;
                }
            }
            foreach (var c in Renderer.GetComponentsInChildren<Collider>()) Block(c);
            // Only the low end of a fallen giant is in the way.
            foreach (var g in giants) for (float t = 0; t <= 1; t += .02f)
            {
                var axis = Vector3.Lerp(g.Low,g.High,t); if (axis.y-GiantRadius-Ground(axis) > 1.9f) continue;
                for (float z = -1.5f; z <= 1.5f; z += cell) for (float x = -1.5f; x <= 1.5f; x += cell)
                    if (x*x+z*z < 1.4f*1.4f) blocked[Index(axis+new Vector3(x,0,z))] = true;
            }
            for (int i = 0; i < houses.Count; i++)
                foreach (var c in data.Terrain.transform.parent.Find("House_"+i).GetComponentsInChildren<Collider>()) Block(c);
            UnityEngine.Object.DestroyImmediate(player.gameObject);
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                var p = new Vector3(x*cell,0,z*cell);
                heights[z*n+x] = owner.Plan.Surface(p);
                var mask = data.MaskAt(x,z);
                if ((mask & LayoutMask.Boundary) != 0) blocked[z*n+x] = true;
                if ((mask & LayoutMask.Water) == 0) continue;
                bool crossing = false;
                foreach (var c in data.Crossings)
                {
                    var local = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                    crossing |= Mathf.Abs(local.x) <= c.Width/2-.39f && Mathf.Abs(local.z) <= c.Length/2 && Mathf.Abs(local.z) > owner.BridgeGap(c);
                }
                if (!crossing) blocked[z*n+x] = true;
            }
            var seen = new bool[n*n];
            var queue = new Queue<int>();
            int start = Index(data.PlayerSpawn.position);
            if (!blocked[start]) { queue.Enqueue(start); seen[start] = true; }
            float rise = cell*Mathf.Tan(s.MaxGrade*Mathf.Deg2Rad);
            int[] offsets = { -1, 1, -n, n };
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                foreach (int offset in offsets)
                {
                    int next = current+offset;
                    if (next < 0 || next >= seen.Length || seen[next] || blocked[next]) continue;
                    if (Mathf.Abs(heights[next]-heights[current]) > rise) continue;
                    seen[next] = true;
                    queue.Enqueue(next);
                }
                if (queue.Count > 0) continue;
                // Over the river by vine, from one landing to the other.
                foreach (var c in crossings)
                {
                    int a = Index(Landing(c.A)), b = Index(Landing(c.B)); if (seen[a] == seen[b]) continue;
                    int to = seen[a] ? b : a; seen[to] = true; queue.Enqueue(to);
                }
            }
            int reached = 0;
            foreach (var h in data.HousePads) if (seen[Index(h.DropOff.position)]) reached++;
            result.Check("dressed forest foot access", reached == data.HousePads.Count,
                $"{reached}/{data.HousePads.Count} drop-offs, 0.42 m courier radius");
        }

        public void Validate(RainforestValidationResult result)
        {
            inGlade = new int[2];
            int dark = 0, samples = 0, plants = 0, rocks = 0, collisions = 0, incursions = 0, blocked = 0;
            int reeds=0, logs=0, wetLogs=0, vines=0, boulders=0, routeBlocks=0;
            var placed = new int[ForestKit.Slots.Length];
            long triangles = 0;
            float dense = 0, normal = 0, minHead = float.MaxValue;
            // Compare the proportion of ground samples underneath a crown. Use a
            // conservative disc inside the measured crown, with overlaps counted once.
            var covered = new bool[n,n];
            foreach (var tree in trees)
            {
                float radius = kit[tree.Id].Radius*tree.Scale*.55f;
                int span = Mathf.CeilToInt(radius/cell);
                int cx = Mathf.RoundToInt(tree.Point.x/cell), cz = Mathf.RoundToInt(tree.Point.z/cell);
                for (int z = Mathf.Max(0,cz-span); z <= Mathf.Min(n-1,cz+span); z++)
                for (int x = Mathf.Max(0,cx-span); x <= Mathf.Min(n-1,cx+span); x++)
                    if (LayoutGeometry.Distance(tree.Point,new Vector3(x*cell,0,z*cell)) <= radius) covered[z,x] = true;
            }
            for (int z = 2; z < n; z+=4) for (int x = 2; x < n; x+=4)
            {
                var p = new Vector3(x*cell,0,z*cell);
                if ((data.MaskAt(x,z)&(LayoutMask.Start|LayoutMask.Boundary|LayoutMask.Water|LayoutMask.HousePad)) != 0) continue;
                samples++;
                if (Zone(p) >= .5f)
                {
                    dark++;
                    if (covered[z,x]) dense++;
                }
                else if (covered[z,x]) normal++;

            }
            foreach (var item in placements)
            {
                int id = item.Id;
                var p = item.Point;
                var model = kit[id];
                var kind = ForestKit.Kind(id);
                bool tree = kind == ForestKind.Tree;
                float reach = Lean(item);
                float foot = model.Foot*item.Scale+reach;
                float radius = model.Radius*item.Scale+reach;
                placed[id]++;
                triangles += model.Triangles;
                if (id==Env.WaterPlant) reeds++;
                if (kind==ForestKind.Deadwood) { logs++; if (item.Shore) wetLogs++; }
                if (kind==ForestKind.Vine) vines++;
                if (kind==ForestKind.Boulder) boulders++;
                if (kind==ForestKind.Boulder || kind==ForestKind.Pebble) rocks++;
                else if (!tree && kind!=ForestKind.Deadwood) plants++;
                if (ForestKit.Solid(id) && Sample(route,p) < foot) routeBlocks++;
                if (!HouseClear(p,id,item.Scale,radius)) collisions++;
                if (!item.Hang && !item.Shore && Glade(p) < 0) inGlade[Hides(id,item.Scale) ? 0 : 1]++;
                if ((!Aquatic(item) && (data.MaskAt(p)&LayoutMask.Water)!=0) ||
                    LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+StartReach(id,radius)) incursions++;
                int x = Mathf.RoundToInt(p.x/cell), z = Mathf.RoundToInt(p.z/cell);
                if (trail[z,x] > radius+cell) continue;
                foreach (var line in data.Tracks)
                {
                    float gap = LayoutGeometry.Distance(p,line,out var q)-line.Width/2;
                    if (gap < foot) blocked++;
                    if (gap < radius)
                        minHead = Mathf.Min(minHead,model.CrownBase*item.Scale+p.y-Ground(q));
                }
            }
            float bestView = -1;
            foreach (var line in data.Tracks)
            for (int i = 0; i+4 < line.Points.Count; i++)
            {
                var p = line.Points[i];
                if (LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+12) continue;
                float score = Zone(p)+Zone(line.Points[i+4]);
                if (score <= bestView) continue;
                bestView = score;
                DarkView = p;
                DarkDirection = line.Points[i+4]-p;
            }
            // A main track can miss the dark biome. Frame the roof from inside the forest.
            foreach (var way in owner.Plan.Ways)
            {
                if (way.Points.Length < 2) continue;
                var p = way.Points[way.Points.Length/2];
                float score = Zone(p);
                if (score < .8f || score <= bestView*.5f) continue;
                bestView = 2*score;
                DarkView = p;
                DarkDirection = (way.Points[0]-p).normalized+Vector3.up*.48f;
            }
            float fraction = (float)dark/samples;
            dense /= Mathf.Max(1,dark);
            normal /= Mathf.Max(1,samples-dark);
            ValidateDistribution(result);
            ValidateWalk(result);
            result.Check("river and forest accents",reeds>0 && vines>0 && wetLogs>0 && logs>wetLogs,
                $"water plants={reeds}, logs={logs}, bank logs={wetLogs}, vines={vines}");
            // Upper limits protect the budget: every real plant is about 20k triangles.
            result.Check("vegetation and rocks",trees.Count >= 1800 && trees.Count <= 5200 &&
                plants >= 20000 && plants <= 90000 && rocks >= 1500 && rocks <= 9000,
                $"trees={trees.Count} plants={plants} rocks={rocks}, {triangles/1000000f:F0}M triangles before culling");
            for (int i = 0; i < placed.Length; i++)
                result.Check("placed "+ForestKit.Slots[i],placed[i] > 0,placed[i].ToString());
            result.Check("solids clear of foot routes",routeBlocks == 0,$"intrusions={routeBlocks}");
            for (int i = 0; i < houses.Count; i++)
            {
                int cleared = 0;
                var h = data.HousePads[i];
                for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
                {
                    if (trail[z,x] >= 9 && (data.MaskAt(x,z) & (LayoutMask.Track | LayoutMask.Approach)) == 0) continue;
                    if (WallDistance(i,new Vector3(x*cell,0,z*cell),out _) < LayoutGeometry.WildMargin) cleared++;
                }
                result.Check($"house {i} / 25 m trail exclusion", cleared == 0, $"track mask or clearing field samples={cleared}");
            }
            result.Check("open circle around every house",inGlade[0] == 0 && inGlade[1] >= 6*houses.Count,$"trees and bushes={inGlade[0]}, low plants={inGlade[1]}, {s.HouseClearing:F0} m");
            result.Check("track clearance",blocked == 0 && minHead >= 2.5f,$"intrusions={blocked}, minimum crown height={minHead:F2} m");
            result.Check("water and start clearing",incursions == 0,$"intrusions={incursions}");
            result.Check("house walls and delivery pockets",collisions == 0,$"intersections={collisions}");
            result.Check("dark zones: estimated overhead cover",fraction >= .03f && fraction <= .2f && dense > normal,
                $"area={fraction:P1}, dark={dense:P1}, ordinary={normal:P1}");
            int visible = ScreenHouses(false);
            result.Check("clearing sightlines at eye height",visible == 0,$"visible={visible}/{houses.Count*20}");
            int unexpected = 0;
            int stoneBoxes = 0, logBoxes = 0;
            // Only live dressing belongs here. Layout colliders are siblings and templates are inactive.
            foreach (var collider in Renderer.GetComponentsInChildren<Collider>())
            {
                if (collider is CapsuleCollider && (collider.transform == Renderer.transform || collider.name == "Bamboo" || collider.name == "Fallen giant" || collider.name == RiverTrunk)) continue;
                if (collider.name == RiverDebris || collider.name == VineDeck || collider.name == VineRamp) continue;
                if (collider is MeshCollider && collider.name == "Roots") continue;
                if (collider.name == "Stone" && collider is BoxCollider) stoneBoxes++;
                else if (collider.name=="Log" && collider is BoxCollider) logBoxes++;
                else unexpected++;
            }
            unexpected += Mathf.Abs(stoneBoxes-boulders)+Mathf.Abs(logBoxes-logs);
            result.Check("no plant colliders",unexpected == 0,$"unexpected dressing colliders={unexpected}");
            string scan = ScanRoots(out int hanging,out int shut);
            result.Check("roots in the ground, room under open trees",hanging == 0 && shut == 0 && rooted.Count >= trees.Count && rootBodies.Count == rooted.Count,scan);
            var (share,widest) = OpenGroundReport(4);
            result.Check("no open fields",share < .02f && widest < 7,$"{share:P1} of the land is 4 m or more from any plant, widest {widest:F1} m");
            ValidateCarpet(result);
            ValidateFloor(result);
            ValidateGiants(result);
            ValidateAtmosphere(result);
            ValidateLife(result);
            ValidateLianas(result);
            ValidateBamboo(result);
            ValidateBiomes(result);
            ValidateRiverTrunks(result);
            ValidateDebris(result);
            ValidateVines(result);
            result.Check("five ground layers",data.Terrain.terrainData.alphamapLayers == 5,data.Terrain.terrainData.alphamapLayers.ToString());
            int capsules = Renderer.GetComponents<CapsuleCollider>().Length;
            result.Check("trunk colliders",capsules == trees.Count,$"capsules={capsules}");
            result.Check("fog",RenderSettings.fog && RenderSettings.fogDensity > 0,$"density={RenderSettings.fogDensity}");
            var map = data.Terrain.terrainData;
            var alpha = map.GetAlphamaps(0,0,map.alphamapResolution,map.alphamapResolution);
            int resolution = map.alphamapResolution;
            for (int i = 0; i < map.alphamapLayers; i++)
            {
                float total = 0;
                for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++) total += alpha[z,x,i];
                result.Check(map.terrainLayers[i].name,total > 0,$"weighted pixels={total:F0}");
            }
        }
    }
}
