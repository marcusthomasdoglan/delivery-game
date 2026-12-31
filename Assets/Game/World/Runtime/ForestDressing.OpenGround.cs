using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DeliveryGame.World
{
    // Finds grass with nothing knee-high nearby and grows a thicket there, so the forest has gaps but no fields.
    public sealed partial class ForestDressing
    {
        private const float KneeHigh = .5f, StandCell = 4;
        private Dictionary<Vector2Int,List<Vector3>> stands;
        private int standing;

        // Land away from tracks, water, houses, the map rim and the small clearing.
        private bool Plantable(Vector3 p, float room)
        {
            if ((data.MaskAt(p)&(LayoutMask.Water|LayoutMask.Boundary|LayoutMask.HousePad)) != 0 || Sample(trail,p) < room ||
                owner.Plan.InPool(p,.3f) || owner.Plan.InHole(p,.3f) ||
                Sample(water,p) < room || LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+room || Glade(p) < room) return false;
            for (int i = 0; i < houses.Count; i++)
                if (LayoutGeometry.Distance(p,data.HousePads[i].Center) < 26 && WallDistance(i,p,out _) < WallMargin+room) return false;
            return true;
        }
        private static Vector2Int StandAt(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x/StandCell),Mathf.FloorToInt(p.z/StandCell));
        private void Stand()
        {
            stands ??= new Dictionary<Vector2Int,List<Vector3>>();
            for (; standing < placements.Count; standing++)
            {
                var item = placements[standing];
                if (item.Hang || kit[item.Id].Height*item.Scale < KneeHigh) continue;
                var key = StandAt(item.Point);
                if (!stands.TryGetValue(key,out var list)) stands.Add(key,list = new List<Vector3>());
                list.Add(new Vector3(item.Point.x,Mathf.Max(item.Girth,.3f),item.Point.z));
            }
        }
        // Distance to the nearest knee-high plant, trunk, stone or log, up to two cells away. Several threads may ask at once
        // when nothing was planted since Stand.
        private float OpenAround(Vector3 p)
        {
            if (standing < placements.Count || stands == null) Stand();
            float best = 2*StandCell; var cell = StandAt(p);
            for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++)
                if (stands.TryGetValue(cell+new Vector2Int(x,z),out var list))
                    foreach (var other in list) best = Mathf.Min(best,LayoutGeometry.Distance(p,other)-other.y);
            return best;
        }
        private void FillOpenGround()
        {
            if (s.OpenGround <= 0) return;
            var rng = new LayoutRandom(data.Seed,120);
            int across = Mathf.FloorToInt(data.MapSize.x/2), deep = Mathf.FloorToInt(data.MapSize.y/2); var points = new Vector3[across*deep]; var room = new float[points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(i%across*2+1+rng.Range(-.9f,.9f),0,i/across*2+1+rng.Range(-.9f,.9f));
            // Gaps only ever get smaller, so whatever is not wide enough now can be left out for good.
            Stand(); Parallel.For(0,points.Length,i => room[i] = Plantable(points[i],.8f) ? OpenAround(points[i]) : 0);
            // The widest gaps first. Leaves some of the smaller ones, which keeps the floor irregular.
            for (float size = s.OpenGround*1.8f; size >= s.OpenGround*.99f; size -= s.OpenGround*.2f)
                for (int i = 0; i < points.Length; i++)
                    if (room[i] >= size && (room[i] = OpenAround(points[i])) >= size) Thicket(rng,points[i],rng.Range(1.2f,2.6f),4,9);
        }

        // Whether leaves or stones taller than this reach over the point.
        public bool Overgrown(Vector3 p, float height)
        {
            foreach (var item in placements)
                if (!item.Hang && kit[item.Id].CrownBase == float.MaxValue && kit[item.Id].Height*item.Scale > height &&
                    LayoutGeometry.Distance(p,item.Point) < kit[item.Id].Radius*item.Scale) return true;
            return false;
        }

        // Share of the plantable land that is far from any plant, and the most open spot.
        public (float Share, float Widest) OpenGroundReport(float radius)
        {
            int land = 0, open = 0; float widest = 0;
            for (float z = .5f; z < data.MapSize.y; z += 1) for (float x = .5f; x < data.MapSize.x; x += 1)
            {
                var p = new Vector3(x,0,z);
                if ((data.MaskAt(p)&(LayoutMask.Water|LayoutMask.Boundary|LayoutMask.HousePad)) != 0) continue;
                if (owner.Plan.InPool(p,1) || owner.Plan.InHole(p,1.5f) || Glade(p) < 7) continue;
                land++; float room = OpenAround(p); widest = Mathf.Max(widest,room);
                if (room >= radius) open++;
            }
            return (open/(float)Mathf.Max(1,land),widest);
        }
    }
}
