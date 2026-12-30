using DeliveryGame.World;
using DeliveryGame.World.EditorTools;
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
            WireScene(scene, session);
            DeliveryItemsSetup.ConfigureScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("GP-02 setup complete.");
        }

        internal static void ConfigurePlayer(GameObject root)
        {
            var controller = root.GetComponent<CharacterController>();
            controller.height = 1.35f;
            controller.radius = 0.39f;
            controller.center = Vector3.up * 0.675f;
            controller.stepOffset = 0.3f;
            var body = root.transform.Find("Visual/PlaceholderBody");
            body.localPosition = controller.center;
            body.localScale = new Vector3(0.78f, 0.675f, 0.78f);
            var camera = root.transform.Find("PlayerCamera");
            camera.tag = "MainCamera";
            camera.localPosition = Vector3.up * 1.02f;
            var socket = root.transform.Find("CarrySocket") ?? camera.Find("CarrySocket");
            socket.SetParent(root.transform, false);
            socket.localPosition = new Vector3(0, 0.5f, 0.45f);
            var player = new SerializedObject(root.GetComponent<FirstPersonPlayer>());
            player.FindProperty("standingHeight").floatValue = controller.height;
            player.FindProperty("crouchingHeight").floatValue = 1;
            player.FindProperty("standingEye").floatValue = camera.localPosition.y;
            player.FindProperty("crouchingEye").floatValue = 0.75f;
            player.ApplyModifiedPropertiesWithoutUndo();
        }

        private static long Hash(NetworkObject obj) =>
            new SerializedObject(obj).FindProperty("GlobalObjectIdHash").longValue;

        internal static void WireScene(Scene scene, CoopSession session)
        {
            var manager = session.GetComponent<NetworkManager>();
            manager.NetworkConfig.EnableSceneManagement = true;
            EditorUtility.SetDirty(manager);
            var world = GameObject.Find("RainforestGenerator") ?? new GameObject("RainforestGenerator");
            var generator = world.GetComponent<RainforestMapGenerator>() ?? world.AddComponent<RainforestMapGenerator>();
            generator.Settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(RainforestSetup.SettingsPath)
                ?? throw new InvalidOperationException("Missing rainforest settings.");
            generator.ShowOverlays = false;
            generator.GenerateOnPlay = true; // Show the same clearing before joining a session.
            var squad = world.GetComponent<GnomeSquad>() ?? world.AddComponent<GnomeSquad>();
            squad.LobbyCamera = GameObject.Find("LobbyCamera").GetComponent<Camera>();
            squad.LobbyCamera.tag = "MainCamera";
            squad.Members = Array.ConvertAll(GnomeSquad.Names, name =>
                AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Art/Monsters/{name}/PF_{name}.prefab")
                ?? throw new InvalidOperationException($"Missing gnome prefab for {name}."));
            EditorUtility.SetDirty(generator);
            EditorUtility.SetDirty(squad);
            ConfigureBellringer(world);
            var root = GameObject.Find("RunSession") ?? new GameObject("RunSession");
            var obj = root.GetComponent<NetworkObject>() ?? root.AddComponent<NetworkObject>();
            var runs = root.GetComponent<RunSession>() ?? root.AddComponent<RunSession>();
            var ambush = root.GetComponent<HedgegrinAmbush>() ?? root.AddComponent<HedgegrinAmbush>();
            ambush.World = generator;
            ambush.Monster = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Art/Monsters/Hedgegrin/PF_Hedgegrin.prefab");
            ambush.Bush = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Art/Environment/Prefabs/PF_Env_Bush_A.prefab");
            ambush.Stump = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Art/Environment/Prefabs/PF_Env_Stump_A.prefab");
            EditorUtility.SetDirty(ambush);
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
        internal static void ConfigureBellringer(GameObject world)
        {
            const string folder = "Assets/Game/Art/Monsters/Bellringer/";
            var patrol = world.GetComponent<BellringerPatrol>() ?? world.AddComponent<BellringerPatrol>();
            patrol.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "PF_Bellringer.prefab");
            patrol.Walk = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + "Lumber.anim");
            if (!patrol.Prefab || !patrol.Walk) throw new InvalidOperationException("Missing Bellringer assets.");
            EditorUtility.SetDirty(patrol);
        }
    }
}
