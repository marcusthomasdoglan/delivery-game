using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryGame.World.EditorTools
{
    // Turns the house models into prefabs, one for each name on the map, and gives them to the map settings.
    // house_models.py (ArtSource/Environment/Houses) makes the models and measures where the door and the walls are.
    public static class HouseSetup
    {
        private const string Art = "Assets/Game/Art/Environment/Houses/", Source = "ArtSource/Environment/Houses/houses.json";
        [Serializable] private sealed class Measured
        {
            public string colour; public float width, depth, height, step, doorHeight, glow;
            public float[] door, core, middle; // The middle of the door: right, up, ahead. A block inside the walls: left, right, back, front.
        }
        [Serializable] private sealed class Post { public string name; public float[] board, boardSize, lamp, middle; public float height, tilt; }
        [Serializable] private sealed class Measures { public Measured[] houses; public Post[] posts; }

        [MenuItem("Delivery Game/World/Build houses")]
        public static void Build()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(RainforestSetup.SettingsPath);
            Build(settings); EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            Debug.Log($"HOUSES {settings.HouseDesigns.Length} built");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        internal static void Build(RainforestMapSettings settings)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var all = JsonUtility.FromJson<Measures>(File.ReadAllText(Source));
            var posts = Array.ConvertAll(all.posts, p => SignPost(settings, p));
            var designs = new HouseDesign[settings.HouseLabels.Length];
            for (int i = 0; i < designs.Length; i++)
            {
                string colour = settings.HouseLabels[i].Split(' ')[0];
                var m = Array.Find(all.houses, h => h.colour == colour) ?? throw new IOException("No house for " + settings.HouseLabels[i]);
                designs[i] = new HouseDesign { Prefab = House(m, posts[i % posts.Length]), Ground = Mathf.Max(m.width, m.depth) + 1.2f, Door = new Vector2(m.door[0], m.step) };
            }
            settings.HouseDesigns = designs;
        }

        private static GameObject House(Measured m, GameObject post)
        {
            string name = m.colour.ToLowerInvariant(), model = Art + name + ".fbx";
            Model(model);
            var material = Surface("M_Env_House_" + m.colour, name);
            if (m.glow > 0)
            {
                Texture(Art + name + "_e.jpg", TextureImporterType.Default, 512);
                material.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + name + "_e.jpg"));
                material.SetColor("_EmissionColor", m.colour == "Black" ? new Color(1.1f, 1.2f, .35f) : new Color(1.5f, .78f, .28f));
            }
            EditorUtility.SetDirty(material);
            Mesh body = null, solid = null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(model)) if (asset is Mesh mesh) { if (mesh.name.EndsWith("_solid")) solid = mesh; else body = mesh; }
            if (!body || !solid) throw new InvalidDataException(model);
            SameWay(body, m.middle);
            var root = new GameObject("PF_Env_House_" + m.colour);
            try
            {
                var shape = new GameObject("Model"); shape.transform.SetParent(root.transform, false);
                shape.AddComponent<MeshFilter>().sharedMesh = body; shape.AddComponent<MeshRenderer>().sharedMaterial = material;
                root.AddComponent<MeshCollider>().sharedMesh = solid;
                // Nobody gets stuck inside the walls. Houses on stilts stay open below.
                var core = root.AddComponent<BoxCollider>(); float floor = Mathf.Max(0, m.door[1] - m.doorHeight / 2 - .1f); if (floor < .6f) floor = 0;
                float top = Mathf.Max(floor + 1.6f, m.height * .55f);
                core.center = new Vector3((m.core[0] + m.core[1]) / 2, (floor + top) / 2, (m.core[2] + m.core[3]) / 2); core.size = new Vector3(m.core[1] - m.core[0], top - floor, m.core[3] - m.core[2]);
                RainforestPlaceholders.Marker("DeliveryPoint", root.transform, new Vector3(m.door[0], 0, m.step + 1.5f));
                // The post with the name stands beside the doorstep, with the lantern towards the door, and turns a little to whoever comes.
                var sign = (GameObject)PrefabUtility.InstantiatePrefab(post, root.transform);
                sign.transform.localPosition = new Vector3(m.door[0] + 2.3f, 0, m.step + .7f); sign.transform.localRotation = Quaternion.Euler(0, -14, 0);
                return PrefabUtility.SaveAsPrefabAsset(root, Art + root.name + ".prefab") ?? throw new IOException(root.name);
            }
            finally { Object.DestroyImmediate(root); }
        }

        // A post with a plank for the name and a burning lantern, which lights the doorstep.
        private static GameObject SignPost(RainforestMapSettings settings, Post p)
        {
            Model(Art + p.name + ".fbx"); var material = Surface("M_Env_" + p.name, p.name);
            Texture(Art + p.name + "_e.jpg", TextureImporterType.Default, 512);
            material.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + p.name + "_e.jpg")); material.SetColor("_EmissionColor", new Color(3.2f, 1.7f, .6f)); EditorUtility.SetDirty(material);
            var root = new GameObject("PF_Env_" + p.name);
            try
            {
                var shape = new GameObject("Model"); shape.transform.SetParent(root.transform, false);
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Art + p.name + ".fbx"); SameWay(mesh, p.middle);
                shape.AddComponent<MeshFilter>().sharedMesh = mesh; shape.AddComponent<MeshRenderer>().sharedMaterial = material;
                var wood = root.AddComponent<BoxCollider>(); wood.center = new Vector3(0, p.height / 2, 0); wood.size = new Vector3(.3f, p.height, .3f);
                // The name is made for a plank of 1.2 x 0.5 metres.
                var board = RainforestPlaceholders.Marker("HouseSign", root.transform, new Vector3(p.board[0], p.board[1], p.board[2] + .03f));
                board.localRotation = Quaternion.Euler(0, 0, p.tilt); board.localScale = Vector3.one * Mathf.Min(p.boardSize[0] * .84f / 1.2f, p.boardSize[1] * .8f / .5f);
                var lamp = RainforestPlaceholders.Marker("DoorGlow", root.transform, new Vector3(p.lamp[0], p.lamp[1], p.lamp[2] + .12f)).gameObject.AddComponent<Light>();
                lamp.type = LightType.Point; lamp.color = settings.DoorGlow; lamp.intensity = 3; lamp.range = 14; lamp.shadows = LightShadows.None;
                return PrefabUtility.SaveAsPrefabAsset(root, Art + root.name + ".prefab") ?? throw new IOException(root.name);
            }
            finally { Object.DestroyImmediate(root); }
        }

        // The measures only fit if the model was imported the way house_models.py expects.
        private static void SameWay(Mesh mesh, float[] middle)
        {
            var sum = Vector3.zero; var points = mesh.vertices; foreach (var p in points) sum += p; sum /= points.Length;
            // Seams count twice here, so this is only about the direction.
            if ((sum - new Vector3(middle[0], middle[1], middle[2])).magnitude > .35f) throw new InvalidDataException($"{mesh.name} is turned: middle {sum:F2}, expected {middle[0]:F2}, {middle[1]:F2}, {middle[2]:F2}");
        }

        private static Material Surface(string asset, string file)
        {
            Texture(Art + file + ".jpg", TextureImporterType.Default, 1024); Texture(Art + file + "_n.jpg", TextureImporterType.NormalMap, 1024);
            string path = Art + asset + ".mat"; var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            ForestThingSetup.Dress(material, ForestThingSetup.Skin.Painted);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + file + ".jpg")); material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + file + "_n.jpg"));
            material.SetColor("_BaseColor", Color.white); material.SetFloat("_Smoothness", .2f);
            return material;
        }
        private static void Model(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter; if (!importer) throw new IOException("Run house_models.py first. Missing " + path);
            importer.materialImportMode = ModelImporterMaterialImportMode.None; importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None; importer.isReadable = true; // The ground cover looks at where walls stand.
            importer.importNormals = ModelImporterNormals.Import; importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.SaveAndReimport();
        }
        private static void Texture(string path, TextureImporterType type, int size)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter; if (!importer) throw new IOException("Missing " + path);
            if (importer.textureType == type && importer.maxTextureSize == size) return;
            importer.textureType = type; importer.maxTextureSize = size; importer.mipmapEnabled = true; importer.anisoLevel = 4; importer.SaveAndReimport();
        }
    }
}
