using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    public static partial class RainforestSetup
    {
        // Same value as LENGTH in ArtSource/Environment/Rainforest/blender/process_liana.py.
        private const float LianaLength = 1.9f;

        // Bakes the liana FBX into the straight +Z piece that LianaKit bends, and assigns it to the map settings.
        [MenuItem("Delivery Game/World/Set up liana model")]
        public static void SetUpLiana()
        {
            const string art = "Assets/Game/Art/Environment/";
            const string model = art + "Models/PF_Env_Liana_A.fbx", texture = art + "Textures/T_Env_Liana_A_BaseColor.png";
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(model);
            if (!importer) throw new IOException("Run process_liana.py first. Missing " + model);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = true;
            importer.SaveAndReimport();
            var image = (TextureImporter)AssetImporter.GetAtPath(texture);
            image.maxTextureSize = 1024;
            image.SaveAndReimport();

            string materialPath = art + "Materials/M_Env_Liana_A.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material,materialPath);
            }
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(texture));
            material.SetColor("_BaseColor",Color.white);
            material.SetFloat("_Metallic",0);
            material.SetFloat("_Smoothness",.08f);
            material.SetFloat("_Cull",0);
            material.doubleSidedGI = true;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);

            var filter = AssetDatabase.LoadAssetAtPath<GameObject>(model).GetComponentInChildren<MeshFilter>();
            var mesh = new Mesh();
            mesh.CombineMeshes(new[] { new CombineInstance { mesh = filter.sharedMesh,
                transform = Matrix4x4.Rotate(Quaternion.Euler(90,0,0))*filter.transform.localToWorldMatrix } });
            mesh.name = "LianaPiece_A";
            var b = mesh.bounds;
            if (b.min.z > 0 || b.max.z < LianaLength || b.size.z > LianaLength*1.15f || Mathf.Max(b.size.x,b.size.y) > .6f)
                throw new IOException("The liana piece has the wrong size or direction: " + b);
            string meshPath = art + "Models/LianaPiece_A.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing) { EditorUtility.CopySerialized(mesh,existing); EditorUtility.SetDirty(existing); }
            else AssetDatabase.CreateAsset(existing = mesh,meshPath);

            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(SettingsPath);
            settings.LianaPiece = existing;
            settings.LianaMaterial = material;
            settings.LianaPieceLength = LianaLength;
            var trees = new List<TrunkShape>();
            var fields = new SerializedObject(settings);
            for (int i = 0; i < ForestKit.Slots.Length; i++)
                if (ForestKit.Slots[i].Contains("Tree_") || ForestKit.Slots[i].Contains("Palm_")) trees.Add(MeasureTrunk(i,(GameObject)fields.FindProperty(ForestKit.Slots[i]).objectReferenceValue));
            settings.TrunkShapes = trees.ToArray();
            RootSetup.Fill(settings);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"LIANA SETUP OK {mesh.GetIndexCount(0)/3} triangles, bounds {b}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        // Follows each trunk upward through the real tree mesh, so lianas meet the wood where trunks curve or thin out.
        private static TrunkShape MeasureTrunk(int slot, GameObject prefab)
        {
            var capsule = prefab.GetComponentInChildren<CapsuleCollider>(true);
            float top = capsule.center.y+capsule.height/2, wide = capsule.radius;
            var center = new Vector2(capsule.center.x,capsule.center.z);
            const int steps = 24;
            var rings = new Vector3[steps+1];
            int first = -1;
            var segments = new List<(Vector2,Vector2)>();
            for (int i = 0; i <= steps; i++)
            {
                float y = Mathf.Max(.05f,top*i/steps);
                segments.Clear();
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    var group = prefab.GetComponent<LODGroup>();
                    if (group && System.Array.IndexOf(group.GetLODs()[0].renderers,filter.GetComponent<Renderer>()) < 0) continue;
                    var v = filter.sharedMesh.vertices; var t = filter.sharedMesh.triangles;
                    var matrix = prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    for (int k = 0; k < v.Length; k++) v[k] = matrix.MultiplyPoint3x4(v[k]);
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        int found = 0;
                        Vector2 a = default, b = default;
                        for (int e = 0; e < 3 && found < 2; e++)
                        {
                            var p = v[t[k+e]]; var q = v[t[k+(e+1)%3]];
                            if (p.y < y == q.y < y) continue;
                            var cut = Vector3.Lerp(p,q,(y-p.y)/(q.y-p.y));
                            if (found++ == 0) a = new Vector2(cut.x,cut.z); else b = new Vector2(cut.x,cut.z);
                        }
                        if (found == 2) segments.Add((a,b));
                    }
                }
                // The point deepest inside the wood, near the one below. Branches and leaves are thinner, so they lose.
                bool Inside(Vector2 p)
                {
                    int votes = 0;
                    for (int d = 0; d < 5; d++)
                    {
                        float angle = .37f+d*1.257f;
                        var ray = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)); var normal = new Vector2(-ray.y,ray.x);
                        int crossed = 0;
                        foreach (var (a,b) in segments)
                        {
                            float u = Vector2.Dot(a-p,normal), w = Vector2.Dot(b-p,normal);
                            if (u < 0 == w < 0) continue;
                            if (Vector2.Dot(Vector2.Lerp(a,b,u/(u-w))-p,ray) > 0) crossed++;
                        }
                        if (crossed%2 == 1) votes++;
                    }
                    return votes >= 3;
                }
                float Depth(Vector2 p)
                {
                    float nearest = float.MaxValue;
                    foreach (var (a,b) in segments)
                    {
                        var side = b-a;
                        float along = side.sqrMagnitude < 1e-10f ? 0 : Mathf.Clamp01(Vector2.Dot(p-a,side)/side.sqrMagnitude);
                        nearest = Mathf.Min(nearest,Vector2.Distance(p,a+side*along));
                    }
                    return nearest;
                }
                float radius = 0, score = float.MinValue;
                var from = center;
                float step = wide*.1f;
                for (int gx = -13; gx <= 13; gx++) for (int gz = -13; gz <= 13; gz++)
                {
                    var p = new Vector2(capsule.center.x+gx*step,capsule.center.z+gz*step);
                    if (!Inside(p)) continue;
                    float depth = Depth(p), value = depth-.2f*Vector2.Distance(p,from);
                    if (value <= score) continue;
                    score = value; center = p; radius = depth;
                }
                // Average distance from there to the bark, for the coils.
                if (radius > 0)
                {
                    var reach = new List<float>();
                    for (int d = 0; d < 24; d++)
                    {
                        var ray = new Vector2(Mathf.Cos(d*.2618f),Mathf.Sin(d*.2618f)); var normal = new Vector2(-ray.y,ray.x);
                        float hit = float.MaxValue;
                        foreach (var (a,b) in segments)
                        {
                            float u = Vector2.Dot(a-center,normal), w = Vector2.Dot(b-center,normal);
                            if (u < 0 == w < 0) continue;
                            float along = Vector2.Dot(Vector2.Lerp(a,b,u/(u-w))-center,ray);
                            if (along > 0) hit = Mathf.Min(hit,along);
                        }
                        if (hit < float.MaxValue) reach.Add(hit);
                    }
                    reach.Sort();
                    radius = reach[reach.Count/2];
                }
                rings[i] = new Vector3(center.x,center.y,radius);
                if (radius > 0 && first < 0) first = i;
            }
            if (first < 0) throw new IOException("No trunk found in " + prefab.name);
            for (int i = 0; i <= steps; i++)
                if (rings[i].z <= 0) rings[i] = i < first ? rings[first] : rings[i-1];
            Debug.Log($"TRUNK {prefab.name} top {top:F1} m, capsule {capsule.radius:F2} at ({capsule.center.x:F2}, {capsule.center.z:F2}): " +
                string.Join(" ",Enumerable.Range(0,7).Select(i => rings[i*4].ToString("F2"))));
            return new TrunkShape { Slot = slot, Height = top, Rings = rings };
        }
    }
}
