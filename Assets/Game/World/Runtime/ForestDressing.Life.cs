using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Touches of color and life: flower patches where light falls in, butterflies over them, fish in the rivers and
    // macaws on the open forest floor. Nothing here has a collider, and nothing here can be delivered, hurt or heard.
    public sealed partial class ForestDressing
    {
        // Animals of one kind on one tile, as a single mesh.
        private sealed class Herd
        {
            private readonly List<Vector3> middle = new List<Vector3>(), normal = new List<Vector3>(); private readonly List<Color> tint = new List<Color>();
            private readonly List<Vector4> shape = new List<Vector4>(), life = new List<Vector4>(); private readonly List<int> triangles = new List<int>();
            private Bounds bounds;
            public void Add(LifeKit.Shape animal, Vector3 at, float own, Vector3 way, float reach)
            {
                int first = middle.Count; if (first == 0) bounds = new Bounds(at,Vector3.zero);
                for (int i = 0; i < animal.At.Count; i++)
                {
                    var p = animal.At[i]; middle.Add(at); normal.Add(animal.Normal[i]); tint.Add(animal.Tint[i]);
                    shape.Add(new Vector4(p.x,p.y,p.z,own)); life.Add(new Vector4(way.x,way.z,reach,animal.Part[i]));
                }
                foreach (int t in animal.Triangles) triangles.Add(first+t);
                bounds.Encapsulate(new Bounds(at,Vector3.one*(3*reach+1.4f)));
            }
            public Mesh Make(string name)
            {
                var mesh = new Mesh { name = name }; if (middle.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(middle); mesh.SetNormals(normal); mesh.SetColors(tint); mesh.SetUVs(0,shape); mesh.SetUVs(1,life);
                mesh.SetTriangles(triangles,0,false); mesh.bounds = bounds; return mesh;
            }
        }
        private readonly List<(Vector3 Middle, float Reach)> patches = new List<(Vector3, float)>();
        private int flowers, butterflies, fish, birds;

        private bool OpenFloor(Vector3 p, float slope)
        {
            if (p.x < 2 || p.z < 2 || p.x > data.MapSize.x-2 || p.z > data.MapSize.y-2 || Buried(p) || OnDeck(p,1) || owner.Plan.InPool(p,.5f) || owner.Plan.InHole(p,.5f) || HouseGap(p,out bool door) < 1 || door) return false;
            Floor(p.x,p.z,out float slopeX,out float slopeZ); return slopeX*slopeX+slopeZ*slopeZ < slope;
        }

        private void Life()
        {
            flowers = butterflies = fish = birds = 0; patches.Clear();
            Flowers();
            var shader = Resources.Load<Shader>("ForestLife"); if (!s.Wildlife || !shader) return;
            Butterflies(shader); Fishes(shader); Macaws(shader);
        }

        private void Flowers()
        {
            if (s.Flowers <= 0) return;
            var rng = new LayoutRandom(data.Seed,126);
            var saved = s.FloorMaterials != null && s.FloorMaterials.Length > 1 ? s.FloorMaterials[1] : null; var colors = owner.Own(LifeKit.FlowerColors());
            var material = owner.Own(saved ? new Material(saved) : FloorKit.Caps(texture => owner.Own(texture))); material.name = "M_Flowers";
            material.SetTexture("_BaseMap",colors); material.SetColor("_BaseColor",new Color(.72f,.72f,.72f)); material.SetTexture("_EmissionMap",colors); material.SetColor("_EmissionColor",new Color(.1f,.1f,.1f)); material.SetFloat("_Cull",0);
            if (s.Wind > 0) ForestWind.Sway(material,.05f,.75f,.12f*s.Wind,.02f*s.Wind);
            var parts = new ForestRenderer.Part[LifeKit.FlowerKinds,2];
            for (int k = 0; k < LifeKit.FlowerKinds; k++) for (int v = 0; v < 2; v++)
                parts[k,v] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = owner.Own(LifeKit.Flowers(k,v)), Material = material, Far = s.CoverDistance, Shadow = 16 };
            int wanted = Mathf.RoundToInt(420*s.Flowers);
            for (int i = 0; i < 17000 && patches.Count < wanted; i++)
            {
                // Draw everything first, so that one rejected patch never shifts the rest.
                var center = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y);
                int count = rng.Range(7,17), kind = rng.Range(0,LifeKit.FlowerKinds); float reach = rng.Range(1.1f,2.7f), turn = rng.Unit()*360, luck = rng.Unit(); uint own = (uint)rng.Range(0,1<<30);
                float shore = Sample(water,center), way = Sample(trail,center);
                // Along trails, on the banks and around the clearing: where people pass and light falls in.
                bool light = way > .8f && way < 4.5f || shore > 2.2f && shore < 6 || Mathf.Abs(LayoutGeometry.Distance(center,data.StartCenter)-s.ClearingRadius) < 2.5f;
                if (shore < 1.8f || way < .8f || !OpenFloor(center,.35f) || luck > (light ? .8f : .07f)) continue;
                bool crowded = false; foreach (var other in patches) if (LayoutGeometry.Distance(other.Middle,center) < 8.5f) { crowded = true; break; }
                if (crowded) continue;
                var mine = new LayoutRandom(data.Seed,own); int here = 0;
                for (int k = 0; k < count; k++)
                {
                    var p = center+Heading(turn+k*137.508f)*(reach*Mathf.Sqrt((k+.4f)/count)); float yaw = mine.Unit()*360, size = mine.Range(.8f,1.22f), stray = mine.Unit(); int look = mine.Range(0,2);
                    // One color per patch, with a stray one now and then.
                    int which = stray < .1f ? (kind+1+look)%LifeKit.FlowerKinds : kind;
                    if (!OpenFloor(p,.5f) || Sample(water,p) < 1.4f || Sample(trail,p) < .35f || InClearing(p)) continue;
                    var matrix = Lay(p,yaw,Vector3.one*size,.02f); Renderer.Add(matrix.GetColumn(3),matrix,parts[which,look]); here++; flowers++;
                    Mix(which); Mix(Mathf.RoundToInt(p.x*1000)); Mix(Mathf.RoundToInt(p.z*1000));
                }
                if (here > 3) patches.Add((center,reach));
            }
        }

        private Material Creatures(Shader shader, ForestRenderer.Life kind)
        {
            var material = owner.Own(new Material(shader) { name = "Forest "+kind }); material.SetFloat("_Kind",(int)kind); return material;
        }
        private void Release(Dictionary<Vector2Int,Herd> herds, ForestRenderer.Life kind, Material material)
        {
            foreach (var herd in herds.Values) Renderer.AddLife(kind,owner.Own(herd.Make("Forest "+kind)),material);
        }
        private static Herd HerdAt(Dictionary<Vector2Int,Herd> herds, Vector3 p)
        {
            var key = new Vector2Int(Mathf.FloorToInt(p.x/40),Mathf.FloorToInt(p.z/40)); if (!herds.TryGetValue(key,out var herd)) herds.Add(key,herd = new Herd()); return herd;
        }

        private void Butterflies(Shader shader)
        {
            var rng = new LayoutRandom(data.Seed,127); var herds = new Dictionary<Vector2Int,Herd>(); var shapes = new LifeKit.Shape[LifeKit.ButterflyKinds];
            for (int i = 0; i < shapes.Length; i++) shapes[i] = LifeKit.Butterfly(i);
            foreach (var (middle,reach) in patches)
            {
                int count = rng.Range(2,6), kind = rng.Range(0,shapes.Length); if (rng.Unit() > .62f) continue;
                for (int i = 0; i < count; i++)
                {
                    var p = middle+Heading(rng.Unit()*360)*rng.Range(0,reach); float up = rng.Range(1,1.7f), own = rng.Unit(), roam = rng.Range(.7f,1.3f); bool other = rng.Unit() < .25f;
                    p.y = Mathf.Max(Ground(p),s.WaterLevel)+up; HerdAt(herds,p).Add(shapes[other ? (kind+1)%shapes.Length : kind],p,own,Vector3.forward,roam); butterflies++;
                }
            }
            Release(herds,ForestRenderer.Life.Butterflies,Creatures(shader,ForestRenderer.Life.Butterflies));
        }

        // Small schools that swim laps just below the surface, where a boat passes over them.
        private void Fishes(Shader shader)
        {
            var rng = new LayoutRandom(data.Seed,128); var herds = new Dictionary<Vector2Int,Herd>();
            var shapes = new LifeKit.Shape[LifeKit.FishKinds,3]; for (int k = 0; k < LifeKit.FishKinds; k++) for (int i = 0; i < 3; i++) shapes[k,i] = LifeKit.Fish(k,.36f+.12f*i);
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline; float half = line.Width*.5f, left = 4;
                for (int i = 1; i < line.Points.Count; i++)
                {
                    Vector3 a = line.Points[i-1], b = line.Points[i]; float length = LayoutGeometry.Distance(a,b); var way = b-a; way.y = 0; way.Normalize(); var side = new Vector3(way.z,0,-way.x);
                    for (; left < length; left += 6)
                    {
                        var p = Vector3.Lerp(a,b,left/Mathf.Max(.01f,length))+side*rng.Range(-half*.7f,half*.7f); int count = rng.Range(3,7), kind = rng.Range(0,LifeKit.FishKinds); bool here = rng.Unit() < .7f;
                        for (int k = 0; k < count; k++)
                        {
                            var q = p+way*rng.Range(-.8f,.8f)+side*rng.Range(-.5f,.5f); float own = rng.Unit(), deep = rng.Range(.13f,.3f), reach = rng.Range(1.1f,2.4f); int size = rng.Range(0,3);
                            if (!here || !Swims(q,way,side,reach,river.WaterLevel)) continue;
                            q.y = river.WaterLevel-deep; HerdAt(herds,q).Add(shapes[kind,size],q,own,way,reach); fish++;
                        }
                    }
                    left -= length;
                }
            }
            Release(herds,ForestRenderer.Life.Fish,Creatures(shader,ForestRenderer.Life.Fish));
        }
        // The whole lap has to be deep enough.
        private bool Swims(Vector3 p, Vector3 way, Vector3 side, float reach, float level)
        {
            for (int i = 0; i < 10; i++)
            {
                float angle = i*Mathf.PI/5; var q = p+way*(Mathf.Cos(angle)*(reach+.3f))+side*(Mathf.Sin(angle)*(reach*.3f+.25f));
                if (q.x < 1 || q.z < 1 || q.x > data.MapSize.x-1 || q.z > data.MapSize.y-1 || Ground(q) > level-.5f) return false;
            }
            return true;
        }

        // Pairs and small families on fallen logs, rocks and bare leaves, where grass does not hide them.
        // They fly up when somebody comes close.
        private void Macaws(Shader shader)
        {
            var rng = new LayoutRandom(data.Seed,129); var material = Creatures(shader,ForestRenderer.Life.Birds); var flocks = new List<Vector3>();
            var shapes = new LifeKit.Shape[LifeKit.BirdKinds]; for (int i = 0; i < shapes.Length; i++) shapes[i] = LifeKit.Bird(i);
            bool Alone(Vector3 p) { foreach (var other in flocks) if (LayoutGeometry.Distance(other,p) < 17) return false; return true; }
            void Settle(List<Vector3> seats, int kind, uint own, Vector3? facing = null)
            {
                if (seats.Count < 2) return;
                var mine = new LayoutRandom(data.Seed,own); var herd = new Herd(); var center = Vector3.zero;
                for (int k = 0; k < seats.Count; k++)
                {
                    herd.Add(shapes[kind],seats[k]+Vector3.up*LifeKit.BirdSeat,(k+mine.Range(.1f,.9f))/seats.Count,facing.HasValue ? Quaternion.Euler(0,mine.Range(-24f,24f)+(mine.Unit() < .25f ? 180 : 0),0)*facing.Value : Heading(mine.Unit()*360),0); center += seats[k]/seats.Count;
                }
                flocks.Add(center); birds += seats.Count; Renderer.AddFlock(center,owner.Own(herd.Make("Macaws")),material);
            }
            // Side by side on a log or a rock.
            foreach (var box in Renderer.GetComponentsInChildren<BoxCollider>())
            {
                int count = rng.Range(2,5), kind = rng.Range(0,shapes.Length); uint own = (uint)rng.Range(0,1<<30); float shift = rng.Range(-.25f,.25f), luck = rng.Unit();
                if (box.name != "Log" && box.name != "Stone" || luck > .7f) continue;
                var t = box.transform; var size = Vector3.Scale(box.size,t.lossyScale); Vector3 middle = t.TransformPoint(box.center), top = t.up, along = size.x > size.z ? t.right : t.forward;
                float length = Mathf.Max(size.x,size.z), high = size.y*.5f; var crown = middle+top*high;
                if (top.y < .93f || length < 1.1f || crown.y-Ground(crown) < .3f || crown.y-Ground(crown) > 2 || !Alone(crown)) continue;
                var seats = new List<Vector3>(); count = Mathf.Min(count,Mathf.FloorToInt(length*.8f/.52f));
                for (int k = 0; k < count; k++)
                {
                    var p = crown+along*((k-(count-1)*.5f)*.56f+shift*Mathf.Min(1,length-1)); if (!Hidden(p)) seats.Add(p-Vector3.up*.02f);
                }
                var across = Vector3.Cross(Vector3.up,along).normalized; Settle(seats,kind,own,luck < .35f ? across : -across); if (flocks.Count >= 26) break;
            }
            for (int i = 0; i < 3600 && flocks.Count < 40; i++)
            {
                var center = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y); int count = rng.Range(2,5), kind = rng.Range(0,shapes.Length); float turn = rng.Unit()*360; uint own = (uint)rng.Range(0,1<<30);
                bool rim = Mathf.Abs(LayoutGeometry.Distance(center,data.StartCenter)-s.ClearingRadius*.7f) < 1.5f;
                if (!rim && !Bare(center) || !OpenFloor(center,.12f) || !Alone(center)) continue;
                var mine = new LayoutRandom(data.Seed,own+1); var seats = new List<Vector3>();
                for (int k = 0; k < count; k++)
                {
                    var p = center+Heading(turn+k*(360f/count)+mine.Range(-25f,25f))*mine.Range(.55f,1.15f); p.y = Floor(p.x,p.z,out _,out _);
                    if (OpenFloor(p,.2f) && Sample(water,p) > .9f && !Overlaps(p,.35f,.35f,true) && (rim || Bare(p)) && !Hidden(p)) seats.Add(p);
                }
                Settle(seats,kind,own);
            }
        }
        // Under or inside a plant that is taller than a bird.
        private bool Hidden(Vector3 p)
        {
            foreach (var item in placements)
            {
                var model = kit[item.Id]; var kind = ForestKit.Kind(item.Id); if (item.Hang || kind != ForestKind.Plant && kind != ForestKind.Cover) continue;
                float x = item.Point.x-p.x, z = item.Point.z-p.z, reach = model.Radius*item.Scale*.85f+.15f;
                if (x*x+z*z < reach*reach && item.Point.y+model.Height*item.Scale > p.y+.12f) return true;
            }
            return false;
        }
        // Fallen leaves without sorrel, where a bird is not hidden.
        private bool Bare(Vector3 p) => Littered(p) && !Sorrel(p,.5f);

        internal void Disturb(Vector3 from, float loud) => Renderer.Startle(from,4+7*loud);

        private void ValidateLife(RainforestValidationResult result)
        {
            if (s.Flowers > 0) result.Check("flowers",patches.Count >= 40 && flowers >= 350,$"{flowers} bunches in {patches.Count} patches");
            if (s.Wildlife) result.Check("wildlife",butterflies >= 50 && fish >= 60 && birds >= 30,$"{butterflies} butterflies, {fish} fish, {birds} macaws in {Renderer.Flocks} flocks");
        }
    }
}
