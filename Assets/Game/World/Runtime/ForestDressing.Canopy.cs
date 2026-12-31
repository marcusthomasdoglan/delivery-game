using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // The roof of the dark forest: the crowns of its big trees grow into each other until no sky is left. Boughs of huge
    // leaves hang under a closed sheet of foliage, and that sheet also throws the shade that makes the place dark.
    public sealed partial class ForestDressing
    {
        private const float RoofHeight = 16.5f, RoofRim = .5f, RoofTile = 24, RoofCell = 3;
        private int boughs;

        // Above every trunk that carries it, and above the body of a bamboo stalker.
        private float Roof(float x, float z)
        {
            float sum = GroundAt(x,z);
            for (int i = 0; i < 8; i++) { var d = Heading(i*45)*(i%2 == 0 ? 7 : 13); sum += GroundAt(x+d.x,z+d.z); }
            return sum/9+RoofHeight+2.4f*(Mathf.PerlinNoise(x/13+7,z/13+3)-.5f)+1.4f*(Mathf.PerlinNoise(x/4.5f+31,z/4.5f+17)-.5f);
        }

        private void Canopy()
        {
            boughs = 0; if (owner.Plan.Zones.Count == 0) return;
            var leaves = new Material[3];
            for (int i = 0; i < leaves.Length; i++)
            {
                // Mean greens sampled from canopy trees A and B, with the same night grade.
                var tint = ForestKit.Tint(i == 0 ? "2F4E1B" : "2C4229") * s.NightTint;
                leaves[i] = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit"))
                    { name = "Canopy foliage", enableInstancing = true, doubleSidedGI = true });
                leaves[i].SetFloat("_Cull",0);
                leaves[i].SetFloat("_Smoothness",.04f);
                leaves[i].SetTexture("_BaseMap",Texture2D.whiteTexture);
                leaves[i].SetColor("_BaseColor",i == 2 ? tint*.48f : tint);
                leaves[i].SetColor("_EmissionColor",Color.black);
                ForestWind.Surface(leaves[i],0,1,i == 2 ? 0 : 2);
                if (s.Wind > 0) ForestWind.Sway(leaves[i],-3,1,.05f*s.Wind,.02f*s.Wind);
            }
            var shapes = new Mesh[3]; for (int i = 0; i < shapes.Length; i++) shapes[i] = owner.Own(Bough(i));
            var parts = new ForestRenderer.Part[shapes.Length*2];
            for (int i = 0; i < parts.Length; i++)
                parts[i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = shapes[i%shapes.Length], Material = leaves[i/shapes.Length], Far = s.TreeDistance, Shadow = 0 };
            var rng = new LayoutRandom(data.Seed,134);
            foreach (var zone in owner.Plan.Zones)
            {
                if (zone.Kind != Biome.Dark) continue;
                float reach = zone.Radius+34; Vector3 from = zone.Center-new Vector3(reach,0,reach);
                for (float z = 0; z < 2*reach; z += RoofTile) for (float x = 0; x < 2*reach; x += RoofTile) RoofPiece(from+new Vector3(x,0,z),leaves[2]);
                const float step = 2.6f;
                for (float z = 0; z < 2*reach; z += step) for (float x = 0; x < 2*reach; x += step)
                {
                    var p = from+new Vector3(x+rng.Range(-.8f,.8f),0,z+rng.Range(-.8f,.8f)); float deep = rng.Unit(), yaw = rng.Unit()*360, size = rng.Range(1.25f,2.3f), a = rng.Range(-16f,16f), b = rng.Range(-16f,16f); int pick = rng.Range(0,parts.Length);
                    if (p.x < 1 || p.z < 1 || p.x > data.MapSize.x-1 || p.z > data.MapSize.y-1) continue;
                    float weight = Zone(p); if (weight < .16f) continue;
                    // Beyond the rim of the sheet they form a round, loose edge that hides it from outside.
                    p.y = Roof(p.x,p.z)-.3f-deep*2.8f; if (weight < .7f) p.y += rng.Range(-3.6f,3f);
                    Renderer.Add(p,Matrix4x4.TRS(p,Quaternion.Euler(a,yaw,b),Vector3.one*size),parts[pick]); boughs++;
                }
            }
        }

        // One closed piece of the sheet. Pieces meet in the same corners, so there is no gap between them.
        private void RoofPiece(Vector3 corner, Material material)
        {
            int n = Mathf.RoundToInt(RoofTile/RoofCell)+1; var points = new Vector3[n*n]; var normals = new Vector3[n*n]; var uv = new Vector2[n*n]; var weights = new float[n*n]; var triangles = new List<int>();
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                int i = z*n+x; float wx = Mathf.Clamp(corner.x+x*RoofCell,0,data.MapSize.x), wz = Mathf.Clamp(corner.z+z*RoofCell,0,data.MapSize.y);
                points[i] = new Vector3(wx,Roof(wx,wz),wz); normals[i] = Vector3.down; uv[i] = new Vector2(.3f,.05f); weights[i] = Zone(points[i]);
            }
            for (int z = 0; z < n-1; z++) for (int x = 0; x < n-1; x++)
            {
                int i = z*n+x; if (Mathf.Max(Mathf.Max(weights[i],weights[i+1]),Mathf.Max(weights[i+n],weights[i+n+1])) < RoofRim) continue;
                triangles.AddRange(new[] { i,i+n,i+1,i+1,i+n,i+n+1 });
            }
            if (triangles.Count == 0) return;
            var middle = corner+new Vector3(RoofTile/2,0,RoofTile/2); middle.y = points[n*n/2].y; for (int i = 0; i < points.Length; i++) points[i] -= middle;
            var mesh = owner.Own(new Mesh { name = "Leaf roof", vertices = points, normals = normals, uv = uv }); mesh.SetTriangles(triangles,0); mesh.RecalculateBounds();
            Renderer.Add(middle,Matrix4x4.Translate(middle),new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Material = material, Far = s.TreeDistance+RoofTile, Shadow = 75 });
        }

        // A fan of long notched leaves that arch out from one twig and droop.
        private static Mesh Bough(int kind)
        {
            var rng = new LayoutRandom(1,(uint)(900+kind)); var points = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            const int Ribs = 5; int count = 9+kind;
            for (int leaf = 0; leaf < count; leaf++)
            {
                var way = Quaternion.Euler(0,leaf*137.5f+rng.Range(-14f,14f),0)*Vector3.forward; var side = Vector3.Cross(Vector3.up,way);
                float length = rng.Range(1.5f,2.5f), wide = length*rng.Range(.24f,.32f), droop = rng.Range(.5f,1.5f), lift = rng.Range(.1f,.5f), hue = (rng.Range(0,8)+.5f)/8, start = rng.Range(-.25f,.35f);
                Vector3 Spine(float t) => way*(length*t*(1-.12f*t))+Vector3.up*(start+lift*t-droop*t*t);
                int stem = points.Count; Point(Spine(0),0,0);
                for (int k = 0; k < Ribs; k++)
                {
                    // Every rib ends in a finger, with a notch before the next one.
                    float t = (k+.75f)/Ribs, half = wide*Mathf.Sin(Mathf.PI*Mathf.Lerp(.22f,.94f,(k+.4f)/Ribs)); var fold = Vector3.down*(half*.32f);
                    Point(Spine(t-.45f/Ribs),t*.7f,0); Point(Spine(t),t*.8f,0);
                    for (int sign = -1; sign <= 1; sign += 2) { Point(Spine(t-.3f/Ribs)+side*(sign*half*.62f)+fold*.6f,.35f+t*.3f,sign); Point(Spine(t+.35f/Ribs)+side*(sign*half)+fold,.55f+t*.4f,sign); }
                }
                int tip = points.Count; Point(Spine(1),1,0);
                for (int k = 0; k < Ribs; k++)
                {
                    int a = stem+1+k*6, before = k == 0 ? stem : a-5, after = k == Ribs-1 ? tip : a+6;
                    for (int j = 0; j < 2; j++) { int notch = a+2+j*2, finger = notch+1; triangles.AddRange(new[] { before,a,notch,a,a+1,notch,a+1,finger,notch,a+1,after,finger }); }
                }
                void Point(Vector3 p, float bright, int sign)
                {
                    points.Add(p); normals.Add((Vector3.down+way*.45f+side*(sign*.5f)).normalized); uv.Add(new Vector2(hue+sign*.05f,Mathf.Clamp(bright,.03f,.97f)));
                }
            }
            var mesh = new Mesh { name = "Bough "+kind }; mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateBounds(); return mesh;
        }

        private void ValidateCanopy(RainforestValidationResult result)
        {
            var rng = new LayoutRandom(data.Seed,135); int spots = 0; float low = float.MaxValue, high = 0;
            foreach (var zone in owner.Plan.Zones)
                for (int i = 0; i < 600 && zone.Kind == Biome.Dark; i++)
                {
                    var p = zone.Center+Heading(rng.Unit()*360)*(zone.Radius*Mathf.Sqrt(rng.Unit())); if (Zone(p) < .5f || (data.MaskAt(p)&LayoutMask.Boundary) != 0) continue;
                    float room = Roof(p.x,p.z)-GroundAt(p.x,p.z); low = Mathf.Min(low,room); high = Mathf.Max(high,room); spots++;
                }
            result.Check("leaf roof over the dark forest",spots > 0 && boughs > 3000 && low > 9 && high < 30,$"{boughs} boughs, {low:F1} to {high:F1} m above the ground");
        }
    }
}
