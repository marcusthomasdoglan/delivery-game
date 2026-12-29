using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The parts of the bamboo stalker's legs, made in code. A spider's leg that passes for bamboo: overlapping
    // plates where a cane has joints, the same greens, but swollen, bristly and clawed when you look closer.
    // Every part starts at the origin at the body's end and runs along +Y; +X is the outer side of the leg.
    internal static class StalkerLimbs
    {
        public const int Shell = 0, Leaves = 1, Dark = 2;

        // Brown fur like that of the jaws, for the roots and joints of the legs.
        private static Material fur;
        public static Material Fur
        {
            get
            {
                if (fur != null) return fur;
                const int w = 128, h = 128; var image = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "StalkerFur", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
                Color root = new Color(.075f, .05f, .032f), hair = new Color(.25f, .155f, .09f), light = new Color(.40f, .27f, .165f); var pixels = new Color[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    float v = y / (float)h, a = x * 2 * Mathf.PI / w, cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                    float strand = Mathf.PerlinNoise(cx * 19 + 40, cz * 19 + 40 + v * 2.2f), tuft = Mathf.PerlinNoise(cx * 5 + 12, cz * 5 + 31 + v * 4), tip = Mathf.PerlinNoise(cx * 27 + 90, cz * 27 + 70 + v * 5);
                    var c = Color.Lerp(root, hair, Mathf.Clamp01(strand * 1.5f - .25f + (tuft - .5f) * .7f)); pixels[y * w + x] = Color.Lerp(c, light, Mathf.Clamp01((tip - .58f) * 4) * .55f);
                }
                image.SetPixels(pixels); image.Apply(true);
                fur = new Material(BambooKit.Shell) { name = "StalkerFur" }; fur.SetTexture("_BaseMap", image); fur.SetColor("_BaseColor", Color.white); fur.SetFloat("_Smoothness", .1f); return fur;
            }
        }

        private sealed class Draft
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int>[] T = { new List<int>(), new List<int>(), new List<int>() };
            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name, subMeshCount = 3 };
                mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetUVs(0, U);
                for (int i = 0; i < 3; i++) mesh.SetTriangles(T[i], i);
                mesh.RecalculateBounds(); return mesh;
            }
        }

        // thick: radius at the start, a third of the way along, and at the end.
        public static Mesh Limb(string name, float length, Vector3 thick, float bow, float plate, int seed, float bristles, float leavesUntil, float darkFrom = 2, float darkUntil = 0)
        {
            const int sides = 12;
            var d = new Draft(); var random = new System.Random(seed * 6113 + 5);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            float Radius(float t) => t < .33f ? Mathf.Lerp(thick.x, thick.y, Mathf.SmoothStep(0, 1, t / .33f)) : Mathf.Lerp(thick.y, thick.z, Mathf.SmoothStep(0, 1, (t - .33f) / .67f));
            Vector3 Middle(float t) => new Vector3(bow * Mathf.Sin(Mathf.PI * t), length * t, 0);
            // One plate: tucked under the one before, swelling, flaring at its lip.
            float[] at = { 0, .05f, .2f, .5f, .8f, .92f, .97f, 1 }, wide = { .8f, .92f, 1, .97f, 1, 1.13f, 1.12f, .84f };
            int plates = Mathf.Max(1, Mathf.RoundToInt(length / plate)); var lips = new List<float>();
            var cuts = new float[plates + 1]; for (int i = 1; i < plates; i++) cuts[i] = (i + R(-.13f, .13f)) / plates; cuts[plates] = 1;
            for (int p = 0; p < plates; p++)
            {
                lips.Add(Mathf.Lerp(cuts[p], cuts[p + 1], .94f)); int skin = cuts[p] + .01f > darkFrom || cuts[p] + .01f < darkUntil ? Dark : Shell;
                for (int i = 0; i < at.Length; i++)
                {
                    float t = Mathf.Lerp(cuts[p], cuts[p + 1], at[i]), r = Radius(t) * wide[i];
                    int a = Mathf.Max(0, i - 1), b = Mathf.Min(at.Length - 1, i + 1);
                    float slope = Radius(t) * (wide[b] - wide[a]) / Mathf.Max(.01f, (at[b] - at[a]) * (cuts[p + 1] - cuts[p]) * length);
                    var center = Middle(t); int start = d.V.Count;
                    for (int j = 0; j <= sides; j++)
                    {
                        float angle = j * 2 * Mathf.PI / sides; var o = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                        // A keel along the outer side, a little flat on the inner one.
                        d.V.Add(center + o * (r * (1 + .1f * Mathf.Cos(angle) + .05f * Mathf.Cos(3 * angle))));
                        d.N.Add((o - Vector3.up * Mathf.Clamp(slope, -1.5f, 1.5f)).normalized); d.U.Add(new Vector2(j / (float)sides, at[i]));
                        if (i == 0 || j == 0) continue;
                        int k = start + j; d.T[skin].AddRange(new[] { k - sides - 2, k - 1, k, k - sides - 2, k, k - sides - 1 });
                    }
                }
            }
            // Bristles: long pairs at the lips of the plates, short ones in between, all leaning towards the foot.
            int count = Mathf.RoundToInt(length * bristles);
            for (int i = 0; i < count; i++)
            {
                bool big = i % 7 == 0; float t = big ? lips[random.Next(lips.Count)] : R(.02f, .98f), angle = big ? R(-75, 75) : R(0, 360);
                var o = Quaternion.Euler(0, -angle, 0) * Vector3.right; float r = Radius(t);
                Spike(d, Middle(t) + o * (r * .85f), (o + Vector3.up * (big ? R(.9f, 1.7f) : R(1, 2.8f))).normalized * (big ? R(.2f, .38f) : R(.08f, .2f)), big ? .013f : .006f);
            }
            // The hairy root of the leg, thinning out over the first green plate.
            float hairy = darkFrom <= 0 ? 1 : darkUntil > 0 ? darkUntil + .1f : 0;
            for (int i = 0; i < hairy * length * 190; i++)
            {
                float t = R(0, hairy), angle = R(0, 360); if (darkUntil > 0 && t > darkUntil && R(0, 1) < (t - darkUntil) / .1f) continue;
                var o = Quaternion.Euler(0, angle, 0) * Vector3.right; Spike(d, Middle(t) + o * (Radius(t) * .85f), (o * R(.5f, .9f) + Vector3.up * R(1, 1.8f)).normalized * R(.13f, .27f), R(.014f, .024f));
            }
            float turn = R(0, 360);
            foreach (float t in lips)
            {
                if (t > leavesUntil) break;
                for (int b = 0; b < 2; b++)
                {
                    turn += 137 + R(-20, 20); var o = Quaternion.Euler(0, turn, 0) * Vector3.forward;
                    var root = Middle(t) + o * (Radius(t) * .7f); var twig = (o - Vector3.up * R(.1f, .6f)).normalized * R(.6f, 1.2f);
                    Spike(d, root, twig, .014f);
                    int leaves = random.Next(4, 8);
                    for (int l = 0; l < leaves; l++)
                    {
                        // The part hangs upside down compared with a cane, so "down" for a leaf is +Y.
                        var way = Quaternion.AngleAxis((l % 2 == 0 ? 1 : -1) * R(20, 65), Vector3.up) * twig.normalized; way.y = way.y * .4f + .25f;
                        BambooKit.Leaf(d.V, d.N, d.U, d.T[Leaves], root + twig * Mathf.Lerp(.3f, 1, l / (leaves - 1f)), way.normalized * R(.3f, .52f), R(.026f, .042f), Vector3.down);
                    }
                }
            }
            return d.Finish(name);
        }

        // A knuckle, longer than it is wide, with a crown of bristles. Its middle is the origin.
        public static Mesh Knuckle(string name, float radius, float length, int seed, int skin)
        {
            var d = new Draft(); var random = new System.Random(seed); const int rings = 9, sides = 12;
            for (int i = 0; i <= rings; i++)
            {
                float a = Mathf.PI * i / rings, r = Mathf.Pow(Mathf.Sin(a), .7f) * radius * (1 + .08f * Mathf.Cos(a * 6)); int start = d.V.Count;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j * 2 * Mathf.PI / sides; var o = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                    d.V.Add(o * (r * (1 + .16f * Mathf.Cos(b))) - Vector3.up * (Mathf.Cos(a) * length * .5f));
                    d.N.Add(new Vector3(o.x * Mathf.Sin(a) / radius, -Mathf.Cos(a) / (length * .5f), o.z * Mathf.Sin(a) / radius).normalized); d.U.Add(new Vector2(j / (float)sides, Mathf.Lerp(.1f, .98f, i / (float)rings)));
                    if (i == 0 || j == 0) continue;
                    int k = start + j; d.T[skin].AddRange(new[] { k - sides - 2, k - 1, k, k - sides - 2, k, k - sides - 1 });
                }
            }
            for (int i = 0; i < 16; i++)
            {
                var o = Quaternion.Euler(0, (float)random.NextDouble() * 360, 0) * Vector3.forward; float up = (float)random.NextDouble() * 1.2f - .4f;
                Spike(d, o * (radius * .8f) + Vector3.up * (up * length * .3f), (o + Vector3.up * up).normalized * (.1f + .16f * (float)random.NextDouble()), .008f);
            }
            return d.Finish(name);
        }

        // Two big hooked claws forward, a small one between them and one behind, standing on the ground at y = 0.
        public static Mesh Claw()
        {
            var d = new Draft();
            void Toe(float angle, float reach, float height, float thick)
            {
                const int rings = 9, sides = 8; var o = Quaternion.Euler(0, -angle, 0) * Vector3.right; var side = Vector3.Cross(Vector3.up, o);
                Vector3 Point(float k) => o * (reach * Mathf.Sin(k * Mathf.PI * .56f)) + Vector3.up * (Mathf.Lerp(.17f, -.1f, k * k) + height * Mathf.Sin(Mathf.PI * Mathf.Pow(k, .8f)));
                for (int i = 0; i <= rings; i++)
                {
                    float k = i / (float)rings, r = thick * Mathf.Pow(1 - k, .7f) + .003f; int start = d.V.Count;
                    var ahead = (Point(Mathf.Min(1, k + .02f)) - Point(Mathf.Max(0, k - .02f))).normalized; var over = Vector3.Cross(ahead, side);
                    for (int j = 0; j <= sides; j++)
                    {
                        float a = j * 2 * Mathf.PI / sides; var n = side * Mathf.Cos(a) + over * Mathf.Sin(a);
                        d.V.Add(Point(k) + n * r); d.N.Add(n); d.U.Add(new Vector2(j / (float)sides, k)); if (i == 0 || j == 0) continue;
                        int q = start + j; d.T[Dark].AddRange(new[] { q - sides - 2, q, q - 1, q - sides - 2, q - sides - 1, q });
                    }
                }
                // The comb under a claw.
                for (int c = 2; c < 7; c++) Spike(d, Point(c / 9f), (o * .5f + Vector3.down).normalized * (.11f * thick / .07f), .012f);
            }
            Toe(27, .62f, .16f, .07f); Toe(-27, .62f, .16f, .07f); Toe(0, .4f, .1f, .045f); Toe(180, .34f, .1f, .05f);
            return d.Finish("StalkerClaw");
        }

        private static void Spike(Draft d, Vector3 root, Vector3 reach, float radius)
        {
            var side = Vector3.Cross(reach, Mathf.Abs(reach.normalized.y) > .9f ? Vector3.right : Vector3.up).normalized; int k = d.V.Count;
            for (int e = 0; e < 2; e++) for (int j = 0; j < 3; j++)
            {
                var o = Quaternion.AngleAxis(j * 120, reach) * side;
                d.V.Add(root + reach * e + o * (e == 0 ? radius : radius * .12f)); d.N.Add(o); d.U.Add(new Vector2(j / 3f, .4f));
            }
            for (int j = 0; j < 3; j++) { int l = (j + 1) % 3; d.T[Dark].AddRange(new[] { k + j, k + 3 + j, k + l, k + l, k + 3 + j, k + 3 + l }); }
        }
    }
}
