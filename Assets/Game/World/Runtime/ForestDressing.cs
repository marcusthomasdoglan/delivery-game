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
            public float Radius, Height, Foot, CrownBase = float.MaxValue;
            public Bounds Trunk;
        }
        private struct Placement
        {
            public int Id;
            public Vector3 Point;
            public float Scale, Yaw;
        }
        private readonly List<Placement> placements = new List<Placement>();
        private readonly List<Placement> trees = new List<Placement>();
        private readonly List<Bounds> houses = new List<Bounds>();
        private readonly Prototype[] kit = new Prototype[10];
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
                var bounds = new Bounds(h.Center, Vector3.zero);
                bounds.Encapsulate(h.DropOff.position);
                foreach (var mesh in house.GetComponentsInChildren<Renderer>())
                    bounds.Encapsulate(GeometryUtility.CalculateBounds(BoxCorners(mesh.localBounds),mesh.transform.localToWorldMatrix));
                foreach (var collider in house.GetComponentsInChildren<Collider>())
                {
                    if (!collider.enabled) continue;
                    if (collider is BoxCollider box)
                        bounds.Encapsulate(GeometryUtility.CalculateBounds(BoxCorners(new Bounds(box.center,box.size)),
                            box.transform.localToWorldMatrix));
                    else bounds.Encapsulate(collider.bounds);
                }
                bounds.Expand(4);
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
            ScreenHouses(true);
            Scatter(1, 38500, 103);
            Scatter(2, 83000, 104);
            Scatter(3, 640, 105);
            Scatter(4, 3900, 106);
        }

        private void ReadKit()
        {
            var slots = new[] { s.PF_Env_CanopyTree_A,s.PF_Env_CanopyTree_B,s.PF_Env_Palm_A,
                s.PF_Env_Broadleaf_A,s.PF_Env_Bush_A,s.PF_Env_Fern_A,s.PF_Env_Undergrowth_A,
                s.PF_Env_Rock_L_A,s.PF_Env_Rock_L_B,s.PF_Env_Rock_S_A };
            Mesh rounded = null;
            var colors = new Dictionary<string,Material>();
            var instanced = new Dictionary<Material,Material>();
            Material ColorMaterial(string hex)
            {
                if (!colors.TryGetValue(hex, out var m))
                {
                    m = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    m.SetColor("_BaseColor", ForestKit.Tint(hex));
                    m.SetFloat("_Smoothness",.05f);
                    m.enableInstancing = true;
                    colors.Add(hex,m);
                }
                return m;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                var prefab = slots[i];
                if (!prefab)
                {
                    if (!rounded) rounded = owner.Own(ForestKit.RoundedMesh());
                    prefab = ForestKit.Make(i,rounded,ColorMaterial);
                    prefab.SetActive(false);
                    prefab.transform.SetParent(Renderer.transform,false);
                }
                var model = kit[i] = new Prototype();
                float limit = i < 3 || i == 7 || i == 8 ? s.TreeDistance :
                    i == 5 || i == 6 || i == 9 ? s.CoverDistance : s.PlantDistance;
                var group = prefab.GetComponent<LODGroup>();
                var lods = group ? group.GetLODs() : Array.Empty<LOD>();
                var capsule = prefab.GetComponentInChildren<CapsuleCollider>(true);
                if (capsule)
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
            foreach (var t in data.Approaches) Stroke(t,trail);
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
                if (layers[i]) continue;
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
                float bank = 1-LayoutGeometry.Smooth((water[v,u]-.3f)/3);
                float bed = (mask & LayoutMask.Water) != 0 ? 1 : 0;
                float patch = Mathf.Sin(u*.049f+data.Seed)+Mathf.Cos(v*.073f-u*.023f);
                float mud = LayoutGeometry.Smooth(.38f+.28f*patch+(s.LowlandHeight-data.HeightAtIndex(u,v))*.12f);
                float wear = .4f+.17f*Mathf.Sin(u*.29f+v*.19f)+.16f*Mathf.Cos(v*.44f-u*.13f);
                float path = (mask & (LayoutMask.Track|LayoutMask.HousePad|LayoutMask.Approach)) == LayoutMask.Track ?
                    wear*LayoutGeometry.Smooth((.48f-trail[v,u]+.25f*patch)/1.55f) : 0;
                float dry = (1-bed)*(1-bank);
                paint[z,x,4] = bed;
                paint[z,x,3] = (1-bed)*bank;
                paint[z,x,2] = dry*(1-path)*mud;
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
                    group == 1 ? rng.Range(3,5) : group == 2 ? rng.Range(5,7) : group == 3 ? rng.Range(7,9) : 9;
                float scale = rng.Range(.8f,1.25f);
                if (group == 0) scale = Mathf.Lerp(scale,1.25f,shade*.73f);
                TryPlace(new Placement { Id=id, Point=p, Scale=scale, Yaw=rng.Unit()*360 },
                    edge ? 6.5f : Mathf.Lerp(8.2f,6.3f,shade));
            }
        }
        private bool HouseClear(Vector3 p,float radius)
        {
            foreach (var b in houses)
            {
                p.y = b.center.y;
                if (b.SqrDistance(p) <= radius*radius) return false;
            }
            return true;
        }
        private bool TryPlace(Placement item, float spacing)
        {
            int id = item.Id;
            var model = kit[id];
            Vector3 p = item.Point;
            float foot = model.Foot*item.Scale, radius = model.Radius*item.Scale;
            int x = Mathf.RoundToInt(p.x/cell), z = Mathf.RoundToInt(p.z/cell);
            float margin = foot + cell*.71f;
            if ((data.MaskAt(x,z) & (LayoutMask.Start|LayoutMask.Water|LayoutMask.HousePad)) != 0 ||
                trail[z,x] < margin || water[z,x] < margin ||
                LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+radius ||
                !HouseClear(p,radius)) return false;
            foreach (var h in data.HousePads)
            {
                float gap = LayoutGeometry.PadDistance(p,h);
                if (gap <= foot) return false;
                if ((id == 5 || id == 6) && gap < 4) item.Scale = Mathf.Min(item.Scale,.7f/model.Height);
            }
            foreach (var c in data.Crossings)
            {
                var q = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                if (Mathf.Abs(q.x) < c.Width/2+foot && Mathf.Abs(q.z) < c.Length/2+foot) return false;
            }
            if (id < 3 || id == 7 || id == 8)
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
            p.y = Ground(p);
            item.Point = p;
            placements.Add(item);
            var rotation = Quaternion.Euler(0,item.Yaw,0);
            var matrix = Matrix4x4.TRS(p,rotation,Vector3.one*item.Scale);
            foreach (var part in model.Parts) Renderer.Add(p,matrix,part);
            Mix(id);
            Mix(Mathf.RoundToInt(p.x*1000));
            Mix(Mathf.RoundToInt(p.y*1000));
            Mix(Mathf.RoundToInt(p.z*1000));
            Mix(Mathf.RoundToInt(item.Yaw*100));
            Mix(Mathf.RoundToInt(item.Scale*1000));
            if (id < 3)
            {
                trees.Add(item);
                var trunk = Renderer.gameObject.AddComponent<CapsuleCollider>();
                trunk.center = matrix.MultiplyPoint3x4(model.Trunk.center);
                trunk.radius = model.Trunk.extents.x*item.Scale;
                trunk.height = model.Trunk.size.y*item.Scale;
            }
            if (id == 7 || id == 8)
            {
                var rock = new GameObject("Stone");
                rock.transform.SetParent(Renderer.transform,false);
                rock.transform.SetPositionAndRotation(p,rotation);
                var box = rock.AddComponent<BoxCollider>();
                box.size = new Vector3(foot,model.Height*item.Scale*.8f,foot);
                box.center = Vector3.up*box.size.y*.46f;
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
                var roof = houses[i].center;
                roof.y = houses[i].max.y-2;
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
            result.Check("mean nearest trunk distance",mean >= 8 && mean <= 12 && darkMean >= 6 && darkMean <= 9,
                $"overall={mean:F2} m, dark={darkMean:F2} m");
        }

        public void Validate(RainforestValidationResult result)
        {
            int dark = 0, samples = 0, plants = 0, rocks = 0, collisions = 0, incursions = 0, blocked = 0;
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
                float foot = model.Foot*item.Scale;
                if (id >= 7) rocks++;
                else if (id >= 3) plants++;
                if (!HouseClear(p,model.Radius*item.Scale)) collisions++;
                if ((data.MaskAt(p)&(LayoutMask.Water|LayoutMask.Start|LayoutMask.HousePad)) != 0 ||
                    LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+model.Radius*item.Scale) incursions++;
                int x = Mathf.RoundToInt(p.x/cell), z = Mathf.RoundToInt(p.z/cell);
                if (trail[z,x] > model.Radius*item.Scale+cell) continue;
                foreach (var lines in new[] { data.Tracks,data.Approaches })
                foreach (var line in lines)
                {
                    float gap = LayoutGeometry.Distance(p,line,out var q)-line.Width/2;
                    if (gap < foot) blocked++;
                    if (gap < model.Radius*item.Scale)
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
            result.Check("vegetation and rocks",trees.Count >= 850 && plants >= 55000 && rocks >= 2000,
                $"trees={trees.Count} plants={plants} rocks={rocks}");
            result.Check("trails and approaches",blocked == 0 && minHead >= 2.5f,$"intrusions={blocked}, minimum crown height={minHead:F2} m");
            result.Check("pads, water and clearing",incursions == 0,$"intrusions={incursions}");
            result.Check("whole house margin",collisions == 0,$"intersections={collisions}");
            result.Check("dark zones: estimated overhead cover",fraction >= .25f && fraction <= .4f && dense > normal,
                $"area={fraction:P1}, dark={dense:P1}, ordinary={normal:P1}");
            int visible = ScreenHouses(false);
            result.Check("clearing sightlines at 1.02 m",visible == 0,$"visible={visible}/{houses.Count*20}");
            int unexpected = 0;
            int expectedRocks = 0;
            foreach (var item in placements) if (item.Id == 7 || item.Id == 8) expectedRocks++;
            int stoneBoxes = 0;
            // Only live dressing belongs here. Layout colliders are siblings and templates are inactive.
            foreach (var collider in Renderer.GetComponentsInChildren<Collider>())
            {
                if (collider.transform == Renderer.transform && collider is CapsuleCollider) continue;
                if (collider.name == "Stone" && collider is BoxCollider) stoneBoxes++;
                else unexpected++;
            }
            unexpected += Mathf.Abs(stoneBoxes-expectedRocks);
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
