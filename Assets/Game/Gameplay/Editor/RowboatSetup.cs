using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Import settings, materials and the plain model prefab of the small rowboat. The models come from
    // ArtSource/Items/Rowboat/blender/process_rowboat.py. The keel is at y = 0 and the bow looks along +Z.
    public static class RowboatSetup
    {
        public const string Art = "Assets/Game/Art/Items/Rowboat/", ModelPath = Art + "PF_Rowboat_Model.prefab";
        // How deep the hull sits in the water, below the floor boards at .55.
        public const float Draught = .42f;
        // Where the oars rest on the rim, beside the pegs of the middle bench. The front bench has pegs too.
        public static readonly Vector3 RightPeg = new Vector3(.83f, 1.16f, -.39f), LeftPeg = new Vector3(-.83f, 1.16f, -.39f);

        [MenuItem("Delivery Game/Set up rowboat model")]
        public static void Save()
        {
            var root = new GameObject("PF_Rowboat_Model");
            Part(root, "Hull", "rowboat", Vector3.zero, Quaternion.identity, 2048);
            // Each oar turns around its rope. The blades rest just above the water.
            Part(root, "Oar_Right", "oar", RightPeg, Quaternion.Euler(0, 12, -21), 1024);
            Part(root, "Oar_Left", "oar", LeftPeg, Quaternion.Euler(0, 168, -21), 1024);
            PrefabUtility.SaveAsPrefabAsset(root, ModelPath); Object.DestroyImmediate(root); AssetDatabase.SaveAssets();
        }
        private static void Part(GameObject root, string name, string model, Vector3 at, Quaternion turn, int size)
        {
            string path = Art + "SM_" + model + ".fbx"; var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) throw new IOException("Run process_rowboat.py first. Missing " + path);
            importer.importAnimation = importer.importCameras = importer.importLights = false; importer.animationType = ModelImporterAnimationType.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None; importer.SaveAndReimport();
            var part = new GameObject(name); part.transform.SetParent(root.transform, false); part.transform.localPosition = at; part.transform.localRotation = turn;
            part.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>().sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = Material(model, size);
        }
        private static Material Material(string model, int size)
        {
            Texture2D Map(string kind, bool color, bool normal)
            {
                string file = Art + "T_" + model + "_" + kind + ".png"; var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; importer.sRGBTexture = color; importer.maxTextureSize = size; importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            }
            string path = Art + "M_" + model + ".mat"; var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetTexture("_BaseMap", Map("BaseColor", true, false)); material.SetColor("_BaseColor", model == "oar" ? new Color(.84f, .95f, .88f) : new Color(.93f, .95f, .93f));
            material.SetTexture("_BumpMap", Map("Normal", false, true)); material.EnableKeyword("_NORMALMAP");
            var smooth = Map("Smooth", false, false); material.SetTexture("_MetallicGlossMap", smooth); material.EnableKeyword("_METALLICSPECGLOSSMAP"); material.SetFloat("_Smoothness", .55f);
            EditorUtility.SetDirty(material); return material;
        }
    }
}
