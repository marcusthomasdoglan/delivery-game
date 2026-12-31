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
        // About two in five random seeds fail one, mostly on a steep riverbank. Recheck with Run-Playtest.ps1 -Mode pool when
        // RainforestMapGenerator.GeneratorVersion changes.
        private static readonly int[] CheckedSeeds = {
            -2051785784, -1993798178, -1948446009, -1916689550, -1888522853, -1846269701,
            -1779252943, -1707984037, -1566121383, -1513181416, -1488152466, -1362890775,
            -1333546996, -1320924777, -1299396619, -1261220363, -1116398129, -1012136036,
            -959471276, -956385366, -843261643, -792637260, -766055955, -739550950, -651432248,
            -530398600, -356358445, -247947435, -177266724, -107181771, -64810757, -7, 1, 4,
            83615351, 219165206, 324705695, 335407853, 348343114, 359307030, 398066425,
            471209683, 639039360, 695182077, 718365176, 748932516, 862734693, 869682295,
            882796150, 900233827, 924036998, 1017962173, 1021719828, 1063171216, 1108432782,
            1123670389, 1263580595, 1269035891, 1304406383, 1341854907, 1364425513, 1464829421,
            1660702855, 1668499651, 1693302707, 1747912767, 1754241826, 1768163074, 1806401511,
            1831321678, 1880018426, 2007324078, 2012723816, 2072036672, 2114404432, 2117712671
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
            FootstepSetup.Apply();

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
            generator.TestSeed = 1;
            generator.GenerateOnPlay = true; // The lobby looks at the gnomes; RunSession then generates with the host's seed.
            generator.ShowOverlays = false;
            var runs = GameplaySceneObjects.First<RunSession>();
            GameplayTestSetup.Assign(runs, "mapGenerator", generator);
            if (runs.GetComponent<DayNightClock>() == null) runs.gameObject.AddComponent<DayNightClock>();
            if (runs.GetComponent<CrewWallet>() == null) runs.gameObject.AddComponent<CrewWallet>();
            var director = runs.GetComponent<MonsterDirector>();
            if (director == null) director = runs.gameObject.AddComponent<MonsterDirector>();
            GameplayTestSetup.Assign(director, "stalkerPrefab", BambooStalkerSetup.Ensure());
            ForestAmbienceSetup.Apply(runs);
            if (runs.GetComponent<ZoneSounds>() == null) runs.gameObject.AddComponent<ZoneSounds>();
            ConfigureMonsters(generator, runs);
            var session = new SerializedObject(runs);
            var pool = session.FindProperty("seedPool");
            pool.arraySize = CheckedSeeds.Length;
            for (int i = 0; i < CheckedSeeds.Length; i++) pool.GetArrayElementAtIndex(i).intValue = CheckedSeeds[i];
            session.ApplyModifiedPropertiesWithoutUndo();

            var spawner = new SerializedObject(GameplaySceneObjects.First<PackageSpawner>());
            spawner.FindProperty("spawnPoint").objectReferenceValue = null;
            spawner.FindProperty("followPlayerSpawn").boolValue = true;
            spawner.FindProperty("boatPrefab").objectReferenceValue = RowboatSetup.Ensure(); // The motor boat stays in the project for later upgrades.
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

        // The gnome squad, the Bellringer on the trail and the Hedgegrin beside it.
        private static void ConfigureMonsters(RainforestMapGenerator generator, RunSession runs)
        {
            const string monsters = "Assets/Game/Art/Monsters/", plants = "Assets/Game/Art/Environment/Prefabs/";
            var world = generator.gameObject;
            var squad = world.GetComponent<GnomeSquad>();
            if (squad == null) squad = world.AddComponent<GnomeSquad>();
            squad.LobbyCamera = GameplaySceneObjects.Named("LobbyCamera").GetComponent<Camera>();
            squad.Members = Array.ConvertAll(GnomeSquad.Names, name => Load<GameObject>($"{monsters}{name}/PF_{name}.prefab"));

            var patrol = world.GetComponent<BellringerPatrol>();
            if (patrol == null) patrol = world.AddComponent<BellringerPatrol>();
            patrol.Prefab = Load<GameObject>(monsters + "Bellringer/PF_Bellringer.prefab");
            patrol.Walk = Load<AnimationClip>(monsters + "Bellringer/Lumber.anim");

            var ambush = runs.GetComponent<HedgegrinAmbush>();
            if (ambush == null) { ambush = runs.gameObject.AddComponent<HedgegrinAmbush>(); ambush.enabled = false; } // Out of the game until the map is approved.
            ambush.World = generator;
            ambush.Monster = Load<GameObject>(monsters + "Hedgegrin/PF_Hedgegrin.prefab");
            ambush.Bush = Load<GameObject>(plants + "PF_Env_Bush_A.prefab");
            ambush.Stump = Load<GameObject>(plants + "PF_Env_Stump_A.prefab");
            foreach (var part in new Component[] { squad, patrol, ambush }) EditorUtility.SetDirty(part);
        }
        private static T Load<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing " + path);
    }
}
