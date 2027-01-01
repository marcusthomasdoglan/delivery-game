using System;
using System.IO;
using System.Linq;
using System.Text;
using DeliveryGame.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeliveryGame.World.EditorTools
{
    public static partial class RainforestSetup
    {
        private const string ArtPrefabs = "Assets/Game/Art/Environment/Prefabs/";

        private static void ValidateArt(RainforestMapSettings settings, RainforestValidationResult result)
        {
            var serialized = new SerializedObject(settings);
            var missing = new StringBuilder();
            foreach (string slot in ForestKit.Slots)
                if (AssetDatabase.GetAssetPath(serialized.FindProperty(slot).objectReferenceValue) != ArtPrefabs + slot + ".prefab")
                    missing.Append(' ').Append(slot);
            result.Check("environment art slots", missing.Length == 0,
                missing.Length == 0 ? $"{ForestKit.Slots.Length} art prefabs" : "not using art:" + missing);
        }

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
                // Final art always wins. Placeholders only fill a slot that has none.
                var art = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPrefabs + ForestKit.Slots[i] + ".prefab");
                if (art)
                {
                    field.objectReferenceValue = art;
                    continue;
                }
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
            settings.HouseCount = 16;
            settings.HobbitHousePrefabs = new[] {
                HousePrefab(settings, "Hobbit_A", "hobbit_a", LayoutPlan.HobbitSpan, .39f * LayoutPlan.HobbitScale, 2.34f * LayoutPlan.HobbitScale, false),
                HousePrefab(settings, "Hobbit_B", "hobbit_b", LayoutPlan.HobbitSpan, .36f * LayoutPlan.HobbitScale, 2.01f * LayoutPlan.HobbitScale, false)
            };
            settings.TreehousePrefabs = new GameObject[0]; // Taken out of the forest. The art stays in the project.
            HouseSetup.Build(settings); // One house of its own for every name. They take the place of the burrows.
            SaveGroundCover(settings);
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

        // Rebuild in place so existing references and GUIDs survive a shape change.
        internal static void SaveGroundCover(RainforestMapSettings settings)
        {
            const string dir = Root + "/GroundCover";
            Folder(dir);
            T Save<T>(T asset, string extension) where T : Object
            {
                string path = dir + "/" + asset.name + extension;
                var existing = AssetDatabase.LoadAssetAtPath<T>(path);
                if (!existing)
                {
                    AssetDatabase.CreateAsset(asset, path);
                    return asset;
                }
                EditorUtility.CopySerialized(asset, existing);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            var meshes = new Mesh[GroundCoverKit.Meshes.Length];
            for (int i = 0; i < meshes.Length; i++) meshes[i] = Save(GroundCoverKit.Shape(i), ".asset");
            var materials = new Material[GroundCoverKit.Materials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = Save(GroundCoverKit.Surface(i, texture => Save(texture, ".asset")), ".mat");
                GroundCoverKit.EnableGlow(materials[i]);
                EditorUtility.SetDirty(materials[i]);
            }
            Material Keep(Material material)
            {
                material = Save(material, ".mat");
                GroundCoverKit.EnableGlow(material); EditorUtility.SetDirty(material);
                return material;
            }
            settings.FloorMaterials = new[] { Keep(FloorKit.Moss(texture => Save(texture, ".asset"))), Keep(FloorKit.Caps(texture => Save(texture, ".asset"))),
                Keep(FloorKit.GlowCaps(texture => Save(texture, ".asset"))) };
            settings.GroundCoverMeshes = meshes;
            settings.GroundCoverMaterials = materials;
        }

        private static Texture2D HouseTexture(string path)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Texture2D texture) return texture;

            // These four binary FBXs each store a single length-prefixed raw JPEG.
            // Use unique names even when the original embedded filenames coincide.
            string jpg = Path.ChangeExtension(path, ".jpg");
            if (!File.Exists(jpg))
            {
                byte[] bytes = File.ReadAllBytes(path);
                for (int i = 5; i < bytes.Length - 2; i++)
                {
                    if (bytes[i] != 255 || bytes[i+1] != 216 || bytes[i+2] != 255 || bytes[i-5] != 'R') continue;
                    int length = BitConverter.ToInt32(bytes, i-4);
                    if (length < 4 || length > bytes.Length-i || bytes[i+length-2] != 255 || bytes[i+length-1] != 217) continue;
                    using (var stream = File.Create(jpg)) stream.Write(bytes, i, length);
                    AssetDatabase.ImportAsset(jpg, ImportAssetOptions.ForceSynchronousImport);
                    break;
                }
            }
            var result = AssetDatabase.LoadAssetAtPath<Texture2D>(jpg);
            if (!result) throw new IOException("Missing base color in " + path);
            return result;
        }

        private static GameObject HousePrefab(RainforestMapSettings settings, string variant, string source,
            float span, float sink, float entrance, bool elevated)
        {
            const string dir = Root + "/Placeholders/Houses/";
            string path = dir + "Tripo/" + source + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) throw new IOException(path);
            var tint = ForestKit.Tint("B5BEB5");
            var mat = Material("Houses/M_House_" + variant, tint);
            mat.SetColor("_BaseColor", tint);
            mat.SetTexture("_BaseMap", HouseTexture(path));
            mat.SetFloat("_Smoothness", .08f); ForestThingSetup.Dress(mat, ForestThingSetup.Skin.House);
            EditorUtility.SetDirty(mat);

            var root = new GameObject("PF_House_" + variant);
            try
            {
                var pivot = RainforestPlaceholders.Marker("Model", root.transform, Vector3.zero);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, pivot);
                // Blender +X entrances import on Unity -X. Keep the FBX's own axis conversion.
                pivot.localRotation = Quaternion.Euler(0, 90, 0);
                var meshes = instance.GetComponentsInChildren<MeshRenderer>();
                if (meshes.Length == 0) throw new InvalidDataException(path);
                var bounds = meshes[0].bounds;
                foreach (var mesh in meshes)
                {
                    bounds.Encapsulate(mesh.bounds);
                    mesh.sharedMaterial = mat;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mesh);
                }
                // The two chimney peaks are left of the door, both canopy peaks behind
                // the trunk. Check the actual import in case the axis conversion flips.
                var peak = new Vector3(0, float.NegativeInfinity, 0);
                foreach (var filter in instance.GetComponentsInChildren<MeshFilter>())
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = filter.transform.TransformPoint(vertex);
                    if (point.y > peak.y) peak = point;
                }
                if (elevated ? peak.z > bounds.center.z : peak.x > bounds.center.x)
                {
                    pivot.localRotation = Quaternion.Euler(0, -90, 0);
                    bounds = meshes[0].bounds;
                    foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
                }
                float factor = span / Mathf.Max(bounds.size.x, bounds.size.z);
                pivot.localScale = Vector3.one * factor;
                pivot.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * factor - Vector3.up * sink;

                void Solid(float width, float rear, float front, float height)
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.center = new Vector3(0, height/2, (front+rear)/2);
                    box.size = new Vector3(width, height, front-rear);
                }
                float scale = elevated ? 1f : LayoutPlan.HobbitScale;
                if (elevated)
                {
                    Solid(4.6f, -3.3f, 1.2f, 5.8f);
                    Solid(1.45f, 1, entrance, 2.2f);
                }
                else Solid(7.4f * scale, -3 * scale, entrance, 3.6f * scale);
                RainforestPlaceholders.Marker("DeliveryPoint", root.transform, Vector3.forward * (entrance + 1.5f));
                RainforestPlaceholders.Marker("HouseSign", root.transform, new Vector3(1.15f * scale, 1.55f * scale, entrance+.25f * scale));
                var lamp = RainforestPlaceholders.Marker("DoorGlow", root.transform,
                    new Vector3(0, 1.9f * scale, entrance+scale)).gameObject.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.color = settings.DoorGlow;
                lamp.intensity = 3;
                lamp.range = 9 * scale;
                lamp.shadows = LightShadows.None;
                string output = dir + root.name + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, output);
                if (!prefab) throw new IOException(output);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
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
                ValidateArt(generator.Settings, result);
                ValidateHouses(generator, result);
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
        private static void ValidateHouses(RainforestMapGenerator generator, RainforestValidationResult result)
        {
            var data = generator.LayoutData;
            int named = 0, hobbits = 0, trees = 0;
            for (int i = 0; i < data.HousePads.Count; i++)
            {
                var pad = data.HousePads[i];
                bool tree = pad.Kind == HouseKind.Treehouse;
                if (tree) trees++;
                if (pad.Kind == HouseKind.Hobbit) hobbits++;
                var house = data.Terrain.transform.parent.Find("House_" + i);
                if (pad.Kind == HouseKind.Named) { named++; ValidateNamed(generator, pad, i, house, result); continue; }
                var slots = tree ? generator.Settings.TreehousePrefabs : generator.Settings.HobbitHousePrefabs;
                var prefab = pad.SlotIndex >= 0 && pad.SlotIndex < slots.Length ? slots[pad.SlotIndex] : null;
                bool complete = prefab && prefab.transform.Find("DeliveryPoint") && prefab.transform.Find("HouseSign")
                    && prefab.GetComponent<BoxCollider>() && house;
                float baseGap = float.PositiveInfinity, stairGap = float.PositiveInfinity;
                if (complete)
                {
                    float landing = house.InverseTransformPoint(pad.DropOff.position).z - 1.5f;
                    foreach (var filter in house.GetComponentsInChildren<MeshFilter>())
                    foreach (var v in filter.sharedMesh.vertices)
                    {
                        Vector3 world = filter.transform.TransformPoint(v);
                        var q = house.InverseTransformPoint(world);
                        if (q.y > 1) continue;
                        float gap = world.y - generator.Dressing.Ground(world);
                        if (Mathf.Abs(q.x) < 1.6f && Mathf.Abs(q.z) < 2) baseGap = Mathf.Min(baseGap, gap);
                        if (Mathf.Abs(q.x) < .75f && Mathf.Abs(q.z - landing) < .45f) stairGap = Mathf.Min(stairGap, gap);
                    }
                }
                bool grounded = baseGap <= .08f && (!tree || stairGap <= .08f);
                result.Check($"house {i} {pad.Kind} / grounding", complete && grounded,
                    $"{(prefab ? prefab.name : "missing")} base gap {baseGap:F2} m" +
                    (tree ? $", stair gap {stairGap:F2} m" : ""));
            }
            bool own = generator.Settings.HouseDesigns.Length > 0;
            result.Check(own ? "all houses of their own" : "all burrows", data.HousePads.Count == generator.Settings.HouseCount && (own ? named : hobbits) == data.HousePads.Count,
                $"named={named}, hobbit={hobbits}, treehouse={trees}");
        }
        // The right model for the name, standing on the ground on all sides, with a door that can be reached.
        private static void ValidateNamed(RainforestMapGenerator generator, HousePad pad, int i, Transform house, RainforestValidationResult result)
        {
            var designs = generator.Settings.HouseDesigns; var prefab = pad.SlotIndex >= 0 && pad.SlotIndex < designs.Length ? designs[pad.SlotIndex].Prefab : null;
            bool complete = house && prefab && prefab.name == "PF_Env_House_" + pad.Label.Split(' ')[0] && prefab.GetComponentInChildren<MeshCollider>()
                && house.Find("DeliveryPoint") && house.GetComponentsInChildren<Transform>().Any(t => t.name == "HouseSign");
            var gaps = new[] { 9f, 9f, 9f, 9f }; float step = 9;
            if (complete)
            {
                foreach (var v in house.Find("Model").GetComponentInChildren<MeshFilter>().sharedMesh.vertices)
                {
                    if (v.y > 1) continue; var world = house.TransformPoint(v); int side = (v.x > 0 ? 1 : 0) + (v.z > 0 ? 2 : 0);
                    gaps[side] = Mathf.Min(gaps[side], world.y - generator.Dressing.Ground(world));
                }
                var at = pad.DropOff.position; step = Mathf.Abs(at.y - generator.Dressing.Ground(at));
            }
            result.Check($"house {i} {pad.Label}", complete && gaps.Max() <= .08f && step < .6f,
                $"{(prefab ? prefab.name : "missing")}, corners {string.Join(" ", gaps.Select(g => g.ToString("F2")))} m above the ground, door {step:F2} m above it");
        }

        private static string Shot(string name) => "Docs/Terrain/dressing-" + name + "-seed1.png";
        private static void Capture(RainforestMapGenerator generator, StringBuilder report)
        {
            var d = generator.LayoutData;
            var forest = generator.Dressing;
            var camera = new GameObject("Seed 1 camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = generator.Settings.Day.Horizon;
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
                if (aerial) camera.clearFlags = CameraClearFlags.SolidColor; else forest.Renderer.ShowSky(camera);
                if (!aerial) point.y = Mathf.Max(forest.Ground(point),generator.Plan.ShoreAt(point) <= 0 ? generator.Settings.WaterLevel : 0)+generator.Settings.CameraHeight;
                camera.transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction,
                    name == "topdown" ? Vector3.forward : Vector3.up));
                forest.Renderer.Draw(camera,aerial);
                if (GraphicsSettings.currentRenderPipeline != null)
                    RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination = target });
                else camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,1920,1080),0,0);
                if (name == "topdown")
                {
                    var pixels = image.GetPixels32();
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        var c = pixels[i];
                        byte Lift(byte value) => (byte)Mathf.RoundToInt(255 * Mathf.Pow(value / 255f, .68f));
                        pixels[i] = new Color32(Lift(c.r), Lift(c.g), Lift(c.b), 255);
                    }
                    image.SetPixels32(pixels);
                }
                image.Apply();
                File.WriteAllBytes(Shot(name),image.EncodeToPNG());
                report.AppendLine(Shot(name) + " at " + point);
            }
            try
            {
                target.Create();
                camera.targetTexture = target;
                camera.orthographic = true;
                camera.orthographicSize = 412;
                View("topdown",new Vector3(400,500,400),Vector3.down,true);
                camera.orthographicSize = 440;
                View("aerial",new Vector3(400,830,-300),new Vector3(0,-800,700),true);
                camera.orthographic = false;
                var path = d.Tracks[0].Points;
                View("eye-clearing",d.PlayerSpawn.position,path[10]-d.PlayerSpawn.position);
                var nearby = d.HousePads[0];
                void Front(string name, HousePad pad, float distance, float pitch)
                {
                    var eye = forest.PreviewFront(pad,distance);
                    var look = pad.Center-eye;
                    look.y = 0;
                    View(name,eye,look.normalized+Vector3.up*pitch);
                }
                Front("eye-trail",nearby,20,0);
                View("eye-darkzone",forest.DarkView,forest.DarkDirection);
                // Look into a bend at courier height, before the far end comes into view.
                foreach (var way in generator.Plan.Ways)
                {
                    var points = way.Points;
                    if (points.Length < 6) continue;
                    var eye = points[1];
                    var middle = points[points.Length/2];
                    if (LayoutGeometry.SegmentDistance(middle,points[0],points[points.Length-1],out _) < way.Half+1 ||
                        forest.Overgrown(eye,1.2f) || generator.Plan.ShoreAt(eye) < 25) continue;
                    View("eye-bend",eye,middle-eye);
                    break;
                }
                var h = d.HousePads[0];
                Front("eye-house",h,10,.13f);
                // Walking into a bush: its leaves fade bit by bit the closer and deeper one gets.
                var bush = forest.PreviewBush(h.Center,out float bushReach); var through = (h.Center-bush).normalized; through.y = 0;
                View("eye-bush-far",bush-through*(bushReach+2.5f),through); View("eye-bush-before",bush-through*(bushReach*1.25f),through);
                View("eye-bush-edge",bush-through*(bushReach*.85f),through); View("eye-bush-inside",bush-through*(bushReach*.4f),through);
                HousePad burrow = null, tree = null;
                foreach (var pad in d.HousePads)
                {
                    if (pad.Kind != HouseKind.Treehouse && burrow == null) burrow = pad;
                    if (pad.Kind == HouseKind.Treehouse && (tree == null || pad.SlotIndex == 0)) tree = pad;
                }
                if (burrow != null)
                    Front("eye-hobbit",burrow,14,.18f);
                if (tree != null)
                {
                    camera.fieldOfView = 87;
                    Front("eye-treehouse",tree,12,.3f);
                    camera.fieldOfView = 67;
                }
                var river = d.Rivers[0].Centerline;
                int j = river.Points.Count/3;
                Vector3 along = (river.Points[j+1]-river.Points[j-1]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up,along);
                Vector3 bankEye = river.Points[j]+side*(river.HalfAt(j)+2.3f), bankLook = along-side;
                forest.PreviewView(true,ref bankEye,ref bankLook);
                View("eye-river",bankEye,bankLook);
                var lianaShots = new System.Collections.Generic.List<(string,Vector3,Vector3)>();
                forest.PreviewLianas(lianaShots);
                forest.PreviewBamboo(lianaShots);
                foreach (var (name,eye,look) in lianaShots) View(name,eye,look);
                var riverEye = d.Rivers[0].Centerline.Points[3]; var riverLook = d.Rivers[0].Centerline.Points[14]-riverEye; riverLook.y = 0;
                foreach (var (time,phase,progress) in new[] { ("day",DayPhase.Day,.25f), ("golden",DayPhase.Day,1f),
                    ("dusk",DayPhase.Dusk,.55f), ("nightfall",DayPhase.Dusk,.85f), ("night",DayPhase.Night,.5f), ("dawn",DayPhase.Dawn,.5f) })
                {
                    generator.ShowTime(phase,progress);
                    View("time-"+time+"-river",riverEye,riverLook.normalized+Vector3.up*.12f);
                    Front("time-"+time+"-house",nearby,14,.1f);
                    View("time-"+time+"-forest",path[path.Count/2],path[path.Count/2+4]-path[path.Count/2]+Vector3.up*.6f);
                }
                generator.ShowTime(DayPhase.Day,.25f);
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
