using System;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay.Editor
{
    public static class GameplayTestSetup
    {
        public const string ScenePath = "Assets/Game/Scenes/GameplayTest.unity";
        internal const string PrefabPath = "Assets/Game/Gameplay/Prefabs/PF_Player.prefab";
        private const string PrefabsListPath = "Assets/DefaultNetworkPrefabs.asset";

        [MenuItem("Delivery Game/Set up GP-01 test scene")]
        public static void Generate()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // Existing scenes keep their serialized network identities and later gameplay fixtures.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                MapHookupSetup.Apply();
                return;
            }
            Folder("Assets/Game/Gameplay/Prefabs");
            Folder("Assets/Game/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Gameplay/Prefabs/TestSurface.mat");
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader was not found.");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, "Assets/Game/Gameplay/Prefabs/TestSurface.mat");
            }
            var root = new GameObject("PF_Player");
            root.AddComponent<NetworkObject>();
            var controller = root.AddComponent<CharacterController>();
            controller.slopeLimit = 45;
            controller.skinWidth = 0.03f;
            var sync = root.AddComponent<OwnerNetworkTransform>();
            sync.Interpolate = true;
            sync.SyncScaleX = sync.SyncScaleY = sync.SyncScaleZ = false;
            sync.SyncRotAngleX = sync.SyncRotAngleZ = false;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "PlaceholderBody";
            capsule.transform.SetParent(visual, false);
            UnityEngine.Object.DestroyImmediate(capsule.GetComponent<Collider>());
            capsule.GetComponent<Renderer>().sharedMaterial = material;
            var cameraObject = new GameObject("PlayerCamera");
            cameraObject.transform.SetParent(root.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 75;
            camera.enabled = false;
            var listener = cameraObject.AddComponent<AudioListener>();
            listener.enabled = false;
            var socket = new GameObject("CarrySocket").transform;
            socket.SetParent(root.transform, false);
            var player = root.AddComponent<FirstPersonPlayer>();
            Assign(player, "playerCamera", camera);
            Assign(player, "playerListener", listener);
            Assign(player, "visual", visual);
            Assign(player, "body", capsule.GetComponent<Renderer>());
            MapHookupSetup.ConfigurePlayer(root);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            // Validate the persistent asset: the temporary scene object has no prefab identity.
            // Saving over the same path preserves the GUID and matching component file IDs.
            var networkObject = prefab.GetComponent<NetworkObject>();
            // Unity validates the saved prefab identity; do not dispatch OnValidate using SendMessage.
            if (new SerializedObject(networkObject).FindProperty("GlobalObjectIdHash").longValue != 482619676)
                throw new InvalidOperationException("PF_Player network prefab hash changed.");
            EditorUtility.SetDirty(networkObject);
            PrefabUtility.SavePrefabAsset(prefab);

            var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);
            if (prefabsList == null)
            {
                prefabsList = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(prefabsList, PrefabsListPath);
            }
            if (!prefabsList.Contains(prefab))
            {
                prefabsList.Add(new NetworkPrefab { Prefab = prefab });
                EditorUtility.SetDirty(prefabsList);
            }

            Box("Floor", new Vector3(0, -0.5f, 0), new Vector3(80, 1, 80), Quaternion.identity, material);
            Box("Ramp_20", new Vector3(-8, 1, 8), new Vector3(5, 0.5f, 9), Quaternion.Euler(-20, 0, 0), material);
            Box("Ramp_40", new Vector3(4, 2.5f, 10), new Vector3(5, 0.5f, 9), Quaternion.Euler(-40, 0, 0), material);
            Box("Ramp_55_SlopeLimit", new Vector3(15, 3.5f, 10), new Vector3(5, 0.5f, 9), Quaternion.Euler(-55, 0, 0), material);
            Box("Step", new Vector3(-4, 0.125f, 0), new Vector3(3, 0.25f, 3), Quaternion.identity, material);
            Box("JumpBlock", new Vector3(3, 0.5f, 0), new Vector3(3, 1, 3), Quaternion.identity, material);
            Box("CrouchCeiling", new Vector3(10, 1.25f, -2), new Vector3(5, 0.3f, 5), Quaternion.identity, material);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);
            var lobby = new GameObject("LobbyCamera").AddComponent<Camera>();
            lobby.transform.position = new Vector3(0, 14, -24);
            lobby.transform.rotation = Quaternion.Euler(30, 0, 0);
            lobby.gameObject.AddComponent<AudioListener>();
            var network = new GameObject("Session");
            var transport = network.AddComponent<UnityTransport>();
            var manager = network.AddComponent<NetworkManager>();
            manager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                ConnectionApproval = true,
                EnableSceneManagement = true,
                TickRate = 30
            };
            // Explicit spawns allow the server to assign the reserved color slot before replication.
            // NetworkConfig.Prefabs.Add is runtime-only; list asset references persist in scenes.
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabsList);
            var generator = network.AddComponent<FlatTestMapGenerator>();
            var session = network.AddComponent<CoopSession>();
            Assign(session, "manager", manager);
            Assign(session, "transport", transport);
            Assign(session, "playerPrefab", prefab);
            Assign(session, "lobbyCamera", lobby);
            MapHookupSetup.WireScene(scene, session, generator);
            DeliveryItemsSetup.ConfigureScene(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("GP-01 setup complete: GameplayTest and PF_Player generated.");
        }

        internal static void Assign(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            Folder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }

        private static void Box(string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetPositionAndRotation(position, rotation);
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
