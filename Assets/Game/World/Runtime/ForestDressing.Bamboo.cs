using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // Bamboo groves beside the ways people walk. Each one is also a spot where the bamboo stalker can stand:
    // no trunk is close enough to be in the way of its legs, and its body hangs above a gap in the leaves.
    public sealed partial class ForestDressing
    {
        private const int MostGroves = 46, FewestGroves = 24;
        private const float GroveRadius = 6.5f, GroveSpacing = 55, TrunkRoom = 5.6f;
        private readonly List<Pose> groves = new List<Pose>();
        private readonly List<Vector4> canes = new List<Vector4>();
        public IReadOnlyList<Pose> Groves => groves;

        private void Bamboo()
        {
            var rng = new LayoutRandom(data.Seed,117);
            var paint = BambooKit.Paint(s.NightTint);
            foreach (var m in paint) owner.Own(m);
            owner.Own(paint[0].GetTexture("_BaseMap"));
            ForestWind.Made(paint[0],ForestSkin.Bamboo); ForestWind.Made(paint[1],ForestSkin.Plant);
            BambooKit.Current = paint;
            var shell = owner.Own(BambooKit.PaintShell(s.NightTint)); owner.Own(shell.GetTexture("_BaseMap")); BambooKit.Shell = shell;
            var shapes = new ForestRenderer.Part[BambooKit.Heights.Length][];
            for (int i = 0; i < shapes.Length; i++)
            {
                var mesh = owner.Own(BambooKit.Cane(BambooKit.Heights[i],i));
                shapes[i] = new[] {
                    new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Submesh = 0, Material = paint[0], Far = s.TreeDistance, Shadow = 80 },
                    new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Submesh = 1, Material = paint[1], Far = s.TreeDistance, Shadow = 80 } };
            }

            // Look at many places and keep the ones with the most open space around them.
            var options = new List<(float Room, Vector3 Point)>();
            for (int i = 0; i < 26000; i++)
            {
                float edge = data.BoundaryBand+9;
                var p = new Vector3(rng.Range(edge,data.MapSize.x-edge),0,rng.Range(edge,data.MapSize.y-edge));
                float path = Mathf.Min(Sample(trail,p),Sample(route,p));
                if (path < 2 || OpenAt(p) > -1.5f || owner.Plan.InHole(p,4) || owner.Plan.InPool(p,2) || Sample(water,p) < 8 ||
                    LayoutGeometry.Distance(p,data.StartCenter) < data.StartRadius+24 || !GroveLevel(p)) continue;
                bool open = true;
                for (int k = 0; k < houses.Count && open; k++)
                    open = LayoutGeometry.Distance(p,data.HousePads[k].Center) > 60 || WallDistance(k,p,out _) > 20;
                if (!open) continue;
                float room = float.MaxValue;
                foreach (var tree in axes) { float x = tree.Center.x-p.x; if (x < 20 && x > -20) room = Mathf.Min(room,LayoutGeometry.Distance(p,tree.Center)-tree.Radius); }
                if (room >= TrunkRoom-.8f) options.Add((room,p));
            }
            options.Sort((a,b) => b.Room.CompareTo(a.Room));
            foreach (var (_,p) in options)
            {
                if (groves.Count >= MostGroves) break;
                if (groves.Exists(g => LayoutGeometry.Distance(g.position,p) < GroveSpacing)) continue;
                var at = p; at.y = Ground(p);
                groves.Add(new Pose(at,Quaternion.Euler(0,rng.Unit()*360,0)));
            }

            var solid = new GameObject("Bamboo");
            solid.transform.SetParent(Renderer.transform,false);
            foreach (var grove in groves)
            {
                int first = canes.Count, wanted = rng.Range(13,21);
                var clump = grove.position;
                for (int tries = 0; tries < 400 && canes.Count-first < wanted; tries++)
                {
                    // Some stand together, some alone, like the stalker's legs do.
                    bool alone = rng.Unit() < .5f;
                    if (rng.Unit() < .22f) clump = grove.position+Heading(rng.Unit()*360)*rng.Range(.5f,GroveRadius-1);
                    var p = alone ? grove.position+Heading(rng.Unit()*360)*(GroveRadius*Mathf.Sqrt(rng.Unit())) : clump+Heading(rng.Unit()*360)*rng.Range(.35f,1.3f);
                    int shape = rng.Range(0,shapes.Length);
                    float yaw = rng.Unit()*360, lean = rng.Range(0,2.6f), way = rng.Unit()*360, thick = rng.Range(.88f,1.12f);
                    if (!CaneClear(p,alone ? 1.1f : .34f)) continue;
                    p.y = Ground(p)-.12f;
                    var matrix = Matrix4x4.TRS(p,Quaternion.AngleAxis(lean,Heading(way))*Quaternion.Euler(0,yaw,0),new Vector3(thick,1,thick));
                    foreach (var part in shapes[shape]) Renderer.Add(p,matrix,part);
                    canes.Add(new Vector4(p.x,p.y,p.z,BambooKit.Heights[shape]));
                    var body = solid.AddComponent<CapsuleCollider>();
                    body.center = p+Vector3.up*2; body.height = 4; body.radius = BambooKit.BaseRadius;
                    Mix(shape); Mix(Mathf.RoundToInt(p.x*1000)); Mix(Mathf.RoundToInt(p.z*1000));
                }
            }
        }

        private bool GroveLevel(Vector3 p)
        {
            float low = Ground(p), high = low;
            for (int i = 0; i < 8; i++)
            {
                float y = Ground(p+Heading(i*45)*4.4f);
                low = Mathf.Min(low,y); high = Mathf.Max(high,y);
            }
            return high-low < 3;
        }
        private bool CaneClear(Vector3 p, float gap)
        {
            if (owner.Plan.InHole(p,.4f) || Sample(trail,p) < .7f || Sample(route,p) < .9f || Sample(water,p) < 1.5f || !HouseClear(p,Env.Fern,1,.5f)) return false;
            foreach (var tree in axes.Near(p,.5f)) if (LayoutGeometry.Distance(p,tree.Center) < tree.Radius+.5f) return false;
            foreach (var rock in solids.Near(p,.2f)) if (LayoutGeometry.Distance(p,rock.Center) < rock.Radius+.2f) return false;
            foreach (var cane in canes) if (LayoutGeometry.Distance(p,cane) < gap) return false;
            return true;
        }

        // Round leafy tops low enough to hide someone from an eye up in the canopy. Radius in w.
        public List<Vector4> LowCrowns()
        {
            var list = new List<Vector4>();
            foreach (var tree in trees)
            {
                if (tree.Id != Env.Palm && tree.Id != Env.Understory) continue;
                var model = kit[tree.Id];
                float bottom = model.CrownBase*tree.Scale, top = model.Height*tree.Scale;
                list.Add(new Vector4(tree.Axis.x,tree.Point.y+(bottom+top)*.5f,tree.Axis.z,Mathf.Min(model.Radius*tree.Scale*.8f,3.6f)));
            }
            return list;
        }

        private void ValidateBamboo(RainforestValidationResult result)
        {
            int blocking = 0; float room = float.MaxValue;
            foreach (var cane in canes)
                if (Sample(trail,cane) < .5f || Sample(route,cane) < .5f || (data.MaskAt(cane)&(LayoutMask.Water|LayoutMask.Start)) != 0) blocking++;
            foreach (var grove in groves)
            foreach (var tree in axes) room = Mathf.Min(room,LayoutGeometry.Distance(grove.position,tree.Center)-tree.Radius);
            result.Check("bamboo groves",groves.Count >= FewestGroves && canes.Count >= groves.Count*8 && blocking == 0,
                $"{groves.Count} groves, {canes.Count} canes, blocking a way={blocking}, nearest trunk={room:F1} m");
        }
#if UNITY_EDITOR
        public void PreviewBamboo(List<(string,Vector3,Vector3)> shots)
        {
            if (groves.Count == 0) return;
            var center = groves[0].position; var eye = center; float most = -1;
            for (int k = 0; k < 24; k++)
            {
                var p = center+Heading(k*15)*10; float open = 9;
                foreach (var tree in axes) open = Mathf.Min(open,LayoutGeometry.SegmentDistance(tree.Center,p,center,out _)-tree.Radius);
                foreach (var cane in canes) open = Mathf.Min(open,LayoutGeometry.Distance(cane,p)-.5f);
                if (open > most) { most = open; eye = p; }
            }
            shots.Add(("eye-bamboo",eye,(center-eye).normalized+Vector3.up*.32f));
        }
#endif
    }
}
