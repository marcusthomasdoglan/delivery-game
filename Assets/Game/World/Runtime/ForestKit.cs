using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Indices into ForestKit.Slots.
    internal static class Env
    {
        public const int CanopyA = 0, CanopyB = 1, Palm = 2, Broadleaf = 3, BushA = 4, Fern = 5, Undergrowth = 6,
            RockLA = 7, RockLB = 8, RockS = 9, WaterPlant = 10, LogA = 11, VineA = 12, Fig = 13, Understory = 14,
            BushB = 15, BushC = 16, BushD = 17, Heliconia = 18, RockM = 19, LogB = 20, VineB = 21, Stump = 22, Roots = 23;
    }
    internal enum ForestKind { Tree, Plant, Cover, Boulder, Pebble, Deadwood, Vine, Root }

    // One source for the editor assets and the empty-slot runtime fallback.
    public static class ForestKit
    {
        internal static ForestKind Kind(int id)
        {
            switch (id)
            {
                case Env.CanopyA: case Env.CanopyB: case Env.Palm: case Env.Fig: case Env.Understory: return ForestKind.Tree;
                case Env.Fern: case Env.Undergrowth: return ForestKind.Cover;
                case Env.RockLA: case Env.RockLB: case Env.RockM: return ForestKind.Boulder;
                case Env.RockS: return ForestKind.Pebble;
                case Env.LogA: case Env.LogB: case Env.Stump: return ForestKind.Deadwood;
                case Env.VineA: case Env.VineB: return ForestKind.Vine;
                case Env.Roots: return ForestKind.Root;
                default: return ForestKind.Plant;
            }
        }
        // Non-tree props with a blocking collider.
        internal static bool Solid(int id) => Kind(id) == ForestKind.Boulder || Kind(id) == ForestKind.Deadwood;
        internal static bool Emergent(int id) => id == Env.CanopyA || id == Env.CanopyB || id == Env.Fig;

        // Closest original placeholder shape for each later slot.
        private static int Shape(int id)
        {
            switch (id)
            {
                case Env.Fig: return Env.CanopyB;
                case Env.Understory: return Env.CanopyA;
                case Env.BushB: case Env.BushC: case Env.BushD: return Env.BushA;
                case Env.Heliconia: return Env.Broadleaf;
                case Env.RockM: case Env.Stump: return Env.RockLB;
                case Env.LogB: return Env.LogA;
                case Env.VineB: return Env.VineA;
                case Env.Roots: return Env.Undergrowth;
                default: return id;
            }
        }

        public static readonly string[] Slots = {
            "PF_Env_CanopyTree_A", "PF_Env_CanopyTree_B", "PF_Env_Palm_A",
            "PF_Env_Broadleaf_A", "PF_Env_Bush_A", "PF_Env_Fern_A", "PF_Env_Undergrowth_A",
            "PF_Env_Rock_L_A", "PF_Env_Rock_L_B", "PF_Env_Rock_S_A",
            "PF_Env_WaterPlant_A", "PF_Env_FallenLog_A", "PF_Env_Vine_A",
            "PF_Env_Tree_Fig_A", "PF_Env_Tree_Understory_A", "PF_Env_Bush_B", "PF_Env_Bush_C", "PF_Env_Bush_D",
            "PF_Env_Plant_Heliconia_A", "PF_Env_Rock_M_A", "PF_Env_FallenLog_B", "PF_Env_Vine_B",
            "PF_Env_Stump_A", "PF_Env_RootCluster_A"
        };
        public static readonly string[] Layers = {
            "TL_RainforestLeafLitter", "TL_RainforestDirtPath", "TL_RainforestMud", "TL_RiverbankMud", "TL_Riverbed"
        };
        private static readonly string[] Colors = { "2B422A", "394C2D", "393C28", "2E432A", "4A463C" };
        public static Color Tint(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }
        public static TerrainLayer Layer(int index)
        {
            string name = Layers[index] + "Placeholder";
            // Seamless soil grain at three scales. Mipmaps keep the fine grit stable at a distance.
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var pixels = new Color32[size*size];
            var rng = new LayoutRandom(1,(uint)(820+index));
            Color c = Tint(Colors[index]);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = x/(float)size, v = y/(float)size;
                float Grain(float scale)
                {
                    float a = 60+index+u*scale, b = 65+v*scale;
                    return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(a,b),Mathf.PerlinNoise(a-scale,b),u),
                        Mathf.Lerp(Mathf.PerlinNoise(a,b-scale),Mathf.PerlinNoise(a-scale,b-scale),u),v)-.5f;
                }
                Color soil = c*(1+.42f*Grain(6)+.38f*Grain(31)+rng.Range(-.09f,.09f));
                soil.a = 1;
                pixels[y*size+x] = soil;
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return new TerrainLayer { name = name, diffuseTexture = texture, tileSize = Vector2.one*(5.3f+index*.7f), smoothness = .05f,
                smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly };
        }

        public static bool Legacy(GameObject prefab)
        {
            var filter = prefab.GetComponentInChildren<MeshFilter>(true);
            return filter && filter.sharedMesh && filter.sharedMesh.name == "RainforestRoundedPlaceholder";
        }

        // Merge all geometry of each tint before instancing. Keep the elevated
        // canopy separate so trail tests reserve only the roots at foot level.
        private sealed class Surface
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<int> T = new List<int>();
            public void Quad(int a,int b,int c,int d)
            {
                T.Add(a); T.Add(b); T.Add(c);
                T.Add(a); T.Add(c); T.Add(d);
            }
            public void Ring(Vector3 center, Vector3 axis, float radius, int sides, bool join,
                float aspect = 1, float warp = 0)
            {
                var u = Vector3.Cross(axis,Mathf.Abs(axis.normalized.z) > .95f ? Vector3.right : Vector3.forward).normalized;
                var v = Vector3.Cross(axis,u).normalized;
                int start = V.Count;
                for (int j=0; j<sides; j++)
                {
                    float a = j*2*Mathf.PI/sides;
                    float r = radius*(1+warp*Mathf.Sin(3*a+.4f));
                    V.Add(center+r*(u*Mathf.Cos(a)+v*(aspect*Mathf.Sin(a))));
                    int k = start+j, next = start+(j+1)%sides;
                    if (join) Quad(k-sides,next-sides,next,k);
                }
            }
            public void Stem(Vector3 a, Vector3 b, float r, float tip, int sides=5)
            {
                Ring(a,b-a,r,sides,false);
                Ring(b,b-a,tip,sides,true);
            }

            // A folded blade with a raised midrib, swept edges and a falling tip.
            public void Leaf(Vector3 origin, Vector3 reach, float width, float arch, int steps=4, bool ear=false)
            {
                var side = Vector3.Cross(Vector3.up,reach).normalized;
                for (int i=0; i<=steps; i++)
                {
                    float t = (float)i/steps;
                    float w = width*(.015f+Mathf.Sin(Mathf.PI*Mathf.Pow(t,ear ? .63f : 1)));
                    var mid = origin+reach*t+Vector3.up*(4*arch*t*(1-t));
                    var rim = mid-Vector3.up*w*.31f;
                    if (ear && i==1) rim -= reach*.32f;
                    int k = V.Count;
                    V.Add(rim-side*w); V.Add(mid); V.Add(rim+side*w);
                    if (i==0) continue;
                    Quad(k-3,k,k+1,k-2);
                    Quad(k-2,k+1,k+2,k-1);
                }
            }
            public void Feather(Vector3 origin, Vector3 forward, float length, float lift, int pairs)
            {
                var side = Vector3.Cross(Vector3.up,forward);
                Vector3 Spine(float t) => origin+length*(forward*t+Vector3.up*t*(lift-.83f*t));
                Leaf(origin,Spine(1)-origin,length*.045f,length*.2075f,pairs);
                for (int i=1; i<=pairs; i++)
                {
                    float t = i/(pairs+1f);
                    float w = length*(.06f+.14f*Mathf.Sin(t*Mathf.PI));
                    foreach (int sign in new[]{-1,1})
                    {
                        int k = V.Count;
                        var tip = Spine(t)+w*(side*sign+forward*.57f-Vector3.up*.73f);
                        V.Add(Spine(t-.45f/pairs));
                        V.Add(Spine(t+.45f/pairs));
                        V.Add(tip);
                        V.Add((Spine(t)+tip)*.5f+Vector3.up*w*.34f-forward*w*.23f);
                        if (sign>0) Quad(k,k+1,k+2,k+3);
                        else Quad(k+3,k+2,k+1,k);
                    }
                }
            }
        }

        public static GameObject Make(int id, Func<Mesh,Mesh> save, Func<string,Material> material)
        {
            var root = new GameObject(Slots[id]+"RichPlaceholder");
            var surfaces = new Dictionary<string,Surface>();
            Surface ColorPart(string hex)
            {
                if (!surfaces.TryGetValue(hex,out var part)) surfaces.Add(hex,part=new Surface());
                return part;
            }
            var up = Vector3.up;
            var zero = Vector3.zero;
            Vector3 Fan(int i) => Quaternion.Euler(0,i*137.508f,0)*Vector3.forward;
            Surface Green(int i) => ColorPart(i%2==0 ? "2A4636" : "38573B");
            var rng = new LayoutRandom(1,(uint)(200+id));
            id = Shape(id);
            if (id<3)
            {
                bool palm = id==2;
                float h = palm ? 11.5f : id==0 ? 18 : 19.5f;
                float r = palm ? .32f : .79f;
                var wood = ColorPart("493D30");
                int rings = palm ? 22 : 10;
                Vector3 Bend(float t) => up*(h*t)+Vector3.right*(t*t*(palm ? 1.35f : .83f))
                    +Vector3.forward*(.36f*Mathf.Sin(t*5)*t);
                for (int j=0; j<=rings; j++)
                {
                    float t = (float)j/rings;
                    float radius = r*(1-t*(palm ? .42f : .73f));
                    var p = Bend(t);
                    wood.Ring(j==0 ? -up*.65f : p,up,radius,9,j>0);
                    if (palm) wood.Ring(p+up*.065f,up,radius*1.15f,9,true);
                }
                if (palm)
                {
                    for (int i=0; i<12; i++)
                        Green(i).Feather(Bend(1),Fan(i),4.5f-i*.094f,.39f+i*.067f,12);
                }
                else
                {
                    for (int i=0; i<6; i++)
                    {
                        var dir = Fan(i);
                        wood.Stem(up*2.6f,dir*1.48f-up*.38f,.36f,.22f,7);
                        wood.Stem(up*.95f,dir*1.65f-up*.4f,.5f,.25f,7);
                    }
                    for (int i=0; i<10; i++)
                    {
                        float t = .53f+i*.05f;
                        var dir = Fan(i+id*3);
                        var joint = Bend(t)+dir*1.68f+up*1.47f;
                        var end = joint+dir*(1.56f-i*.16f)+up*1.84f;
                        var branch = ColorPart("392F26");
                        branch.Stem(Bend(t),joint,.36f,.25f,7);
                        branch.Stem(joint,end,.26f,.09f,7);
                        var pad = ColorPart(i%2==0 ? "172820" : "233B2C");
                        for (int j=0; j<=6; j++)
                        {
                            float a = Mathf.PI*j/6;
                            pad.Ring(end+up*(.65f-1.47f*Mathf.Cos(a)),up,
                                .02f+2.37f*Mathf.Sin(a),12,j>0,.91f,.13f);
                        }
                        for (int j=0; j<12; j++)
                            Green(j).Leaf(end+up*(j%3*.68f),Fan(j+i)*rng.Range(2.4f,3.15f)-up*.77f,.83f,1.1f);
                    }
                }
                var trunk = root.AddComponent<CapsuleCollider>();
                trunk.radius=r; trunk.height=h; trunk.center=up*(h*.5f);
            }
            else if (id==3 || id==4 || id==10)
            {
                var stem = ColorPart("233B2C");
                for (int i=0; i<(id==10 ? 16 : 8); i++)
                {
                    var dir = Fan(i);
                    float reach = id==10 ? .44f : .62f;
                    var basePoint = id==10 ? dir*rng.Range(.1f,.52f) : zero;
                    float height = rng.Range(.62f,1.34f)+(id==3 ? .23f : 0);
                    var knee = basePoint+up*height*.55f+dir*.12f;
                    var end = basePoint+up*height+dir*reach;
                    stem.Stem(basePoint-up*(id==10 ? 1.9f : .23f),knee,.038f,.026f);
                    stem.Stem(knee,end,.027f,.015f);
                    if (id==3)
                        Green(i).Leaf(end,dir*1.12f-up*.34f,.51f,.45f,8,true);
                    else if (id==4)
                        for (int j=0; j<5; j++)
                            Green(i+j).Leaf(Vector3.Lerp(knee,end,j*.25f),Fan(i+j)*.62f+up*.13f,.23f,.19f,3);
                    else
                    {
                        Green(i).Leaf(basePoint,dir*.49f+up*height,.072f,.38f,3);
                        Green(i).Leaf(knee,dir*.65f+up*.24f,i%4==0 ? .21f : .053f,.23f,3);
                    }
                }
            }
            else if (id==5)
            {
                for (int i=0; i<9; i++)
                    Green(i).Feather(zero,Fan(i),1.04f-i*.034f,.88f+i*.08f,6);
            }
            else if (id==6)
            {
                for (int i=0; i<36; i++)
                {
                    var p = Fan(i)*rng.Range(0f,.84f);
                    Green(i).Leaf(p-up*.14f,Fan(i*5)*.38f+up*rng.Range(.25f,.56f),.12f,.16f,2);
                }
            }
            else if (id<=9)
            {
                float size = id==9 ? .34f : id==7 ? 1.2f : 1;
                float height = id==9 ? .43f : id==7 ? 1.68f : 2.2f;
                for (int i=0; i<(id==9 ? 1 : 3); i++)
                {
                    var p = i==0 ? zero : Fan(i)*size*.89f;
                    float r = size*(i==0 ? 1 : .62f);
                    float h = height*(1-i*.28f);
                    var stone = ColorPart("454841");
                    stone.Ring(p-up*.48f,up,r*.78f,10,false,.82f,.13f);
                    stone.Ring(p+up*h*.23f,up,r,10,true,.82f,.13f);
                    p += Vector3.right*r*.17f;
                    stone.Ring(p+up*h*.73f,up,r*.92f,10,true,.82f,.13f);
                    var moss = ColorPart("384B30");
                    moss.Ring(p+up*h*.73f,up,r*.92f,10,false,.82f,.13f);
                    moss.Ring(p+up*h*.94f,up,r*.72f,10,true,.82f,.13f);
                    moss.Ring(p+up*h,up,0,10,true);
                }
                if (id!=9)
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.size = new Vector3(size*1.6f,height*.89f,size*1.33f);
                    box.center = up*box.size.y*.46f;
                }
            }
            else if (id==11)
            {
                var bark = ColorPart("45362B");
                var moss = ColorPart("38573B");
                for (int j=0; j<=8; j++)
                {
                    float z = (j-4)*.58f;
                    var p = new Vector3(.048f*z*z,.32f,z);
                    bark.Ring(p,Vector3.forward,.4f-j*.013f,10,j>0,1,.07f);
                    if (j==0 || j==8)
                        ColorPart("796044").Stem(p,p+Vector3.forward*Mathf.Sign(z)*.04f,.4f-j*.013f,0,10);
                    if (j>0 && j<8 && j!=5)
                        moss.Stem(p+up*(.29f-j*.01f)-Vector3.forward*.34f,
                            p+up*(.29f-j*.01f)+Vector3.forward*.34f,.21f,.14f,8);
                }
                bark.Stem(up*.4f,up*1.1f+Vector3.right*.47f,.18f,.09f);
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(.1f,.32f,0);
                box.size = new Vector3(.67f,.66f,4.57f);
            }
            else
            {
                for (int i=0; i<4; i++)
                {
                    var p = Vector3.right*(i-1.5f)*.19f;
                    for (int j=0; j<12-i*2; j++)
                    {
                        var next = p-up*.24f+Vector3.forward*(.067f*Mathf.Sin(j+i));
                        ColorPart("233B2C").Stem(p,next,.023f,.022f);
                        Green(i+j).Leaf(next,Fan(j)*.18f-up*.27f,.11f,.072f,3,true);
                        p = next;
                    }
                }
            }
            foreach (var entry in surfaces)
            {
                var part = new GameObject(entry.Key);
                part.transform.SetParent(root.transform,false);
                var mesh = new Mesh { name = root.name+"_"+entry.Key };
                mesh.SetVertices(entry.Value.V);
                mesh.SetTriangles(entry.Value.T,0);
                mesh.RecalculateNormals();
                part.AddComponent<MeshFilter>().sharedMesh = save(mesh);
                part.AddComponent<MeshRenderer>().sharedMaterial = material(entry.Key);
            }
            return root;
        }
    }
}
