using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Moss cushions and mushrooms for the forest floor, built when the map is.
    public static class FloorKit
    {
        private static Mesh Build(string name, List<Vector3> points, List<Vector2> uv, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // A soft, lumpy mound about 1 m wide and .5 m high.
        public static Mesh Cushion(int shape)
        {
            const int around = 14, rings = 5;
            var rng = new LayoutRandom(1,(uint)(420+shape));
            float a = rng.Range(0f,6f), b = rng.Range(0f,6f), c = rng.Range(0f,6f);
            var points = new List<Vector3> { new Vector3(0,.42f,0) }; var uv = new List<Vector2> { new Vector2(.5f,1) }; var triangles = new List<int>();
            for (int r = 1; r <= rings; r++) for (int i = 0; i < around; i++)
            {
                float t = r/(float)rings, angle = i*2*Mathf.PI/around;
                float wide = .5f*t*(1+.13f*Mathf.Sin(angle*2+a)+.08f*Mathf.Sin(angle*3+b)), high = .42f*Mathf.Pow(Mathf.Max(0,1-t*t),.62f);
                high *= 1+.2f*Mathf.Sin(angle*3+c+t*3)*t;
                points.Add(new Vector3(Mathf.Cos(angle)*wide,r == rings ? -.08f : high,Mathf.Sin(angle)*wide)); uv.Add(new Vector2(i/(float)around,1-t));
            }
            for (int i = 0; i < around; i++)
            {
                int next = (i+1)%around;
                triangles.Add(0); triangles.Add(1+next); triangles.Add(1+i);
                for (int r = 0; r < rings-1; r++)
                {
                    int p = 1+r*around+i, q = 1+r*around+next, u = p+around, v = q+around;
                    triangles.Add(p); triangles.Add(q); triangles.Add(v); triangles.Add(p); triangles.Add(v); triangles.Add(u);
                }
            }
            return Build("Moss cushion "+shape,points,uv,triangles);
        }

        // A group of four to six mushrooms, the tallest about .3 m. Texture columns: stem, gills, then three caps.
        public static Mesh Mushrooms(int shape)
        {
            var rng = new LayoutRandom(1,(uint)(440+shape));
            var points = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            void Ring(Vector3 center, Quaternion tilt, float radius, float height, int sides, float column, float row)
            {
                for (int i = 0; i < sides; i++)
                {
                    float angle = i*2*Mathf.PI/sides;
                    points.Add(center+tilt*new Vector3(Mathf.Cos(angle)*radius,height,Mathf.Sin(angle)*radius)); uv.Add(new Vector2(column,row));
                }
            }
            void Join(int lower, int upper, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    int next = (i+1)%sides;
                    triangles.Add(lower+i); triangles.Add(upper+i); triangles.Add(upper+next);
                    triangles.Add(lower+i); triangles.Add(upper+next); triangles.Add(lower+next);
                }
            }
            int count = 4+shape%3;
            for (int k = 0; k < count; k++)
            {
                float size = k == 0 ? 1 : rng.Range(.38f,.78f), height = .28f*size, wide = .12f*size*rng.Range(.85f,1.25f), stem = .022f*size+.004f;
                var root = k == 0 ? Vector3.zero : Quaternion.Euler(0,k*137.5f+rng.Range(-25f,25f),0)*Vector3.forward*rng.Range(.09f,.24f);
                var tilt = Quaternion.Euler(rng.Range(-13f,13f),0,rng.Range(-13f,13f)); float cap = (2.5f+(shape+k)%3)/5;
                int first = points.Count;
                Ring(root,tilt,stem*1.35f,-.03f,5,.1f,.1f); Ring(root,tilt,stem,height*.78f,5,.1f,.9f); Join(first,first+5,5);
                int under = points.Count;
                // Gills face down, then the cap closes over them. Own points keep the rim crisp.
                Ring(root,tilt,stem,height*.8f,8,.3f,.1f); Ring(root,tilt,wide,height*.74f,8,.3f,.9f); Join(under+8,under,8);
                int rim = points.Count;
                Ring(root,tilt,wide,height*.74f,8,cap,.05f); Ring(root,tilt,wide*.82f,height*.9f,8,cap,.45f); Ring(root,tilt,wide*.42f,height*1.02f,8,cap,.85f);
                Join(rim,rim+8,8); Join(rim+8,rim+16,8);
                int tip = points.Count; points.Add(root+tilt*new Vector3(0,height*1.06f,0)); uv.Add(new Vector2(cap,1));
                for (int i = 0; i < 8; i++) { triangles.Add(rim+16+i); triangles.Add(tip); triangles.Add(rim+16+(i+1)%8); }
            }
            return Build("Mushrooms "+shape,points,uv,triangles);
        }

        // A shelf mushroom: half a disc, domed above and flat below, 1 m from the wood to the rim. Grows along +Z.
        public static Mesh Shelf(int shape)
        {
            const int around = 9; float[] reach = { .3f,.72f,1 }, high = { .3f,.2f,.02f };
            var rng = new LayoutRandom(1,(uint)(460+shape)); float wave = rng.Range(0f,6f);
            var points = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            Vector3 Rim(int i, float r, float y)
            {
                float angle = Mathf.PI*i/(around-1); r *= 1+.07f*Mathf.Sin(angle*4+wave);
                return new Vector3(Mathf.Cos(angle)*r,y,Mathf.Sin(angle)*r-.25f);
            }
            int top = 0; points.Add(new Vector3(0,.33f,-.25f)); uv.Add(new Vector2(.5f,1));
            for (int k = 0; k < 3; k++) for (int i = 0; i < around; i++) { points.Add(Rim(i,reach[k],high[k])); uv.Add(new Vector2(.5f,1-reach[k])); }
            for (int i = 0; i < around-1; i++)
            {
                triangles.Add(top); triangles.Add(2+i); triangles.Add(1+i);
                for (int k = 0; k < 2; k++)
                {
                    int a = 1+k*around+i, b = a+around;
                    triangles.Add(a); triangles.Add(a+1); triangles.Add(b+1); triangles.Add(a); triangles.Add(b+1); triangles.Add(b);
                }
            }
            // Own points below, so the rim stays crisp.
            int under = points.Count; points.Add(new Vector3(0,-.12f,-.25f)); uv.Add(new Vector2(.5f,.1f));
            for (int i = 0; i < around; i++) { points.Add(Rim(i,1,.02f)); uv.Add(new Vector2(.5f,0)); }
            for (int i = 0; i < around-1; i++) { triangles.Add(under); triangles.Add(under+1+i); triangles.Add(under+2+i); }
            return Build("Shelf mushroom "+shape,points,uv,triangles);
        }

        private static Material Surface(string name, Texture2D texture, float glow)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, enableInstancing = true };
            material.SetTexture("_BaseMap",texture); material.SetFloat("_Smoothness",.08f); material.SetFloat("_Metallic",0);
            material.SetTexture("_EmissionMap",texture); material.SetColor("_EmissionColor",new Color(glow,glow,glow)); GroundCoverKit.EnableGlow(material);
            return material;
        }
        private static Texture2D Columns(string name, params (string Low, string High)[] colors)
        {
            const int rows = 16;
            var texture = new Texture2D(colors.Length,rows,TextureFormat.RGBA32,false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < colors.Length; x++) for (int y = 0; y < rows; y++)
                texture.SetPixel(x,y,Color.Lerp(ForestKit.Tint(colors[x].Low),ForestKit.Tint(colors[x].High),y/(rows-1f)));
            texture.Apply(); return texture;
        }
        public static Material Moss(Func<Texture2D,Texture2D> save) => Surface("M_Moss",save(Columns("T_Moss",("2F3A18","6B7A32"))),.1f);
        // The gills and the edges of the caps shine; the stems hardly do.
        public static Material GlowCaps(Func<Texture2D,Texture2D> save)
        {
            var material = Caps(save); material.name = "M_MushroomsGlow";
            material.SetTexture("_EmissionMap",save(Columns("T_MushroomsGlow",("303030","505050"),("909090","FFFFFF"),("D0D0D0","484848"),("C0C0C0","505050"),("D8D8D8","404040"))));
            return material;
        }
        // Pale, so that it can take the color of a house. Lighter at the rim.
        public static Material Shelves(Func<Texture2D,Texture2D> save) => Surface("M_ShelfMushrooms",save(Columns("T_ShelfMushrooms",("FFFFFF","7C7C7C"))),.1f);
        public static Material Caps(Func<Texture2D,Texture2D> save) => Surface("M_Mushrooms",save(Columns("T_Mushrooms",
            ("8A7A5E","D8CBAE"),("6B5642","B8A283"),("D9B78A","8C4A2C"),("E4D3B0","A9743F"),("C8A08A","6E3A30"))),.12f);
    }
}
