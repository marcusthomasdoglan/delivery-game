using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // The brush along the ways, and what makes the biomes different: thick growth in the dark, pools in the swamp.
    public sealed partial class ForestDressing
    {
        // Metres beside a way; below zero on one.
        internal float OpenAt(Vector3 p) => owner.Plan.OpenAt(p);
        internal float Weight(Biome kind, Vector3 p) => owner.Plan.Weight(kind,p);
        private const float Overhead = 1.9f; // Taller than any player.
        private int poolCount;

        private bool Level(Vector3 p, float reach, float most)
        {
            float low = Ground(p), high = low;
            for (int i = 0; i < 6; i++) { float y = Ground(p+Heading(i*60)*reach); low = Mathf.Min(low,y); high = Mathf.Max(high,y); }
            return high-low < most;
        }

        // Put an occasional trunk on the inside of a bend, where a straight look
        // would otherwise reveal both legs. Keep the outside open for running.
        private readonly List<(Vector3 Center, Vector3 Along)> bends = new List<(Vector3, Vector3)>();
        private void BendTrees()
        {
            bends.Clear();
            var rng = new LayoutRandom(data.Seed,136);
            foreach (var way in owner.Plan.Ways)
            {
                var points = way.Points;
                if (points.Length < 4) continue;
                var a = points[0]; var b = points[points.Length-1];
                var along = (b-a).normalized;
                var middle = points[points.Length/2];
                var inside = Vector3.ProjectOnPlane(a-middle,along);
                if (inside.magnitude < 2.5f) continue;
                var p = middle+inside.normalized*(way.Half+.35f);
                if (OpenAt(p) < -.65f || !Plantable(p,2)) continue;
                bends.Add((p,along));
                int id = rng.Unit() < .6f ? Env.Fig : Env.CanopyB;
                TryPlace(new Placement { Id=id, Point=p, Scale=TreeSize(rng,id,Zone(p)), Yaw=rng.Unit()*360 },OpenSpacing);
            }
        }

        private void BendBrush()
        {
            var rng = new LayoutRandom(data.Seed,137);
            foreach (var (center,along) in bends)
            {
                var across = Vector3.Cross(Vector3.up,along);
                for (int i = -3; i <= 3; i++)
                {
                    var p = center+along*(i*1.2f+rng.Range(-.35f,.35f))+across*rng.Range(-.85f,.85f);
                    if (OpenAt(p) < -.65f) continue;
                    int id = rng.Unit() < .55f ? Bush(rng) : Env.Broadleaf;
                    float height = rng.Range(2.3f,3.5f)-.22f*Mathf.Abs(i);
                    TryPlace(new Placement { Id=id, Point=p, Scale=Mathf.Min(2.5f,height/kit[id].Height), Yaw=rng.Unit()*360 },0);
                }
            }
        }

        // Tall brush along the ways. One can push through it anywhere, but not see what stands on the other side.
        private void Curtains()
        {
            BendBrush();
            var rng = new LayoutRandom(data.Seed,130); const float step = 1.6f;
            for (float z = 1; z < data.MapSize.y; z += step) for (float x = 1; x < data.MapSize.x; x += step)
            {
                var p = new Vector3(x+rng.Range(-.7f,.7f),0,z+rng.Range(-.7f,.7f)); float pick = rng.Unit(), luck = rng.Unit(), tall = rng.Range(Overhead,3.6f), yaw = rng.Unit()*360, open = OpenAt(p);
                if (open < -.6f || open > 2.9f || luck > .95f*owner.Plan.Brush(p) || (data.MaskAt(p)&LayoutMask.Boundary) != 0 || Sample(trail,p) < 3) continue;
                int id = pick < .62f ? Bush(rng) : pick < .84f ? Env.Heliconia : Env.Broadleaf;
                TryPlace(new Placement { Id = id, Point = p, Scale = Mathf.Min(2.5f,tall/kit[id].Height), Yaw = yaw },0);
            }
        }

        // Growth upon growth where the sun never comes through.
        private void Darkness()
        {
            var rng = new LayoutRandom(data.Seed,131);
            foreach (var zone in owner.Plan.Zones)
            {
                if (zone.Kind != Biome.Dark) continue;
                for (int i = 0; i < 1100; i++)
                {
                    var p = zone.Center+Heading(rng.Unit()*360)*(zone.Radius*Mathf.Sqrt(rng.Unit())); float reach = rng.Range(1.5f,3.2f);
                    if (Weight(Biome.Dark,p) > .4f) Thicket(rng,p,reach,4,9);
                }
            }
        }

        private void Pools()
        {
            poolCount = 0; var shader = Resources.Load<Shader>("ForestPool"); if (!shader || owner.Plan.Pools.Count == 0) return;
            var material = owner.Own(new Material(shader) { name = "M_Pool" }); Renderer.Pool = material;
            var reeds = new LayoutRandom(data.Seed,132);
            foreach (var pool in owner.Plan.Pools)
            {
                const int Corners = 28; var points = new List<Vector3> { Vector3.zero }; var triangles = new List<int>();
                for (int i = 0; i < Corners; i++) { points.Add(Heading(i*360f/Corners)*(pool.w*1.06f)); triangles.AddRange(new[] { 0,1+i,1+(i+1)%Corners }); }
                var mesh = owner.Own(new Mesh { name = "Pool" }); mesh.SetVertices(points); mesh.SetTriangles(triangles,0); mesh.RecalculateBounds();
                var go = new GameObject("Pool"); go.transform.SetParent(Renderer.transform,false); go.transform.position = new Vector3(pool.x,pool.y,pool.z);
                go.AddComponent<MeshFilter>().sharedMesh = mesh; var look = go.AddComponent<MeshRenderer>(); look.sharedMaterial = material; look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                poolCount++;
                for (int i = reeds.Range(2,6); i > 0; i--)
                {
                    var p = go.transform.position+Heading(reeds.Unit()*360)*(pool.w*reeds.Range(.72f,1.02f));
                    TryPlace(new Placement { Id = reeds.Unit() < .6f ? Env.WaterPlant : Env.Undergrowth, Point = p, Scale = reeds.Range(.55f,1), Yaw = reeds.Unit()*360 },0);
                }
            }
        }

        private void ValidateBiomes(RainforestValidationResult result)
        {
            var plan = owner.Plan; var names = new List<string>(); foreach (var zone in plan.Zones) names.Add($"{zone.Kind} at {zone.Center.x:F0},{zone.Center.z:F0} r{zone.Radius:F0}");
            result.Check("biomes",plan.Zones.Count >= s.ZonesPerBiome*3-1,string.Join("; ",names));
            ValidateCanopy(result);
            result.Check("swamp pools",poolCount >= 20 && poolCount == plan.Pools.Count,poolCount.ToString());
            int stuck = 0, cracks = 0; foreach (var hole in plan.Holes) { if (!plan.LeadsOut(hole)) stuck++; if (hole.Line != null) cracks++; }
            result.Check("cracks and pits",stuck == 0 && cracks >= s.Cracks*.6f && plan.Holes.Count-cracks >= s.Pits*.6f,$"{cracks} cracks, {plan.Holes.Count-cracks} pits, without a way out={stuck}");
            var (view,widest,most) = Views(); result.Check("never a long view",view < 22,$"on average {view:F1} m to the next thing in the way, a tenth of the views are longer than {widest:F0} m, longest {most:F0} m");
        }
        // How far one sees from the ways at eye height, past ground, trunks, stones and plants. Leaves have gaps, so a plant only
        // hides what is behind its inner half.
        internal (float Mean, float Tenth, float Most) Views()
        {
            const float Cell = 6; var plan = owner.Plan; var tall = new Dictionary<Vector2Int,List<(Vector3 At, float Radius)>>();
            foreach (var item in placements)
            {
                if (item.Hang) continue; bool tree = item.Girth > 0; float radius = tree ? item.Girth : kit[item.Id].Radius*item.Scale*.5f, height = kit[item.Id].Height*item.Scale; if (height < .8f) continue;
                var at = tree ? item.Axis : item.Point; at.y = item.Point.y+height*(tree ? 1 : .9f); var key = new Vector2Int(Mathf.FloorToInt(at.x/Cell),Mathf.FloorToInt(at.z/Cell));
                if (!tall.TryGetValue(key,out var list)) tall.Add(key,list = new List<(Vector3, float)>()); list.Add((at,radius));
            }
            var rng = new LayoutRandom(data.Seed,133); var seen = new List<float>();
            foreach (var way in plan.Ways)
                for (int k = 1; k < way.Points.Length; k += 2)
                {
                    var from = way.Points[k]; if (plan.ShoreAt(from) < 25) continue; from.y = Ground(from)+s.CameraHeight;
                    for (int i = 0; i < 5; i++)
                    {
                        var d = Heading(rng.Unit()*360); float t = 1; bool blocked = false;
                        for (; t < 100 && !blocked; t += .5f)
                        {
                            var q = from+d*t; blocked = GroundAt(q.x,q.z) > q.y; var key = new Vector2Int(Mathf.FloorToInt(q.x/Cell),Mathf.FloorToInt(q.z/Cell));
                            for (int a = -1; a <= 1 && !blocked; a++) for (int b = -1; b <= 1 && !blocked; b++)
                                if (tall.TryGetValue(key+new Vector2Int(a,b),out var list))
                                    foreach (var (at,radius) in list) if (at.y > q.y && (at.x-q.x)*(at.x-q.x)+(at.z-q.z)*(at.z-q.z) < radius*radius) { blocked = true; break; }
                        }
                        seen.Add(t);
                    }
                }
            seen.Sort(); float sum = 0; foreach (float t in seen) sum += t;
            return seen.Count == 0 ? (0,0,0) : (sum/seen.Count,seen[seen.Count*9/10],seen[seen.Count-1]);
        }
    }
}
