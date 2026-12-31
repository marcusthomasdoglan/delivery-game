using System;
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryGame.Gameplay.Editor
{
    public static class DeliveryItemsSetup
    {
        private const string Root = "Assets/Game/Gameplay/Prefabs/";
        private const string PackagePath = Root + "PF_DeliveryPackage.prefab";
        private const string CargoPath = Root + "PF_TestCargoHolder.prefab";
        [MenuItem("Delivery Game/Apply GP-03 delivery items")]
        public static void Apply()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(GameplayTestSetup.ScenePath);
            ConfigureScene(scene);
            Debug.Log("GP-03 setup complete. Run multiplayer manual checks in GP-03.md.");
        }
        internal static void ConfigureScene(Scene scene)
        {
            var runs = GameplaySceneObjects.First<RunSession>();
            if (runs == null) throw new InvalidOperationException("Apply GP-02 before GP-03.");
            if (Hash(runs.NetworkObject) != 3540233528) throw new InvalidOperationException("RunSession hash changed.");
            using (var edit = new PrefabUtility.EditPrefabContentsScope(GameplayTestSetup.PrefabPath))
            {
                var root = edit.prefabContentsRoot;
                if (root.GetComponent<PlayerInteraction>() == null) root.AddComponent<PlayerInteraction>();
                if (root.GetComponent<DeliveryDebugPrompt>() == null) root.AddComponent<DeliveryDebugPrompt>();
            }
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(GameplayTestSetup.PrefabPath);
            if (Hash(player.GetComponent<NetworkObject>()) != 482619676) throw new InvalidOperationException("PF_Player hash changed.");
            var definition = AssetDatabase.LoadAssetAtPath<DeliveryItemDefinition>(Root + "Item_SealedCrate.asset");
            if (definition == null)
            {
                definition = ScriptableObject.CreateInstance<DeliveryItemDefinition>();
                AssetDatabase.CreateAsset(definition, Root + "Item_SealedCrate.asset");
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "PackageCardboard.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetColor("_BaseColor", new Color(0.47f, 0.29f, 0.12f)); World.EditorTools.ForestThingSetup.Dress(material, World.EditorTools.ForestThingSetup.Skin.Cloth, .6f);
                AssetDatabase.CreateAsset(material, Root + "PackageCardboard.mat");
            }
            var package = EnsurePackage(definition, material);
            var cargo = EnsureCargo(material);
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (list == null) throw new InvalidOperationException("DefaultNetworkPrefabs is missing; apply GP-01 first.");
            foreach (var prefab in new[] { package, cargo })
                if (!list.Contains(prefab)) list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
            var spawn = GameplaySceneObjects.Named("PackageSpawnPoint");
            if (spawn == null)
            {
                spawn = new GameObject("PackageSpawnPoint").transform;
                var generator = GameplaySceneObjects.First<FlatTestMapGenerator>();
                var position = new SerializedObject(generator).FindProperty("playerSpawn").vector3Value;
                spawn.position = new Vector3(position.x - 3, 0, position.z + 1);
            }
            var spawner = GameplaySceneObjects.First<PackageSpawner>();
            if (spawner == null) spawner = new GameObject("PackageSpawner").AddComponent<PackageSpawner>();
            GameplayTestSetup.Assign(spawner, "runs", runs);
            GameplayTestSetup.Assign(spawner, "packagePrefab", package.GetComponent<DeliveryItem>());
            GameplayTestSetup.Assign(spawner, "spawnPoint", spawn);
            var settings = new SerializedObject(spawner);
            settings.FindProperty("autoSpawn").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var test = GameplaySceneObjects.Named("TEST_MovingCargoHolder");
            if (test == null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(cargo, scene);
                instance.name = "TEST_MovingCargoHolder";
                instance.transform.position = new Vector3(-9, 0, -8);
                test = instance.transform;
            }
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save GameplayTest.");
            RefreshIdentity(test.GetComponent<NetworkObject>());
            if (PrefabUtility.IsPartOfPrefabInstance(test))
                PrefabUtility.RecordPrefabInstancePropertyModifications(test.GetComponent<NetworkObject>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }
        private static GameObject EnsurePackage(DeliveryItemDefinition definition, Material material)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PackagePath) == null)
            {
                var root = new GameObject("PF_DeliveryPackage");
                root.AddComponent<NetworkObject>();
                var body = root.AddComponent<Rigidbody>();
                body.mass = definition.Weight;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(0.55f, 0.42f, 0.40f);
                box.center = Vector3.up * 0.21f;
                var item = root.AddComponent<DeliveryItem>();
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh.name = "CardboardBox";
                mesh.transform.SetParent(visual, false);
                mesh.transform.localPosition = box.center;
                mesh.transform.localScale = box.size;
                UnityEngine.Object.DestroyImmediate(mesh.GetComponent<Collider>());
                mesh.GetComponent<Renderer>().sharedMaterial = material;
                var tag = new GameObject("ItemTag").transform;
                tag.SetParent(visual, false);
                tag.localPosition = new Vector3(0, 0.21f, 0.205f);
                GameplayTestSetup.Assign(item, "definition", definition);
                GameplayTestSetup.Assign(item, "placeholderVisual", visual);
                PrefabUtility.SaveAsPrefabAsset(root, PackagePath);
                UnityEngine.Object.DestroyImmediate(root);
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PackagePath);
            RefreshIdentity(prefab.GetComponent<NetworkObject>());
            PrefabUtility.SavePrefabAsset(prefab);
            return prefab;
        }
        private static GameObject EnsureCargo(Material material)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(CargoPath) == null)
            {
                var root = new GameObject("PF_TestCargoHolder");
                root.AddComponent<NetworkObject>();
                root.AddComponent<CargoHolder>();
                root.AddComponent<TestCargoMotion>();
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(1.7f, 0.15f, 2.5f);
                box.center = Vector3.up * 0.075f;
                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh.name = "TEST_Platform";
                mesh.transform.SetParent(root.transform, false);
                mesh.transform.localPosition = box.center;
                mesh.transform.localScale = box.size;
                mesh.GetComponent<Renderer>().sharedMaterial = material;
                UnityEngine.Object.DestroyImmediate(mesh.GetComponent<Collider>());
                PrefabUtility.SaveAsPrefabAsset(root, CargoPath);
                UnityEngine.Object.DestroyImmediate(root);
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CargoPath);
            RefreshIdentity(prefab.GetComponent<NetworkObject>());
            PrefabUtility.SavePrefabAsset(prefab);
            return prefab;
        }
        internal static long Hash(NetworkObject obj) => new SerializedObject(obj).FindProperty("GlobalObjectIdHash").longValue;
        internal static void RefreshIdentity(NetworkObject obj)
        {
            // Use NGO's own hash routine for the saved asset/scene identity. Do not SendMessage
            // OnValidate: that dispatch on persistent assets can log ShouldRunBehaviour assertions.
            var global = GlobalObjectId.GetGlobalObjectIdSlow(obj);
            if (global.identifierType == 0) throw new InvalidOperationException("Save the object before hashing it.");
            var hashing = typeof(NetworkObject).Assembly.GetType("Unity.Netcode.XXHash", true);
            var method = hashing.GetMethod("Hash32", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (method == null) throw new InvalidOperationException("NGO Hash32 API changed.");
            var hash = (uint)method.Invoke(null, new object[] { global.ToString() });
            if (hash == 0) throw new InvalidOperationException("Network hash is zero.");
            var data = new SerializedObject(obj);
            data.FindProperty("GlobalObjectIdHash").longValue = hash;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(obj);
        }
    }
}
