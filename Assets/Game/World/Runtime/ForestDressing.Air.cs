using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // Places the low mist over the rivers, the fireflies and the sun rays. ForestAir.shader moves them.
    public sealed partial class ForestDressing
    {
        // Sheets of one kind, split over tiles so far ones can be skipped.
        private sealed class Sheets
        {
            private const float Size = 48;
            private sealed class Tile { public readonly List<Vector3> Middle = new List<Vector3>(); public readonly List<Vector4> Corner = new List<Vector4>(); public readonly List<Vector2> Half = new List<Vector2>(); public Bounds Bounds; }
            private readonly Dictionary<Vector2Int,Tile> tiles = new Dictionary<Vector2Int,Tile>();
            public int Count { get; private set; }
            public void Add(Vector3 middle, float own, float light, float wide, float tall, float reach)
            {
                var key = new Vector2Int(Mathf.FloorToInt(middle.x/Size),Mathf.FloorToInt(middle.z/Size));
                if (!tiles.TryGetValue(key,out var tile)) tiles.Add(key,tile = new Tile { Bounds = new Bounds(middle,Vector3.zero) });
                for (int i = 0; i < 4; i++)
                {
                    tile.Middle.Add(middle); tile.Half.Add(new Vector2(wide,tall));
                    tile.Corner.Add(new Vector4(i == 0 || i == 3 ? -1 : 1,i < 2 ? -1 : 1,own,light));
                }
                tile.Bounds.Encapsulate(new Bounds(middle,Vector3.one*(2*reach)));
                Count++;
            }
            public IEnumerable<Mesh> Meshes(string name)
            {
                foreach (var tile in tiles.Values)
                {
                    var triangles = new List<int>();
                    for (int i = 0; i < tile.Middle.Count; i += 4) triangles.AddRange(new[] { i,i+1,i+2,i,i+2,i+3 });
                    var mesh = new Mesh { name = name };
                    mesh.SetVertices(tile.Middle); mesh.SetUVs(0,tile.Corner); mesh.SetUVs(1,tile.Half); mesh.SetTriangles(triangles,0,false);
                    mesh.bounds = tile.Bounds;
                    yield return mesh;
                }
            }
        }
        private int mists, fireflies, rays;

        private void Atmosphere()
        {
            var shader = Resources.Load<Shader>("ForestAir");
            if (!shader) return;
            mists = Fill(shader,ForestRenderer.Air.Mist,Color.white,RiverMist());
            fireflies = Fill(shader,ForestRenderer.Air.Fireflies,new Color(.85f,1,.32f),Fireflies());
            rays = Fill(shader,ForestRenderer.Air.Rays,Color.white,SunRays());
        }
        private int Fill(Shader shader, ForestRenderer.Air kind, Color color, Sheets sheets)
        {
            var material = owner.Own(new Material(shader) { name = "Forest "+kind });
            material.SetFloat("_Kind",(int)kind); material.SetColor("_Color",color);
            foreach (var mesh in sheets.Meshes("Forest "+kind)) Renderer.AddAir(kind,owner.Own(mesh),material);
            return sheets.Count;
        }

        private Sheets RiverMist()
        {
            var sheets = new Sheets(); var rng = new LayoutRandom(data.Seed,123);
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline; float half = line.Width*.5f, left = 0;
                for (int i = 1; i < line.Points.Count; i++)
                {
                    Vector3 a = line.Points[i-1], b = line.Points[i]; float length = LayoutGeometry.Distance(a,b);
                    var side = Vector3.Cross(Vector3.up,(b-a).normalized);
                    for (; left < length; left += river.Main ? 1.5f : 3)
                    {
                        // Reaches a little over the banks, where it lies between the plants.
                        var p = Vector3.Lerp(a,b,left/Mathf.Max(.01f,length))+side*rng.Range(-half-3,half+3);
                        float own = rng.Unit(), light = rng.Range(.25f,.75f), wide = rng.Range(2.6f,6.2f), tall = rng.Range(.6f,1.35f);
                        if (p.x < 0 || p.z < 0 || p.x > data.MapSize.x || p.z > data.MapSize.y) continue;
                        p.y = Mathf.Max(river.WaterLevel,Ground(p))+tall*.55f;
                        sheets.Add(p,own,light,wide,tall,wide+3);
                    }
                    left -= length;
                }
            }
            return sheets;
        }

        // Small swarms by the water, over fallen leaves and at the fallen giants.
        private Sheets Fireflies()
        {
            var sheets = new Sheets(); var rng = new LayoutRandom(data.Seed,124);
            void Swarm(Vector3 center, int count, float reach)
            {
                for (int i = 0; i < count; i++)
                {
                    var p = center+Heading(rng.Unit()*360)*(reach*Mathf.Sqrt(rng.Unit())); float up = rng.Range(.5f,2.3f), own = rng.Unit(), light = rng.Range(.5f,1);
                    p.y = Mathf.Max(Ground(p),s.WaterLevel)+up;
                    sheets.Add(p,own,light,.12f,.12f,1.6f);
                }
            }
            for (int i = 0; i < 5000; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y); float shore = Sample(water,p); int count = rng.Range(5,13); float reach = rng.Range(2.5f,6);
                bool here = Zone(p) > .5f || shore > -2 && shore < 7 ? rng.Unit() < .75f : shore > 0 && Littered(p) && rng.Unit() < .3f;
                if (here) Swarm(p,count,reach);
            }
            Swarm(data.StartCenter,24,s.ClearingRadius+2);
            foreach (var giant in giants) Swarm(giant.Middle,12,4);
            return sheets;
        }

        // Two or three together where the trunks leave a gap.
        private Sheets SunRays()
        {
            var sheets = new Sheets(); var rng = new LayoutRandom(data.Seed,125);
            for (int i = 0; i < 6000 && sheets.Count < 1700; i++)
            {
                var p = new Vector3(rng.Unit()*data.MapSize.x,0,rng.Unit()*data.MapSize.y); int count = rng.Range(2,5);
                float room = 9; foreach (var neighbour in treeNeighbours.Near(p,9))
                {
                    var trunk = axes[neighbour.Index];
                    room = Mathf.Min(room,LayoutGeometry.Distance(p,trunk.Center)-trunk.Radius);
                }
                if (room < 2.6f || Sample(water,p) < -3 || Zone(p) > .1f || Weight(Biome.Swamp,p) > .1f) continue;
                for (int k = 0; k < count; k++)
                {
                    var q = p+Heading(rng.Unit()*360)*rng.Range(0,2.4f); float own = rng.Unit(), light = rng.Range(.45f,1), wide = rng.Range(.35f,1.25f), tall = rng.Range(15,24f);
                    q.y = Ground(q)-1.5f;
                    sheets.Add(q,own,light,wide,tall,tall+1);
                }
            }
            return sheets;
        }

        private void ValidateAtmosphere(RainforestValidationResult result) =>
            result.Check("mist, fireflies and sun rays",mists >= 100 && fireflies >= 300 && rays >= 200,$"{mists} wisps, {fireflies} fireflies, {rays} rays");
    }
}
