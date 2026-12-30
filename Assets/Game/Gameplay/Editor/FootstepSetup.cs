using System;
using DeliveryGame.Shared;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Gives the player the step sounds. They are cut by ArtSource/Audio/Footsteps/make_footsteps.py.
    public static class FootstepSetup
    {
        private const string Folder = "Assets/Game/Audio/Footsteps/Step";
        private const int Count = 8;

        [MenuItem("Delivery Game/Set up footsteps")]
        public static void Apply()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            using (var edit = new PrefabUtility.EditPrefabContentsScope(GameplayTestSetup.PrefabPath))
            {
                var steps = edit.prefabContentsRoot.GetComponent<Footsteps>();
                if (steps == null) steps = edit.prefabContentsRoot.AddComponent<Footsteps>();
                var data = new SerializedObject(steps); var list = data.FindProperty("surfaces");
                var grounds = (Footing[])Enum.GetValues(typeof(Footing)); bool fresh = list.arraySize != grounds.Length; list.arraySize = grounds.Length;
                for (int i = 0; i < grounds.Length; i++)
                {
                    var one = list.GetArrayElementAtIndex(i); one.FindPropertyRelative("Ground").enumValueIndex = (int)grounds[i];
                    if (fresh) one.FindPropertyRelative("Volume").floatValue = 1; // Keeps hand-made changes.
                    var clips = one.FindPropertyRelative("Clips"); clips.arraySize = Count;
                    for (int k = 0; k < Count; k++) clips.GetArrayElementAtIndex(k).objectReferenceValue = Clip(grounds[i].ToString() + (k + 1));
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Footsteps are set up.");
        }
        private static AudioClip Clip(string name)
        {
            string path = Folder + name + ".ogg"; var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) throw new InvalidOperationException("Missing sound: " + path);
            var settings = importer.defaultSampleSettings;
            // Short, and needed at once: kept unpacked in memory (about 2 MB for all of them).
            if (settings.loadType != AudioClipLoadType.DecompressOnLoad || settings.quality != .7f)
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad; settings.compressionFormat = AudioCompressionFormat.Vorbis; settings.quality = .7f;
                importer.defaultSampleSettings = settings; importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
