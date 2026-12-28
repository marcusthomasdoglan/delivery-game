using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // One source for the editor assets and the empty-slot runtime fallback.
    public static class ForestKit
    {
        public static readonly string[] Slots = {
            "PF_Env_CanopyTree_A", "PF_Env_CanopyTree_B", "PF_Env_Palm_A",
            "PF_Env_Broadleaf_A", "PF_Env_Bush_A", "PF_Env_Fern_A", "PF_Env_Undergrowth_A",
            "PF_Env_Rock_L_A", "PF_Env_Rock_L_B", "PF_Env_Rock_S_A"
        };
        public static readonly string[] Layers = {
            "TL_RainforestLeafLitter", "TL_RainforestDirtPath", "TL_RainforestMud", "TL_RiverbankMud", "TL_Riverbed"
        };
        private static readonly string[] Colors = { "363026", "564838", "3A3128", "2C261F", "4A463C" };
        public static Color Tint(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }
        public static TerrainLayer Layer(int index)
        {
            string name = Layers[index] + "Placeholder";
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name };
            Color c = Tint(Colors[index]);
            texture.SetPixels(new[] { c, c, c, c });
            texture.Apply();
            return new TerrainLayer { name = name, diffuseTexture = texture, smoothness = .05f,
                smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly };
        }

        // Smooth ellipsoid with shared latitude rings and analytic normals.
        public static Mesh RoundedMesh()
        {
            const int sides = 10, rings = 7;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                float a = Mathf.PI * i / rings;
                for (int j = 0; j < sides; j++)
                {
                    float b = 2 * Mathf.PI * j / sides;
                    vertices.Add(new Vector3(Mathf.Sin(a)*Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a)*Mathf.Sin(b)));
                    if (i == 0) continue;
                    int k = i*sides+j, next = i*sides+(j+1)%sides;
                    if (i > 1) indices.AddRange(new[] { k-sides, next-sides, k });
                    if (i < rings) indices.AddRange(new[] { k, next-sides, next });
                }
            }
            var mesh = new Mesh { name = "RainforestRoundedPlaceholder" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(vertices);
            mesh.SetTriangles(indices, 0);
            return mesh;
        }
        public static GameObject Make(int id, Mesh mesh, Func<string, Material> material)
        {
            var root = new GameObject(Slots[id] + "Placeholder");
            void Oval(string name, Vector3 center, Vector3 radius, Quaternion rotation, string color)
            {
                var part = new GameObject(name);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = center;
                part.transform.localRotation = rotation;
                part.transform.localScale = radius;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = material(color);
            }
            if (id < 3)
            {
                bool palm = id == 2;
                float h = palm ? 10 : id == 0 ? 15 : 18;
                float r = palm ? .53f : .88f;
                Oval("Trunk", Vector3.up * (h*.4f), new Vector3(r,h*.82f,r), Quaternion.identity, "172820");
                var trunk = root.AddComponent<CapsuleCollider>();
                trunk.radius = r;
                trunk.height = h;
                trunk.center = Vector3.up * (h*.5f);
                if (!palm)
                    Oval("Crown", Vector3.up*h, new Vector3(5.6f,6,5.6f), Quaternion.identity, "2A4636");
                int count = palm ? 6 : 3;
                for (int i = 0; i < count; i++)
                {
                    var yaw = Quaternion.Euler(0, i * 360f / count, 0);
                    Oval("Bough", yaw * new Vector3(0,h-(palm ? 0 : 2)+i*.19f,2.65f),
                        palm ? new Vector3(1.32f,.66f,3.4f) : new Vector3(3.9f,4.1f,4.3f),
                        yaw * Quaternion.Euler(palm ? 14 : -8,0,0), i%2 == 0 ? "253F30" : "2A4636");
                }
            }
            else if (id < 7)
            {
                float size = id == 3 ? 1.7f : id == 4 ? 1.45f : id == 5 ? .68f : .47f;
                int count = id == 5 ? 5 : 3;
                for (int i = 0; i < count; i++)
                {
                    var yaw = Quaternion.Euler(0, i*360f/count, 0);
                    bool bush = id == 4;
                    Oval("Leaf", yaw * new Vector3(0,.38f,.29f)*size,
                        (bush ? new Vector3(.56f,.56f,.65f) : new Vector3(.24f,.65f,.15f))*size,
                        yaw * Quaternion.Euler(bush ? 0 : 28+i*6,0,0), i == 0 ? "365641" : "294733");
                }
            }
            else
            {
                Vector3 radius = id == 7 ? new Vector3(1.35f,1.12f,1) :
                    id == 8 ? new Vector3(.87f,1.45f,1.08f) : new Vector3(.39f,.26f,.31f);
                Oval("Stone", Vector3.up*radius.y*.5f, radius, Quaternion.Euler(0,0,12), "454841");
                if (id < 9)
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.center = Vector3.up*radius.y*.6f;
                    box.size = radius*1.37f;
                }
            }
            return root;
        }
    }
}
