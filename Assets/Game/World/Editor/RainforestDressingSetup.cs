using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeliveryGame.World.EditorTools
{
    public static partial class RainforestSetup
    {
        [MenuItem("Delivery Game/World/Set up rainforest dressing")]
        public static void GenerateDressing()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit play mode first.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
            if (!settings || !File.Exists(ScenePath))
            {
                Generate();
                settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
            }
            const string dir = Root + "/Placeholders/";
            Mesh SaveMesh(Mesh mesh)
            {
                string path = dir+mesh.name+".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (!existing)
                {
                    AssetDatabase.CreateAsset(mesh,path);
                    return mesh;
                }
                EditorUtility.CopySerialized(mesh,existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            Material Swatch(string hex)
            {
                var mat = Material("M_Env_Rich_" + hex + "Placeholder",ForestKit.Tint(hex));
                mat.enableInstancing = true;
                mat.SetFloat("_Cull",0);
                mat.SetFloat("_Smoothness",.05f);
                EditorUtility.SetDirty(mat);
                return mat;
            }
            var serialized = new SerializedObject(settings);
            for (int i = 0; i < ForestKit.Slots.Length; i++)
            {
                var field = serialized.FindProperty(ForestKit.Slots[i]);
                if (field.objectReferenceValue && !ForestKit.Legacy((GameObject)field.objectReferenceValue)) continue;
                string name = ForestKit.Slots[i] + "RichPlaceholder";
                Prefab(name,() => ForestKit.Make(i,SaveMesh,Swatch));
                field.objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(dir + name + ".prefab");
                if (!field.objectReferenceValue) throw new IOException("Missing " + name);
            }
            for (int i = 0; i < ForestKit.Layers.Length; i++)
            {
                var field = serialized.FindProperty(ForestKit.Layers[i]);
                if (field.objectReferenceValue) continue;
                string path = dir + ForestKit.Layers[i] + "Placeholder.terrainlayer";
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (!layer)
                {
                    layer = ForestKit.Layer(i);
                    AssetDatabase.CreateAsset(layer,path);
                    AssetDatabase.AddObjectToAsset(layer.diffuseTexture,layer);
                    EditorUtility.SetDirty(layer);
                }
                field.objectReferenceValue = layer;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!settings.Water) settings.Water = Material("M_Env_RiverWaterPlaceholder",settings.WaterColor);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            foreach (var obj in scene.GetRootGameObjects())
            {
                var generator = obj.GetComponentInChildren<RainforestMapGenerator>();
                if (!generator) continue;
                generator.Settings = settings;
                generator.TestSeed = 1;
                generator.GenerateOnPlay = true;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException(ScenePath);
                return;
            }
            throw new InvalidOperationException("Test generator missing.");
        }

        [MenuItem("Delivery Game/World/Validate rainforest dressing")]
        public static void ValidateDressing()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            const string output = "Docs/Terrain";
            var report = new StringBuilder("Rainforest dressing, seed 1\n");
            bool passed = false;
            RainforestMapGenerator generator = null;
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit play mode first.");
                Directory.CreateDirectory(output);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                generator = new GameObject("Dressing validation").AddComponent<RainforestMapGenerator>();
                generator.Settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
                generator.Generate(1);
                var hash = generator.Dressing.Hash;
                var layout = generator.LayoutHash;
                report.AppendLine($"First generation {generator.LastGenerationMilliseconds:F1} ms");
                generator.Generate(1);
                var result = RainforestValidation.Check(generator);
                result.Check("repeat layout and dressing",hash == generator.Dressing.Hash && layout == generator.LayoutHash,
                    $"{layout}/{hash:X16} and {generator.LayoutHash}/{generator.Dressing.Hash:X16}");
                generator.Dressing.Validate(result);
                report.AppendLine(result.ToString());
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    report.AppendLine("Previews skipped (-nographics). Run ValidateDressing in the editor with graphics.");
                else
                {
                    if (!SystemInfo.supportsInstancing) throw new NotSupportedException("GPU instancing unavailable.");
                    Capture(generator,report);
                }
                passed = result.Passed;
            }
            catch (Exception e) { report.AppendLine("FAIL " + e); }
            finally
            {
                try
                {
                    if (generator) Object.DestroyImmediate(generator.gameObject);
                    if (!Application.isBatchMode && previous.Length > 0 && !string.IsNullOrEmpty(previous[0].path))
                        EditorSceneManager.RestoreSceneManagerSetup(previous);
                }
                catch (Exception e) { passed = false; report.AppendLine("FAIL cleanup " + e); }
                report.AppendLine(passed ? "OVERALL PASS" : "OVERALL FAIL");
                try { File.WriteAllText(output + "/dressing-validation.txt",report.ToString()); }
                catch (Exception e) { passed = false; Debug.LogException(e); }
                if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
            }
            if (!passed && !Application.isBatchMode) throw new InvalidOperationException(report.ToString());
            Debug.Log(report.ToString());
        }
        private static string Shot(string name) => "Docs/Terrain/dressing-" + name + "-seed1.png";
        private static void Capture(RainforestMapGenerator generator, StringBuilder report)
        {
            var d = generator.LayoutData;
            var forest = generator.Dressing;
            var camera = new GameObject("Seed 1 camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = generator.Settings.Fog;
            camera.nearClipPlane = .08f;
            camera.farClipPlane = 1100;
            camera.fieldOfView = 67;
            var target = new RenderTexture(1920,1080,24);
            var image = new Texture2D(1920,1080,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            bool fog = RenderSettings.fog;
            void View(string name, Vector3 point, Vector3 direction, bool aerial = false)
            {
                RenderSettings.fog = !aerial;
                if (!aerial) point.y = forest.Ground(point)+1.02f;
                camera.transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction,
                    name == "topdown" ? Vector3.forward : Vector3.up));
                forest.Renderer.Draw(camera,aerial);
                if (GraphicsSettings.currentRenderPipeline != null)
                    RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination = target });
                else camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,1920,1080),0,0);
                image.Apply();
                File.WriteAllBytes(Shot(name),image.EncodeToPNG());
                report.AppendLine(Shot(name) + " at " + point);
            }
            try
            {
                target.Create();
                camera.targetTexture = target;
                camera.orthographic = true;
                camera.orthographicSize = 212;
                View("topdown",new Vector3(200,500,200),Vector3.down,true);
                camera.orthographicSize = 224;
                View("aerial",new Vector3(200,430,-150),new Vector3(0,-415,350),true);
                camera.orthographic = false;
                var path = d.Tracks[0].Points;
                int k = path.Count/2;
                View("eye-clearing",d.PlayerSpawn.position,path[10]-d.PlayerSpawn.position);
                Vector3 trailEye = path[k], trailLook = path[k+4]-path[k];
                forest.PreviewView(false,ref trailEye,ref trailLook);
                View("eye-trail",trailEye,trailLook);
                View("eye-darkzone",forest.DarkView,forest.DarkDirection);
                var h = d.HousePads[0];
                View("eye-house",h.Center+h.Forward*10,-h.Forward+Vector3.up*.13f);
                var river = d.Rivers[0].Centerline;
                int j = river.Points.Count/3;
                Vector3 along = (river.Points[j+1]-river.Points[j-1]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up,along);
                Vector3 bankEye = river.Points[j]+side*(river.Width*.5f+2.3f), bankLook = along-side;
                forest.PreviewView(true,ref bankEye,ref bankLook);
                View("eye-river",bankEye,bankLook);
            }
            finally
            {
                RenderSettings.fog = fog;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
