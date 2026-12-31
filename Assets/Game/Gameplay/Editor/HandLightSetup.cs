using System.IO;
using UnityEditor;
using UnityEngine;
using DeliveryGame.World.EditorTools;

namespace DeliveryGame.Gameplay.Editor
{
    // Turns the models from process_hand_lights.py into light prefabs and gives them to the player, worst first.
    public static class HandLightSetup
    {
        private const string Art = "Assets/Game/Art/Items/HandLights/", Prefabs = "Assets/Game/Gameplay/Prefabs/PF_HandLight_";
        private static readonly string[] Levels = { "lantern", "flashlight_1", "flashlight_2", "flashlight_3" };

        // Keeps existing light prefabs, including hand-made changes to their strength.
        public static void Ensure()
        {
            foreach (string name in Levels) if (Load(name) == null) { Rebuild(); return; }
            GiveToPlayer();
        }

        [MenuItem("Delivery Game/Rebuild flashlights and lantern")]
        public static void Rebuild()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            // Weak on purpose: the night should stay frightening. Everyone starts with the lantern; each flashlight reaches further and wider.
            Flashlight("flashlight_1", .085f, new Color(1, .80f, .52f), 22, 15, 46, .9f);
            Flashlight("flashlight_2", .105f, new Color(1, .90f, .72f), 48, 24, 52, 1.6f);
            Flashlight("flashlight_3", .135f, new Color(.93f, .96f, 1), 105, 36, 60, 2.6f);
            var glow = new Color(1, .56f, .2f);
            var root = Build("lantern", glow * 1.5f, out var light);
            light.transform.localPosition = new Vector3(0, -.21f, 0);
            light.type = LightType.Point; light.color = new Color(1, .64f, .32f); light.intensity = 1.1f; light.range = 7.5f;
            light.shadows = LightShadows.None;
            Save(root, "lantern");
            GiveToPlayer();
        }

        private static void Flashlight(string name, float lens, Color color, float intensity, float range, float angle, float glow)
        {
            var root = Build(name, color * glow, out var light);
            light.transform.localPosition = new Vector3(0, 0, lens - .02f);
            light.type = LightType.Spot; light.color = color; light.intensity = intensity; light.range = range;
            light.spotAngle = angle; light.innerSpotAngle = angle * .25f;
            light.shadows = LightShadows.Soft; light.shadowNearPlane = .2f; light.shadowStrength = 1;
            Save(root, name);
        }

        private static GameObject Build(string name, Color glow, out Light light)
        {
            string model = Art + "SM_" + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            if (importer == null) throw new IOException("Run process_hand_lights.py first. Missing " + model);
            importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            // Unity orders the parts its own way, so read which is which from the material names before dropping those.
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();
            var parts = System.Array.ConvertAll(AssetDatabase.LoadAssetAtPath<GameObject>(model).GetComponentInChildren<MeshRenderer>().sharedMaterials, m => m.name);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
            string texture = Art + "T_" + name + "_";
            Texture(texture + "BaseColor.png", true, false); Texture(texture + "Normal.png", false, true); Texture(texture + "MetalSmooth.png", false, false);

            var body = Material(name + "_Body");
            body.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture + "BaseColor.png"));
            body.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture + "Normal.png")); body.EnableKeyword("_NORMALMAP");
            body.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture + "MetalSmooth.png")); body.EnableKeyword("_METALLICSPECGLOSSMAP");
            body.SetFloat("_Smoothness", .8f);
            // A trace of its own light, or the thing in your hand would be a black shape at night.
            body.EnableKeyword("_EMISSION"); body.SetTexture("_EmissionMap", body.GetTexture("_BaseMap")); body.SetColor("_EmissionColor", glow * .05f);
            body.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var glass = Material(name + "_Glass");
            glass.SetColor("_BaseColor", new Color(.5f, .5f, .5f)); glass.SetFloat("_Smoothness", .7f);
            glass.EnableKeyword("_EMISSION"); glass.SetColor("_EmissionColor", glow);
            glass.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var cap = Material("Cap");
            cap.SetColor("_BaseColor", new Color(.12f, .115f, .11f)); cap.SetFloat("_Smoothness", .25f);
            cap.EnableKeyword("_EMISSION"); cap.SetColor("_EmissionColor", new Color(.005f, .005f, .005f)); cap.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            var root = new GameObject("PF_HandLight_" + name);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(model);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = System.Array.ConvertAll(parts, p => p == "Glass" ? glass : p == "Cap" ? cap : body);
            Debug.Log($"HAND LIGHT {name}: {string.Join(" ", parts)}, bounds {mesh.bounds.min:F3} to {mesh.bounds.max:F3}");
            light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            return root;
        }

        private static void Texture(string path, bool color, bool normal)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = color; importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        private static Material Material(string name)
        {
            string path = Art + "M_HandLight_" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            return ForestThingSetup.Dress(material, ForestThingSetup.Skin.Plain);
        }
        private static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + name + ".prefab");
        private static void Save(GameObject root, string name)
        {
            PrefabUtility.SaveAsPrefabAsset(root, Prefabs + name + ".prefab");
            Object.DestroyImmediate(root);
        }

        private static void GiveToPlayer()
        {
            using (var edit = new PrefabUtility.EditPrefabContentsScope(GameplayTestSetup.PrefabPath))
            {
                var hand = edit.prefabContentsRoot.GetComponent<HandLight>();
                if (hand == null) hand = edit.prefabContentsRoot.AddComponent<HandLight>();
                var data = new SerializedObject(hand);
                var list = data.FindProperty("levels"); list.arraySize = Levels.Length;
                for (int i = 0; i < Levels.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = Load(Levels[i]);
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }
    }
}
