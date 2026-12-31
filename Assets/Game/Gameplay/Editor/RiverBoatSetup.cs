using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Builds the river boat prefab from code: an original low-poly Amazon-style wooden boat.
    // Layout from bow to stern: lantern, cargo within reach of the bank, one seat, two seats, driver, motor.
    public static class RiverBoatSetup
    {
        public const string PrefabPath = "Assets/Game/Gameplay/Prefabs/PF_RiverBoat.prefab";
        private const string ArtPath = "Assets/Game/Gameplay/Prefabs/RiverBoatHull.asset";
        private const string MaterialRoot = "Assets/Game/Gameplay/Prefabs/Boat_";

        // Keeps an existing prefab, including hand-made changes.
        public static RiverBoat Ensure()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Rebuild();
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<RiverBoat>();
        }

        [MenuItem("Delivery Game/Rebuild river boat prefab")]
        public static void Rebuild()
        {
            var wood = Paint("Wood", new Color(.36f, .22f, .13f));
            var bench = Paint("Bench", new Color(.52f, .36f, .21f));
            var paint = Paint("Paint", new Color(.10f, .42f, .42f));
            var metal = Paint("Motor", new Color(.16f, .17f, .19f));
            var glass = Paint("Lantern", new Color(1, .72f, .34f), new Color(2.2f, 1.25f, .45f));

            var root = new GameObject("PF_RiverBoat");
            root.AddComponent<NetworkObject>();
            var body = root.AddComponent<Rigidbody>(); body.isKinematic = true;
            var motion = root.AddComponent<NetworkTransform>();
            motion.SyncScaleX = motion.SyncScaleY = motion.SyncScaleZ = false;
            var boat = root.AddComponent<RiverBoat>();

            var hull = new GameObject("Hull"); hull.transform.SetParent(root.transform, false);
            hull.AddComponent<MeshFilter>().sharedMesh = SaveHull();
            hull.AddComponent<MeshRenderer>().sharedMaterials = new[] { wood, paint };
            // Simple solid shapes for standing on, looking at and reaching.
            Solid(root, new Vector3(0, .06f, -.1f), new Vector3(1.6f, .16f, 6.2f));
            Solid(root, new Vector3(.88f, .1f, -.5f), new Vector3(.12f, .62f, 5.4f));
            Solid(root, new Vector3(-.88f, .1f, -.5f), new Vector3(.12f, .62f, 5.4f));
            Solid(root, new Vector3(0, .18f, 3), new Vector3(.8f, .5f, .6f));
            Solid(root, new Vector3(0, .2f, -3.3f), new Vector3(1.4f, .66f, .12f));

            Box(root, "Floor", new Vector3(0, .12f, -.75f), new Vector3(1.34f, .05f, 4.9f), bench);
            Box(root, "FrontFloor", new Vector3(0, .12f, 2f), new Vector3(.8f, .05f, .7f), bench);
            Box(root, "FrontBench", new Vector3(0, .36f, .15f), new Vector3(1.66f, .07f, .42f), bench);
            Box(root, "MiddleBench", new Vector3(0, .36f, -1.05f), new Vector3(1.66f, .07f, .42f), bench);
            Box(root, "DriverBench", new Vector3(0, .42f, -2.45f), new Vector3(1.2f, .6f, .46f), bench);
            foreach (float z in new[] { 2.56f, .66f }) Box(root, "CargoRail", new Vector3(0, .2f, z), new Vector3(z > 1 ? .7f : 1.36f, .14f, .06f), wood);
            Box(root, "Pallet", new Vector3(0, .22f, 1.6f), new Vector3(1.24f, .1f, 1.75f), wood);
            Box(root, "MotorHead", new Vector3(0, .82f, -3.42f), new Vector3(.34f, .36f, .42f), metal);
            Box(root, "MotorCap", new Vector3(0, 1.02f, -3.42f), new Vector3(.36f, .06f, .44f), paint);
            Box(root, "MotorLeg", new Vector3(0, .3f, -3.5f), new Vector3(.12f, .8f, .16f), metal);
            var tiller = Box(root, "Tiller", new Vector3(.12f, .86f, -2.98f), new Vector3(.05f, .05f, .62f), metal);
            tiller.localRotation = Quaternion.Euler(-6, -14, 0);
            Box(root, "LanternPost", new Vector3(0, .95f, 3.12f), new Vector3(.05f, .62f, .05f), wood);
            Box(root, "LanternTop", new Vector3(0, 1.42f, 3.12f), new Vector3(.2f, .04f, .2f), metal);
            Box(root, "LanternGlass", new Vector3(0, 1.32f, 3.12f), new Vector3(.14f, .17f, .14f), glass);
            var light = new GameObject("LanternLight").AddComponent<Light>();
            light.transform.SetParent(root.transform, false); light.transform.localPosition = new Vector3(0, 1.45f, 3.3f);
            light.type = LightType.Point; light.color = new Color(1, .74f, .42f); light.range = 13; light.intensity = 9; light.shadows = LightShadows.None;

            // The cargo area is part of the boat's network object, as CargoHolder expects.
            var area = new GameObject("CargoArea"); area.transform.SetParent(root.transform, false);
            area.transform.localPosition = new Vector3(0, .15f, 1.6f);
            var pad = area.AddComponent<BoxCollider>(); pad.center = new Vector3(0, .06f, 0); pad.size = new Vector3(1.3f, .13f, 1.8f);
            var cargo = area.AddComponent<CargoHolder>();
            var hold = new SerializedObject(cargo);
            hold.FindProperty("columns").intValue = 2; hold.FindProperty("rows").intValue = 3;
            hold.FindProperty("spacing").vector2Value = new Vector2(.68f, .66f);
            hold.FindProperty("slotOrigin").vector3Value = new Vector3(0, .13f, 0);
            hold.ApplyModifiedPropertiesWithoutUndo();

            // Seat positions are where the feet of a seated player's body rest.
            var seats = new[] {
                Seat(root, "Seat_Driver", new Vector3(0, .52f, -2.4f)), Seat(root, "Seat_Left", new Vector3(-.42f, .16f, -1.02f)),
                Seat(root, "Seat_Right", new Vector3(.42f, .16f, -1.02f)), Seat(root, "Seat_Front", new Vector3(0, .16f, .18f)) };
            var data = new SerializedObject(boat);
            var list = data.FindProperty("seats"); list.arraySize = seats.Length;
            for (int i = 0; i < seats.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
            data.FindProperty("cargo").objectReferenceValue = cargo;
            data.ApplyModifiedPropertiesWithoutUndo();

            Register(root, PrefabPath);
        }
        // Saves the prefab and makes it known to the network.
        internal static void Register(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            DeliveryItemsSetup.RefreshIdentity(prefab.GetComponent<NetworkObject>());
            PrefabUtility.SavePrefabAsset(prefab);
            var network = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (network == null) throw new InvalidOperationException("DefaultNetworkPrefabs is missing.");
            if (!network.Contains(prefab)) network.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(network);
            AssetDatabase.SaveAssets();
        }

        internal static Transform Seat(GameObject root, string name, Vector3 at)
        { var t = new GameObject(name).transform; t.SetParent(root.transform, false); t.localPosition = at; return t; }
        internal static void Solid(GameObject root, Vector3 center, Vector3 size)
        { var box = root.AddComponent<BoxCollider>(); box.center = center; box.size = size; }
        private static Transform Box(GameObject root, string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false); go.transform.localPosition = at; go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material; return go.transform;
        }
        private static Material Paint(string name, Color color, Color? glow = null)
        {
            string path = MaterialRoot + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", .18f);
            if (glow.HasValue)
            {
                material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", glow.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (name == "Bench" || name == "Paint" || name == "Wood") World.EditorTools.ForestThingSetup.Dress(material, World.EditorTools.ForestThingSetup.Skin.PaintedWood);
            EditorUtility.SetDirty(material); return material;
        }
        private static Mesh SaveHull()
        {
            // Cross-sections from stern to bow: z, half width at the rim, keel height, rim height.
            var ribs = new[] {
                new Vector4(-3.4f, .72f, -.16f, .56f), new Vector4(-2.4f, .90f, -.25f, .52f), new Vector4(-1f, .97f, -.28f, .50f),
                new Vector4(.6f, .96f, -.28f, .52f), new Vector4(1.8f, .90f, -.25f, .56f), new Vector4(2.6f, .70f, -.16f, .64f),
                new Vector4(3.25f, .32f, .10f, .82f), new Vector4(3.62f, .03f, .5f, 1f) };
            var wood = new List<Vector3>(); var stripe = new List<Vector3>();
            Vector3[] Shell(Vector4 r, float inset)
            {
                float w = Mathf.Max(.01f, r.y - inset), keel = r.z + inset, rim = r.w;
                float band = rim - .15f;
                return new[] { new Vector3(-w, rim, r.x), new Vector3(-w * .98f, band, r.x), new Vector3(-w * .72f, Mathf.Lerp(keel, rim, .16f), r.x), new Vector3(0, keel, r.x),
                    new Vector3(w * .72f, Mathf.Lerp(keel, rim, .16f), r.x), new Vector3(w * .98f, band, r.x), new Vector3(w, rim, r.x) };
            }
            void Quad(List<Vector3> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { into.AddRange(new[] { a, b, c, a, c, d }); }
            for (int i = 1; i < ribs.Length; i++)
            {
                Vector3[] a = Shell(ribs[i - 1], 0), b = Shell(ribs[i], 0), c = Shell(ribs[i - 1], .06f), d = Shell(ribs[i], .06f);
                for (int j = 0; j < 6; j++)
                {
                    Quad(j == 0 || j == 5 ? stripe : wood, a[j], b[j], b[j + 1], a[j + 1]);
                    Quad(wood, c[j], c[j + 1], d[j + 1], d[j]);
                }
                Quad(wood, a[0], c[0], d[0], b[0]); Quad(wood, a[6], b[6], d[6], c[6]);
            }
            Vector3[] outer = Shell(ribs[0], 0);
            for (int j = 0; j < 6; j++)
            {
                var middle = new Vector3(0, .2f, ribs[0].x);
                wood.AddRange(new[] { outer[j], outer[j + 1], middle, outer[j + 1], outer[j], middle });
            }
            wood.AddRange(new[] { outer[0], new Vector3(0, .2f, ribs[0].x), outer[6], outer[6], new Vector3(0, .2f, ribs[0].x), outer[0] });

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ArtPath);
            bool created = mesh == null; if (created) mesh = new Mesh();
            mesh.Clear(); mesh.name = "RiverBoatHull";
            var all = new List<Vector3>(wood); all.AddRange(stripe); mesh.SetVertices(all);
            mesh.subMeshCount = 2; int[] first = new int[wood.Count], second = new int[stripe.Count];
            for (int i = 0; i < first.Length; i++) first[i] = i;
            for (int i = 0; i < second.Length; i++) second[i] = wood.Count + i;
            mesh.SetTriangles(first, 0); mesh.SetTriangles(second, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (created) AssetDatabase.CreateAsset(mesh, ArtPath); else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
