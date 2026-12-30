using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // A huge fallen trunk leans over the way to each house, high enough to walk under. The shelf mushrooms on it have
    // the color of that house, by day and faintly by night, so the trunks double as signposts.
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
        // Where the trunks cross the ways, and which house each way leads to.
        public IEnumerable<(Vector3 Point, string House)> Landmarks { get { foreach (var g in giants) yield return (g.Middle,data.HousePads[g.House].Label); } }

        private static Color HouseColor(string label)
        {
            switch (label.Split(' ')[0])
            {
                case "Red": return new Color(1,.12f,.08f);
                case "Green": return new Color(.2f,1,.25f);
                case "Blue": return new Color(.12f,.4f,1);
                case "Yellow": return new Color(1,.8f,.1f);
                case "Orange": return new Color(1,.42f,.05f);
                case "Purple": return new Color(.62f,.15f,1);
                case "Black": return new Color(.13f,.11f,.15f);
                default: return new Color(.9f,.92f,.88f);
            }
        }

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
                for (int k = 0; k < houses.Count; k++) if (LayoutGeometry.Distance(p,data.HousePads[k].Center) < 30 && WallDistance(k,p,out _) < 7) return false;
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

        private void Lay(Giant giant)
        {
            giants.Add(giant);
            var model = kit[Env.LogB]; var log = model.Solid; Vector3 way = giant.Way, up = Vector3.ProjectOnPlane(Vector3.up,way).normalized;
            var turn = model.LongX ? Quaternion.LookRotation(Vector3.Cross(way,up),up) : Quaternion.LookRotation(way,up);
            float along = GiantLength/(model.LongX ? log.size.x : log.size.z), thick = GiantRadius/log.extents.y;
            var size = model.LongX ? new Vector3(along,thick,thick) : new Vector3(thick,thick,along);
            var middle = (giant.Low+giant.High)*.5f;
            var matrix = Matrix4x4.TRS(middle,turn,size)*Matrix4x4.Translate(-log.center);
            foreach (var part in model.Parts)
            {
                if (part.Near > 0) continue;
                if (!bark.TryGetValue(part.Material,out var material))
                {
                    bark.Add(part.Material,material = owner.Own(new Material(part.Material)));
                    // Moss is measured from the middle of the trunk here, and lies along its whole back.
                    ForestWind.Mossy(material,s.Moss,.01f,100);
                }
                Renderer.Add(middle,matrix,new ForestRenderer.Part { Local = part.Local, Mesh = part.Mesh, Submesh = part.Submesh, Material = material, Near = 0, Far = s.TreeDistance, Shadow = 80 });
            }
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

        // Shelf mushrooms in the color of the house, on both sides of the trunk and mostly over the way.
        private void Signposts(Material glow)
        {
            if (giants.Count == 0) return;
            var rng = new LayoutRandom(data.Seed,127);
            var shelves = new[] { owner.Own(FloorKit.Shelf(0)), owner.Own(FloorKit.Shelf(1)) };
            foreach (var g in giants)
            {
                var color = HouseColor(data.HousePads[g.House].Label); var material = owner.Own(new Material(glow));
                material.SetColor("_BaseColor",Color.Lerp(color,Color.white,.12f)); Renderer.ShineAtNight(material,color*.6f);
                Vector3 way = g.Way, up = Vector3.ProjectOnPlane(Vector3.up,way).normalized, side = Vector3.Cross(way,up);
                float center = Vector3.Dot(new Vector3(g.Middle.x-g.Low.x,0,g.Middle.z-g.Low.z),new Vector3(way.x,0,way.z).normalized)/Mathf.Max(.1f,new Vector2(way.x,way.z).magnitude);
                for (int cluster = 0; cluster < 10; cluster++)
                {
                    float at = center+(cluster < 7 ? rng.Range(-2.8f,2.8f) : rng.Range(-5.5f,6)), tilt = rng.Range(-28f,30f); int face = cluster%2 == 0 ? 1 : -1, count = rng.Range(3,7);
                    for (int i = 0; i < count; i++)
                    {
                        float angle = tilt+rng.Range(-17f,17f), wide = rng.Range(.16f,.4f), there = Mathf.Clamp(at+rng.Range(-.65f,.65f),.6f,GiantLength-.6f); int shape = rng.Range(0,2);
                        var outward = Quaternion.AngleAxis(-angle*face,way)*(side*face);
                        var p = g.Low+way*there+outward*(GiantRadius*.86f);
                        var matrix = Matrix4x4.TRS(p,Quaternion.LookRotation(Vector3.ProjectOnPlane(outward,Vector3.up).normalized,Vector3.up)*Quaternion.Euler(rng.Range(-8f,8f),0,rng.Range(-9f,9f)),Vector3.one*wide);
                        Renderer.Add(p,matrix,new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = shelves[shape], Material = material, Far = s.PlantDistance, Shadow = 30 });
                    }
                }
            }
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
