using System.Collections.Generic;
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
                Sample(water,p) < room || LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+room) return false;
            for (int i = 0; i < houses.Count; i++)
                if (LayoutGeometry.Distance(p,data.HousePads[i].Center) < 20 && WallDistance(i,p,out _) < WallMargin+room) return false;
            return true;
        }
        private static Vector2Int StandAt(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x/StandCell),Mathf.FloorToInt(p.z/StandCell));
        // Distance to the nearest knee-high plant, trunk, stone or log, up to two cells away.
        private float OpenAround(Vector3 p)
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
            // The widest gaps first. Leaves some of the smaller ones, which keeps the floor irregular.
            for (float size = s.OpenGround*1.8f; size >= s.OpenGround*.99f; size -= s.OpenGround*.2f)
                for (float z = 1; z < data.MapSize.y; z += 2) for (float x = 1; x < data.MapSize.x; x += 2)
                {
                    var p = new Vector3(x+rng.Range(-.9f,.9f),0,z+rng.Range(-.9f,.9f));
                    if (Plantable(p,.8f) && OpenAround(p) >= size) Thicket(rng,p,rng.Range(1.2f,2.6f),4,9);
                }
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
                land++; float room = OpenAround(p); widest = Mathf.Max(widest,room);
                if (room >= radius) open++;
            }
            return (open/(float)Mathf.Max(1,land),widest);
        }
    }
}
