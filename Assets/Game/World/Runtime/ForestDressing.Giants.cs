using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // A huge fallen trunk leans over the way to each house, high enough to walk under.
    public sealed partial class ForestDressing
    {
        private const float GiantRadius = 1, GiantLength = 16.5f, UnderRoom = 2.35f, GiantSpacing = 20;
        private sealed class Giant
        {
            public int House;
            public Vector3 Low, High, Middle; // Ends of the axis, and the point on the way that it crosses.
            public float Room;
            public Vector3 Way => (High-Low).normalized;
        }
        private readonly List<Giant> giants = new List<Giant>();
        private void Giants()
        {
            if (!s.FallenGiants) return;
            var rng = new LayoutRandom(data.Seed,126);
            for (int house = 0; house < data.HousePads.Count && house < data.VanRoutes.Count; house++)
            {
                var way = data.VanRoutes[house].Points; float walked = 0; bool found = false;
                for (int i = way.Count-2; i > 1 && !found && walked < 120; i--)
                {
                    walked += LayoutGeometry.Distance(way[i],way[i+1]);
                    if (walked < 14) continue;
                    var ahead = way[i-1]-way[i+1]; ahead.y = 0;
                    // Both ways round, a few angles each.
                    for (int k = 0; k < 12 && !found; k++)
                    {
                        float turn = (k%2 == 0 ? 90 : -90)+rng.Range(-30f,30f);
                        found = Fell(house,way[i],Quaternion.Euler(0,turn,0)*ahead.normalized,ahead.normalized,rng.Range(6.2f,8.6f));
                    }
                }
            }
        }

        // Tries to lay one trunk over the way, low end first, leaning on a tree beside its high end.
        private bool Fell(int house, Vector3 middle, Vector3 flat, Vector3 ahead, float behind)
        {
            foreach (var other in giants) if (LayoutGeometry.Distance(middle,other.Middle) < GiantSpacing) return false;
            var foot = middle-flat*behind; foot.y = Ground(foot)+GiantRadius*.5f;
            // High enough over the lower side of the way as well.
            float over = Mathf.Max(Ground(middle),Mathf.Max(Ground(middle+flat*1.4f),Ground(middle-flat*1.4f)))+UnderRoom+GiantRadius*1.08f+.6f;
            float rise = (over-foot.y)/behind;
            if (rise < .18f || rise > .6f) return false;
            var direction = (flat+Vector3.up*rise).normalized;
            var low = foot-direction*1.2f; var high = low+direction*GiantLength;
            var giant = new Giant { House = house, Low = low, High = high, Middle = middle };
            giant.Room = float.MaxValue;
            for (int i = 0; i <= 22; i++)
            {
                var p = Vector3.Lerp(low,high,i/22f); float room = p.y-GiantRadius*1.08f-Ground(p);
                if (p.x < 6 || p.z < 6 || p.x > data.MapSize.x-6 || p.z > data.MapSize.y-6 || (data.MaskAt(p)&(LayoutMask.Water|LayoutMask.Boundary)) != 0 || Sample(water,p) < 3) return false;
                bool walkway = Sample(route,p) < GiantRadius+.5f || Sample(trail,p) < GiantRadius+.5f;
                if (walkway) { giant.Room = Mathf.Min(giant.Room,room); if (room < UnderRoom-.15f) return false; }
                // The Bellringer is taller than any trunk could hang.
                if (LayoutGeometry.Distance(p,data.Tracks[0],out _) < 9 || LayoutGeometry.Distance(p,data.StartCenter) < s.StartRadius+4) return false;
                if (Glade(p) < GiantRadius || StandGap(p) < GiantRadius+1) return false;
                foreach (var c in data.Crossings) if (LayoutGeometry.Distance(p,c.Center) < c.Length*.5f+4) return false;
                foreach (var spawn in data.MonsterSpawns) if (room < 3 && LayoutGeometry.Distance(p,spawn.position) < s.MonsterClearRadius+GiantRadius) return false;
                foreach (var trunk in axes) if (LayoutGeometry.Distance(p,trunk.Center) < trunk.Radius+GiantRadius) return false;
            }
            var rest = Vector3.Lerp(low,high,.9f); rest.y = 0;
            foreach (int side in new[] { 1,-1 })
                foreach (int id in new[] { Env.CanopyB,Env.CanopyA })
                {
                    float scale = id == Env.CanopyA ? WalkUnder : 1, girth = scale*Mathf.Max(kit[id].Trunk.extents.x,kit[id].Trunk.extents.z);
                    var lean = Vector3.Cross(Vector3.up,flat)*side; var p = rest+lean*(girth*.8f+GiantRadius*.75f);
                    if (!TryPlace(new Placement { Id = id, Point = p, Scale = scale, Yaw = Mathf.Repeat(p.x*37+p.z*11,360) },DarkSpacing*.6f)) continue;
                    Lay(giant); return true;
                }
            return false;
        }

        // Stretches a log between two points.
        private void DrawLog(int id, Vector3 low, Vector3 high, float radius)
        {
            var model = kit[id]; var log = model.Solid; Vector3 way = (high-low).normalized, up = Vector3.ProjectOnPlane(Vector3.up,way).normalized;
            var turn = model.LongX ? Quaternion.LookRotation(Vector3.Cross(way,up),up) : Quaternion.LookRotation(way,up);
            float along = Vector3.Distance(low,high)/(model.LongX ? log.size.x : log.size.z), thick = radius/log.extents.y;
            var size = model.LongX ? new Vector3(along,thick,thick) : new Vector3(thick,thick,along);
            var middle = (low+high)*.5f;
            var matrix = Matrix4x4.TRS(middle,turn,size)*Matrix4x4.Translate(-log.center);
            foreach (var part in model.Parts)
            {
                if (part.Near > 0) continue;
                if (!bark.TryGetValue(part.Material,out var material))
                {
                    bark.Add(part.Material,material = owner.Own(new Material(part.Material)));
                    // Moss is measured from the middle of the trunk here, and lies along its whole back.
                    ForestWind.Made(material,ForestSkin.Wood); ForestWind.Mossy(material,s.Moss,.01f,100);
                }
                Renderer.Add(middle,matrix,new ForestRenderer.Part { Local = part.Local, Mesh = part.Mesh, Submesh = part.Submesh, Material = material, Near = 0, Far = s.TreeDistance, Shadow = 80 });
            }
        }
        private void Lay(Giant giant)
        {
            giants.Add(giant); DrawLog(Env.LogB,giant.Low,giant.High,GiantRadius);
            Vector3 way = giant.Way, up = Vector3.ProjectOnPlane(Vector3.up,way).normalized; var middle = (giant.Low+giant.High)*.5f;
            var body = new GameObject("Fallen giant"); body.transform.SetParent(Renderer.transform,false);
            body.transform.SetPositionAndRotation(middle,Quaternion.LookRotation(way,up));
            var solid = body.AddComponent<CapsuleCollider>(); solid.direction = 2; solid.radius = GiantRadius*.93f; solid.height = GiantLength;
            // Keep stones and logs away from the end that lies on the ground.
            for (float t = 0; t < 1; t += .06f)
            {
                var p = Vector3.Lerp(giant.Low,giant.High,t);
                if (p.y-GiantRadius-Ground(p) < 1) solids.Add(new Disc { Root = p, Center = p, Radius = GiantRadius });
            }
            Mix(giant.House); Mix(Mathf.RoundToInt(middle.x*1000)); Mix(Mathf.RoundToInt(middle.z*1000)); Mix(Mathf.RoundToInt(way.y*1000));
        }
        private readonly Dictionary<Material,Material> bark = new Dictionary<Material,Material>();

        // Trees come later and stay clear of the trunks, except the ones they lean on.
        private bool UnderGiant(Vector3 p, float girth)
        {
            foreach (var g in giants) if (LayoutGeometry.SegmentDistance(p,g.Low,g.High,out _) < GiantRadius+girth+.6f) return true;
            return false;
        }

        private void ValidateGiants(RainforestValidationResult result)
        {
            if (!s.FallenGiants) return;
            float least = float.MaxValue; var ways = new List<string>();
            foreach (var g in giants) { least = Mathf.Min(least,g.Room); ways.Add(data.HousePads[g.House].Label); }
            result.Check("fallen giants",giants.Count >= 3 && least >= 2.1f,$"{giants.Count} over the ways to {string.Join(", ",ways)}, head room {least:F1} m");
        }
    }
}
