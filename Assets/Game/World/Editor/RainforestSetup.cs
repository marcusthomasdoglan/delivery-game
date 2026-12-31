using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeliveryGame.World.EditorTools
{
    public static partial class RainforestSetup
    {
        public const string Root = "Assets/Game/World";
        public const string SettingsPath = Root + "/Settings/RainforestMapSettings.asset";
        public const string ScenePath = Root + "/Scenes/RainforestGeneratorTest.unity";
        [MenuItem("Delivery Game/World/Set up Rainforest test scene")]
        public static void Generate()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Run setup outside play mode.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Folder(Root + "/Settings"); Folder(Root + "/Placeholders"); Folder(Root + "/Scenes");
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
            if (settings == null) { settings = ScriptableObject.CreateInstance<RainforestMapSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            if (settings.GroundMaterial == null) settings.GroundMaterial = Material("M_Env_LeafLitter", settings.GroundColor);
            if (settings.TrackMaterial == null) settings.TrackMaterial = Material("M_Env_DirtPath", settings.TrackColor);
            if (settings.StructureMaterial == null) settings.StructureMaterial = ForestThingSetup.Dress(Material("M_Placeholder_Structure", new Color(.36f, .29f, .23f)), ForestThingSetup.Skin.PaintedWood);
            if (settings.DoorMaterial == null) settings.DoorMaterial = ForestThingSetup.Dress(Material("M_Placeholder_Door", new Color(.79f, .59f, .29f)), ForestThingSetup.Skin.PaintedWood);
            Material("M_Env_RiverWater", settings.WaterColor); // Water slot can remain empty to exercise the runtime fallback.
            Prefab("PF_House_Placeholder", () => RainforestPlaceholders.House(settings.StructureMaterial, settings.DoorMaterial));
            Prefab("PF_Env_Bridge_Deck_A", () => RainforestPlaceholders.Deck(settings.StructureMaterial));
            Prefab("PF_Env_Bridge_Ramp_A", () => RainforestPlaceholders.Ramp(settings.StructureMaterial));
            Prefab("PF_Env_Ford_A", () => RainforestPlaceholders.Ford(settings.StructureMaterial));
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var generator = new GameObject("RainforestGenerator").AddComponent<RainforestMapGenerator>(); generator.Settings = settings;
            var camera = new GameObject("FreeFlyCamera").AddComponent<Camera>(); camera.tag = "MainCamera"; camera.nearClipPlane = .1f; camera.farClipPlane = 1000;
            camera.transform.position = new Vector3(100, 35, 60); camera.transform.rotation = Quaternion.Euler(20, 0, 0);
            camera.gameObject.AddComponent<AudioListener>(); camera.gameObject.AddComponent<RainforestFlyCamera>().Generator = generator;
            var light = new GameObject("Directional Light").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.2f; light.transform.rotation = Quaternion.Euler(45, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.35f, .38f, .4f);
            RenderSettings.fog = false; // Neutral, readable layout review; final lighting belongs to art/dressing.
            EditorSceneManager.SaveScene(scene, ScenePath); Selection.activeGameObject = generator.gameObject;
            Debug.Log("Rainforest setup complete. Play for seed 1; use Delivery Game > World > Rainforest Generator for tools.");
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/'); Folder(path.Substring(0, slash)); AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
        private static Material Material(string name, Color color)
        {
            string path = Root + "/Placeholders/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path); if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit"); if (shader == null) throw new InvalidOperationException("URP Lit not installed.");
            var material = new Material(shader) { name = name }; material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", .2f);
            AssetDatabase.CreateAsset(material, path); return material;
        }
        private static void Prefab(string name, Func<GameObject> make)
        {
            string path = Root + "/Placeholders/" + name + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var root = make();
            try
            {
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.sharedMesh == null || filter.sharedMesh.name != "RainforestRampMesh") continue;
                    string meshPath = Root + "/Placeholders/RainforestRampMesh.asset";
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                    if (mesh == null) { mesh = filter.sharedMesh; AssetDatabase.CreateAsset(mesh, meshPath); }
                    else UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                    filter.sharedMesh = mesh; filter.GetComponent<MeshCollider>().sharedMesh = mesh;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        [MenuItem("Delivery Game/World/Validate Rainforest seed 1")]
        public static void Validate()
        {
            string output = Path.GetFullPath("Docs/Terrain"); Directory.CreateDirectory(output);
            var report = new StringBuilder(); report.AppendLine("Rainforest generator version " + RainforestMapGenerator.GeneratorVersion);
            report.AppendLine("Unity " + Application.unityVersion + "; all measurements below were generated in this editor process.");
            report.AppendLine("Restart/play-mode comparison uses the saved hash baseline on subsequent Validate invocations.");
            Scene temporary = default;
            RainforestMapGenerator generator = null;
            var hashes = new List<string>(); bool all = true;
            try
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("Run validation outside play mode.");
                var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
                if (settings == null) throw new InvalidOperationException("Run DeliveryGame.World.EditorTools.RainforestSetup.Generate first.");
                // Preview scenes do not require saving or replacing an untitled user scene.
                // They also work in a fresh -executeMethod batch session.
                temporary = EditorSceneManager.NewPreviewScene();
                var root = new GameObject("RainforestValidation");
                SceneManager.MoveGameObjectToScene(root, temporary);
                generator = root.AddComponent<RainforestMapGenerator>();
                generator.Settings = settings; generator.GenerateOnPlay = false;
                foreach (string name in new[] { "seed-1.png", "seed-1-start.png" })
                    File.Delete(Path.Combine(output, name)); // Never leave a previous run's preview after a failure.
                foreach (int seed in new[] { 1 })
                {
                    try
                    {
                        int events = 0; Action<DeliveryGame.Shared.MapLayout> callback = _ => events++;
                        generator.MapReady += callback;
                        try { generator.Generate(seed); } finally { generator.MapReady -= callback; }
                        var result = RainforestValidation.Check(generator); result.Check("MapReady exactly once", events == 1, events.ToString());
                        result.Check("distinct seed hash", !hashes.Contains(generator.LayoutHash), generator.LayoutHash); hashes.Add(generator.LayoutHash);
                        report.AppendLine($"\nSEED {seed} HASH {generator.LayoutHash} {(result.Passed ? "PASS" : "FAIL")}"); report.AppendLine(result.ToString()); all &= result.Passed;
                        RainforestPreviews.TopDown(generator, Path.Combine(output, "seed-" + seed + ".png"));
                        if (seed == 1)
                        {
                            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                                report.AppendLine("GROUND PREVIEW SKIPPED: no graphics device (-nographics); top-down PNGs are generated from layout data.");
                            else
                            {
                                RainforestPreviews.Ground(generator, Path.Combine(output, "seed-1-start.png"));
                                report.AppendLine("GROUND PREVIEW saved: seed-1-start.png");
                            }
                        }
                    }
                    catch (Exception exception) { all = false; report.AppendLine($"\nSEED {seed} FAIL {exception}"); }
                }
                string baselinePath = Path.Combine(output, $"determinism-baseline-v{RainforestMapGenerator.GeneratorVersion}.txt"); var baseline = File.Exists(baselinePath) ? File.ReadAllLines(baselinePath) : Array.Empty<string>(); var current = new List<string>();
                foreach (int seed in new[] { 1 })
                {
                    try
                    {
                        generator.Generate(seed); string first = generator.LayoutHash; generator.Clear(); generator.Generate(seed); string second = generator.LayoutHash;
                        string row = seed + " " + first; current.Add(row);
                        bool match = first == second; all &= match;
                        report.AppendLine($"DETERMINISM {seed}: {first} / {second} {(match ? "PASS" : "FAIL")}");
                        if (baseline.Length > 0)
                        { bool persisted = Array.IndexOf(baseline, row) >= 0; all &= persisted; report.AppendLine("PERSISTED BASELINE " + seed + " " + (persisted ? "PASS" : "FAIL (version/settings change or nondeterminism)")); }
                    }
                    catch (Exception exception) { all = false; report.AppendLine("DETERMINISM " + seed + " FAIL " + exception); }
                }
                if (baseline.Length == 0 && current.Count == 1 && all) File.WriteAllLines(baselinePath, current);
                report.AppendLine("Restart the editor and rerun Validate; then use the inspector's play-mode baseline check. A same-process check cannot prove restart stability.");
            }
            catch (Exception exception) { all = false; report.AppendLine("VALIDATION FAIL " + exception); }
            finally
            {
                try
                {
                    if (generator != null) generator.Clear();
                    if (temporary.IsValid()) EditorSceneManager.ClosePreviewScene(temporary);
                }
                catch (Exception exception) { all = false; report.AppendLine("CLEANUP FAIL " + exception); }
                report.AppendLine("\nOVERALL " + (all ? "PASS" : "FAIL"));
                try { File.WriteAllText(Path.Combine(output, "validation.txt"), report.ToString()); }
                catch (Exception exception) { all = false; Debug.LogError("Cannot write rainforest validation report: " + exception); }
            }
            if (Application.isBatchMode) { EditorApplication.Exit(all ? 0 : 1); return; }
            if (!all) throw new InvalidOperationException("Rainforest validation failed. See Docs/Terrain/validation.txt.");
            Debug.Log("Rainforest validation passed. Report and previews: " + output);
        }
    }
}
