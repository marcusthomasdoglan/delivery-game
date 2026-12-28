using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryGame.Art.Environment.Editor
{
    /// <summary>
    /// Builds the rainforest environment prefabs from the FBX and PNG files written by
    /// ArtSource/Environment/Rainforest/blender/process_rainforest_pack.py. Safe to run again.
    /// </summary>
    public static class RainforestEnvironmentPrefabSetup
    {
        private const string Root = "Assets/Game/Art/Environment";
        private const string ReportPath = "ArtSource/Environment/Rainforest/blender/process_report.json";
        private const string LitShader = "Universal Render Pipeline/Lit";
        private const float Smoothness = .08f;

        private enum Shape { None, Trunk, Box, Log }

        private readonly struct Item
        {
            public readonly string Name;
            public readonly Shape Shape;
            public readonly bool DoubleSided;

            public Item(string name, Shape shape, bool doubleSided = false)
            {
                Name = name;
                Shape = shape;
                DoubleSided = doubleSided;
            }

            public string Prefab => "PF_Env_" + Name;
            public string ModelPath => $"{Root}/Models/PF_Env_{Name}.fbx";
            public string TexturePath => $"{Root}/Textures/T_Env_{Name}_BaseColor.png";
            public string MaterialPath => $"{Root}/Materials/M_Env_{Name}.mat";
            public string PrefabPath => $"{Root}/Prefabs/PF_Env_{Name}.prefab";
        }

        private static readonly Item[] Items =
        {
            // The 13 RainforestMapSettings slots
            new Item("CanopyTree_A", Shape.Trunk),
            new Item("CanopyTree_B", Shape.Trunk),
            new Item("Palm_A", Shape.Trunk, true),
            new Item("Broadleaf_A", Shape.None, true),
            new Item("Bush_A", Shape.None, true),
            new Item("Fern_A", Shape.None, true),
            new Item("Undergrowth_A", Shape.None, true),
            new Item("Rock_L_A", Shape.Box),
            new Item("Rock_L_B", Shape.Box),
            new Item("Rock_S_A", Shape.Box),
            new Item("WaterPlant_A", Shape.None, true),
            new Item("FallenLog_A", Shape.Log),
            new Item("Vine_A", Shape.None, true),
            // Extra variety
            new Item("Tree_Fig_A", Shape.Trunk),
            new Item("Tree_Understory_A", Shape.Trunk),
            new Item("Bush_B", Shape.None, true),
            new Item("Bush_C", Shape.None, true),
            new Item("Bush_D", Shape.None, true),
            new Item("Plant_Heliconia_A", Shape.None, true),
            new Item("Rock_M_A", Shape.Box),
            new Item("FallenLog_B", Shape.Log),
            new Item("Vine_B", Shape.None, true),
            new Item("Stump_A", Shape.Box),
            new Item("RootCluster_A", Shape.Box),
        };

#pragma warning disable 0649 // Filled by JsonUtility
        [Serializable] private class Report { public ReportModel[] models; }

        [Serializable]
        private class ReportModel
        {
            public string name;
            public bool target_vertical;
            public float target_m;
            public float[] final_size_m;
        }
#pragma warning restore 0649

        [MenuItem("DeliveryGame/Art/Build Rainforest Environment Prefabs")]
        public static void Build()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var item in Items)
            foreach (var path in new[] { item.ModelPath, item.TexturePath })
                if (!File.Exists(path)) throw new FileNotFoundException("Run process_rainforest_pack.py first. Missing " + path);

            foreach (var folder in new[] { "Materials", "Prefabs" })
                if (!AssetDatabase.IsValidFolder($"{Root}/{folder}")) AssetDatabase.CreateFolder(Root, folder);

            foreach (var item in Items)
            {
                ImportModel(item.ModelPath);
                BuildPrefab(item, BuildMaterial(item));
            }
            AssetDatabase.SaveAssets();
        }

        [MenuItem("DeliveryGame/Art/Verify Rainforest Environment Prefabs")]
        public static void VerifyMenu() => Verify();

        public static void BuildBatch() => RunBatch(() =>
        {
            Build();
            return Verify();
        });

        public static void VerifyBatch() => RunBatch(Verify);

        private static void RunBatch(Func<bool> work)
        {
            bool passed = false;
            try { passed = work(); }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.LogError("RAINFOREST_ENV_VERIFY FAIL\n" + e.Message);
            }
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }

        private static void ImportModel(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            string before = EditorJsonUtility.ToJson(importer);
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.addCollider = false;
            if (EditorJsonUtility.ToJson(importer) != before) importer.SaveAndReimport();
        }

        private static void ImportTexture(string path)
        {
            bool normal = path.EndsWith("_Normal.png", StringComparison.Ordinal);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            string before = EditorJsonUtility.ToJson(importer);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = path.EndsWith("_BaseColor.png", StringComparison.Ordinal)
                || path.EndsWith("_Emission.png", StringComparison.Ordinal);
            importer.maxTextureSize = 2048;
            if (EditorJsonUtility.ToJson(importer) != before) importer.SaveAndReimport();
        }

        private static Material BuildMaterial(Item item)
        {
            foreach (var path in Directory.GetFiles(Root + "/Textures", $"T_Env_{item.Name}_*.png"))
                ImportTexture(path.Replace('\\', '/'));

            var shader = Shader.Find(LitShader);
            if (!shader) throw new InvalidOperationException("Shader not found: " + LitShader);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(item.TexturePath);
            if (!texture) throw new IOException("Texture did not import: " + item.TexturePath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(item.MaterialPath);
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, item.MaterialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0);
            material.SetFloat("_Smoothness", Smoothness);
            material.SetFloat("_Surface", 0);
            material.SetFloat("_Cull", item.DoubleSided ? 0 : 2);
            material.doubleSidedGI = item.DoubleSided;
            material.DisableKeyword("_EMISSION");
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void BuildPrefab(Item item, Material material)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(item.ModelPath);
            if (!model) throw new IOException("Model did not import: " + item.ModelPath);
            var root = new GameObject(item.Prefab);
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                instance.name = "Model";
                foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
                {
                    renderer.sharedMaterials = Enumerable.Repeat(material, Mathf.Max(1, renderer.sharedMaterials.Length)).ToArray();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                AddCollider(root, item.Shape);
                if (!PrefabUtility.SaveAsPrefabAsset(root, item.PrefabPath)) throw new IOException(item.PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void AddCollider(GameObject root, Shape shape)
        {
            if (shape == Shape.None) return;
            var points = Vertices(root);
            var x = Sorted(points.Select(p => p.x));
            var y = Sorted(points.Select(p => p.y));
            var z = Sorted(points.Select(p => p.z));
            switch (shape)
            {
                case Shape.Trunk:
                    FitTrunk(root.AddComponent<CapsuleCollider>(), points, y[y.Length - 1]);
                    break;
                case Shape.Box:
                {
                    // Skip the outermost vertices so moss tufts and root tips do not inflate the box.
                    var min = new Vector3(At(x, .04f), 0, At(z, .04f));
                    var max = new Vector3(At(x, .96f), At(y, .97f), At(z, .96f));
                    var box = root.AddComponent<BoxCollider>();
                    box.center = (min + max) / 2;
                    box.size = max - min;
                    break;
                }
                case Shape.Log:
                {
                    bool alongX = x[x.Length - 1] - x[0] >= z[z.Length - 1] - z[0];
                    var length = alongX ? x : z;
                    var across = alongX ? z : x;
                    float from = At(length, .005f), to = At(length, .995f);
                    float left = At(across, .05f), right = At(across, .95f), top = At(y, .95f);
                    float middle = (from + to) / 2, side = (left + right) / 2;
                    float radius = (right - left + top) / 4;
                    var capsule = root.AddComponent<CapsuleCollider>();
                    capsule.direction = alongX ? 0 : 2;
                    capsule.radius = radius;
                    capsule.height = Mathf.Max(to - from, radius * 2);
                    capsule.center = alongX ? new Vector3(middle, top / 2, side) : new Vector3(side, top / 2, middle);
                    break;
                }
            }
        }

        /// <summary>
        /// Measures thin horizontal slices. Trunk slices are narrow and the canopy ones are wide, so the
        /// narrower lower slices give the trunk, and the first clearly wider one above it is the canopy.
        /// </summary>
        private static void FitTrunk(CapsuleCollider capsule, List<Vector3> points, float height)
        {
            const int slices = 24;
            var found = new List<(float top, Vector2 center, float radius)>();
            for (int i = 0; i < slices; i++)
            {
                float low = height * i / slices, high = height * (i + 1) / slices;
                var slice = points.Where(p => p.y >= low && p.y < high).ToList();
                if (slice.Count < 8) continue;
                var center = new Vector2(At(Sorted(slice.Select(p => p.x)), .5f), At(Sorted(slice.Select(p => p.z)), .5f));
                var spread = Sorted(slice.Select(p => Vector2.Distance(center, new Vector2(p.x, p.z))));
                found.Add((high, center, At(spread, .7f)));
            }
            // Leave out the root flare below 8% and anything above the middle.
            var lower = found.Where(s => s.top > height * .08f && s.top <= height * .5f).OrderBy(s => s.radius).ToList();
            if (lower.Count == 0) throw new InvalidDataException(capsule.name + ": no trunk vertices found");
            var trunk = lower.Take((lower.Count + 1) / 2).ToList();
            float radius = trunk[trunk.Count / 2].radius;
            float highestTrunk = trunk.Max(s => s.top);
            float top = height * .9f;
            foreach (var slice in found)
                if (slice.top > highestTrunk && slice.radius > radius * 2.5f)
                {
                    top = slice.top - height / slices;
                    break;
                }
            capsule.direction = 1;
            capsule.radius = radius;
            capsule.height = Mathf.Max(top, radius * 2);
            capsule.center = new Vector3(trunk.Average(s => s.center.x), capsule.height / 2, trunk.Average(s => s.center.y));
        }

        private static float[] Sorted(IEnumerable<float> values)
        {
            var result = values.ToArray();
            Array.Sort(result);
            return result;
        }

        private static float At(float[] sorted, float fraction) =>
            sorted[Mathf.Clamp(Mathf.RoundToInt((sorted.Length - 1) * fraction), 0, sorted.Length - 1)];

        private static List<Vector3> Vertices(GameObject root)
        {
            var result = new List<Vector3>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh)
                    result.AddRange(filter.sharedMesh.vertices.Select(v =>
                        root.transform.InverseTransformPoint(filter.transform.TransformPoint(v))));
            if (result.Count == 0) throw new InvalidDataException(root.name + " has no vertices");
            return result;
        }

        private static bool Verify()
        {
            var expected = File.Exists(ReportPath)
                ? JsonUtility.FromJson<Report>(File.ReadAllText(ReportPath)).models.ToDictionary(m => m.name)
                : new Dictionary<string, ReportModel>();
            var log = new StringBuilder();
            int failed = 0;
            foreach (var item in Items)
            {
                var problems = new List<string>();
                string details = "";
                try { details = Check(item, expected, problems); }
                catch (Exception e) { problems.Add(e.Message); }
                if (problems.Count > 0) failed++;
                log.AppendLine($"{(problems.Count == 0 ? "OK  " : "FAIL")} {item.Prefab} {details} {string.Join("; ", problems)}");
            }
            if (failed == 0) Debug.Log($"RAINFOREST_ENV_VERIFY OK ({Items.Length} prefabs)\n{log}");
            else Debug.LogError($"RAINFOREST_ENV_VERIFY FAIL ({failed} of {Items.Length})\n{log}");
            return failed == 0;
        }

        private static string Check(Item item, Dictionary<string, ReportModel> expected, List<string> problems)
        {
            void Need(bool condition, string problem) { if (!condition) problems.Add(problem); }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.PrefabPath);
            if (!prefab)
            {
                problems.Add("prefab missing");
                return "";
            }
            Need(prefab.name == item.Prefab, "wrong root name");
            Need(prefab.transform.localPosition == Vector3.zero && prefab.transform.localRotation == Quaternion.identity
                && prefab.transform.localScale == Vector3.one, "root transform is not identity");

            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            Need(filters.Length > 0 && filters.All(f => f.sharedMesh), "mesh missing");
            Need(filters.All(f => (f.transform.lossyScale - Vector3.one).magnitude < .001f), "model scale is not 1");
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Need(renderers.Length > 0, "no renderer");
            foreach (var material in renderers.SelectMany(r => r.sharedMaterials))
            {
                Need(material, "null material");
                if (!material) continue;
                Need(material.shader && material.shader.name == LitShader, "not URP Lit");
                Need(material.GetTexture("_BaseMap"), "no base map");
                Need(AssetDatabase.GetAssetPath(material) == item.MaterialPath, "wrong material " + material.name);
            }

            var points = Vertices(prefab);
            Vector3 min = points[0], max = points[0];
            foreach (var p in points)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var size = max - min;
            var center = (min + max) / 2;
            float tolerance = Mathf.Max(.01f, size.magnitude * .002f);
            Need(Mathf.Abs(min.y) <= tolerance, $"base at {min.y:F3}");
            Need(Mathf.Abs(center.x) <= tolerance && Mathf.Abs(center.z) <= tolerance, "pivot is not centered");

            if (expected.TryGetValue(item.Prefab, out var target) && target.final_size_m?.Length == 3)
            {
                float measured = target.target_vertical ? size.y : Mathf.Max(size.x, size.z);
                Need(Mathf.Abs(measured - target.target_m) <= target.target_m * .01f, $"target {target.target_m:F2} m, got {measured:F2} m");
                var wanted = new Vector3(target.final_size_m[0], target.final_size_m[1], target.final_size_m[2]);
                Need((size - wanted).magnitude <= wanted.magnitude * .01f, $"expected size {wanted:F2}, check the axes");
            }
            else problems.Add("no entry in " + ReportPath);

            var colliders = prefab.GetComponentsInChildren<Collider>(true);
            Need(colliders.Length == (item.Shape == Shape.None ? 0 : 1), $"{colliders.Length} colliders");
            var text = new StringBuilder($"size {size.x:F2} x {size.y:F2} x {size.z:F2} m, base {min.y:F3}, ");
            if (colliders.Length == 0) text.Append("no collider");
            foreach (var collider in colliders)
            {
                Need(collider.gameObject == prefab, "collider is not on the root");
                Need(!collider.isTrigger, "collider is a trigger");
                if (collider is CapsuleCollider capsule)
                {
                    text.Append($"capsule axis {"XYZ"[capsule.direction]} radius {capsule.radius:F2} height {capsule.height:F2} at {capsule.center:F2}");
                    Need(capsule.radius > .02f, "capsule is too thin");
                    if (item.Shape == Shape.Trunk)
                    {
                        Need(capsule.direction == 1, "trunk capsule is not vertical");
                        Need(capsule.radius <= .3f * Mathf.Min(size.x, size.z), "trunk capsule is canopy-sized");
                    }
                    else Need(item.Shape == Shape.Log && capsule.direction == (size.x >= size.z ? 0 : 2), "wrong capsule axis");
                }
                else if (collider is BoxCollider box)
                {
                    text.Append($"box {box.size:F2} at {box.center:F2}");
                    Need(item.Shape == Shape.Box && Mathf.Min(box.size.x, box.size.y, box.size.z) > .02f, "unexpected box");
                }
                else problems.Add("unexpected " + collider.GetType().Name);
            }
            return text.ToString();
        }
    }
}
