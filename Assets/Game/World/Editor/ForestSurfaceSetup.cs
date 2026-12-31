using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    // Draws the hand-painted looking bark, rock and leaves that ForestWind.hlsl lays over the plant models: big clean shapes, few tones.
    public static class ForestSurfaceSetup
    {
        private const string Folder = "Assets/Game/World/Surfaces", Saved = "Assets/Game/World/Resources/ForestWind.mat";
        private const int Size = 1024;

        [MenuItem("Delivery Game/World/Set up plant surfaces")]
        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            Draw("Bark",Bark,5); Draw("Rock",Rock,0); Draw("Leaf",Leaf,2.5f);
            // Only after the last import: an import lets go of pictures loaded before it.
            var material = AssetDatabase.LoadAssetAtPath<Material>(Saved);
            foreach (string name in new[] { "Bark","Rock","Leaf" }) material.SetTexture("_"+name+"Map",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/T_Surface_"+name+".png"));
            EditorUtility.SetDirty(material); AssetDatabase.SaveAssets();
        }

        // Relief in red and green, paint tone in blue, height in alpha. Every surface repeats without a seam.
        private static void Draw(string name, Func<float,float,(float height, float tone, Vector2 lean)> surface, float relief)
        {
            var points = new (float height, float tone, Vector2 lean)[Size*Size];
            System.Threading.Tasks.Parallel.For(0,Size,y => { for (int x = 0; x < Size; x++) points[y*Size+x] = surface(x/(float)Size,y/(float)Size); });
            float H(int x, int y) => points[(y+Size)%Size*Size+(x+Size)%Size].height;
            var pixels = new Color[Size*Size];
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
            {
                var p = points[y*Size+x];
                pixels[y*Size+x] = new Color(.5f+p.lean.x-(H(x+2,y)-H(x-2,y))*relief,.5f+p.lean.y-(H(x,y+2)-H(x,y-2))*relief,Mathf.Clamp01(p.tone),Mathf.Clamp01(p.height));
            }
            var texture = new Texture2D(Size,Size,TextureFormat.RGBA32,false,true); texture.SetPixels(pixels);
            string path = Folder+"/T_Surface_"+name+".png"; File.WriteAllBytes(path,texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture); AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false; importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency = false; importer.anisoLevel = 8; importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat; importer.textureCompression = TextureImporterCompression.CompressedHQ; importer.SaveAndReimport();
        }

        // Long plates with rounded edges and wavy cracks between them, each plate its own tone, a few broad brush strokes.
        private static (float,float,Vector2) Bark(float u, float v)
        {
            float wave = .016f*Turn(v+u)+.006f*Turn(3*v-u);
            var big = Cells(u+wave,v,7,2,1); var small = Cells(u+wave*1.4f,v,15,5,2);
            float plate = Smooth(.02f,.34f,big.edge), split = Smooth(0,.2f,small.edge), stroke = Brush(u+wave,v,46,3,3);
            return (.12f+plate*(.6f+.14f*big.own+.1f*split+.05f*stroke),.5f+.34f*(big.own-.5f)+.14f*(small.own-.5f)+.3f*(stroke-.5f),Vector2.zero);
        }
        // Flat chiselled faces, each leaning its own way, with a light worn line where they meet.
        private static (float,float,Vector2) Rock(float u, float v)
        {
            float wave = .02f*Turn(2*v+u), rise = .02f*Turn(2*u-v);
            var big = Cells(u+wave,v+rise,3,3,4); var small = Cells(u+rise,v+wave,7,7,5);
            Vector2 Lean(float own) => new Vector2(own-.5f,Mathf.Repeat(own*7.3f,1)-.5f);
            float flat = Smooth(0,.06f,big.edge), stroke = Brush(u,v,14,9,6);
            return (.68f+.2f*(1-Smooth(.01f,.07f,big.edge)),.5f+.3f*(big.own-.5f)+.14f*(small.own-.5f)+.22f*(stroke-.5f),Lean(big.own)*(.34f*flat)+Lean(small.own)*(.12f*Smooth(0,.08f,small.edge)));
        }
        // Calm soft fields, each a little lighter or darker.
        private static (float,float,Vector2) Leaf(float u, float v)
        {
            var big = Cells(u,v,5,5,7); var small = Cells(u,v,11,11,8);
            return (.6f+.2f*Smooth(0,.6f,big.edge)+.1f*Smooth(0,.5f,small.edge),.42f+.34f*(big.own-.5f)*Smooth(0,.12f,big.edge)+.16f*(small.own-.5f)*Smooth(0,.12f,small.edge),Vector2.zero);
        }

        private static float Turn(float x) => Mathf.Sin(2*Mathf.PI*x);
        private static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x-a)/(b-a)); return x*x*(3-2*x); }
        private static float Random(int x, int y, int seed)
        {
            uint n = (uint)(x*374761393+y*668265263+seed*974711); n = (n^(n>>13))*1274126177u; n ^= n>>16; return (n&0xffff)/65535f;
        }
        private static int Wrap(int i, int count) => (i%count+count)%count;
        private static float Brush(float u, float v, int across, int along, int seed)
        {
            float x = u*across, y = v*along; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float a = Smooth(0,1,x-i), b = Smooth(0,1,y-j);
            float At(int p, int q) => Random(Wrap(i+p,across),Wrap(j+q,along),seed);
            return Mathf.Lerp(Mathf.Lerp(At(0,0),At(1,0),a),Mathf.Lerp(At(0,1),At(1,1),a),b);
        }
        // Distance to the border with the next cell, the cell's own number, and the place in the cell.
        private static (float edge, float own, float x, float y) Cells(float u, float v, int across, int along, int seed)
        {
            float x = u*across, y = v*along, near = 9, next = 9, own = 0, px = 0, py = 0; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            for (int a = -2; a <= 2; a++) for (int b = -2; b <= 2; b++)
            {
                int p = Wrap(i+a,across), q = Wrap(j+b,along);
                float dx = i+a+.5f+.75f*(Random(p,q,seed)-.5f)-x, dy = j+b+.5f+.75f*(Random(p,q,seed+50)-.5f)-y, d = Mathf.Sqrt(dx*dx+dy*dy);
                if (d < near) { next = near; near = d; own = Random(p,q,seed+99); px = -dx; py = -dy; } else if (d < next) next = d;
            }
            return (next-near,own,px,py);
        }
    }
}
