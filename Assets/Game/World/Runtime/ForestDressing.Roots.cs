using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace DeliveryGame.World
{
    // Stands trees, stumps and root clusters on bumpy ground. Each foot is slanted along the hill, and then every root
    // bends to the ground right below it. The shader does that for the picture, Bend for the colliders, with the same sum.
    public sealed partial class ForestDressing
    {
        // Steeper than this and crowns would look bent.
        private const float MaxSlant = 1.05f;
        // Up to this height, unscaled, the wood follows the ground. Above BodyTop the capsule around the trunk takes over.
        private const float FollowTop = 3, BodyTop = 3.2f;
        private readonly Dictionary<int, RootShape> roots = new Dictionary<int, RootShape>();
        private readonly List<(int Id, Matrix4x4 Matrix, float Scale)> rooted = new List<(int, Matrix4x4, float)>();
        private readonly List<MeshCollider> rootBodies = new List<MeshCollider>();
        private float[,] groundHeights;
        private Texture2D groundMap;

        private void ReadRoots()
        {
            foreach (var shape in s.RootShapes)
                if (shape.Model && shape.Body && shape.Tips != null && shape.Tips.Length > 0) roots[shape.Slot] = shape;
            var terrain = data.Terrain.terrainData; int size = terrain.heightmapResolution;
            groundHeights = terrain.GetHeights(0,0,size,size); var pixels = new float[size*size];
            for (int z = 0; z < size; z++) for (int x = 0; x < size; x++) pixels[z*size+x] = groundHeights[z,x] *= terrain.size.y;
            groundMap = owner.Own(new Texture2D(size,size,TextureFormat.RFloat,false,true) { name = "Ground heights", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear });
            groundMap.SetPixelData(pixels,0); groundMap.Apply(false,true);
            Renderer.Climate = p => new Vector3(owner.Plan.Weight(DeliveryGame.Shared.Biome.Dark,p),owner.Plan.Weight(DeliveryGame.Shared.Biome.Swamp,p),owner.Plan.Weight(DeliveryGame.Shared.Biome.Mist,p));
            Renderer.SetUpRain(groundMap,data.MapSize.x);
        }
        // Safe on any thread, unlike Ground.
        private float GroundAt(float x, float z)
        {
            int last = groundHeights.GetLength(0)-1;
            float u = Mathf.Clamp01(x/data.MapSize.x)*last, v = Mathf.Clamp01(z/data.MapSize.y)*last;
            int i = Mathf.Min((int)u,last-1), j = Mathf.Min((int)v,last-1); u -= i; v -= j;
            return Mathf.Lerp(Mathf.Lerp(groundHeights[j,i],groundHeights[j,i+1],u),Mathf.Lerp(groundHeights[j+1,i],groundHeights[j+1,i+1],u),v);
        }

        // The ends of the roots of every tree.
        private readonly List<(Vector3 Middle, Vector3[] Tips, float Reach)> feet = new List<(Vector3, Vector3[], float)>();
        // A player always fits between the roots of two trees.
        private const float RootsApart = 1.5f;
        private Vector3[] World(int id, Vector3 p, Quaternion rotation, float scale) =>
            roots.TryGetValue(id,out var shape) ? Array.ConvertAll(shape.Tips,tip => p+rotation*tip*scale) : Array.Empty<Vector3>();
        private float Reach(int id, float scale)
        {
            float far = 0; if (roots.TryGetValue(id,out var shape)) foreach (var tip in shape.Tips) far = Mathf.Max(far,tip.x*tip.x+tip.z*tip.z);
            return Mathf.Sqrt(far)*scale;
        }
        // The trees whose roots could come close. False if one is too close however this one is turned.
        private readonly List<(Vector3 Middle, Vector3[] Tips, float Reach)> near = new List<(Vector3, Vector3[], float)>();
        private bool FindNeighbours(int id, Vector3 p, float scale)
        {
            near.Clear();
            // Nobody walks on the cliff around the map.
            if ((data.MaskAt(p)&LayoutMask.Boundary) != 0) return true;
            // Root clusters lean on a tree of their own.
            float own = ForestKit.Kind(id) == ForestKind.Tree ? 0 : 3.4f; float reach = Reach(id,scale);
            foreach (var neighbour in treeNeighbours.Near(p,reach+RootsApart))
            {
                var (middle,tips,far) = feet[neighbour.Index];
                float x = middle.x-p.x, z = middle.z-p.z, away = x*x+z*z, touch = reach+far+RootsApart; if (away > touch*touch || away < own*own) continue;
                foreach (var tip in tips) { x = tip.x-p.x; z = tip.z-p.z; if (x*x+z*z < RootsApart*RootsApart) return false; }
                near.Add((middle,tips,far));
            }
            return true;
        }
        private bool ClearOfOthers(int id, Vector3 p, Quaternion rotation, float scale)
        {
            if (near.Count == 0) return true;
            float reach = Reach(id,scale); var mine = World(id,p,rotation,scale);
            foreach (var (middle,tips,far) in near)
            {
                foreach (var a in mine) if (Off(a,middle,tips,far)) return false;
                foreach (var b in tips) if (Off(b,p,mine,reach)) return false;
            }
            return true;
            // Whether a point is too close to a root, taken as a line from the trunk to its end.
            static bool Off(Vector3 q, Vector3 from, Vector3[] ends, float reach)
            {
                float u0 = q.x-from.x, v0 = q.z-from.z; reach += RootsApart; if (u0*u0+v0*v0 > reach*reach) return false;
                foreach (var end in ends)
                {
                    float x = end.x-from.x, z = end.z-from.z, u = u0, v = v0, t = Mathf.Clamp01((u*x+v*z)/Mathf.Max(.0001f,x*x+z*z));
                    u -= x*t; v -= z*t; if (u*u+v*v < RootsApart*RootsApart) return true;
                }
                return false;
            }
        }

        // Roots stay off paths, doorsteps, open water, spawn points and the roots of other trees.
        private bool RootsFit(int id, Vector3 p, Quaternion rotation, float scale)
        {
            if (!ClearOfOthers(id,p,rotation,scale)) return false;
            foreach (var tip in roots[id].Tips)
            {
                var q = p+rotation*tip*scale;
                if (Sample(trail,q) < .8f || Sample(route,q) < .8f || Sample(water,q) < -.5f || LayoutGeometry.Distance(q,data.PlayerSpawn.position) < 1.6f) return false;
                for (int i = 0; i < houses.Count; i++)
                {
                    var h = data.HousePads[i]; if (LayoutGeometry.Distance(q,h.Center) > 20) continue;
                    if (WallDistance(i,q,out var local) < .5f) return false;
                    if (Mathf.Abs(local.x-h.Door.x) < 1.6f && Mathf.Abs(local.z-Vector3.Dot(h.DropOff.position-h.Center,h.Forward)) < 1.8f) return false;
                }
            }
            return true;
        }

        // The trunk stays upright. The model is slanted (a shear, y grows with x and z) so that its foot lies along the hill.
        // Nothing moves sideways, so all distances stay as planned.
        private Vector3 SeatRoots(int id, Vector3 p, Quaternion rotation, float scale, out Vector2 slant)
        {
            var tips = roots[id].Tips;
            float mean = 0, xx = 0, zz = 0, xz = 0, xh = 0, zh = 0, mx = 0, mz = 0;
            foreach (var tip in tips) { var q = rotation*tip*scale; mx += q.x/tips.Length; mz += q.z/tips.Length; mean += GroundAt(p.x+q.x,p.z+q.z)/tips.Length; }
            foreach (var tip in tips)
            {
                var q = rotation*tip*scale; float x = q.x-mx, z = q.z-mz, h = GroundAt(p.x+q.x,p.z+q.z)-mean;
                xx += x*x; zz += z*z; xz += x*z; xh += x*h; zh += z*h;
            }
            float det = xx*zz-xz*xz;
            slant = det > 1e-4f ? Vector2.ClampMagnitude(new Vector2((xh*zz-zh*xz)/det,(zh*xx-xh*xz)/det),MaxSlant) : Vector2.zero;
            p.y = mean-slant.x*mx-slant.y*mz+roots[id].Lift*scale;
            return p;
        }
        private float evenness = 1; // Lower for a tree that has to stand on even ground.
        // Whether the ground under a foot bulges or drops more than its roots can follow.
        private bool Uneven(int id, Vector3 p, float scale, Vector2 slant)
        {
            float reach = Reach(id,scale), foot = p.y-roots[id].Lift*scale;
            for (int i = 0; i < 24; i++)
            {
                var q = Heading(i*45)*(reach*(1+i/8)/3);
                if (Mathf.Abs(GroundAt(p.x+q.x,p.z+q.z)-foot-slant.x*q.x-slant.y*q.z) > (.32f*scale+.45f)*evenness) return true;
            }
            return false;
        }
        private static Matrix4x4 Slanted(Vector2 slant)
        {
            var m = Matrix4x4.identity; m.m10 = slant.x; m.m12 = slant.y; return m;
        }

        // Same as ForestRoots in ForestWind.hlsl.
        private Vector3 Bend(Vector3 local, in Matrix4x4 matrix, float scale, float lift)
        {
            var p = matrix.MultiplyPoint3x4(local); float height = (local.y+lift)*scale;
            float follow = 1-Mathf.SmoothStep(0,1,height/(FollowTop*scale));
            p.y += (GroundAt(p.x,p.z)-(p.y-height))*follow;
            return p;
        }

        private struct Cook : IJobParallelFor
        {
            [ReadOnly] public NativeArray<EntityId> Meshes;
            public void Execute(int i) => Physics.BakeMesh(Meshes[i],false);
        }
        // One solid shape per foot, bent like the picture. Worked out on all processor cores.
        private void BuildRootBodies()
        {
            if (rooted.Count == 0) return;
            var source = new Dictionary<int,(Vector3[] Points, int[] Triangles)>();
            foreach (var pair in roots) source[pair.Key] = (pair.Value.Body.vertices,pair.Value.Body.triangles);
            var bent = new Vector3[rooted.Count][];
            Parallel.For(0,rooted.Count,i =>
            {
                var (id,matrix,scale) = rooted[i]; var from = source[id].Points; var to = new Vector3[from.Length]; var middle = (Vector3)matrix.GetColumn(3);
                for (int k = 0; k < to.Length; k++) to[k] = Bend(from[k],matrix,scale,roots[id].Lift)-middle;
                bent[i] = to;
            });
            var meshes = new Mesh[rooted.Count]; var ids = new NativeArray<EntityId>(rooted.Count,Allocator.TempJob);
            for (int i = 0; i < meshes.Length; i++)
            {
                var mesh = meshes[i] = owner.Own(new Mesh { name = "Roots" });
                mesh.vertices = bent[i]; mesh.triangles = source[rooted[i].Id].Triangles; ids[i] = mesh.GetEntityId();
            }
            new Cook { Meshes = ids }.Schedule(meshes.Length,8).Complete(); ids.Dispose();
            for (int i = 0; i < meshes.Length; i++)
            {
                var body = new GameObject("Roots"); body.transform.SetParent(Renderer.transform,false); body.transform.position = rooted[i].Matrix.GetColumn(3);
                var collider = body.AddComponent<MeshCollider>(); collider.sharedMesh = meshes[i]; rootBodies.Add(collider);
            }
        }

        // Whether light from the side reaches a place. The hollow inside of the wood is closed all around.
        private static bool Seen(MeshCollider body, Vector3 from, float reach)
        {
            for (int k = 0; k < 16; k++) if (!body.Raycast(new Ray(from,Heading(k*22.5f)),out _,reach*2.5f)) return true;
            return false;
        }

        // Looks up from the ground everywhere under every tree. A closed foot may show no air. Under an open one a player must fit.
        public string ScanRoots(out int hanging, out int closed, List<Vector3> found = null)
        {
            bool backs = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            hanging = closed = 0; string tight = ""; int open = 0, inside = 0, outside = 0; float worst = 0, room = 0; var names = new SortedDictionary<string,int>();
            // Mushrooms on stumps, moss and ridges in the bark stick out on level ground too. Those are not gaps.
            var level = new Dictionary<int,MeshCollider>();
            foreach (var pair in roots) { level[pair.Key] = new GameObject("Level").AddComponent<MeshCollider>(); level[pair.Key].sharedMesh = pair.Value.Body; }
            MeshCollider plain = null;
            bool Ledge(in Matrix4x4 matrix, float scale, Vector3 at)
            {
                Vector3 x = matrix.GetColumn(0), z = matrix.GetColumn(2), d = at-(Vector3)matrix.GetColumn(3); x.y = z.y = d.y = 0;
                var local = new Vector3(Vector3.Dot(d,x),0,Vector3.Dot(d,z))/(scale*scale); Physics.queriesHitBackfaces = false; bool any = false;
                for (int k = 0; k < 9 && !any; k++)
                    any = plain.Raycast(new Ray(local+new Vector3(k%3-1,0,k/3-1)*.12f+Vector3.up*.02f,Vector3.up),out var above,1.3f) && above.distance > .04f;
                Physics.queriesHitBackfaces = true; return any;
            }
            var probe = new GameObject("Player size").AddComponent<CapsuleCollider>(); probe.radius = .42f; probe.height = 1.4f;
            for (int i = 0; i < rooted.Count; i++)
            {
                var (id,matrix,scale) = rooted[i]; var shape = roots[id]; var body = rootBodies[i]; plain = level[id]; var middle = (Vector3)matrix.GetColumn(3);
                // Nobody gets to the cliff around the map.
                if (Mathf.Min(Mathf.Min(middle.x,middle.z),Mathf.Min(data.MapSize.x-middle.x,data.MapSize.y-middle.z)) < s.BoundaryBand) { outside++; continue; }
                float reach = 0; foreach (var tip in shape.Tips) reach = Mathf.Max(reach,new Vector2(tip.x,tip.z).magnitude*scale);
                if (shape.Open)
                {
                    // Too steep to stand on.
                    if (new Vector2(matrix.m10,matrix.m12).magnitude > .85f*scale) { outside++; continue; }
                    open++; const float step = .2f; int half = Mathf.CeilToInt((reach+1)/step), wide = 2*half+1; var seen = new bool[wide,wide];
                    bool Free(int x, int z)
                    {
                        float px = middle.x+(x-half)*step, pz = middle.z+(z-half)*step;
                        // Feet step over what is lower than 30 cm.
                        return !Physics.ComputePenetration(probe,new Vector3(px,GroundAt(px,pz)+.3f+.7f,pz),Quaternion.identity,body,body.transform.position,Quaternion.identity,out _,out _);
                    }
                    var queue = new Queue<(int,int)>(); queue.Enqueue((0,0)); seen[0,0] = true; int core = 0, reached = 0;
                    while (queue.Count > 0)
                    {
                        var (x,z) = queue.Dequeue();
                        foreach (var (a,b) in new[] { (x+1,z),(x-1,z),(x,z+1),(x,z-1) })
                            if (a >= 0 && b >= 0 && a < wide && b < wide && !seen[a,b] && Free(a,b)) { seen[a,b] = true; queue.Enqueue((a,b)); }
                    }
                    for (int z = 0; z < wide; z++) for (int x = 0; x < wide; x++)
                        if ((x-half)*(x-half)+(z-half)*(z-half) < scale*scale/(step*step)) { core++; if (seen[x,z]) reached++; }
                    room += reached/(float)core;
                    if (reached*4 >= core) inside++; else { closed++; found?.Add(middle); tight += FormattableString.Invariant($" [{middle.x:F0},{middle.z:F0} {scale:F2}x, slope {new Vector2(matrix.m10,matrix.m12).magnitude/scale:F2}, free {reached/(float)core:P0}]"); }
                    continue;
                }
                int air = 0; float high = 0;
                for (float z = -reach; z <= reach; z += .2f) for (float x = -reach; x <= reach; x += .2f)
                {
                    var from = new Vector3(middle.x+x,0,middle.z+z); from.y = GroundAt(from.x,from.z)+.02f;
                    // The first bark overhead must be an underside. From inside the wood it is the back of a side.
                    var up = new Ray(from,Vector3.up); Physics.queriesHitBackfaces = false;
                    bool under = body.Raycast(up,out var hit,Mathf.Min(1.2f,.4f*scale+.3f)); Physics.queriesHitBackfaces = true;
                    if (under && hit.distance > .06f && body.Raycast(up,out var first,2) && first.distance > hit.distance-.002f && !Ledge(matrix,scale,from) && Seen(body,from+Vector3.up*(hit.distance/2),reach)) { air++; high = Mathf.Max(high,hit.distance); }
                }
                if (air < 2) continue;
                hanging++; worst = Mathf.Max(worst,high); found?.Add(middle); if (hanging < 6) tight += FormattableString.Invariant($" [air under {ForestKit.Slots[id]} at {middle.x:F1},{middle.z:F1}, {scale:F2}x, slope {new Vector2(matrix.m10,matrix.m12).magnitude/scale:F2}]"); names.TryGetValue(ForestKit.Slots[id],out int count); names[ForestKit.Slots[id]] = count+1;
            }
            foreach (var mesh in level.Values) UnityEngine.Object.DestroyImmediate(mesh.gameObject);
            Physics.queriesHitBackfaces = backs; UnityEngine.Object.DestroyImmediate(probe.gameObject);
            var parts = new List<string>(); foreach (var pair in names) parts.Add(pair.Key+" "+pair.Value);
            return FormattableString.Invariant($"{hanging} of {rooted.Count-open-outside} closed feet show air (highest {worst:F2} m; {string.Join(", ",parts)}). A player can walk under {inside} of {open} open trees, on average {room/Mathf.Max(1,open):P0} of the middle{tight}");
        }
    }
}
