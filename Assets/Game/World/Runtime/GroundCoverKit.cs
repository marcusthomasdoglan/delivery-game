using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Light meshes and materials for the knee-high carpet. The editor saves them under
    // World/GroundCover. Empty settings slots build the same shapes at runtime.
    public static class GroundCoverKit
    {
        public const int Grass = 0, Fern = 1, Leafy = 2, Clover = 3, Litter = 4, Sorrel = 5;
        // Every kind comes in three tones. Greens share a set, fallen leaves and sorrel have their own.
        public const int Tones = 3;
        public static int MaterialSet(int kind) => kind == Litter ? 1 : kind == Sorrel ? 2 : 0;
        public static readonly string[] Meshes = {
            "GroundCover_Grass", "GroundCover_Fern", "GroundCover_Leafy", "GroundCover_Clover",
            "GroundCover_Litter", "GroundCover_Sorrel"
        };
        public static readonly string[] Materials = {
            "M_GroundCover_DeepMoss", "M_GroundCover_Jungle", "M_GroundCover_Leaf",
            "M_GroundCover_LitterRust", "M_GroundCover_LitterUmber", "M_GroundCover_LitterTan",
            "M_GroundCover_SorrelDeep", "M_GroundCover_SorrelTeal", "M_GroundCover_SorrelPale"
        };
        // Leaf tip colors. The shared gradient darkens each plant toward its roots.
        private static readonly string[] Tips = { "37613A", "437A3A", "56904A", "7A4A2A", "5E4330", "8A6A42", "356446", "447852", "5C8C52" };
        // Shade under the canopy is almost unlit. This fraction of the tip color stays
        // visible there, like light passing through the leaves.
        private const float Glow = .62f;
        // Cools and dims the carpet so it sits in the same moonlight as the trees.
        private static readonly Color Grade = new Color(.76f,.74f,.78f), GlowGrade = new Color(.32f,.27f,.33f);
        private const int Hues = 8;

        // URP derives the emission keyword from the direct emission flag whenever it
        // touches a material. Without the flag it silently strips the keyword.
        public static void EnableGlow(Material material)
        {
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
            material.EnableKeyword("_EMISSION");
        }

        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();
            private readonly float top;
            public Builder(float height) { top = height; }

            private int Point(Vector3 p, Vector3 normal, float t, int hue, float across = .4f)
            {
                vertices.Add(p);
                normals.Add(normal.normalized);
                uv.Add(new Vector2((hue%Hues+.5f+.44f*across)/Hues,Mathf.Clamp01(.55f*t+.45f*p.y/top)));
                return vertices.Count-1;
            }

            // An arching strip. Zero width stations collapse to a point. Side normals
            // spread apart so a flat strip is lit like a rounded, fleshy leaf.
            public void Blade(Vector3 root, Vector3 dir, float reach, float rise, float sag, float width,
                float[] stations, float[] widths, int hue)
            {
                var side = Vector3.Cross(Vector3.up,dir);
                int left = -1, right = -1;
                for (int i = 0; i < stations.Length; i++)
                {
                    float t = stations[i], w = width*widths[i];
                    var p = root+dir*(reach*t)+Vector3.up*(rise*t-sag*t*t);
                    var normal = Vector3.up*.85f+dir*.4f;
                    int a = Point(p-side*w,normal-side*.5f,t,hue,w > 0 ? -widths[i] : 0);
                    int b = w > 0 ? Point(p+side*w,normal+side*.5f,t,hue,widths[i]) : a;
                    if (i > 0)
                    {
                        if (left != right) Triangle(left,b,right);
                        if (a != b) Triangle(left,a,b);
                    }
                    left = a;
                    right = b;
                }
            }

            // One arching rib with three pairs of broad, overlapping leaflets.
            public void Frond(Vector3 root, Vector3 dir, float reach, float rise, float sag, int hue)
            {
                var side = Vector3.Cross(Vector3.up,dir);
                Vector3 Rib(float t) => root+dir*(reach*t)+Vector3.up*(rise*t-sag*t*t);
                var up = Vector3.up*.85f+dir*.4f;
                Triangle(Point(Rib(0)-side*.025f,up,0,hue),Point(Rib(.45f),up,.45f,hue),Point(Rib(0)+side*.025f,up,0,hue));
                for (int j = 0; j < 3; j++)
                {
                    float t = .34f+j*.27f, length = .25f-.05f*j;
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        var outward = side*sign;
                        int a = Point(Rib(t-.17f),up,t-.1f,hue,-.7f);
                        int b = Point(Rib(t+.16f),up,t+.1f,hue,.7f);
                        int tip = Point(Rib(t)+(outward+dir*(.45f+.45f*j))*length-Vector3.up*.05f,up+outward*.6f,t+.18f,hue,0);
                        int belly = Point(Rib(t)+outward*length*.62f-dir*.045f,up+outward*.4f,t,hue,-1);
                        if (sign > 0) { Triangle(a,b,tip); Triangle(a,tip,belly); }
                        else { Triangle(a,tip,b); Triangle(a,belly,tip); }
                    }
                }
            }
            // A dark, almost flat disc that hides the soil under open growth.
            public void Mat(int hue)
            {
                int middle = Point(Vector3.up*.02f,Vector3.up,0,hue), first = middle+1;
                for (int i = 0; i < 9; i++) Point(Quaternion.Euler(0,i*40,0)*Vector3.forward*.5f+Vector3.down*.02f,Vector3.up,0,hue);
                for (int i = 0; i < 9; i++) Triangle(middle,first+i,first+(i+1)%9);
            }
            // A dry leaf lying on others, folded along its rib and curled at the tip.
            public void Fallen(Vector3 middle, Vector3 dir, float length, float curl, float lean, int hue, float light)
            {
                var side = Vector3.Cross(Vector3.up,dir); float wide = length*.3f;
                Vector3 At(float along, float across) => middle+dir*(along*length)+side*(across*wide)+
                    Vector3.up*(curl*(4*along*along)+Mathf.Abs(across)*curl*.8f+across*lean*wide);
                Vector3 Facing(float across) => Vector3.up-side*(across*.7f+lean);
                int a = Point(At(-.5f,0),Vector3.up-dir*.4f,light,hue,0), l = Point(At(-.08f,-1),Facing(-1),light,hue,-1), r = Point(At(-.08f,1),Facing(1),light,hue,1);
                int rib = Point(At(.05f,0),Facing(0),light*.6f,hue,0), tip = Point(At(.5f,0),Vector3.up+dir*.4f,light,hue,0);
                Triangle(a,l,rib); Triangle(a,rib,r); Triangle(l,tip,rib); Triangle(rib,tip,r);
            }
            // A thin twig: two crossed slivers.
            public void Twig(Vector3 from, Vector3 to, float width, int hue)
            {
                var side = Vector3.Cross(Vector3.up,(to-from).normalized)*width; var up = Vector3.up*width;
                Triangle(Point(from-side,Vector3.up,.2f,hue),Point(to,Vector3.up,.5f,hue),Point(from+side,Vector3.up,.2f,hue));
                Triangle(Point(from-up,side,.2f,hue),Point(to,side,.5f,hue),Point(from+up,side,.2f,hue));
            }
            // A stalk with three round, notched leaflets that droop a little.
            public void Trefoil(Vector3 root, Vector3 head, float size, float turn, int hue)
            {
                var side = Vector3.Cross(Vector3.up,Quaternion.Euler(0,turn,0)*Vector3.forward)*.008f;
                Triangle(Point(root-side,Vector3.up,0,hue),Point(head,Vector3.up,.5f,hue),Point(root+side,Vector3.up,0,hue));
                for (int j = 0; j < 3; j++)
                {
                    var dir = Quaternion.Euler(0,turn+j*120,0)*Vector3.forward; var across = Vector3.Cross(Vector3.up,dir);
                    int Leaf(float along, float wide, float drop, float t) => Point(head+dir*(along*size)+across*(wide*size)-Vector3.up*(drop*size),
                        Vector3.up+dir*.25f+across*(wide*.8f),t,hue+j,wide*2);
                    int start = Leaf(0,0,0,.55f), l1 = Leaf(.42f,-.5f,.14f,.95f), l2 = Leaf(.88f,-.4f,.28f,1), notch = Leaf(.9f,0,.16f,.85f),
                        r2 = Leaf(.88f,.4f,.28f,1), r1 = Leaf(.42f,.5f,.14f,.95f);
                    Triangle(start,l1,l2); Triangle(start,l2,notch); Triangle(start,notch,r2); Triangle(start,r2,r1);
                }
            }
            private void Triangle(int a, int b, int c)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
            }
            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(triangles,0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // About half a meter in radius and 130 to 155 triangles. The scatter sets the final
        // height and width. Every clump has a closed mat of broad leaves that hides the soil,
        // with upright growth spread across it so neighbors merge into one mass.
        public static Mesh Shape(int kind)
        {
            var rng = new LayoutRandom(1,(uint)(300+kind));
            var root = Vector3.down*.06f;
            bool low = kind == Clover;
            var builder = new Builder(kind == Litter ? .1f : kind == Sorrel ? .34f : low ? .16f : .55f);
            float[] leaf = { 0,.3f,.65f,.9f,1 }, broad = { 0,.75f,1,.7f,0 };
            float[] blade = { 0,.4f,.75f,1 }, slim = { .6f,1,.72f,0 };
            Vector3 Fan(int i) => Quaternion.Euler(0,i*137.508f+rng.Range(-9f,9f),0)*Vector3.forward;
            // Evenly spread starting points inside a disc.
            Vector3 Spot(int i, int count, float radius) =>
                Quaternion.Euler(0,i*137.508f+70,0)*Vector3.forward*(radius*Mathf.Sqrt((i+.5f)/count));
            void Upright(int count, float radius, float width)
            {
                for (int i = 0; i < count; i++)
                    builder.Blade(root+Spot(i,count,radius),Fan(i),rng.Range(.1f,.2f),rng.Range(.62f,.74f),
                        rng.Range(.06f,.14f),width,blade,slim,i);
            }

            if (kind == Litter)
            {
                builder.Mat(1);
                for (int i = 0; i < 31; i++)
                    builder.Fallen(Spot(i,31,.47f)+Vector3.up*rng.Range(.02f,.05f),Fan(i*3+1),rng.Range(.1f,.17f),rng.Range(.005f,.035f),rng.Range(-.35f,.35f),rng.Range(0,Hues),rng.Range(.35f,1f));
                for (int i = 0; i < 4; i++)
                {
                    var from = Spot(i,4,.3f)+Vector3.up*.035f;
                    builder.Twig(from,from+Fan(i+5)*rng.Range(.2f,.34f)+Vector3.up*rng.Range(0f,.04f),.007f,1);
                }
                return builder.Build(Meshes[kind]);
            }
            if (kind == Sorrel)
            {
                builder.Mat(1);
                for (int i = 0; i < 11; i++)
                {
                    var at = Spot(i,11,.42f); float tall = rng.Range(.2f,.34f);
                    builder.Trefoil(at+Vector3.down*.02f,at*1.08f+Fan(i)*.04f+Vector3.up*tall,rng.Range(.085f,.13f),rng.Range(0f,120f),i);
                }
                return builder.Build(Meshes[kind]);
            }

            // Eight leaves, each wider than its 45 degree share of the circle.
            for (int i = 0; i < 8; i++)
            {
                var dir = Quaternion.Euler(0,i*45+rng.Range(-6f,6f),0)*Vector3.forward;
                float lift = (low ? .5f : 1)*rng.Range(.46f,.62f);
                builder.Blade(Vector3.down*(low ? .025f : .045f),dir,rng.Range(.47f,.51f),lift,lift*.78f,.165f,leaf,broad,i+3);
            }
            if (kind == Grass)
            {
                Upright(12,.32f,.062f);
                for (int i = 0; i < 8; i++)
                {
                    var dir = Fan(i);
                    builder.Blade(root+dir*.05f,dir,rng.Range(.4f,.47f),1.12f,rng.Range(.7f,.82f),.07f,blade,slim,i);
                }
            }
            else if (kind == Fern)
            {
                Upright(5,.3f,.075f);
                for (int i = 0; i < 6; i++)
                    builder.Frond(root,Quaternion.Euler(0,i*60+rng.Range(-10f,10f),0)*Vector3.forward,
                        rng.Range(.34f,.4f),rng.Range(1.25f,1.45f),rng.Range(.95f,1.1f),i);
            }
            else if (kind == Leafy)
            {
                Upright(4,.34f,.07f);
                for (int i = 0; i < 14; i++)
                {
                    var dir = Fan(i);
                    var start = root+Spot(i,14,.24f);
                    if (i < 7) builder.Blade(start,dir,.2f,rng.Range(.66f,.76f),.14f,.115f,leaf,broad,i);
                    else builder.Blade(start,dir,.29f,rng.Range(.8f,.95f),.52f,.13f,leaf,broad,i);
                }
            }
            else
                for (int i = 0; i < 15; i++)
                    builder.Blade(Spot(i,15,.36f)+Vector3.down*.02f,Fan(i),.19f,rng.Range(.26f,.36f),.2f,.105f,leaf,broad,i);
            return builder.Build(Meshes[kind]);
        }

        // Rows run from root to tip, columns give each leaf its own slight tint.
        private static Texture2D Gradient(string name, Color tip)
        {
            const int rows = 32;
            var texture = new Texture2D(Hues,rows,TextureFormat.RGBA32,false) {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            for (int x = 0; x < Hues; x++)
            {
                float tone = .82f+.18f*((x*5%Hues)/(Hues-1f)), warmth = x%3 == 0 ? .95f : x%3 == 1 ? .88f : 1;
                for (int y = 0; y < rows; y++)
                {
                    float shade = tone*Mathf.Lerp(.42f,1,LayoutGeometry.Smooth(y/(rows-1f)));
                    texture.SetPixel(x,y,new Color(tip.r*shade*warmth,tip.g*shade,tip.b*shade*warmth,1));
                }
            }
            texture.Apply();
            return texture;
        }

        public static Material Surface(int index, Func<Texture2D,Texture2D> save)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("URP Lit shader missing.");
            var material = new Material(shader) { name = Materials[index], enableInstancing = true, doubleSidedGI = true };
            var tip = ForestKit.Tint(Tips[index]);
            string id = Materials[index].Substring(2);
            material.SetTexture("_BaseMap",save(Gradient("T_"+id+"_Base",tip)));
            material.SetColor("_BaseColor",Grade);
            // The brightness lives in the texture, so the HDR color needs no color space conversion.
            material.SetTexture("_EmissionMap",save(Gradient("T_"+id+"_Glow",tip*Glow)));
            material.SetColor("_EmissionColor",GlowGrade);
            EnableGlow(material);
            material.SetFloat("_Smoothness",.04f);
            material.SetFloat("_Metallic",0);
            // Lit keeps the authored normal on back faces. These all point up, so both
            // sides of a leaf get the same light without duplicated triangles.
            material.SetFloat("_Cull",0);
            return material;
        }
    }
}
