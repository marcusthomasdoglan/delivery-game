using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    // Finds where the roots of the trees, stumps and root clusters end, so the generator can seat them on slopes.
    public static class RootSetup
    {
        private const int Sectors = 24;
        private const float Cut = .1f;

        [MenuItem("Delivery Game/World/Measure tree roots")]
        public static void Measure()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(RainforestSetup.SettingsPath);
            Fill(settings); AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        internal static void Fill(RainforestMapSettings settings)
        {
            var shapes = new List<RootShape>(); var fields = new SerializedObject(settings);
            for (int i = 0; i < ForestKit.Slots.Length; i++)
            {
                string name = ForestKit.Slots[i];
                if (!name.Contains("Tree_") && !name.Contains("Palm_") && !name.Contains("Stump_") && !name.Contains("RootCluster_")) continue;
                var prefab = fields.FindProperty(ForestKit.Slots[i]).objectReferenceValue as GameObject;
                if (prefab) shapes.Add(new RootShape { Slot = i, Tips = Tips(prefab) });
            }
            settings.RootShapes = shapes.ToArray(); EditorUtility.SetDirty(settings);
        }
        private static Vector3[] Tips(GameObject prefab)
        {
            // The outline of the wood a hand above the ground. With that in the earth, the ends of the roots are in it too.
            var group = prefab.GetComponent<LODGroup>(); var points = new List<Vector3>();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (group && System.Array.IndexOf(group.GetLODs()[0].renderers,filter.GetComponent<Renderer>()) < 0) continue;
                var matrix = prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var v = filter.sharedMesh.vertices; var t = filter.sharedMesh.triangles;
                for (int k = 0; k < v.Length; k++) v[k] = matrix.MultiplyPoint3x4(v[k]);
                for (int k = 0; k < t.Length; k++)
                {
                    var p = v[t[k]]; var q = v[t[k%3 == 2 ? k-2 : k+1]];
                    if (p.y < Cut != q.y < Cut) points.Add(Vector3.Lerp(p,q,(Cut-p.y)/(q.y-p.y)));
                }
            }
            var middle = Vector3.zero; foreach (var p in points) middle += p/points.Count;
            // The far end in every direction.
            var tips = new List<Vector3>();
            for (int k = 0; k < Sectors; k++)
            {
                float far = 0; Vector3 tip = default;
                foreach (var p in points) if (Sector(p-middle) == k && Flat(p-middle) > far) { far = Flat(p-middle); tip = p; }
                if (far > 0) tips.Add(tip);
            }
            float reach = 0; foreach (var t in tips) reach = Mathf.Max(reach,Flat(t));
            Debug.Log($"ROOTS {prefab.name}: {tips.Count} tips, up to {reach:F2} m out");
            return tips.ToArray();
        }
        private static float Flat(Vector3 p) => new Vector2(p.x,p.z).magnitude;
        private static int Sector(Vector3 p) => Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(p.z,p.x)/(2*Mathf.PI),1)*Sectors)%Sectors;
    }
}
