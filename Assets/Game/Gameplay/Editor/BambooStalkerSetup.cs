using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // The bamboo stalker's network prefab. Its legs, silk and sounds are made in code when it appears;
    // only the two halves of the body are models.
    public static class BambooStalkerSetup
    {
        public const string PrefabPath = "Assets/Game/Gameplay/Prefabs/PF_BambooStalker.prefab";
        private const string Art = "Assets/Game/Art/Monsters/BambooStalker/";
        private const string MaterialRoot = "Assets/Game/Gameplay/Prefabs/Stalker_";

        public static BambooStalker Ensure()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null || Environment.GetEnvironmentVariable("REBUILD_STALKER") == "1") { Rebuild(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
            return prefab.GetComponent<BambooStalker>();
        }

        // Keeps the numbers set in the Inspector.
        [MenuItem("Delivery Game/Rebuild bamboo stalker prefab")]
        public static void Rebuild()
        {
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var root = old != null ? (GameObject)PrefabUtility.InstantiatePrefab(old) : new GameObject("PF_BambooStalker");
            if (old != null) PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            T Need<T>() where T : Component => root.TryGetComponent<T>(out var found) ? found : root.AddComponent<T>();
            Need<NetworkObject>();
            var motion = Need<NetworkTransform>();
            motion.SyncScaleX = motion.SyncScaleY = motion.SyncScaleZ = false; motion.SyncRotAngleX = motion.SyncRotAngleZ = false;
            var data = new SerializedObject(Need<BambooStalker>());
            data.FindProperty("bodyModel").objectReferenceValue = Body("StalkerBody");
            data.FindProperty("abdomenModel").objectReferenceValue = Body("StalkerAbdomen");
            data.FindProperty("dark").objectReferenceValue = Paint("Claw", new Color(.075f, .06f, .05f), .42f);
            data.FindProperty("silkSkin").objectReferenceValue = Paint("Silk", new Color(.80f, .79f, .72f), .35f);
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            DeliveryItemsSetup.RefreshIdentity(prefab.GetComponent<NetworkObject>());
            PrefabUtility.SavePrefabAsset(prefab);
            var network = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (network == null) throw new InvalidOperationException("DefaultNetworkPrefabs is missing.");
            if (!network.Contains(prefab)) network.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(network);
            AssetDatabase.SaveAssets();
        }

        // Null until the model is there; the stalker then shows a plain stand-in.
        private static GameObject Body(string part)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Art + part + ".fbx");
            if (model == null) return null;
            // The jaws are rigged when the monster appears, which needs the mesh in memory.
            if (part == "StalkerBody" && AssetImporter.GetAtPath(Art + part + ".fbx") is ModelImporter file && !file.isReadable) { file.isReadable = true; file.SaveAndReimport(); model = AssetDatabase.LoadAssetAtPath<GameObject>(Art + part + ".fbx"); }
            foreach (string name in new[] { part + "_Normal", part + "_Mask" })
                if (AssetImporter.GetAtPath(Art + name + ".png") is TextureImporter map)
                {
                    bool normal = name.EndsWith("Normal"); var kind = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (map.textureType != kind || map.sRGBTexture) { map.textureType = kind; map.sRGBTexture = false; map.SaveAndReimport(); }
                }
            Texture2D Map(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Art + part + "_" + name + ".png");
            string path = Art + "M_" + part + ".mat";
            var skin = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (skin == null) { skin = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(skin, path); }
            skin.SetTexture("_BaseMap", Map("Color")); skin.SetColor("_BaseColor", part == "StalkerAbdomen" ? new Color(.62f, .66f, .58f) : new Color(.9f, .92f, .86f)); skin.SetFloat("_Smoothness", .12f);
            if (Map("Normal") != null) { skin.SetTexture("_BumpMap", Map("Normal")); skin.EnableKeyword("_NORMALMAP"); }
            // Smoothness per spot: wet eyes, matte everything else.
            if (Map("Mask") != null) { skin.SetTexture("_MetallicGlossMap", Map("Mask")); skin.SetFloat("_Smoothness", 1); skin.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            EditorUtility.SetDirty(skin);
            string prefabPath = Art + "PF_" + part + ".prefab";
            var root = new GameObject("PF_" + part); var shape = (GameObject)PrefabUtility.InstantiatePrefab(model); shape.transform.SetParent(root.transform, false);
            foreach (var look in root.GetComponentsInChildren<Renderer>())
            {
                var set = look.sharedMaterials; for (int i = 0; i < set.Length; i++) set[i] = skin; look.sharedMaterials = set;
                look.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            }
            var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath); UnityEngine.Object.DestroyImmediate(root);
            return saved;
        }
        private static Material Paint(string name, Color color, float smooth)
        {
            string path = MaterialRoot + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.SetFloat("_EnvironmentReflections", 0); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); EditorUtility.SetDirty(m); return m;
        }
    }
}
