using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Import settings, materials and prefabs of the small rowboat, the boat every crew starts with. The models come from
    // ArtSource/Items/Rowboat/blender/process_rowboat.py. The keel is at y = 0 and the bow looks along +Z.
    public static class RowboatSetup
    {
        public const string Art = "Assets/Game/Art/Items/Rowboat/", ModelPath = Art + "PF_Rowboat_Model.prefab", PrefabPath = "Assets/Game/Gameplay/Prefabs/PF_Rowboat.prefab";
        // How deep the hull sits in the water, below the floor boards at .55.
        public const float Draught = .42f;
        // Where the oars rest on the rim, between the pegs of the front bench. Rowing from there keeps the view ahead free.
        public static readonly Vector3 RightPeg = new Vector3(.76f, 1.15f, .83f), LeftPeg = new Vector3(-.76f, 1.15f, .83f);

        [MenuItem("Delivery Game/Set up rowboat model")]
        public static void Save()
        {
            var root = new GameObject("PF_Rowboat_Model");
            Part(root, "Hull", "rowboat", Vector3.zero, Quaternion.identity, 2048);
            // Each oar turns around its rope. RowingOars moves them in the game.
            Part(root, "Oar_Right", "oar", RightPeg, Quaternion.Euler(0, 68, -9), 1024);
            Part(root, "Oar_Left", "oar", LeftPeg, Quaternion.Euler(0, 112, -9), 1024);
            PrefabUtility.SaveAsPrefabAsset(root, ModelPath); Object.DestroyImmediate(root); AssetDatabase.SaveAssets();
        }
        // Keeps an existing prefab, including hand-made changes.
        public static RiverBoat Ensure()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) Rebuild();
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<RiverBoat>();
        }

        // The boat of the game: seats, room for packages, driving and rowing. Its y = 0 is the waterline.
        [MenuItem("Delivery Game/Rebuild rowboat prefab")]
        public static void Rebuild()
        {
            Save();
            var root = new GameObject("PF_Rowboat");
            root.AddComponent<NetworkObject>();
            var body = root.AddComponent<Rigidbody>(); body.isKinematic = true;
            var motion = root.AddComponent<NetworkTransform>(); motion.SyncScaleX = motion.SyncScaleY = motion.SyncScaleZ = false;
            var boat = root.AddComponent<RiverBoat>();
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath), root.transform);
            model.name = "Model"; model.transform.localPosition = Vector3.down * Draught;

            // Heights below are measured from the keel, like the model.
            Vector3 At(float x, float y, float z) => new Vector3(x, y - Draught, z);
            // Simple solid shapes for standing on, looking at and reaching.
            RiverBoatSetup.Solid(root, At(0, .46f, -.2f), new Vector3(1.2f, .16f, 3.4f));
            foreach (int side in new[] { -1, 1 })
            {
                RiverBoatSetup.Solid(root, At(side * .87f, .74f, -.45f), new Vector3(.14f, .68f, 2.5f));
                RiverBoatSetup.Solid(root, At(side * .66f, .74f, 1.1f), new Vector3(.14f, .68f, .7f));
            }
            RiverBoatSetup.Solid(root, At(0, .78f, 1.72f), new Vector3(.6f, .7f, .5f));
            RiverBoatSetup.Solid(root, At(0, .76f, -1.86f), new Vector3(1.4f, .74f, .36f));

            // Two packages side by side on the floor in front of the stern bench and two more behind the rower.
            var area = new GameObject("CargoArea"); area.transform.SetParent(root.transform, false); area.transform.localPosition = At(0, .56f, -.42f);
            var pad = area.AddComponent<BoxCollider>(); pad.center = new Vector3(0, .01f, 0); pad.size = new Vector3(1.2f, .04f, 1.7f);
            var cargo = area.AddComponent<CargoHolder>(); var hold = new SerializedObject(cargo);
            hold.FindProperty("columns").intValue = 2; hold.FindProperty("rows").intValue = 2;
            hold.FindProperty("spacing").vector2Value = new Vector2(.6f, 1.16f); hold.FindProperty("slotOrigin").vector3Value = Vector3.zero;
            hold.ApplyModifiedPropertiesWithoutUndo();

            // A seat is where the feet of a standing courier would be with the hips at the height of the bench.
            var seats = new[] {
                RiverBoatSetup.Seat(root, "Seat_Rower", At(0, .57f, .77f)), RiverBoatSetup.Seat(root, "Seat_SternLeft", At(-.33f, .59f, -1.5f)),
                RiverBoatSetup.Seat(root, "Seat_SternRight", At(.33f, .59f, -1.5f)), RiverBoatSetup.Seat(root, "Seat_Middle", At(0, .57f, -.35f)) };
            var lamp = RiverBoatSetup.Seat(root, "Lamp", At(0, 1.46f, 1.52f));

            var oars = root.AddComponent<RowingOars>(); var row = new SerializedObject(oars);
            row.FindProperty("boat").objectReferenceValue = boat; row.FindProperty("lamp").objectReferenceValue = lamp;
            row.FindProperty("right").objectReferenceValue = model.transform.Find("Oar_Right"); row.FindProperty("left").objectReferenceValue = model.transform.Find("Oar_Left");
            row.FindProperty("splash").objectReferenceValue = Splash(root);
            row.ApplyModifiedPropertiesWithoutUndo();

            var data = new SerializedObject(boat); var list = data.FindProperty("seats"); list.arraySize = seats.Length;
            for (int i = 0; i < seats.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
            data.FindProperty("cargo").objectReferenceValue = cargo; data.FindProperty("oars").objectReferenceValue = oars;
            data.FindProperty("hullHalfSize").vector2Value = new Vector2(.98f, 2);
            // Boats differ mostly in how much they carry. This one is only a little slower than the motor boat (7.5), and turns quicker.
            data.FindProperty("topSpeed").floatValue = 6.5f; data.FindProperty("reverseSpeed").floatValue = 2.8f;
            data.FindProperty("acceleration").floatValue = 2.6f; data.FindProperty("turnDegrees").floatValue = 70;
            data.ApplyModifiedPropertiesWithoutUndo();
            RiverBoatSetup.Register(root, PrefabPath);
        }
        private static ParticleSystem Splash(GameObject root)
        {
            string path = Art + "M_splash.mat"; var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", new Color(.62f, .78f, .74f)); material.SetFloat("_Smoothness", .8f); EditorUtility.SetDirty(material);
            var drops = new GameObject("Splash").AddComponent<ParticleSystem>(); drops.transform.SetParent(root.transform, false); drops.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var main = drops.main; main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = 1; main.maxParticles = 80;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .5f); main.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2); main.startSize = new ParticleSystem.MinMaxCurve(.025f, .06f);
            var emission = drops.emission; emission.enabled = false;
            var shape = drops.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35; shape.radius = .16f;
            var draw = drops.GetComponent<ParticleSystemRenderer>(); draw.renderMode = ParticleSystemRenderMode.Mesh; draw.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            draw.sharedMaterial = material; draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return drops;
        }

        private static void Part(GameObject root, string name, string model, Vector3 at, Quaternion turn, int size)
        {
            string path = Art + "SM_" + model + ".fbx"; var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) throw new IOException("Run process_rowboat.py first. Missing " + path);
            importer.importAnimation = importer.importCameras = importer.importLights = false; importer.animationType = ModelImporterAnimationType.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None; importer.SaveAndReimport();
            var part = new GameObject(name); part.transform.SetParent(root.transform, false); part.transform.localPosition = at; part.transform.localRotation = turn;
            part.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>().sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = Material(model, size);
        }
        private static Material Material(string model, int size)
        {
            Texture2D Map(string kind, bool color, bool normal)
            {
                string file = Art + "T_" + model + "_" + kind + ".png"; var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default; importer.sRGBTexture = color; importer.maxTextureSize = size; importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            }
            string path = Art + "M_" + model + ".mat"; var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetTexture("_BaseMap", Map("BaseColor", true, false)); material.SetColor("_BaseColor", model == "oar" ? new Color(.84f, .95f, .88f) : new Color(.93f, .95f, .93f));
            material.SetTexture("_BumpMap", Map("Normal", false, true)); material.EnableKeyword("_NORMALMAP");
            var smooth = Map("Smooth", false, false); material.SetTexture("_MetallicGlossMap", smooth); material.EnableKeyword("_METALLICSPECGLOSSMAP"); material.SetFloat("_Smoothness", .55f); World.EditorTools.ForestThingSetup.Dress(material, World.EditorTools.ForestThingSetup.Skin.PaintedWood, model == "oar" ? 1.3f : 1);
            EditorUtility.SetDirty(material); return material;
        }
    }
}
