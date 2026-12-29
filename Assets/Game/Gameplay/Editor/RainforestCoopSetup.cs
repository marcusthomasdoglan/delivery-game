using System;
using System.Collections.Generic;
using System.Linq;
using DeliveryGame.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Builds the playable rainforest scene from GameplayTest, which stays the flat test course.
    public static class RainforestCoopSetup
    {
        public const string ScenePath = "Assets/Game/Scenes/RainforestCoop.unity";
        private const string SettingsPath = "Assets/Game/World/Settings/RainforestMapSettings.asset";
        private static readonly string[] CourseOnly = {
            "Floor", "Step", "JumpBlock", "CrouchCeiling", "Ramp_20", "Ramp_40", "Ramp_55_SlopeLimit",
            "TEST_MovingCargoHolder", "PackageSpawnPoint"
        };

        // Maps that passed every rainforest check: walking access to all six houses and a clear river for the boat.
        // About one in five random seeds fails one. Recheck with Run-Playtest.ps1 -Mode seeds when
        // RainforestMapGenerator.GeneratorVersion changes.
        private static readonly int[] CheckedSeeds = {
            -2140597857, -2051785784, -1976849031, -1974802113, -1916689550, -1888522853, -1595001473,
            -1566121383, -1362890775, -1322505663, -1299396619, -1235649088, -977708542, -802404501,
            -682103688, -644817371, -595741203, -530398600, -250021670, -247947435, -177266724, -134974263,
            -64810757, -7, 1, 2, 3, 4, 5, 777, 63128410, 158909951, 324705695, 432766454, 443323637, 617585476,
            748932516, 903334243, 1287180266, 1404920645, 1598682846, 1643210622, 1668499651, 1961716607,
            2025793035, 2114612723
        };

        [MenuItem("Delivery Game/Set up rainforest co-op scene")]
        public static void Apply()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
            if (settings == null) throw new InvalidOperationException("Rainforest settings are missing.");

            // The forest only draws its trees and plants for Camera.main.
            using (var edit = new PrefabUtility.EditPrefabContentsScope(GameplayTestSetup.PrefabPath))
                edit.prefabContentsRoot.GetComponentInChildren<Camera>(true).gameObject.tag = "MainCamera";
            HandLightSetup.Ensure();

            // An existing scene keeps its identity and any hand-made additions.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null &&
                !AssetDatabase.CopyAsset(GameplayTestSetup.ScenePath, ScenePath))
                throw new InvalidOperationException("Could not create " + ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath);
            foreach (string name in CourseOnly)
            {
                var found = GameplaySceneObjects.Named(name);
                if (found != null) UnityEngine.Object.DestroyImmediate(found.gameObject);
            }
            var flat = GameplaySceneObjects.First<FlatTestMapGenerator>();
            if (flat != null) UnityEngine.Object.DestroyImmediate(flat);

            var generator = GameplaySceneObjects.First<RainforestMapGenerator>();
            if (generator == null) generator = new GameObject("RainforestMap").AddComponent<RainforestMapGenerator>();
            generator.Settings = settings;
            generator.GenerateOnPlay = false; // RunSession generates with the host's seed.
            generator.ShowOverlays = false;
            var runs = GameplaySceneObjects.First<RunSession>();
            GameplayTestSetup.Assign(runs, "mapGenerator", generator);
            if (runs.GetComponent<DayNightClock>() == null) runs.gameObject.AddComponent<DayNightClock>();
            var session = new SerializedObject(runs);
            var pool = session.FindProperty("seedPool");
            pool.arraySize = CheckedSeeds.Length;
            for (int i = 0; i < CheckedSeeds.Length; i++) pool.GetArrayElementAtIndex(i).intValue = CheckedSeeds[i];
            session.ApplyModifiedPropertiesWithoutUndo();

            var spawner = new SerializedObject(GameplaySceneObjects.First<PackageSpawner>());
            spawner.FindProperty("spawnPoint").objectReferenceValue = null;
            spawner.FindProperty("followPlayerSpawn").boolValue = true;
            spawner.FindProperty("boatPrefab").objectReferenceValue = RiverBoatSetup.Ensure();
            spawner.FindProperty("groundRayHeight").floatValue = 1.5f;
            spawner.FindProperty("groundRayDistance").floatValue = 6;
            spawner.ApplyModifiedPropertiesWithoutUndo();

            var lobby = GameplaySceneObjects.Named("LobbyCamera").GetComponent<Camera>();
            lobby.gameObject.tag = "MainCamera";
            lobby.clearFlags = CameraClearFlags.SolidColor;
            lobby.backgroundColor = settings.Dusk.Horizon;

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + ScenePath);
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != ScenePath));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Rainforest co-op scene ready: " + ScenePath);
        }
    }
}
