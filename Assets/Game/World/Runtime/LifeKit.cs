using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // The shapes of flowers, butterflies, fish and birds, built when the map is.
    public static class LifeKit
    {
        // One animal, looking along +Z. ForestLife.shader moves the body parts by their number.
        internal sealed class Shape
        {
            public readonly List<Vector3> At = new List<Vector3>(), Normal = new List<Vector3>();
            public readonly List<Color> Tint = new List<Color>();
            public readonly List<float> Part = new List<float>();
            public readonly List<int> Triangles = new List<int>();
            private int Point(Vector3 at, Vector3 normal, Color tint, float part) { At.Add(at); Normal.Add(normal.normalized); Tint.Add(tint.linear); Part.Add(part); return At.Count-1; }
            public void Flat(float part, Color tint, params Vector3[] rim)
            {
                var normal = Vector3.Cross(rim[1]-rim[0],rim[rim.Length-1]-rim[0]); int first = At.Count;
                foreach (var p in rim) Point(p,normal,tint,part);
                for (int i = 1; i < rim.Length-1; i++) { Triangles.Add(first); Triangles.Add(first+i); Triangles.Add(first+i+1); }
            }
            // A band between two rims of the same length.
            public void Band(float part, Color inner, Color outer, Vector3[] a, Vector3[] b)
            {
                int first = At.Count; for (int i = 0; i < a.Length; i++) { Point(a[i],Vector3.up,inner,part); Point(b[i],Vector3.up,outer,part); }
                for (int i = 0; i < a.Length; i++)
                {
                    int p = first+2*i, q = first+2*((i+1)%a.Length);
                    Triangles.AddRange(new[] { p,p+1,q+1,p,q+1,q });
                }
            }
            // A round body from nose to tail. Rings: place along Z, height of the middle, half width, half height.
            public void Body(Vector4[] rings, int sides, Func<int,float,Color> tint, Func<float,float> part, Vector3 shift = default)
            {
                int first = At.Count;
                foreach (var _ in rings)
                {
                    int r = (At.Count-first)/sides; var ring = rings[r];
                    for (int i = 0; i < sides; i++)
                    {
                        float angle = i*2*Mathf.PI/sides, x = Mathf.Sin(angle), y = Mathf.Cos(angle);
                        float lean = r == 0 ? 1 : r == rings.Length-1 ? -1 : (rings[r+1].z-rings[r-1].z)/Mathf.Max(.01f,Mathf.Abs(rings[r-1].x-rings[r+1].x));
                        Point(shift+new Vector3(x*ring.z,ring.y+y*ring.w,ring.x),new Vector3(x,y,Mathf.Clamp(lean,-1.5f,1.5f)),tint(r,y),part(ring.x));
                    }
                }
                for (int r = 0; r < rings.Length-1; r++) for (int i = 0; i < sides; i++)
                {
                    int a = first+r*sides+i, b = first+r*sides+(i+1)%sides;
                    Triangles.AddRange(new[] { a,b,b+sides,a,b+sides,a+sides });
                }
            }
        }
        private static Color C(string hex) => ForestKit.Tint(hex);

        private static readonly (string Wing, string Rim)[] Wings = { ("2F8FE8","10203A"), ("F58A1F","2A1408"), ("F6E04A","5A4310"), ("F3F0E4","4A4A55") };
        internal static int ButterflyKinds => Wings.Length;
        // Wings about 25 cm across.
        internal static Shape Butterfly(int kind)
        {
            var shape = new Shape(); Color wing = C(Wings[kind].Wing), rim = C(Wings[kind].Rim);
            var fore = new[] { new Vector2(.03f,.1f),new Vector2(.4f,.62f),new Vector2(.86f,.72f),new Vector2(1,.45f),new Vector2(.72f,.06f),new Vector2(.03f,-.04f) };
            var hind = new[] { new Vector2(.03f,0),new Vector2(.6f,.02f),new Vector2(.74f,-.32f),new Vector2(.5f,-.7f),new Vector2(.24f,-.5f),new Vector2(.03f,-.2f) };
            foreach (int side in new[] { -1,1 }) foreach (var rough in new[] { fore,hind })
            {
                var middle = Vector2.zero; foreach (var p in rough) middle += p/rough.Length;
                var outer = Array.ConvertAll(rough,p => new Vector3(side*p.x,0,p.y)*.125f);
                var inner = Array.ConvertAll(rough,p => { var q = Vector2.Lerp(middle,p,.7f); return new Vector3(side*q.x,0,q.y)*.125f; });
                shape.Flat(1,wing,inner); shape.Band(1,rim,rim,inner,outer);
            }
            shape.Body(new[] { new Vector4(.055f,.004f,.002f,.002f),new Vector4(.035f,.004f,.009f,.009f),new Vector4(-.01f,.002f,.008f,.008f),new Vector4(-.055f,0,.002f,.002f) },5,(r,y) => rim,z => 0);
            return shape;
        }

        private static readonly (string Back, string Belly, string Fin)[] Scales = { ("E8631C","FFE2B0","F7A234"), ("2A7FA8","D6F0EA","3FC0C4"), ("E8C22A","FFF6C8","2B2B33"), ("C8362E","F4D9C4","8E1F26") };
        internal static int FishKinds => Scales.Length;
        internal static Shape Fish(int kind, float size)
        {
            var shape = new Shape(); Color back = C(Scales[kind].Back), belly = C(Scales[kind].Belly), fin = C(Scales[kind].Fin);
            float Tail(float z) => Mathf.Clamp01((.12f*size-z)/(.6f*size))*size;
            var rings = new[] { new Vector4(.5f,0,.01f,.015f),new Vector4(.42f,.005f,.06f,.08f),new Vector4(.22f,.01f,.095f,.15f),new Vector4(0,.005f,.085f,.145f),new Vector4(-.2f,0,.045f,.085f),new Vector4(-.34f,0,.016f,.035f) };
            for (int i = 0; i < rings.Length; i++) rings[i] *= size;
            shape.Body(rings,8,(r,y) => kind == 2 && (r == 2 || r == 4) ? fin : Color.Lerp(belly,back,Mathf.SmoothStep(0,1,y+.65f)),Tail);
            void Fin(params Vector3[] rim) { int first = shape.At.Count; shape.Flat(0,fin,Array.ConvertAll(rim,p => p*size)); for (int i = first; i < shape.At.Count; i++) shape.Part[i] = Tail(shape.At[i].z); }
            Fin(new Vector3(0,.02f,-.31f),new Vector3(0,.17f,-.56f),new Vector3(0,.02f,-.47f)); Fin(new Vector3(0,-.02f,-.31f),new Vector3(0,.02f,-.47f),new Vector3(0,-.17f,-.56f));
            Fin(new Vector3(0,.14f,.16f),new Vector3(0,.25f,-.02f),new Vector3(0,.12f,-.12f));
            foreach (int side in new[] { -1,1 })
            {
                Fin(new Vector3(side*.08f,-.04f,.2f),new Vector3(side*.21f,-.1f,.04f),new Vector3(side*.08f,-.05f,.08f));
                Eye(shape,new Vector3(side*.062f,.03f,.375f)*size,.022f*size);
            }
            return shape;
        }
        private static void Eye(Shape shape, Vector3 at, float size) =>
            shape.Body(new[] { new Vector4(size,0,size*.2f,size*.2f),new Vector4(size*.6f,0,size*.8f,size*.8f),new Vector4(-size*.6f,0,size*.8f,size*.8f),new Vector4(-size,0,size*.2f,size*.2f) },6,(r,y) => new Color(.02f,.02f,.03f),z => 0,at);

        private static readonly (string Body, string Wing, string Tip, string Tail)[] Feathers = { ("D9281E","F4B81E","1F5FC4","C2241C"), ("F2B01E","2E8FD6","1B4FA8","2470C0"), ("3FA63A","E0452A","1E6FB8","2F7F32") };
        internal static int BirdKinds => Feathers.Length;
        // A chubby macaw, about 45 cm from beak to rump and a long tail.
        internal static Shape Bird(int kind)
        {
            const float size = .78f;
            var shape = new Shape(); var f = Feathers[kind]; Color body = C(f.Body), wing = C(f.Wing), tip = C(f.Tip), tail = C(f.Tail), face = C("F4EBDD"), beak = C("2A2624");
            shape.Body(new[] { new Vector4(.51f,.05f,.03f,.03f)*size,new Vector4(.47f,.05f,.095f,.095f)*size,new Vector4(.38f,.05f,.125f,.13f)*size,new Vector4(.28f,.03f,.115f,.12f)*size,
                new Vector4(.14f,0,.15f,.155f)*size,new Vector4(-.04f,-.01f,.145f,.15f)*size,new Vector4(-.2f,0,.09f,.09f)*size,new Vector4(-.3f,.01f,.03f,.03f)*size },9,(r,y) => r == 1 && y < .5f ? face : r > 5 ? Color.Lerp(tail,tip,.5f) : Color.Lerp(body*.8f,Color.Lerp(body,wing,.18f),Mathf.SmoothStep(0,1,.5f-.6f*y)),z => 0);
            // The hooked beak.
            shape.Body(new[] { new Vector4(.48f,.045f,.05f,.06f)*size,new Vector4(.57f,.03f,.036f,.045f)*size,new Vector4(.62f,-.02f,.018f,.03f)*size,new Vector4(.615f,-.07f,.003f,.005f)*size },6,(r,y) => beak,z => 0);
            foreach (int side in new[] { -1,1 })
            {
                Eye(shape,new Vector3(side*.108f,.085f,.425f)*size,.021f*size);
                // Three bands of color from the shoulder to the tip.
                Vector3 W(float x, float z) => new Vector3(side*x,.05f,z)*size;
                shape.Flat(1,body,W(.1f,.18f),W(.3f,.2f),W(.3f,-.12f),W(.1f,-.1f)); shape.Flat(1,wing,W(.3f,.2f),W(.48f,.15f),W(.48f,-.15f),W(.3f,-.12f)); shape.Flat(1,tip,W(.48f,.15f),W(.76f,-.02f),W(.7f,-.14f),W(.48f,-.15f));
                shape.Flat(0,Color.Lerp(tail,tip,side > 0 ? .8f : 0),new Vector3(0,.03f,-.24f)*size,new Vector3(side*.07f,.02f,-.3f)*size,new Vector3(side*.05f,-.01f,-.72f)*size,new Vector3(0,0,-.84f)*size);
                shape.Flat(2,beak,new Vector3(side*.05f-.012f,-.08f,.0f)*size,new Vector3(side*.05f+.012f,-.08f,0)*size,new Vector3(side*.05f+.02f,-BirdSeat/size,.03f)*size,new Vector3(side*.05f-.02f,-BirdSeat/size,.03f)*size);
            }
            return shape;
        }
        // How high the middle of a sitting bird is above the ground.
        internal const float BirdSeat = .24f;

        // Texture columns: stem, leaf, heart, then the petals of the five kinds.
        internal const int FlowerKinds = 5;
        public static Texture2D FlowerColors()
        {
            var colors = new[] { ("2F4A1E","5E7F33"),("33551F","6FA03C"),("C98412","FFD23E"),("D9D2C0","FFFDF2"),("4B2FA0","9C7CF0"),("C73A12","FF8A2A"),("B01E6A","FF7FBE"),("D99A10","FFE45A") };
            const int rows = 16; var texture = new Texture2D(colors.Length,rows,TextureFormat.RGBA32,false) { name = "T_Flowers", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int x = 0; x < colors.Length; x++) for (int y = 0; y < rows; y++) texture.SetPixel(x,y,Color.Lerp(C(colors[x].Item1),C(colors[x].Item2),y/(rows-1f)));
            texture.Apply(); return texture;
        }
        // A bunch of flowers about .75 m tall: daisies, violet spires, orange cups, pink stars or yellow buttons.
        public static Mesh Flowers(int kind, int shape)
        {
            var rng = new LayoutRandom(1,(uint)(460+kind*10+shape));
            var points = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            float Column(int c) => (c+.5f)/8;
            int Dot(Vector3 p, int column, float row) { points.Add(p); uv.Add(new Vector2(Column(column),row)); return points.Count-1; }
            void Blade(Vector3 from, Vector3 mid, Vector3 end, Vector3 side, int column, float low = .05f, float high = 1)
            {
                int a = Dot(from,column,low), b = Dot(mid-side,column,(low+high)/2), c = Dot(mid+side,column,(low+high)/2), d = Dot(end,column,high);
                triangles.AddRange(new[] { a,b,c,b,d,c });
            }
            void Dome(Vector3 at, Quaternion turn, float radius, float height, int column)
            {
                const int sides = 7; int first = points.Count;
                for (int i = 0; i < sides; i++) Dot(at+turn*(Heading(i*360f/sides)*radius),column,.1f);
                for (int i = 0; i < sides; i++) Dot(at+turn*(Heading(i*360f/sides)*radius*.62f+Vector3.up*height*.75f),column,.7f);
                int tip = Dot(at+turn*Vector3.up*height,column,1);
                for (int i = 0; i < sides; i++) { int j = (i+1)%sides; triangles.AddRange(new[] { first+i,first+sides+i,first+sides+j,first+i,first+sides+j,first+j,first+sides+i,tip,first+sides+j }); }
            }
            int stems = kind == 1 ? 4 : 5+shape;
            for (int k = 0; k < stems; k++)
            {
                var root = k == 0 ? Vector3.zero : Heading(k*137.5f+rng.Range(-20f,20f))*rng.Range(.08f,.27f);
                float tall = (k == 0 ? .76f : rng.Range(.5f,.74f))*(kind == 1 ? 1.12f : 1), size = rng.Range(.85f,1.15f), yaw = rng.Unit()*360;
                var top = root*1.35f+Vector3.up*tall; var lean = Quaternion.FromToRotation(Vector3.up,(top-root).normalized+root*.9f); var turn = lean*Quaternion.Euler(rng.Range(-14f,14f),yaw,0);
                for (int i = 0; i < 2; i++) { var side = Heading(yaw+i*90)*.008f; int a = Dot(root-side,0,0), b = Dot(root+side,0,0), c = Dot(top-side,0,1), d = Dot(top+side,0,1); triangles.AddRange(new[] { a,c,d,a,d,b }); }
                for (int i = 0; i < 3; i++) { var way = Heading(yaw+i*120+40); var from = root+Vector3.up*(tall*(.08f+.14f*i)); Blade(from,from+way*.1f+Vector3.up*.09f,from+way*.22f+Vector3.up*.05f,Vector3.Cross(Vector3.up,way)*.026f,1); }
                int petal = 3+kind;
                if (kind == 1)
                {
                    // Small bells all the way up.
                    for (int r = 0; r < 10; r++) for (int i = 0; i < 5; i++)
                    {
                        float t = r/9f, wide = Mathf.Lerp(.07f,.024f,t)*size; var way = Heading(yaw+i*72+r*36); var from = Vector3.Lerp(root,top,.42f+.58f*t);
                        Blade(from,from+way*wide*.72f+Vector3.down*.008f,from+way*wide+Vector3.down*.05f,Vector3.Cross(Vector3.up,way)*wide*.45f,petal,.1f+.3f*t,.7f+.3f*t);
                    }
                    Blade(top+Vector3.down*.02f,top+Vector3.up*.02f,top+Vector3.up*.055f,Heading(yaw)*.012f,petal,.8f,1); Blade(top+Vector3.down*.02f,top+Vector3.up*.02f,top+Vector3.up*.055f,Heading(yaw+90)*.012f,petal,.8f,1);
                    continue;
                }
                if (kind == 4) { Dome(top,turn,.062f*size,.06f*size,petal); for (int i = 0; i < 2; i++) { var way = Heading(yaw+i*170); var from = Vector3.Lerp(root,top,.7f-.12f*i); var other = Vector3.Lerp(root,top,.86f-.1f*i)+way*.075f; Blade(from,Vector3.Lerp(from,other,.5f)+way*.012f,other+Vector3.up*.02f,Vector3.Cross(Vector3.up,way)*.007f,0,.4f,1); Dome(other,turn,.048f*size,.046f*size,petal); } continue; }
                int petals = kind == 0 ? 9 : kind == 2 ? 6 : 6; float reach = (kind == 0 ? .115f : kind == 2 ? .1f : .145f)*size;
                for (int i = 0; i < petals; i++)
                {
                    var way = Heading(i*360f/petals); var side = Vector3.Cross(Vector3.up,way);
                    Vector3 mid, end; float broad;
                    if (kind == 0) { mid = way*reach*.6f+Vector3.up*.012f; end = way*reach; broad = .024f; }
                    else if (kind == 2) { mid = way*reach*.75f+Vector3.up*.055f; end = way*reach*.85f+Vector3.up*.14f*size; broad = .056f; }
                    else { mid = way*reach*.52f+Vector3.up*.045f; end = way*reach+Vector3.up*.012f; broad = .036f; }
                    Blade(top,top+turn*mid,top+turn*end,turn*side*broad*size,petal);
                }
                Dome(top,turn,(kind == 0 ? .036f : .02f)*size,(kind == 0 ? .026f : .05f)*size,2);
            }
            var mesh = new Mesh { name = "Flowers "+kind+" "+shape };
            mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals();
            // Seen from above and below alike, petals are lit from above.
            var normals = mesh.normals; for (int i = 0; i < normals.Length; i++) { if (normals[i].y < 0) normals[i] = -normals[i]; normals[i] = (normals[i]+Vector3.up*.6f).normalized; }
            mesh.normals = normals; mesh.RecalculateBounds(); return mesh;
        }
        private static Vector3 Heading(float angle) => Quaternion.Euler(0,angle,0)*Vector3.forward;
    }
}
