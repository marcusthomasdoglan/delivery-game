using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    public sealed class ForestDressing : IMapDressingStage
    {
        private sealed class Prototype
        {
            public readonly List<ForestRenderer.Part> Parts = new List<ForestRenderer.Part>();
            public float Radius, Height, Foot, Downward, CrownBase = float.MaxValue;
            public Bounds Trunk, Solid;
        }
        private struct Placement
        {
            public int Id;
            public Vector3 Point;
            public float Scale, Yaw, Pitch;
            public bool Shore;
        }
        private readonly List<Placement> placements = new List<Placement>();
        private readonly List<Placement> trees = new List<Placement>();
        private readonly List<Bounds> houses = new List<Bounds>();
        private readonly Prototype[] kit = new Prototype[ForestKit.Slots.Length];
        private readonly RainforestMapGenerator owner;
        private readonly RainforestMapSettings s;
        private RainforestLayoutData data;
        private readonly Vector3[] zones = new Vector3[9];
        private float[,] trail, water;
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
            Renderer.Night(s);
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
            ReadKit();
            var rng = new LayoutRandom(data.Seed, 101);
            for (int i = 0; i < zones.Length; i++)
                zones[i] = new Vector3((i%3+.5f)*data.MapSize.x/3 + rng.Range(-14f,14f),0,
                    (i/3+.5f)*data.MapSize.y/3 + rng.Range(-14f,14f));
            BuildFields();
            Paint();
            Scatter(0, 4800, 102);
            // Retry sparse edges at normal spacing, without carving a viewing lane.
            var edgeRng = new LayoutRandom(data.Seed,111);
            for (int i = 0; i < houses.Count; i++)
            {
                int count = 0;
                foreach (var tree in trees)
                    if (WallDistance(i,tree.Point,out _) <= 8) count++;
                for (int k = 0; count < 2 && k < 120; k++)
                {
                    var p = data.HousePads[i].Center + new Vector3(edgeRng.Range(-14f,14f),0,edgeRng.Range(-14f,14f));
                    if (WallDistance(i,p,out _) > 8) continue;
                    if (TryPlace(new Placement { Id=edgeRng.Range(0,3), Point=p, Scale=edgeRng.Range(.91f,1.13f),
                        Yaw=edgeRng.Unit()*360 }, Mathf.Lerp(8.2f,6.3f,Zone(p)))) count++;
                }
            }
            ScreenHouses(true);
            Scatter(1, 38500, 103);
            Scatter(2, 83000, 104);
            Scatter(3, 640, 105);
            Scatter(4, 3900, 106);
            Scatter(5, s.ExtraTuftAttempts, 107);
            Scatter(6, s.ForestLogAttempts, 108);
            DressBanks();
            Accents();
        }

        private void ReadKit()
        {
            var slots = new[] { s.PF_Env_CanopyTree_A,s.PF_Env_CanopyTree_B,s.PF_Env_Palm_A,
                s.PF_Env_Broadleaf_A,s.PF_Env_Bush_A,s.PF_Env_Fern_A,s.PF_Env_Undergrowth_A,
                s.PF_Env_Rock_L_A,s.PF_Env_Rock_L_B,s.PF_Env_Rock_S_A,
                s.PF_Env_WaterPlant_A,s.PF_Env_FallenLog_A,s.PF_Env_Vine_A };
            var colors = new Dictionary<string,Material>();
            var instanced = new Dictionary<Material,Material>();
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
                if (!prefab || ForestKit.Legacy(prefab))
                {
                    prefab = ForestKit.Make(i,mesh => owner.Own(mesh),ColorMaterial);
                    prefab.SetActive(false);
                    prefab.transform.SetParent(Renderer.transform,false);
                }
                var model = kit[i] = new Prototype();
                float limit = i < 3 || i == 7 || i == 8 ? s.TreeDistance :
                    i == 5 || i == 6 || i == 9 ? s.CoverDistance : s.PlantDistance;
                var box = prefab.GetComponent<BoxCollider>();
                if (box) model.Solid = new Bounds(box.center,box.size);
                var group = prefab.GetComponent<LODGroup>();
                var lods = group ? group.GetLODs() : Array.Empty<LOD>();
                var capsule = prefab.GetComponentInChildren<CapsuleCollider>(true);
                if (capsule && i<3)
                {
                    var matrix = prefab.transform.worldToLocalMatrix * capsule.transform.localToWorldMatrix;
                    model.Trunk = GeometryUtility.CalculateBounds(BoxCorners(new Bounds(capsule.center,
                        new Vector3(2*capsule.radius,capsule.height,2*capsule.radius))),matrix);
                }
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (!mesh || !renderer) continue;
                    var local = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    var b = GeometryUtility.CalculateBounds(BoxCorners(mesh.bounds),local);
                    var far = new Vector2(Mathf.Abs(b.center.x)+b.extents.x,Mathf.Abs(b.center.z)+b.extents.z).magnitude;
                    model.Radius = Mathf.Max(model.Radius,far);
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
                        if (!m.enableInstancing)
                        {
                            if (!instanced.TryGetValue(m,out var copy))
                            {
                                copy = owner.Own(new Material(m) { enableInstancing = true });
                                instanced.Add(m,copy);
                            }
                            m = copy;
                        }
                        model.Parts.Add(new ForestRenderer.Part { Local = local, Material = m,
                            Mesh = mesh, Submesh = j, Near = near, Far = end });
                    }
                }
                if (model.Parts.Count == 0) throw new InvalidOperationException(prefab.name + " needs static mesh renderers.");
                if (i < 3 && model.Trunk.size == Vector3.zero)
                    model.Trunk = new Bounds(Vector3.up*model.Height*.32f,new Vector3(1.3f,model.Height*.64f,1.3f));
                model.Foot = Mathf.Max(model.Foot,model.Trunk.extents.x);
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
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) trail[z,x] = water[z,x] = 100;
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
                        float d = LayoutGeometry.SegmentDistance(new Vector3(x*cell,0,z*cell),a,b,out _);
                        field[z,x] = Mathf.Min(field[z,x],d-line.Width*.5f);
                    }
                }
            }
            foreach (var t in data.Tracks) Stroke(t,trail);
            foreach (var r in data.Rivers) Stroke(r.Centerline,water);
        }
        private float Zone(Vector3 p)
        {
            float d = 1000;
            foreach (var center in zones) d = Mathf.Min(d,LayoutGeometry.Distance(center,p));
            float warp = 8*Mathf.Sin(p.x*.072f+p.z*.046f)+5*Mathf.Cos(p.z*.12f-p.x*.03f);
            return LayoutGeometry.Smooth((50+warp-d)/18);
        }
        private void Paint()
        {
            var terrain = data.Terrain.terrainData;
            var layers = new[] { s.TL_RainforestLeafLitter,s.TL_RainforestDirtPath,s.TL_RainforestMud,s.TL_RiverbankMud,s.TL_Riverbed };
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] && (i!=2 || layers[i].name!="TL_RainforestMudPlaceholder")) continue;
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
                float wear = .4f+.17f*Mathf.Sin(u*.29f+v*.19f)+.16f*Mathf.Cos(v*.44f-u*.13f);
                float path = (mask & (LayoutMask.Track|LayoutMask.HousePad|LayoutMask.Approach)) == LayoutMask.Track ?
                    wear*LayoutGeometry.Smooth((.48f-trail[v,u]+.25f*patch)/1.55f) : 0;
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
        private void Scatter(int group, int attempts, uint stream)
        {
            var rng = new LayoutRandom(data.Seed,stream);
            for (int i = 0; i < attempts; i++)
            {
                Vector3 p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                float shade = Zone(p);
                bool edge = (data.MaskAt(p)&LayoutMask.Boundary) != 0;
                if (!edge && rng.Unit() > .66f+.34f*shade) continue;
                int id = group == 0 ? (rng.Unit() < .17f ? 2 : rng.Range(0,2)) :
                    group == 1 ? rng.Range(3,5) : group == 2 ? rng.Range(5,7) : group == 3 ? rng.Range(7,9) :
                    group == 4 ? 9 : group == 5 ? 6 : 11;
                float scale = rng.Range(.8f,1.25f);
                if (group == 0) scale = Mathf.Clamp(Mathf.Lerp(scale,1.25f,shade*.73f),.91f,1.13f);
                if (id==3) scale = Mathf.Clamp(scale,.85f,1.19f);
                TryPlace(new Placement { Id=id, Point=p, Scale=scale, Yaw=rng.Unit()*360 },
                    edge ? 6.5f : Mathf.Lerp(8.2f,6.3f,shade));
            }
        }
        private void DressBanks()
        {
            var rng = new LayoutRandom(data.Seed,109);
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline;
                float stride = Mathf.Max(.5f,s.BankPlantSpacing);
                float distance = stride*.5f;
                for (int j=1; j<line.Points.Count; j++)
                {
                    var a = line.Points[j-1];
                    var delta = line.Points[j]-a;
                    delta.y = 0;
                    float length = delta.magnitude;
                    var along = delta.normalized;
                    float yaw = Mathf.Atan2(along.x,along.z)*Mathf.Rad2Deg;
                    for (; distance<length; distance+=stride)
                    for (int sign=-1; sign<=1; sign+=2)
                    {
                        var normal = Vector3.Cross(Vector3.up,along)*sign;
                        var lip = a+along*distance+normal*(line.Width*.5f);
                        bool At(int id,float offset,float scale,float angle)
                        {
                            return TryPlace(new Placement { Id=id,Point=lip+normal*offset,
                                Scale=scale,Yaw=angle,Shore=true },0);
                        }
                        At(10,rng.Range(-.35f,.48f),rng.Range(.78f,1.18f),rng.Range(0f,360f));
                        At(9,rng.Range(.13f,1.45f),rng.Range(.5f,1.3f),yaw);
                        At(6,rng.Range(.78f,2.4f),1,rng.Range(0f,360f));
                        if (rng.Unit()<.58f) At(5,rng.Range(1.4f,3.6f),1,yaw);
                        if (rng.Unit()<.42f) At(3,rng.Range(2f,5f),rng.Range(.82f,1.2f),yaw);
                        if (rng.Unit()<.075f) At(11,-.15f,rng.Range(.78f,1.18f),yaw+rng.Range(-21f,21f));
                        // Follow the steepest part of the bank from its upper lip
                        // toward the water, keeping the attachment just above soil.
                        var crest = lip+normal*((s.BankWidth+5)*.55f);
                        if (rng.Unit()<.18f && crest.x>2 && crest.z>2 &&
                            crest.x<data.MapSize.x-2 && crest.z<data.MapSize.y-2)
                        {
                            crest.y = Ground(crest);
                            float rise = crest.y-Ground(crest-normal);
                            if (rise>.65f)
                                TryPlace(new Placement { Id=12,Point=crest+Vector3.up*.08f,
                                    Scale=Mathf.Min(1,rise*.41f),Shore=true,
                                    Yaw=yaw-90*sign,Pitch=-Mathf.Atan(1.2f/rise)*Mathf.Rad2Deg },0);
                        }
                        if (rng.Unit()<.085f)
                        {
                            At(7,2.18f,1.1f,yaw);
                            At(8,3.8f,1.26f,yaw+57);
                        }
                    }
                    distance -= length;
                }
            }
        }

        private void Accents()
        {
            var rng = new LayoutRandom(data.Seed,110);
            int count = placements.Count;
            for (int i=0; i<count; i++)
            {
                var item = placements[i];
                bool tree = item.Id<2;
                if (!tree && item.Id!=7 && item.Id!=8) continue;
                if (tree && rng.Unit()>.48f) continue;
                float scale = item.Scale;
                var turn = Quaternion.Euler(0,item.Yaw,0);
                var anchor = item.Point+turn*Vector3.forward*(tree ? .58f : .69f)*scale;
                anchor.y += (tree ? 5.8f : kit[item.Id].Height*.91f)*scale;
                TryPlace(new Placement { Id=12,Point=anchor,Yaw=item.Yaw,
                    Scale=scale*(tree ? 1.54f : .56f) },0);
                if (tree) continue;
                for (int j=0; j<5; j++)
                {
                    float angle = rng.Unit()*360;
                    var p = item.Point+Quaternion.Euler(0,angle,0)*Vector3.forward*scale*1.43f;
                    TryPlace(new Placement { Id=j==0 ? 3 : j==1 ? 5 : 6,Point=p,
                        Scale=rng.Range(.84f,1.16f),Yaw=angle },0);
                }
            }
        }

        private const float WallMargin = 1.65f;
        private float WallDistance(int i, Vector3 p, out Vector3 local)
        {
            var h = data.HousePads[i];
            local = Quaternion.Euler(0,-h.Yaw,0) * (p-h.Center);
            local.y = houses[i].center.y;
            return Mathf.Sqrt(houses[i].SqrDistance(local));
        }

        private bool HouseClear(Vector3 p, int id, float scale, float radius)
        {
            bool solid = id < 3 || id == 7 || id == 8 || id == 11;
            // Crowns can overhang the margin. Reserve the trunk itself at ground level.
            float reach = id < 3 ? kit[id].Trunk.extents.x * scale : radius;
            for (int i = 0; i < houses.Count; i++)
            {
                var h = data.HousePads[i];
                if (LayoutGeometry.Distance(p,h.Center) > 15 + radius) continue;
                float gap = WallDistance(i,p,out var local);
                if (gap <= reach + (solid ? WallMargin : 0)) return false;
                float drop = Vector3.Dot(h.DropOff.position-h.Center,h.Forward);
                if (Mathf.Abs(local.x) < 1.35f + reach && Mathf.Abs(local.z-drop) < 1.5f + reach) return false;
            }
            return true;
        }
        private bool TryPlace(Placement item, float spacing)
        {
            int id = item.Id;
            var model = kit[id];
            Vector3 p = item.Point;
            float foot = model.Foot*item.Scale, radius = model.Radius*item.Scale;
            if (item.Pitch!=0)
            {
                float reach = model.Downward*item.Scale*Mathf.Abs(Mathf.Sin(item.Pitch*Mathf.Deg2Rad));
                foot += reach;
                radius += reach;
            }
            int x = Mathf.RoundToInt(p.x/cell), z = Mathf.RoundToInt(p.z/cell);
            if (p.x<0 || p.z<0 || p.x>data.MapSize.x || p.z>data.MapSize.y) return false;
            bool aquatic = item.Shore && (id==10 || id==11);
            float margin = foot + cell*.71f;
            if ((data.MaskAt(x,z) & LayoutMask.Start) != 0 ||
                trail[z,x] < margin || (!aquatic && (data.MaskAt(x,z)&LayoutMask.Water)!=0) ||
                (!item.Shore && water[z,x] < margin) ||
                LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+radius ||
                !HouseClear(p,id,item.Scale,radius)) return false;
            foreach (var c in data.Crossings)
            {
                var q = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                if (Mathf.Abs(q.x) < c.Width/2+foot && Mathf.Abs(q.z) < c.Length/2+foot) return false;
            }
            if (id < 3 || id == 7 || id == 8 || id == 11)
                foreach (var spawn in data.MonsterSpawns)
                    if (LayoutGeometry.Distance(p,spawn.position) < foot+s.MonsterClearRadius) return false;
            if (id < 3)
            {
                foreach (var tree in trees)
                    if (LayoutGeometry.Distance(tree.Point,p) < spacing) return false;
                if (trail[z,x] < radius+cell && model.CrownBase*item.Scale < 2.5f+radius*.45f) return false;
            }
            if ((id == 5 || id == 6) && trail[z,x] < 4 && model.Height*item.Scale > .7f)
                item.Scale = .7f/model.Height;
            if (id!=12) p.y = Ground(p);
            if (aquatic)
            {
                if (p.y>s.WaterLevel+.55f || water[z,x]<-1.2f) return false;
                p.y = Mathf.Max(p.y,s.WaterLevel-(id==11 ? .32f : .16f)*item.Scale);
            }
            item.Point = p;
            placements.Add(item);
            var rotation = Quaternion.Euler(item.Pitch,item.Yaw,0);
            var matrix = Matrix4x4.TRS(p,rotation,Vector3.one*item.Scale);
            foreach (var part in model.Parts) Renderer.Add(p,matrix,part);
            Mix(id);
            Mix(Mathf.RoundToInt(p.x*1000));
            Mix(Mathf.RoundToInt(p.y*1000));
            Mix(Mathf.RoundToInt(p.z*1000));
            Mix(Mathf.RoundToInt(item.Yaw*100));
            if (item.Pitch!=0) Mix(Mathf.RoundToInt(item.Pitch*100));
            Mix(Mathf.RoundToInt(item.Scale*1000));
            if (id < 3)
            {
                trees.Add(item);
                var trunk = Renderer.gameObject.AddComponent<CapsuleCollider>();
                trunk.center = matrix.MultiplyPoint3x4(model.Trunk.center);
                trunk.radius = model.Trunk.extents.x*item.Scale;
                trunk.height = model.Trunk.size.y*item.Scale;
            }
            if (id == 7 || id == 8 || id == 11)
            {
                var rock = new GameObject(id==11 ? "Log" : "Stone");
                rock.transform.SetParent(Renderer.transform,false);
                rock.transform.SetPositionAndRotation(p,rotation);
                var box = rock.AddComponent<BoxCollider>();
                var solid = model.Solid;
                if (solid.size==Vector3.zero)
                {
                    var size = id==11 ? new Vector3(.66f,.66f,model.Radius*1.8f) :
                        new Vector3(model.Foot,model.Height*.8f,model.Foot);
                    solid = new Bounds(Vector3.up*size.y*.46f,size);
                }
                box.size = solid.size*item.Scale;
                box.center = solid.center*item.Scale;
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
                if (j >= 0) eye += Quaternion.Euler(0,j*45,0)*Vector3.forward*(data.StartRadius-1);
                eye.y = Ground(eye)+1.02f;
                var pad = data.HousePads[i];
                var roof = pad.Center + Quaternion.Euler(0,pad.Yaw,0)*houses[i].center;
                roof.y = pad.Center.y + houses[i].max.y;
                foreach (var target in new[] { data.HousePads[i].DropOff.position+Vector3.up,roof })
                {
                    bool hidden = false;
                    foreach (var t in trees)
                    {
                        var trunk = kit[t.Id].Trunk;
                        float d = LayoutGeometry.SegmentDistance(t.Point,eye,target,out float fraction);
                        float h = Mathf.Lerp(eye.y,target.y,fraction)-t.Point.y;
                        if (d < trunk.extents.x*t.Scale*.72f && h >= 0 && h < trunk.size.y*t.Scale)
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
                        for (int pass = 0; pass < 2 && !hidden; pass++)
                        {
                            float spacing = pass == 0 ? 8.2f : 5.5f;
                            float stride = pass == 0 ? 1f : .25f;
                            for (float step = 2; step < distance-2; step += stride)
                            {
                                var p = Vector3.Lerp(eye,target,step/distance);
                                float height = p.y-Ground(p);
                                if (height < 0 || height >= kit[0].Trunk.size.y*1.1f) continue;
                                if (!TryPlace(new Placement { Id=0,Point=p,Scale=1.1f,Yaw=step*13%360 },spacing)) continue;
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
                eye.y = Ground(eye)+1.02f;
                float score = Mathf.Abs(i)*.1f;
                foreach (var item in placements)
                {
                    if (LayoutGeometry.Distance(item.Point,eye) > distance+3) continue;
                    var model = kit[item.Id];
                    var door = pad.DropOff.position + Vector3.up;
                    float gap = LayoutGeometry.SegmentDistance(item.Point,eye,door,out float t);
                    float radius = item.Id < 3 ? model.Trunk.extents.x : model.Foot;
                    if (gap < radius*item.Scale+.3f && item.Point.y+model.Height*item.Scale > Mathf.Lerp(eye.y,door.y,t)-.25f)
                        score += 1 + (1-t)*2;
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
                if (p.Id!=6 && p.Id!=9) subjects.Add(p);
            float best = float.NegativeInfinity;
            Vector3 selectedPoint = eye, selectedDirection = direction;
            void Score(Vector3 point,Vector3 forward)
            {
                if (point.x<12 || point.z<12 || point.x>data.MapSize.x-12 || point.z>data.MapSize.y-12) return;
                point.y = Ground(point)+1.02f;
                forward.y = 0;
                forward.Normalize();
                int seen = 0;
                float score = 0;
                foreach (var item in subjects)
                {
                    var d = item.Point-point;
                    float sq = d.x*d.x+d.z*d.z;
                    if (sq>36*36) continue;
                    if (sq<2.25f && item.Id!=5 && item.Id!=12) return;
                    float depth = Vector3.Dot(d,forward);
                    if (depth<1 || depth*depth<sq*.41f) continue;
                    if (depth<3 && item.Id!=5 && item.Id!=12) score-=4;
                    if (item.Id==2 ? depth<17 : depth>13) continue;
                    if (Mathf.Abs(d.y)>depth*.52f+1) continue;
                    int bit = 1<<item.Id;
                    if ((seen&bit)!=0) continue;
                    seen |= bit;
                    switch (item.Id)
                    {
                        case 2: case 3: case 11: case 12: score+=4; break;
                        case 5: case 7: case 8: case 10: score+=2; break;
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
                    if (log.Id!=11 || !log.Shore) continue;
                    var along = Quaternion.Euler(0,log.Yaw,0)*Vector3.forward;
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

                float nearest = float.PositiveInfinity;
                for (int j = 0; j < trees.Count; j++)
                    if (j != i) nearest = Mathf.Min(nearest,LayoutGeometry.Distance(p,trees[j].Point));
                nearestSum += nearest;
                if (Zone(p) >= .5f) { darkSum += nearest; darkCount++; }
            }
            int minimum = Mathf.Min(regions);
            result.Check("forest across 64 tiles and four boundary bands",minimum > 0,
                $"minimum trees={minimum}, west={regions[64]}, east={regions[65]}, south={regions[66]}, north={regions[67]}");
            float mean = nearestSum/Mathf.Max(1,trees.Count);
            float darkMean = darkSum/Mathf.Max(1,darkCount);
            result.Check("mean nearest trunk distance",mean >= 8 && mean <= 8.5f && darkMean >= 6 && darkMean <= 9,
                $"overall={mean:F2} m, dark={darkMean:F2} m");
        }

        // Independent flood over the dressed terrain. No trail or route information.
        private void ValidateWalk(RainforestValidationResult result)
        {
            Physics.SyncTransforms();
            var blocked = new bool[n*n];
            var heights = new float[n*n];
            int Index(Vector3 p) => Mathf.RoundToInt(p.z/cell)*n + Mathf.RoundToInt(p.x/cell);
            void Block(Collider collider)
            {
                if (!collider.enabled || collider.isTrigger) return;
                var b = collider.bounds;
                b.Expand(new Vector3(.78f,0,.78f));
                for (int z = Mathf.Max(0,Mathf.CeilToInt(b.min.z/cell)); z <= Mathf.Min(n-1,Mathf.FloorToInt(b.max.z/cell)); z++)
                for (int x = Mathf.Max(0,Mathf.CeilToInt(b.min.x/cell)); x <= Mathf.Min(n-1,Mathf.FloorToInt(b.max.x/cell)); x++)
                {
                    var point = new Vector3(x*cell,b.center.y,z*cell);
                    if (LayoutGeometry.Distance(point,collider.ClosestPoint(point)) <= .39f) blocked[z*n+x] = true;
                }
            }
            foreach (var c in Renderer.GetComponentsInChildren<Collider>()) Block(c);
            for (int i = 0; i < houses.Count; i++)
                foreach (var c in data.Terrain.transform.parent.Find("House_"+i).GetComponentsInChildren<Collider>()) Block(c);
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
                    crossing |= Mathf.Abs(local.x) <= c.Width/2-.39f && Mathf.Abs(local.z) <= c.Length/2;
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
            }
            int reached = 0;
            foreach (var h in data.HousePads) if (seen[Index(h.DropOff.position)]) reached++;
            result.Check("dressed forest foot access", reached == data.HousePads.Count,
                $"{reached}/{data.HousePads.Count} drop-offs, 0.39 m courier radius");
        }

        public void Validate(RainforestValidationResult result)
        {
            var trunks = new int[houses.Count];
            var foliage = new int[houses.Count];
            int dark = 0, samples = 0, plants = 0, rocks = 0, collisions = 0, incursions = 0, blocked = 0;
            int reeds=0, logs=0, wetLogs=0, vines=0;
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
                float reach = model.Downward*item.Scale*Mathf.Abs(Mathf.Sin(item.Pitch*Mathf.Deg2Rad));
                float foot = model.Foot*item.Scale+reach;
                float radius = model.Radius*item.Scale+reach;
                if (id==10) reeds++;
                if (id==11) { logs++; if (item.Shore) wetLogs++; }
                if (id==12) vines++;
                if (id >= 7 && id<=9) rocks++;
                else if (id >= 3 && id!=11) plants++;
                if (!HouseClear(p,id,item.Scale,radius)) collisions++;
                for (int i = 0; i < houses.Count; i++)
                {
                    if (LayoutGeometry.Distance(p,data.HousePads[i].Center) > 20) continue;
                    float gap = WallDistance(i,p,out _);
                    if (gap < WallMargin || gap > 8) continue;
                    if (id < 3) trunks[i]++;
                    else if (id <= 6) foliage[i]++;
                }
                bool aquatic = item.Shore && (id==10 || id==11);
                if ((!aquatic && (data.MaskAt(p)&LayoutMask.Water)!=0) ||
                    (data.MaskAt(p)&LayoutMask.Start) != 0 ||
                    LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+radius) incursions++;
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
                if (LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+12) continue;
                float score = Zone(p)+Zone(line.Points[i+4]);
                if (score <= bestView) continue;
                bestView = score;
                DarkView = p;
                DarkDirection = line.Points[i+4]-p;
            }
            float fraction = (float)dark/samples;
            dense /= Mathf.Max(1,dark);
            normal /= Mathf.Max(1,samples-dark);
            ValidateDistribution(result);
            ValidateWalk(result);
            result.Check("river and forest accents",reeds>0 && vines>0 && wetLogs>0 && logs>wetLogs,
                $"water plants={reeds}, logs={logs}, bank logs={wetLogs}, vines={vines}");
            result.Check("vegetation and rocks",trees.Count >= 850 && plants >= 55000 && rocks >= 2000,
                $"trees={trees.Count} plants={plants} rocks={rocks}");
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
                result.Check($"house {i} / nearby vegetation", trunks[i] >= 1 && foliage[i] >= 30,
                    $"within 1.65–8 m of walls: trunks={trunks[i]}, plants={foliage[i]}");
            }
            result.Check("track clearance",blocked == 0 && minHead >= 2.5f,$"intrusions={blocked}, minimum crown height={minHead:F2} m");
            result.Check("water and start clearing",incursions == 0,$"intrusions={incursions}");
            result.Check("house walls and delivery pockets",collisions == 0,$"intersections={collisions}");
            result.Check("dark zones: estimated overhead cover",fraction >= .25f && fraction <= .4f && dense > normal,
                $"area={fraction:P1}, dark={dense:P1}, ordinary={normal:P1}");
            int visible = ScreenHouses(false);
            result.Check("clearing sightlines at 1.02 m",visible == 0,$"visible={visible}/{houses.Count*20}");
            int unexpected = 0;
            int expectedRocks = 0;
            foreach (var item in placements) if (item.Id == 7 || item.Id == 8) expectedRocks++;
            int stoneBoxes = 0, logBoxes = 0;
            // Only live dressing belongs here. Layout colliders are siblings and templates are inactive.
            foreach (var collider in Renderer.GetComponentsInChildren<Collider>())
            {
                if (collider.transform == Renderer.transform && collider is CapsuleCollider) continue;
                if (collider.name == "Stone" && collider is BoxCollider) stoneBoxes++;
                else if (collider.name=="Log" && collider is BoxCollider) logBoxes++;
                else unexpected++;
            }
            unexpected += Mathf.Abs(stoneBoxes-expectedRocks)+Mathf.Abs(logBoxes-logs);
            result.Check("no plant colliders",unexpected == 0,$"unexpected dressing colliders={unexpected}");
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
