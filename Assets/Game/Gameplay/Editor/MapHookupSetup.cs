using System;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryGame.Gameplay.Editor
{
    public static class MapHookupSetup
    {
        [MenuItem("Delivery Game/Apply GP-02 map hookup")]
        public static void Apply()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(GameplayTestSetup.ScenePath);
            string path = GameplayTestSetup.PrefabPath;
            using (var edit = new PrefabUtility.EditPrefabContentsScope(path))
                ConfigurePlayer(edit.prefabContentsRoot);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (Hash(prefab.GetComponent<NetworkObject>()) != 482619676)
                throw new InvalidOperationException("PF_Player network prefab hash changed.");

            var session = GameObject.Find("Session").GetComponent<CoopSession>();
            WireScene(scene, session, session.GetComponent<FlatTestMapGenerator>());
            DeliveryItemsSetup.ConfigureScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("GP-02 setup complete.");
        }

        internal static void ConfigurePlayer(GameObject root)
        {
            var controller = root.GetComponent<CharacterController>();
            controller.height = 1.7f;
            controller.radius = 0.42f;
            controller.center = Vector3.up * 0.85f;
            controller.stepOffset = 0.55f;
            var body = root.transform.Find("Visual/PlaceholderBody");
            // The courier model replaces the capsule and already stands at the right size.
            if (body != null)
            {
                body.localPosition = controller.center;
                body.localScale = new Vector3(0.84f, 0.85f, 0.84f);
            }
            var camera = root.transform.Find("PlayerCamera");
            camera.localPosition = Vector3.up * 1.45f;
            var socket = root.transform.Find("CarrySocket") ?? camera.Find("CarrySocket");
            socket.SetParent(root.transform, false);
            socket.localPosition = new Vector3(0, 0.64f, 0.56f);
            var player = new SerializedObject(root.GetComponent<FirstPersonPlayer>());
            player.FindProperty("standingHeight").floatValue = controller.height;
            player.FindProperty("crouchingHeight").floatValue = 1.2f;
            player.FindProperty("standingEye").floatValue = camera.localPosition.y;
            player.FindProperty("crouchingEye").floatValue = 0.98f;
            player.ApplyModifiedPropertiesWithoutUndo();
        }

        private static long Hash(NetworkObject obj) =>
            new SerializedObject(obj).FindProperty("GlobalObjectIdHash").longValue;

        internal static void WireScene(Scene scene, CoopSession session, FlatTestMapGenerator generator)
        {
            var manager = session.GetComponent<NetworkManager>();
            manager.NetworkConfig.EnableSceneManagement = true;
            EditorUtility.SetDirty(manager);
            GameObject.Find("CrouchCeiling").transform.position = new Vector3(10, 1.48f, -2);
            var root = GameObject.Find("RunSession") ?? new GameObject("RunSession");
            var obj = root.GetComponent<NetworkObject>() ?? root.AddComponent<NetworkObject>();
            var runs = root.GetComponent<RunSession>() ?? root.AddComponent<RunSession>();
            GameplayTestSetup.Assign(runs, "mapGenerator", generator);
            GameplayTestSetup.Assign(session, "runs", runs);

            // NGO derives the scene object's identity from the saved scene GUID and local file ID.
            if (!EditorSceneManager.SaveScene(scene, GameplayTestSetup.ScenePath))
                throw new InvalidOperationException("Could not save GameplayTest.");
            // Preserve the existing scene identity without dispatching a MonoBehaviour message.
            var identity = new SerializedObject(obj);
            identity.FindProperty("GlobalObjectIdHash").longValue = 3540233528;
            identity.ApplyModifiedPropertiesWithoutUndo();
            if (Hash(obj) == 0) throw new InvalidOperationException("RunSession network hash is zero.");
            EditorUtility.SetDirty(obj);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save RunSession identity.");
        }
    }
}
