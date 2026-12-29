using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Shared
{
    // Bamboo canes made in code. The groves in the forest and the legs of the bamboo stalker use the
    // same meshes and materials on purpose: standing still, one must pass for the other.
    public static class BambooKit
    {
        // Metres. The last ones are as long as the stalker's shins.
        public static readonly float[] Heights = { 10.5f, 12.5f, 14, 15, 15, 16.5f };
        public const float BaseRadius = .115f, TipRadius = .04f;

        // Skin and leaves of the forest on screen, graded for the time of day like everything around it.
        private static Material[] current;
        public static Material[] Current
        {
            get => current != null && current[0] != null ? current : current = Paint(Color.white);
            set => current = value;
        }

        // The skin of the stalker's legs: the greens of a cane on something that is alive.
        private static Material shell;
        public static Material Shell { get => shell != null ? shell : shell = PaintShell(Color.white); set => shell = value; }
        public static Material PaintShell(Color tint)
        {
            var m = Lit("StalkerShell", new Color(.80f, .88f, .72f) * tint, ShellSkin());
            m.SetFloat("_Smoothness", .3f); return m;
        }

        public static Material[] Paint(Color tint)
        {
            var skin = Lit("Bamboo", new Color(.80f, .88f, .72f) * tint, Skin());
            var leaf = Lit("BambooLeaf", new Color(.30f, .44f, .18f) * tint, null);
            leaf.SetFloat("_Cull", 0);
            return new[] { skin, leaf };
        }
        private static Material Lit(string name, Color color, Texture2D map)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, enableInstancing = true };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", map ? .22f : .08f);
            if (map) m.SetTexture("_BaseMap", map);
            return m;
        }

        // One cane segment from joint to joint: a pale waxy ring, darker just above it, streaks and moss blotches.
        private static Texture2D Skin()
        {
            const int w = 64, h = 128;
            var image = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "BambooSkin", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            Color young = new Color(.33f, .44f, .17f), old = new Color(.48f, .47f, .22f), wax = new Color(.66f, .68f, .50f),
                joint = new Color(.17f, .16f, .08f), moss = new Color(.16f, .25f, .09f);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h, a = u * 2 * Mathf.PI;
                float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                float streak = Mathf.PerlinNoise(cx * 7 + 20, cz * 7 + 20 + v * .6f);
                float patch = Mathf.PerlinNoise(cx * 1.3f + 5, cz * 1.3f + 9 + v * 2.2f);
                var c = Color.Lerp(young, old, Mathf.Clamp01(streak * .8f + patch * .5f - .25f));
                c = Color.Lerp(c, moss, Mathf.Clamp01((patch - .56f) * 4) * .7f);
                c = Color.Lerp(c, joint, Mathf.Exp(-v * 26) * .85f + Mathf.Exp(-(1 - v) * 60) * .8f);
                c = Color.Lerp(c, wax, Mathf.Exp(-Mathf.Pow((v - .93f) * 24, 2)) * .65f);
                pixels[y * w + x] = c;
            }
            image.SetPixels(pixels); image.Apply(true);
            return image;
        }

        // One plate of a leg. Across: the outer side at 0, the pale inner side at a half. Up: from the plate before to the lip.
        private static Texture2D ShellSkin()
        {
            const int w = 128, h = 128;
            var image = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "StalkerShell", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            Color young = new Color(.30f, .41f, .15f), old = new Color(.47f, .45f, .20f), pale = new Color(.60f, .56f, .36f),
                dark = new Color(.10f, .085f, .045f), lip = new Color(.62f, .60f, .38f), moss = new Color(.15f, .24f, .08f);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (float)h, a = x * 2 * Mathf.PI / w, cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                float fibre = Mathf.PerlinNoise(cx * 11 + 30, cz * 11 + 30 + v * .8f), patch = Mathf.PerlinNoise(cx * 1.6f + 5, cz * 1.6f + 9 + v * 2.4f);
                float spot = Mathf.PerlinNoise(cx * 5 + 40, cz * 5 + 60 + v * 9), torn = Mathf.PerlinNoise(cx * 6 + 70, cz * 6 + 80);
                var c = Color.Lerp(young, old, Mathf.Clamp01(fibre * .8f + patch * .5f - .25f));
                c = Color.Lerp(c, pale, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.2f, -.95f, cx)) * .6f);
                c = Color.Lerp(c, moss, Mathf.Clamp01((patch - .55f) * 4) * .7f);
                c = Color.Lerp(c, dark, Mathf.Clamp01((spot - .62f) * 7) * .75f);
                // Dark where the plate comes out from under the last one, in uneven tongues; a pale worn lip.
                c = Color.Lerp(c, dark, Mathf.Clamp01((.12f + torn * .3f - v) * 6) * .85f);
                c = Color.Lerp(c, lip, Mathf.Exp(-Mathf.Pow((v - .93f) * 26, 2)) * .7f);
                c = Color.Lerp(c, dark, Mathf.Clamp01((v - .955f) * 60) * .95f);
                pixels[y * w + x] = c;
            }
            image.SetPixels(pixels); image.Apply(true);
            return image;
        }

        // A long drooping leaf. The parts of a leg can hang upside down, so "up" is given.
        internal static void Leaf(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> leaf, Vector3 root, Vector3 reach, float width, Vector3 up)
        {
            var side = Vector3.Cross(up, reach).normalized * width; int k = v.Count;
            for (int j = 0; j <= 3; j++)
            {
                float t = j / 3f, w = j == 0 ? .15f : j == 3 ? .02f : j == 1 ? 1 : .72f;
                var mid = root + reach * t - up * (reach.magnitude * .38f * t * t);
                foreach (int s in new[] { -1, 1 }) { v.Add(mid + side * (w * s)); n.Add((up + side.normalized * (s * .4f)).normalized); uv.Add(new Vector2(s, t)); }
                if (j > 0) { int q = k + j * 2; leaf.AddRange(new[] { q - 2, q, q + 1, q - 2, q + 1, q - 1 }); }
            }
        }

        // A straight cane from the ground up along +Y. Submesh 0 is the cane, 1 the leafy side branches.
        public static Mesh Cane(float height, int seed, float radius = BaseRadius, float tip = TipRadius, float leavesFrom = .5f)
        {
            const int sides = 9;
            var random = new System.Random(seed * 7919 + 17);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            var cane = new List<int>(); var leaf = new List<int>();
            void Ring(float y, float r, float t, bool join)
            {
                int start = v.Count;
                for (int j = 0; j <= sides; j++)
                {
                    float a = j * 2 * Mathf.PI / sides; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    v.Add(o * r + Vector3.up * y); n.Add(o); uv.Add(new Vector2(j / (float)sides, t));
                    if (!join || j == 0) continue;
                    int k = start + j; cane.AddRange(new[] { k - sides - 2, k - 1, k, k - sides - 2, k, k - sides - 1 });
                }
            }
            var joints = new List<float> { 0 };
            for (float y = 0; y < height - .3f;)
            {
                // Short segments at the foot, long ones in the middle, short again at the tip.
                float part = y / height, step = Mathf.Lerp(.3f, .62f, Mathf.Sin(Mathf.PI * Mathf.Clamp01(part * .9f + .08f))) * R(.93f, 1.07f);
                float next = y + step > height - .3f ? height : y + step;
                float r0 = Mathf.Lerp(radius, tip, Mathf.Pow(part, 1.4f)), r1 = Mathf.Lerp(radius, tip, Mathf.Pow(next / height, 1.4f));
                Ring(y, r0 * 1.16f, 0, false); Ring(y + .035f, r0, .07f, true);
                Ring(next - .05f, r1, .9f, true); Ring(next, r1 * 1.16f, 1, true);
                y = next; joints.Add(y);
            }
            float turn = R(0, 360);
            foreach (float y in joints)
            {
                if (y < height * leavesFrom || y > height - .05f) continue;
                float high = (y / height - leavesFrom) / (1 - leavesFrom);
                int branches = high < .15f ? 1 : 2;
                for (int b = 0; b < branches; b++)
                {
                    turn += 137 + R(-20, 20);
                    var outward = Quaternion.Euler(0, turn, 0) * Vector3.forward;
                    var root = Vector3.up * y + outward * (radius * .4f);
                    var reach = (outward + Vector3.up * R(.35f, .8f)).normalized * R(.7f, 1.35f) * Mathf.Lerp(1.1f, .65f, high);
                    // The branch itself is a thin three-sided stalk.
                    int k = v.Count;
                    for (int e = 0; e < 2; e++) for (int j = 0; j < 3; j++)
                    {
                        var o = Quaternion.AngleAxis(j * 120, reach) * Vector3.Cross(reach, Vector3.up).normalized;
                        v.Add(root + reach * e + o * (e == 0 ? .014f : .006f)); n.Add(o); uv.Add(new Vector2(j / 3f, .4f));
                    }
                    for (int j = 0; j < 3; j++) cane.AddRange(new[] { k + j, k + 3 + j, k + (j + 1) % 3, k + (j + 1) % 3, k + 3 + j, k + 3 + (j + 1) % 3 });
                    int leaves = random.Next(5, 9);
                    for (int l = 0; l < leaves; l++)
                    {
                        float t = Mathf.Lerp(.3f, 1, l / (leaves - 1f));
                        var way = Quaternion.AngleAxis(l % 2 == 0 ? R(20, 65) : -R(20, 65), Vector3.up) * reach.normalized;
                        way.y *= .4f; Leaf(v, n, uv, leaf, root + reach * t, way.normalized * R(.3f, .52f), R(.026f, .042f), Vector3.up);
                    }
                }
            }
            var mesh = new Mesh { name = $"BambooCane_{height:0.0}_{seed}", subMeshCount = 2 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.SetTriangles(cane, 0); mesh.SetTriangles(leaf, 1); mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }
    }
}
