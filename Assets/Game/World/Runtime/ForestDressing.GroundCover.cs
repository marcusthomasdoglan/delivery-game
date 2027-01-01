using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DeliveryGame.World
{
    // A continuous instanced carpet from the knees down. It adds no game objects or
    // colliders, so it hides the soil without affecting any walking route.
    public sealed partial class ForestDressing
    {
        private const float Tile = 24, BuriedCell = .5f;
        private const float WaterEdge = .15f, DeckMargin = .58f;
        private ForestRenderer.Part[] carpetParts;
        private List<Matrix4x4>[] carpetTiles;
        private float[] carpetHeight, carpetRadius;
        private int tilesX, tilesZ, buriedX, buriedZ, carpetColliders;
        private bool[] buried;
        private Footprint[] footprints;
        private double carpetMilliseconds;
        // What grows under the trees.
        private static readonly int[] ShadeKinds = { GroundCoverKit.Clover, GroundCoverKit.Leafy, GroundCoverKit.Fern };
        private const float ShadeGlow = 2.2f;
        public int CarpetCount { get; private set; }

        // Distance on the ground to the part of a house below knee height. Measured from
        // the mesh because raised treehouse decks and round burrows do not fill their bounds.
        private sealed class Footprint
        {
            public const float Cell = .125f, Low = .1f, High = .75f;
            private const int Size = 160;
            private readonly float[] distance = new float[Size*Size];
            private static int Index(float v) => Mathf.FloorToInt(v/Cell)+Size/2;
            public Footprint()
            {
                for (int i = 0; i < distance.Length; i++) distance[i] = 100;
            }
            public void Mark(float x, float z)
            {
                int u = Index(x), v = Index(z);
                if (u >= 0 && v >= 0 && u < Size && v < Size) distance[v*Size+u] = 0;
            }
            // The y components are heights above the terrain.
            public void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Mathf.Min(a.y,Mathf.Min(b.y,c.y)) > High || Mathf.Max(a.y,Mathf.Max(b.y,c.y)) < Low) return;
                float edge = Mathf.Sqrt(Mathf.Max((a-b).sqrMagnitude,Mathf.Max((b-c).sqrMagnitude,(c-a).sqrMagnitude)));
                int steps = Mathf.Clamp(Mathf.CeilToInt(edge/(Cell*.7f)),1,150);
                for (int i = 0; i <= steps; i++) for (int j = 0; j <= steps-i; j++)
                {
                    var p = a+(b-a)*((float)i/steps)+(c-a)*((float)j/steps);
                    if (p.y >= Low && p.y <= High) Mark(p.x,p.z);
                }
            }
            public void Finish()
            {
                // Anything the outside cannot reach is a house interior.
                var outside = new bool[distance.Length];
                var stack = new Stack<int>();
                stack.Push(0);
                outside[0] = true;
                void Visit(int next)
                {
                    if (outside[next] || distance[next] == 0) return;
                    outside[next] = true;
                    stack.Push(next);
                }
                while (stack.Count > 0)
                {
                    int i = stack.Pop(), x = i%Size;
                    if (x > 0) Visit(i-1);
                    if (x < Size-1) Visit(i+1);
                    if (i >= Size) Visit(i-Size);
                    if (i < distance.Length-Size) Visit(i+Size);
                }
                for (int i = 0; i < distance.Length; i++) if (!outside[i]) distance[i] = 0;
                const float diagonal = Cell*1.4142f;
                for (int z = 1; z < Size-1; z++) for (int x = 1; x < Size-1; x++)
                {
                    int i = z*Size+x;
                    distance[i] = Mathf.Min(distance[i],Mathf.Min(Mathf.Min(distance[i-1],distance[i-Size])+Cell,
                        Mathf.Min(distance[i-Size-1],distance[i-Size+1])+diagonal));
                }
                for (int z = Size-2; z > 0; z--) for (int x = Size-2; x > 0; x--)
                {
                    int i = z*Size+x;
                    distance[i] = Mathf.Min(distance[i],Mathf.Min(Mathf.Min(distance[i+1],distance[i+Size])+Cell,
                        Mathf.Min(distance[i+Size-1],distance[i+Size+1])+diagonal));
                }
            }
            public float Distance(Vector3 local)
            {
                int u = Index(local.x), v = Index(local.z);
                return u < 0 || v < 0 || u >= Size || v >= Size ? 100 : distance[v*Size+u];
            }
        }

        // The layout heights, sampled directly. Much faster than half a million terrain calls.
        private float Floor(float x, float z, out float slopeX, out float slopeZ)
        {
            float u = Mathf.Clamp(x/cell,0,n-1.001f), v = Mathf.Clamp(z/cell,0,n-1.001f);
            int i = (int)u, j = (int)v;
            u -= i; v -= j;
            float a = data.HeightAtIndex(i,j), b = data.HeightAtIndex(i+1,j);
            float c = data.HeightAtIndex(i,j+1), d = data.HeightAtIndex(i+1,j+1);
            slopeX = ((b-a)*(1-v)+(d-c)*v)/cell;
            slopeZ = ((c-a)*(1-u)+(d-b)*u)/cell;
            return (a*(1-u)+b*u)*(1-v)+(c*(1-u)+d*u)*v;
        }
        private float Smoothed(float[,] field, Vector3 p)
        {
            float u = Mathf.Clamp(p.x/cell,0,n-1.001f), v = Mathf.Clamp(p.z/cell,0,n-1.001f);
            int i = (int)u, j = (int)v;
            u -= i; v -= j;
            return (field[j,i]*(1-u)+field[j,i+1]*u)*(1-v)+(field[j+1,i]*(1-u)+field[j+1,i+1]*u)*v;
        }

        private void Carpet()
        {
            var timer = System.Diagnostics.Stopwatch.StartNew(); // Telemetry only.
            int colliders = Renderer.GetComponentsInChildren<Collider>(true).Length;
            PrepareCarpet();
            BuildFootprints();
            BuryCovered();

            var rng = new LayoutRandom(data.Seed,114);
            float spacing = Mathf.Max(.35f,s.CarpetSpacing/Mathf.Sqrt(Mathf.Max(1,s.Vegetation)));
            int columns = Mathf.CeilToInt(data.MapSize.x/spacing), rows = Mathf.CeilToInt(data.MapSize.y/spacing);
            // Each row has random numbers of its own, so that all processor cores can sow at once and the result is always the same.
            const int Batch = 48; var sown = new List<Clump>[Batch]; for (int i = 0; i < Batch; i++) sown[i] = new List<Clump>(columns);
            for (int from = 0; from < rows; from += Batch)
            {
                int count = Mathf.Min(Batch,rows-from), start = from;
                Parallel.For(0,count,i =>
                {
                    int z = start+i; var own = new LayoutRandom(data.Seed,(uint)(100000+z)); float offset = (z&1) == 0 ? .25f : .75f; sown[i].Clear();
                    for (int x = 0; x < columns; x++)
                    {
                        // Little enough jitter that the closed mats of neighbors always meet.
                        float px = (x+offset+own.Range(-.24f,.24f))*spacing, pz = (z+.5f+own.Range(-.24f,.24f))*spacing;
                        if (Sow(own,new Vector3(px,0,pz),out var clump)) sown[i].Add(clump);
                    }
                });
                for (int i = 0; i < count; i++) foreach (var clump in sown[i]) Lay(clump);
            }
            // The random grid can miss the shore by half a step. Finish it with its own row.
            AlongBanks(spacing*.8f,(lip,normal,yaw,sign,width) => { if (Sow(rng,lip+normal*rng.Range(.2f,.42f),out var clump)) Lay(clump); });
            carpetColliders = Renderer.GetComponentsInChildren<Collider>(true).Length-colliders;
            carpetMilliseconds = timer.Elapsed.TotalMilliseconds;
        }

        private void PrepareCarpet()
        {
            int kinds = GroundCoverKit.Meshes.Length, tones = GroundCoverKit.Tones;
            var surfaces = new Material[GroundCoverKit.Materials.Length];
            for (int i = 0; i < surfaces.Length; i++)
            {
                var saved = s.GroundCoverMaterials != null && i < s.GroundCoverMaterials.Length ? s.GroundCoverMaterials[i] : null;
                surfaces[i] = owner.Own(saved ? new Material(saved) : GroundCoverKit.Surface(i,texture => owner.Own(texture)));
                if (i/tones == GroundCoverKit.MaterialSet(GroundCoverKit.Grass))
                {
                    surfaces[i].SetColor("_BaseColor",new Color(.69f,.60f,.71f));
                    surfaces[i].SetColor("_EmissionColor",new Color(.20f,.15f,.22f));
                }
                ForestWind.Made(surfaces[i],ForestSkin.Carpet);
                if (s.Wind > 0 && i/tones != GroundCoverKit.MaterialSet(GroundCoverKit.Litter)) ForestWind.Sway(surfaces[i],.11f,.58f,.021f*s.Wind,.004f*s.Wind, grass:true);
            }
            carpetParts = new ForestRenderer.Part[kinds*tones+ShadeKinds.Length*tones];
            carpetHeight = new float[kinds];
            carpetRadius = new float[kinds];
            for (int k = 0; k < kinds; k++)
            {
                var saved = s.GroundCoverMeshes != null && k < s.GroundCoverMeshes.Length ? s.GroundCoverMeshes[k] : null;
                var mesh = saved ? saved : owner.Own(GroundCoverKit.Shape(k));
                var b = mesh.bounds;
                carpetHeight[k] = b.max.y;
                carpetRadius[k] = Mathf.Max(b.extents.x,b.extents.z);
                for (int i = 0; i < tones; i++)
                    carpetParts[k*tones+i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh,
                        Material = surfaces[GroundCoverKit.MaterialSet(k)*tones+i], Near = 0, Far = s.CarpetDistance, Shadow = 0, Low = true, Carpet = true };
            }
            // The same greens once more for the deep shade under trees, paler and with more light coming through the leaves.
            for (int i = 0; i < tones; i++)
            {
                var pale = owner.Own(new Material(surfaces[i])); pale.SetColor("_BaseColor",pale.GetColor("_BaseColor")*new Color(1.7f,1.7f,1.5f)); pale.SetColor("_EmissionColor",pale.GetColor("_EmissionColor")*ShadeGlow);
                for (int k = 0; k < ShadeKinds.Length; k++)
                    carpetParts[(kinds+k)*tones+i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = carpetParts[ShadeKinds[k]*tones].Mesh,
                        Material = pale, Near = 0, Far = s.CarpetDistance, Shadow = 0, Low = true, Carpet = true };
            }
            tilesX = Mathf.CeilToInt(data.MapSize.x/Tile);
            tilesZ = Mathf.CeilToInt(data.MapSize.y/Tile);
            carpetTiles = new List<Matrix4x4>[tilesX*tilesZ*carpetParts.Length];
            CarpetCount = 0;
        }

        private void BuildFootprints()
        {
            footprints = new Footprint[houses.Count];
            for (int i = 0; i < houses.Count; i++)
            {
                var print = footprints[i] = new Footprint();
                var house = data.Terrain.transform.parent.Find("House_"+i);
                var pad = data.HousePads[i];
                var toPad = Matrix4x4.TRS(pad.Center,Quaternion.Euler(0,pad.Yaw,0),Vector3.one).inverse;
                Vector3 Local(Vector3 world)
                {
                    var p = toPad.MultiplyPoint3x4(world);
                    p.y = world.y-Floor(world.x,world.z,out _,out _);
                    return p;
                }
                bool measured = false;
                foreach (var filter in house.GetComponentsInChildren<MeshFilter>())
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh || !mesh.isReadable) continue;
                    measured = true;
                    var points = mesh.vertices;
                    var matrix = filter.transform.localToWorldMatrix;
                    for (int j = 0; j < points.Length; j++) points[j] = Local(matrix.MultiplyPoint3x4(points[j]));
                    var triangles = mesh.triangles;
                    for (int j = 0; j < triangles.Length; j += 3)
                        print.Triangle(points[triangles[j]],points[triangles[j+1]],points[triangles[j+2]]);
                }
                // Replacement houses without readable meshes fall back to their solid boxes.
                if (!measured)
                    foreach (var box in house.GetComponentsInChildren<BoxCollider>())
                    {
                        int across = Mathf.CeilToInt(box.size.x*box.transform.lossyScale.x/(Footprint.Cell*.7f));
                        int deep = Mathf.CeilToInt(box.size.z*box.transform.lossyScale.z/(Footprint.Cell*.7f));
                        for (int u = 0; u <= across; u++) for (int v = 0; v <= deep; v++)
                        {
                            var p = Local(box.transform.TransformPoint(box.center+new Vector3(
                                ((float)u/across-.5f)*box.size.x,-.5f*box.size.y,((float)v/deep-.5f)*box.size.z)));
                            if (p.y < Footprint.High) print.Mark(p.x,p.z);
                        }
                    }
                print.Finish();
            }
        }

        // Skip clumps in the cores of trunks, boulders and logs, where they are hidden
        // or would grow through the top.
        private void BuryCovered()
        {
            buriedX = Mathf.CeilToInt(data.MapSize.x/BuriedCell);
            buriedZ = Mathf.CeilToInt(data.MapSize.y/BuriedCell);
            buried = new bool[buriedX*buriedZ];
            foreach (var item in placements)
            {
                bool tree = item.Girth > 0;
                if (!tree && !ForestKit.Solid(item.Id)) continue;
                if (tree && Open(item.Id)) continue; // Nothing stands in the middle.
                var solid = kit[item.Id].Solid;
                Vector3 center = tree ? item.Axis : item.Point, half = solid.extents*(item.Scale*.75f);
                float girth = item.Girth*(roots.ContainsKey(item.Id) ? .4f : .65f);
                float reach = tree ? girth : new Vector2(half.x,half.z).magnitude+new Vector2(solid.center.x,solid.center.z).magnitude*item.Scale;
                var inverse = Quaternion.Euler(0,-item.Yaw,0);
                int x0 = Mathf.Max(0,(int)((center.x-reach)/BuriedCell)), x1 = Mathf.Min(buriedX-1,(int)((center.x+reach)/BuriedCell));
                int z0 = Mathf.Max(0,(int)((center.z-reach)/BuriedCell)), z1 = Mathf.Min(buriedZ-1,(int)((center.z+reach)/BuriedCell));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector3((x+.5f)*BuriedCell-center.x,0,(z+.5f)*BuriedCell-center.z);
                    bool inside;
                    if (tree) inside = q.sqrMagnitude < girth*girth;
                    else
                    {
                        q = inverse*q-solid.center*item.Scale;
                        inside = Mathf.Abs(q.x) < half.x && Mathf.Abs(q.z) < half.z;
                    }
                    if (inside) buried[z*buriedX+x] = true;
                }
            }
        }
        private bool Buried(Vector3 p) =>
            buried[Mathf.Clamp((int)(p.z/BuriedCell),0,buriedZ-1)*buriedX+Mathf.Clamp((int)(p.x/BuriedCell),0,buriedX-1)];
        private bool OnDeck(Vector3 p, float margin)
        {
            foreach (var c in data.Crossings)
            {
                var q = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                if (Mathf.Abs(q.x) < c.Width/2+margin && Mathf.Abs(q.z) < c.Length/2+margin) return true;
            }
            return false;
        }
        // Distance to the nearest house shell, and whether p lies in front of its door.
        private float HouseGap(Vector3 p, out bool doorway)
        {
            doorway = false;
            float gap = 100;
            for (int i = 0; i < footprints.Length; i++)
            {
                var h = data.HousePads[i];
                float dx = p.x-h.Center.x, dz = p.z-h.Center.z;
                if (dx*dx+dz*dz > 200) continue;
                var local = Quaternion.Euler(0,-h.Yaw,0)*new Vector3(dx,0,dz);
                gap = Mathf.Min(gap,footprints[i].Distance(local));
                float drop = Vector3.Dot(h.DropOff.position-h.Center,h.Forward);
                doorway |= Mathf.Abs(local.x-h.Door.x) < 1.35f && local.z > drop-3 && local.z < drop+1.5f;
            }
            return gap;
        }

        private bool InClearing(Vector3 p) => LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius-.4f;

        private struct Clump { public int Slot; public Matrix4x4 Matrix; public int Tall; }
        // Safe on any thread.
        private bool Sow(LayoutRandom rng, Vector3 p, out Clump clump)
        {
            clump = default;
            // Draw every value first so one rejected clump never shifts the rest.
            float pick = rng.Unit(), tone = rng.Unit(), yaw = rng.Unit()*2*Mathf.PI, size = rng.Unit();
            float spread = rng.Range(.6f,.76f), leanX = rng.Range(-.09f,.09f), leanZ = rng.Range(-.09f,.09f);
            if (p.x < 0 || p.z < 0 || p.x >= data.MapSize.x || p.z >= data.MapSize.y) return false;
            float shore = Smoothed(water,p);
            if (Buried(p) || shore < WaterEdge || OnDeck(p,DeckMargin) || owner.Plan.InPool(p,-.5f)) return false;
            // Leaves hide the muddy lip but do not reach far over the water.
            spread = Mathf.Min(spread,shore+.4f);
            float gap = HouseGap(p,out bool doorway);
            if (gap < .14f) return false;

            // Broad drifts of one plant and tone read as growth rather than noise.
            float drift = .5f*(Mathf.Sin(p.x*.31f+p.z*.17f)+Mathf.Cos(p.z*.27f-p.x*.13f));
            float shade = .5f*(Mathf.Sin(p.x*.11f-p.z*.19f+2)+Mathf.Cos(p.z*.09f+p.x*.21f));
            int kind, shape = -1;
            float height;
            if (InClearing(p))
            {
                kind = pick < .85f ? GroundCoverKit.Clover : GroundCoverKit.Grass;
                height = Mathf.Lerp(.08f,.18f,size);
            }
            else if (doorway)
            {
                kind = pick < .7f ? GroundCoverKit.Clover : GroundCoverKit.Grass;
                height = Mathf.Lerp(.15f,.25f,size);
            }
            else if (AtFoot(p))
            {
                int which = pick < .5f ? 0 : pick < .8f ? 1 : 2;
                kind = ShadeKinds[which]; shape = GroundCoverKit.Meshes.Length+which;
                height = Mathf.Lerp(.26f,.42f,size);
            }
            else if (Littered(p))
            {
                bool sorrel = Sorrel(p,pick);
                kind = sorrel ? GroundCoverKit.Sorrel : GroundCoverKit.Litter;
                height = sorrel ? Mathf.Lerp(.24f,.4f,size) : Mathf.Lerp(.07f,.13f,size);
            }
            else
            {
                pick += .22f*drift;
                kind = pick < .4f ? GroundCoverKit.Grass : pick < .72f ? GroundCoverKit.Leafy : GroundCoverKit.Fern;
                height = Mathf.Clamp(Mathf.Lerp(.43f,.63f,size)+.04f*drift,.4f,.65f);
                // The southern track is overgrown too, only a little lower.
                height *= Mathf.Lerp(.76f,1,LayoutGeometry.Smooth((Smoothed(trail,p)+.9f)/1.6f));
            }
            if (gap < 2) spread = Mathf.Min(spread,gap+.1f);
            tone += .3f*shade;
            int part = (shape < 0 ? kind : shape)*GroundCoverKit.Tones+(tone < .34f ? 0 : tone < .76f ? 1 : 2);

            float y = Floor(p.x,p.z,out float slopeX,out float slopeZ);
            var up = new Vector3(leanX-.6f*slopeX,1,leanZ-.6f*slopeZ).normalized;
            var ahead = new Vector3(Mathf.Sin(yaw),0,Mathf.Cos(yaw));
            var right = Vector3.Cross(up,ahead).normalized;
            ahead = Vector3.Cross(right,up);
            float tall = height/carpetHeight[kind], wide = spread/carpetRadius[kind];
            var matrix = Matrix4x4.identity;
            matrix.m00 = right.x*wide; matrix.m10 = right.y*wide; matrix.m20 = right.z*wide;
            matrix.m01 = up.x*tall; matrix.m11 = up.y*tall; matrix.m21 = up.z*tall;
            matrix.m02 = ahead.x*wide; matrix.m12 = ahead.y*wide; matrix.m22 = ahead.z*wide;
            matrix.m03 = p.x; matrix.m13 = y; matrix.m23 = p.z;

            int tx = Mathf.Min(tilesX-1,(int)(p.x/Tile)), tz = Mathf.Min(tilesZ-1,(int)(p.z/Tile));
            clump = new Clump { Slot = (tz*tilesX+tx)*carpetParts.Length+part, Matrix = matrix, Tall = Mathf.RoundToInt(height*1000) };
            return true;
        }
        private void Lay(in Clump clump)
        {
            int slot = clump.Slot, part = slot%carpetParts.Length, tile = slot/carpetParts.Length;
            var list = carpetTiles[slot];
            if (list == null)
            {
                var center = new Vector3((tile%tilesX+.5f)*Tile,0,(tile/tilesX+.5f)*Tile);
                center.y = Floor(center.x,center.z,out _,out _);
                list = carpetTiles[slot] = Renderer.Open(center,carpetParts[part]);
            }
            list.Add(clump.Matrix);
            CarpetCount++;
            Mix(part);
            Mix(Mathf.RoundToInt(clump.Matrix.m03*1000));
            Mix(Mathf.RoundToInt(clump.Matrix.m23*1000));
            Mix(clump.Tall);
        }

        // Reads back the submitted instances instead of trusting the scatter rules.
        private void ValidateCarpet(RainforestValidationResult result)
        {
            int count = 0, green = 0, knee = 0, wet = 0, deck = 0, walls = 0, tallStart = 0, tallDoor = 0, wrong = 0;
            long triangles = 0;
            int width = Mathf.FloorToInt(data.MapSize.x), depth = Mathf.FloorToInt(data.MapSize.y);
            var covered = new bool[width*depth];
            foreach (var (part,instances) in Renderer.Carpet())
            {
                float top = part.Mesh.bounds.max.y, radius = Mathf.Max(part.Mesh.bounds.extents.x,part.Mesh.bounds.extents.z);
                bool fallen = System.Array.IndexOf(carpetParts,part)/GroundCoverKit.Tones is GroundCoverKit.Litter or GroundCoverKit.Sorrel;
                triangles += (long)part.Mesh.GetIndexCount(0)/3*instances.Count;
                foreach (var m in instances)
                {
                    count++;
                    var p = new Vector3(m.m03,0,m.m23);
                    float height = top*((Vector3)m.GetColumn(1)).magnitude, reach = radius*((Vector3)m.GetColumn(0)).magnitude;
                    if (Smoothed(water,p) < 2)
                        foreach (var r in data.Rivers)
                            if (LayoutGeometry.Distance(p,r.Centerline,out _) < r.Centerline.Width/2) { wet++; break; }
                    if (OnDeck(p,0)) deck++;
                    float gap = HouseGap(p,out bool doorway);
                    if (gap <= 0) walls++;
                    if (InClearing(p)) { if (height > .185f) tallStart++; }
                    else if (doorway) { if (height > .255f) tallDoor++; }
                    else if (fallen) { if (height > .41f) wrong++; }
                    else
                    {
                        green++;
                        if (height >= .295f) knee++;
                        if (height < .2f || height > .66f) wrong++;
                    }
                    int x0 = Mathf.Max(0,Mathf.CeilToInt(p.x-reach-.5f)), x1 = Mathf.Min(width-1,Mathf.FloorToInt(p.x+reach-.5f));
                    int z0 = Mathf.Max(0,Mathf.CeilToInt(p.z-reach-.5f)), z1 = Mathf.Min(depth-1,Mathf.FloorToInt(p.z+reach-.5f));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float dx = x+.5f-p.x, dz = z+.5f-p.z;
                        if (dx*dx+dz*dz <= reach*reach) covered[z*width+x] = true;
                    }
                }
            }
            int land = 0, bare = 0;
            for (int z = 1; z < depth-1; z++) for (int x = 1; x < width-1; x++)
            {
                var p = new Vector3(x+.5f,0,z+.5f);
                if (owner.Plan.InPool(p,.5f) || Buried(p) || Smoothed(water,p) < .5f || OnDeck(p,1) || HouseGap(p,out _) < .4f) continue;
                land++;
                if (!covered[z*width+x]) bare++;
            }
            float fraction = 1-(float)bare/Mathf.Max(1,land);
            result.Check("ground carpet instances",count == CarpetCount && count >= 300000,
                $"{count}, spacing={s.CarpetSpacing:F2} m, {triangles/1000000f:F1}M triangles before culling, visible to {s.CarpetDistance:F0} m, built in {carpetMilliseconds:F0} ms");
            result.Check("ground carpet coverage",fraction >= .985f,$"{fraction:P2} of land sample points, bare={bare}/{land}");
            result.Check("ground carpet heights",wrong == 0 && tallStart == 0 && tallDoor == 0 && knee > green*.8f,
                $"0.30-0.65 m={knee}, out of range={wrong}, tall in clearing={tallStart}, tall in doorways={tallDoor}");
            result.Check("ground carpet exclusions",wet == 0 && deck == 0 && walls == 0,
                $"river={wet}, bridge={deck}, house walls={walls}");
            // A material that lost its emission keyword renders black under the canopy.
            int unlit = 0, heaviest = 0;
            foreach (var part in carpetParts)
            {
                if (!part.Material.IsKeywordEnabled("_EMISSION") || !part.Material.GetTexture("_EmissionMap")) unlit++;
                heaviest = Mathf.Max(heaviest,(int)part.Mesh.GetIndexCount(0)/3);
            }
            result.Check("ground carpet shade glow",unlit == 0,$"parts without emission={unlit}/{carpetParts.Length}");
            result.Check("ground carpet clump size",heaviest <= 160,$"largest clump={heaviest} triangles");
            result.Check("ground carpet colliders",carpetColliders == 0,carpetColliders.ToString());
        }
    }
}
