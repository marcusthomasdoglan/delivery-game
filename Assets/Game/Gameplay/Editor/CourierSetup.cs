using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Turns SK_Char_Courier.fbx (from ArtSource/Characters/Courier/TripoFinal) into the player's body.
    public static class CourierSetup
    {
        private const string Art = "Assets/Game/Art/Characters/Courier/", Model = Art + "SK_Char_Courier.fbx";
        private const float Size = 1.26f; // The model is 1.35 m tall, a player 1.7 m.
        private static readonly string[] Bones =
        {
            "Hips", "Spine", "Chest", "Neck", "Head",
            "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot"
        };

        [MenuItem("Delivery Game/Rebuild courier")]
        public static void Rebuild()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportModel();
            var material = Material();
            var controller = Controller();
            GiveToPlayer(material, controller);
            AssetDatabase.SaveAssets();
            Debug.Log("Courier setup complete.");
        }

        private static void ImportModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (importer == null) throw new IOException("Missing " + Model);
            importer.importCameras = importer.importLights = importer.importBlendShapes = false;
            importer.isReadable = true; // CourierAnimator cuts out the arms a rower sees.
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.SaveAndReimport();

            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var description = importer.humanDescription;
            description.human = Bones.Select(b => new HumanBone { boneName = b, humanName = b, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            description.skeleton = root.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
            { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray();
            importer.humanDescription = description;

            var clips = importer.defaultClipAnimations.Where(c => !c.takeName.EndsWith("0_TPose")).ToArray();
            foreach (var clip in clips)
            {
                clip.name = clip.takeName.Split('|').Last();
                clip.loopTime = true;
                // Movement comes from the player, so the clips stay exactly in place.
                clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = clip.keepOriginalPositionY = clip.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("The courier's Humanoid avatar is not valid.");
        }

        private static Material Material()
        {
            Texture(Art + "T_Char_Courier_BaseColor.png", false);
            Texture(Art + "T_Char_Courier_Normal.png", true);
            string path = Art + "M_Char_Courier.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "T_Char_Courier_BaseColor.png"));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "T_Char_Courier_Normal.png"));
            material.EnableKeyword("_NORMALMAP");
            material.SetColor("_BaseColor", Color.white); material.SetFloat("_Metallic", 0); material.SetFloat("_Smoothness", .12f); World.EditorTools.ForestThingSetup.Dress(material, World.EditorTools.ForestThingSetup.Skin.Cloth);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void Texture(string path, bool normal)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal; importer.maxTextureSize = 2048; importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        private static AnimatorController Controller()
        {
            string path = Art + "AC_Char_Courier.controller", maskPath = Art + "AM_Char_Courier_Arms.mask";
            var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, maskPath); }
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm);
            EditorUtility.SetDirty(mask);

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null) return controller; // Keeps hand-made changes.
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter { name = "Direction", type = AnimatorControllerParameterType.Float, defaultFloat = 1 });
            var state = controller.CreateBlendTreeInController("Move", out var tree);
            tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
            tree.AddChild(clips["Idle"], 0); tree.AddChild(clips["Walk"], 4); tree.AddChild(clips["Run"], 7);
            state.speedParameterActive = true; state.speedParameter = "Direction";
            controller.AddLayer(new AnimatorControllerLayer { name = "Carry", defaultWeight = 0, avatarMask = mask, stateMachine = new AnimatorStateMachine { name = "Carry", hideFlags = HideFlags.HideInHierarchy } });
            var machine = controller.layers[1].stateMachine;
            AssetDatabase.AddObjectToAsset(machine, controller);
            machine.AddState("Carry").motion = clips["Carry"];
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void GiveToPlayer(Material material, AnimatorController controller)
        {
            string path = GameplayTestSetup.PrefabPath;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var visual = root.transform.Find("Visual");
                foreach (string old in new[] { "PlaceholderBody", "Courier" })
                    if (visual.Find(old) is Transform t) UnityEngine.Object.DestroyImmediate(t.gameObject);
                var courier = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model), visual);
                courier.name = "Courier";
                courier.transform.localPosition = Vector3.zero; courier.transform.localScale = Vector3.one * Size; courier.transform.localRotation = Quaternion.identity;
                var body = courier.GetComponentInChildren<SkinnedMeshRenderer>();
                body.sharedMaterial = material;
                var animator = courier.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // At most four players, and shadows must keep moving off screen.
                if (!courier.GetComponent<CourierAnimator>()) courier.AddComponent<CourierAnimator>();

                var player = new SerializedObject(root.GetComponent<FirstPersonPlayer>());
                player.FindProperty("body").objectReferenceValue = body;
                // The slot colors tinted a plain capsule. The courier keeps his own colors: every courier wears white.
                var colors = player.FindProperty("colors");
                for (int i = 0; i < colors.arraySize; i++) colors.GetArrayElementAtIndex(i).colorValue = Color.white;
                player.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
