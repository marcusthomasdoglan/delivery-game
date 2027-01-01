using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // What the forest drops into its rivers: trees that fell in from the bank, drifting logs, dead snags and mossy rocks.
    // A winding lane down every river stays free of all of it, so that a boat always gets through. Trunks and debris may stand
    // anywhere else, also in the middle where the lane swings to one side.
    public sealed partial class ForestDressing
    {
        internal const string RiverDebris = "River debris";
        // LaneHalf: free water on either side of the lane. LaneBank: how close the lane comes to a bank.
        private const float LaneHalf = 3.4f, LaneBank = 4.8f, LaneSwing = 85;
        private enum Drift { FallenTree, Log, Snag, Rock }
        private readonly List<Vector3[]> lanes = new List<Vector3[]>();
        private readonly List<(Drift Kind, Vector3 A, Vector3 B, float Radius)> debris = new List<(Drift, Vector3, Vector3, float)>();
        // One point of the lane beside each point of the centerline.
        internal Vector3[] Lane(int river) => lanes[river];

        private void PlanLanes()
        {
            lanes.Clear(); var rng = new LayoutRandom(data.Seed,139);
            foreach (var river in data.Rivers)
            {
                var points = river.Centerline.Points; var lane = new Vector3[points.Count]; var along = new float[points.Count];
                for (int i = 1; i < lane.Length; i++) along[i] = along[i-1]+LayoutGeometry.Distance(points[i-1],points[i]);
                float start = rng.Unit()*2*Mathf.PI, slow = rng.Unit()*2*Mathf.PI;
                for (int i = 0; i < lane.Length; i++)
                {
                    // Straight down the middle at both ends and under bridges.
                    float free = Mathf.Min(along[i],along[lane.Length-1]-along[i])-35;
                    foreach (var c in data.Crossings) free = Mathf.Min(free,LayoutGeometry.Distance(points[i],c.Center)-c.Width/2-10);
                    float swing = Mathf.Sin(along[i]*2*Mathf.PI/LaneSwing+start+1.2f*Mathf.Sin(along[i]/61+slow));
                    float offset = swing*Mathf.Max(0,river.Centerline.HalfAt(i)-LaneBank)*.85f*LayoutGeometry.Smooth(free/30);
                    var way = points[Mathf.Min(lane.Length-1,i+1)]-points[Mathf.Max(0,i-1)]; way.y = 0;
                    lane[i] = points[i]+Vector3.Cross(Vector3.up,way.normalized)*(river.Main ? offset : 0);
                }
                lanes.Add(lane);
            }
        }
        private float LaneDistance(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var lane in lanes) for (int i = 1; i < lane.Length; i++) best = Mathf.Min(best,LayoutGeometry.SegmentDistance(p,lane[i-1],lane[i],out _));
            return best;
        }

        private void Debris()
        {
            debris.Clear(); var rng = new LayoutRandom(data.Seed,140);
            var dead = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "River snag", enableInstancing = true });
            dead.SetTexture("_BaseMap",Texture2D.whiteTexture); dead.SetColor("_BaseColor",ForestKit.Tint("6A5A48")*s.NightTint); dead.SetFloat("_Smoothness",.05f);
            ForestWind.Made(dead,ForestSkin.Wood); ForestWind.Mossy(dead,s.Moss,1.2f,2);
            var snags = new ForestRenderer.Part[3];
            for (int i = 0; i < snags.Length; i++) snags[i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = owner.Own(Snag(i)), Material = dead, Far = s.TreeDistance, Shadow = 60 };
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline; float left = rng.Range(5f,15f);
                for (int i = 1; i < line.Points.Count; i++)
                {
                    Vector3 a = line.Points[i-1], b = line.Points[i]; float length = LayoutGeometry.Distance(a,b); var along = b-a; along.y = 0; along.Normalize();
                    for (; left < length; left += s.DebrisSpacing*rng.Range(.55f,1.45f))
                    {
                        // A few tries for each, because the lane, a tree or a bridge may be in the way.
                        bool done = false; float pick = rng.Unit();
                        for (int k = 0; k < 8; k++)
                        {
                            float t = Mathf.Clamp01((left+rng.Range(-2f,2f))/Mathf.Max(.01f,length)), half = line.HalfAt(i,t); int sign = rng.Unit() < .5f ? -1 : 1; uint own = (uint)rng.Range(0,1<<30);
                            if (!done) done = Drop(new LayoutRandom(data.Seed,own),pick < .42f ? Drift.FallenTree : pick < .7f ? Drift.Log : pick < .87f ? Drift.Snag : Drift.Rock,
                                Vector3.Lerp(a,b,t),Vector3.Cross(Vector3.up,along)*sign,along,half,river.WaterLevel,snags);
                        }
                    }
                    left -= length;
                }
            }
        }

        private bool Drop(LayoutRandom rng, Drift kind, Vector3 middle, Vector3 side, Vector3 along, float half, float level, ForestRenderer.Part[] snags)
        {
            Vector3 low, high; float radius;
            if (kind == Drift.FallenTree)
            {
                // Its foot lies on the bank, its top in the water.
                radius = rng.Range(.3f,.46f); float size = rng.Range(6f,11f); var way = Quaternion.Euler(0,rng.Range(-48f,48f),0)*-side;
                high = middle+side*(half+rng.Range(1.2f,2.8f)); low = high+way*size;
                high.y = GroundAt(high.x,high.z)+radius*.6f; low.y = level-rng.Range(.25f,.6f);
                // Dips into the water at the shore rather than hanging high over it.
                if (high.y-level > 2.2f) return false;
            }
            else
            {
                var p = middle+side*(rng.Range(-.9f,.98f)*(half-.6f));
                if (kind == Drift.Log)
                {
                    radius = rng.Range(.28f,.42f); var way = Quaternion.Euler(0,rng.Range(-40f,40f),0)*along*(rng.Range(3.2f,6f)/2); float tip = rng.Range(-.14f,.14f);
                    low = p-way; high = p+way; low.y = level+.06f-tip; high.y = level+.06f+tip;
                }
                else if (kind == Drift.Snag)
                {
                    radius = .3f; var lean = Quaternion.AngleAxis(rng.Range(18f,52f),Heading(rng.Unit()*360))*Vector3.up;
                    low = p-lean*1.5f; high = p+lean*4.2f; low.y += level-p.y; high.y += level-p.y;
                }
                else
                {
                    // Only where it is shallow, so that it stands on the bed.
                    p = middle+side*(half-rng.Range(.8f,3.2f)); float bed = GroundAt(p.x,p.z); if (bed < level-1.3f) return false;
                    radius = rng.Range(.8f,1.15f); low = high = p; low.y = high.y = Mathf.Max(bed,level-.55f);
                }
            }
            if (!DebrisFits(kind,low,high,radius)) return false;
            var at = (low+high)/2; GameObject body;
            if (kind == Drift.Rock)
            {
                int id = rng.Unit() < .5f ? Env.RockLA : Env.RockLB; var model = kit[id]; float scale = radius/model.Foot; var turn = Quaternion.Euler(rng.Range(-8f,8f),rng.Unit()*360,rng.Range(-8f,8f));
                foreach (var part in model.Parts) Renderer.Add(at,Matrix4x4.TRS(at,turn,Vector3.one*scale),part);
                body = new GameObject(RiverDebris); body.transform.SetPositionAndRotation(at,turn); var box = body.AddComponent<BoxCollider>(); box.size = model.Solid.size*scale; box.center = model.Solid.center*scale;
            }
            else
            {
                var way = (high-low).normalized;
                if (kind == Drift.Snag)
                {
                    var p = low+way*1.5f; var part = snags[rng.Range(0,snags.Length)];
                    Renderer.Add(p,Matrix4x4.TRS(p,Quaternion.FromToRotation(Vector3.up,way)*Quaternion.Euler(0,rng.Unit()*360,0),Vector3.one),part);
                }
                else DrawLog(rng.Unit() < .6f ? Env.LogB : Env.LogA,low,high,radius);
                body = new GameObject(RiverDebris); body.transform.SetPositionAndRotation(at,Quaternion.LookRotation(way,Mathf.Abs(way.y) > .95f ? Vector3.forward : Vector3.up));
                var solid = body.AddComponent<CapsuleCollider>(); solid.direction = 2; solid.radius = radius*.93f; solid.height = Vector3.Distance(low,high);
            }
            body.transform.SetParent(Renderer.transform,true); debris.Add((kind,low,high,radius));
            Mix((int)kind); Mix(Mathf.RoundToInt(at.x*1000)); Mix(Mathf.RoundToInt(at.z*1000));
            return true;
        }

        private bool DebrisFits(Drift kind, Vector3 low, Vector3 high, float radius)
        {
            foreach (var other in debris) if (LayoutGeometry.Distance((other.A+other.B)/2,(low+high)/2) < 8) return false;
            for (int i = 0; i <= 8; i++)
            {
                var p = Vector3.Lerp(low,high,i/8f); float shore = Sample(water,p);
                if (owner.Plan.Edge(p) < s.BoundaryBand+10 || LayoutGeometry.Distance(p,data.PlayerSpawn.position) < 6 || LayoutGeometry.Distance(p,owner.Plan.Boat.position) < 18) return false;
                if (Sample(trail,p) < 1.5f || Sample(route,p) < 1.5f || LaneDistance(p) < LaneHalf+radius) return false;
                if (StandGap(p) < radius+.9f || kind == Drift.Snag && VineGap(p) < 2.4f) return false;
                if (kind != Drift.FallenTree && shore > -.3f || kind == Drift.FallenTree && i >= 4 && GroundAt(p.x,p.z) > p.y+radius) return false;
                foreach (var trunk in axes.Near(p,2)) if (LayoutGeometry.Distance(p,trunk.Center) < trunk.Radius+radius+.3f) return false;
                foreach (var stone in solids.Near(p,1)) if (LayoutGeometry.Distance(p,stone.Center) < stone.Radius+radius) return false;
                foreach (var trunk in riverTrunks) if (LayoutGeometry.Distance(p,trunk) < radius+2.4f) return false;
                foreach (var c in data.Crossings) if (LayoutGeometry.Distance(p,c.Center) < c.Length/2+4) return false;
            }
            // The top of a fallen tree has to reach the water.
            return kind != Drift.FallenTree || Sample(water,low) < -1.2f;
        }

        // A dead top of a tree with a few broken branches, upright around the water line.
        private static Mesh Snag(int kind)
        {
            var rng = new LayoutRandom(1,(uint)(960+kind)); var shape = new WoodShape(); float bow = rng.Range(-.35f,.35f);
            Vector3 Spine(float y) => new Vector3(bow*Mathf.Sin(y*.55f),y,.5f*bow*Mathf.Cos(y*.4f));
            shape.Tube(t => Spine(Mathf.Lerp(-1.6f,4.3f,t)),(t,angle) => Mathf.Lerp(.31f,.11f,t)*(1+.14f*Mathf.Cos(3*angle+kind)),9,9);
            int count = 4+kind%2; float turn = rng.Unit()*360;
            for (int i = 0; i < count; i++)
            {
                float from = rng.Range(.5f,3.6f), reach = rng.Range(.5f,1.7f), rise = rng.Range(.2f,1f); var root = Spine(from); var way = Heading(turn+i*137.5f);
                shape.Tube(t => root+way*(reach*t)+Vector3.up*(rise*t*t),(t,angle) => Mathf.Lerp(.1f,.03f,t),4,5);
            }
            return shape.Make("River snag "+kind);
        }

        // Bent tubes of wood in one mesh.
        private sealed class WoodShape
        {
            private readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>(); private readonly List<Vector2> uv = new List<Vector2>(); private readonly List<int> triangles = new List<int>();
            public void Tube(Func<float,Vector3> path, Func<float,float,float> width, int rings, int around)
            {
                int first = points.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float t = r/(float)rings; var at = path(t); var way = (path(Mathf.Min(1,t+.02f))-path(Mathf.Max(0,t-.02f))).normalized;
                    var x = Vector3.Cross(way,Mathf.Abs(way.y) > .9f ? Vector3.forward : Vector3.up).normalized; var z = Vector3.Cross(x,way);
                    for (int k = 0; k <= around; k++)
                    {
                        float angle = k%around*2*Mathf.PI/around; var away = x*Mathf.Cos(angle)+z*Mathf.Sin(angle);
                        points.Add(at+away*width(t,angle)); normals.Add(away); uv.Add(new Vector2(k/(float)around,t));
                        if (r == rings || k == around) continue;
                        int i = first+r*(around+1)+k, up = i+around+1; triangles.AddRange(new[] { i,up,i+1,i+1,up,up+1 });
                    }
                }
                // The broken end.
                int rim = first+rings*(around+1), tip = points.Count; points.Add(path(1)); normals.Add((path(1)-path(.97f)).normalized); uv.Add(Vector2.one);
                for (int k = 0; k < around; k++) triangles.AddRange(new[] { rim+k,tip,rim+k+1 });
            }
            // A plank with the grain along its longest side.
            public void Board(Vector3 middle, Vector3 half, Quaternion turn)
            {
                var size = new[] { half.x,half.y,half.z }; int along = size[0] >= size[1] && size[0] >= size[2] ? 0 : size[1] >= size[2] ? 1 : 2; float start = (Mathf.Abs(middle.x*3.7f+middle.z*5.3f)%1f)*.6f;
                for (int face = 0; face < 6; face++)
                {
                    int axis = face/2, u = (axis+1)%3, v = (axis+2)%3; var away = Vector3.zero; away[axis] = face%2 == 0 ? 1 : -1; int first = points.Count;
                    for (int c = 0; c < 4; c++)
                    {
                        var p = Vector3.zero; p[axis] = away[axis]*size[axis]; p[u] = (c == 1 || c == 2 ? 1 : -1)*size[u]; p[v] = (c > 1 ? 1 : -1)*size[v];
                        points.Add(middle+turn*p); normals.Add(turn*away);
                        int over = axis == along ? u : u == along ? v : u; uv.Add(new Vector2(start+(p[over]+size[over])*.9f,axis == along ? .02f : (p[along]/size[along]+1)*.5f));
                    }
                    if (face%2 == 0) triangles.AddRange(new[] { first,first+1,first+2,first,first+2,first+3 }); else triangles.AddRange(new[] { first,first+2,first+1,first,first+3,first+2 });
                }
            }
            public Mesh Make(string name)
            {
                var mesh = new Mesh { name = name }; mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateBounds(); mesh.RecalculateTangents(); return mesh;
            }
        }

        private void ValidateDebris(RainforestValidationResult result)
        {
            // Slides a hull with room to spare down the lane of the main river.
            Physics.SyncTransforms(); var lane = lanes[0]; var river = data.Rivers[0]; int hits = 0; string first = "clear"; float shallow = float.MaxValue;
            for (int i = 4; i < lane.Length-4; i++)
            {
                var ahead = lane[i+1]-lane[i-1]; var p = lane[i]; p.y = river.WaterLevel+.8f; if (owner.Plan.Edge(p) > 8) shallow = Mathf.Min(shallow,river.WaterLevel-GroundAt(p.x,p.z));
                foreach (var hit in Physics.OverlapBox(p,new Vector3(1.9f,.8f,3.8f),Quaternion.LookRotation(ahead),~0,QueryTriggerInteraction.Ignore))
                    if (!(hit is TerrainCollider) && hits++ == 0) first = $"{hit.name} at {p.x:F0},{p.z:F0}";
            }
            result.Check("a free lane for the boat",hits == 0 && shallow > .7f,$"{first}, shallowest {shallow:F1} m");
            float length = 0; foreach (var r in data.Rivers) length += LayoutGeometry.Length(r.Centerline);
            var kinds = new int[4]; foreach (var d in debris) kinds[(int)d.Kind]++;
            // The longest stretch of the main river without any.
            float gap = 0, run = 0; var points = river.Centerline.Points;
            for (int i = 1; i < points.Count; i++)
            {
                if (owner.Plan.Edge(points[i]) < s.BoundaryBand+12) { run = 0; continue; }
                bool near = false; foreach (var d in debris) near |= LayoutGeometry.SegmentDistance(points[i],d.A,d.B,out _) < river.Centerline.HalfAt(i)+4;
                run = near ? 0 : run+LayoutGeometry.Distance(points[i-1],points[i]); gap = Mathf.Max(gap,run);
            }
            result.Check("forest debris along the river",s.DebrisSpacing > 90 || debris.Count > length/s.DebrisSpacing*.5f && gap < 110,
                $"{debris.Count} on {length:F0} m: {kinds[0]} fallen trees, {kinds[1]} logs, {kinds[2]} snags, {kinds[3]} rocks; longest stretch without {gap:F0} m");
        }
    }
}
