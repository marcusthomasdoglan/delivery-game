using System;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.Gameplay.Editor
{
    // Puts the forest sounds on the run object. The loops are mixed by ArtSource/Audio/Forest/make_forest_loops.py.
    public static class ForestAmbienceSetup
    {
        private const string Folder = "Assets/Game/Audio/Forest/";
        public static void Apply(RunSession runs)
        {
            var ambience = runs.GetComponent<ForestAmbience>();
            if (ambience == null) ambience = runs.gameObject.AddComponent<ForestAmbience>();
            GameplayTestSetup.Assign(ambience, "birds", Clip("ForestDay"));
            GameplayTestSetup.Assign(ambience, "crickets", Clip("ForestNight"));
            GameplayTestSetup.Assign(ambience, "wind", Clip("ForestWind"));
            var zones = runs.GetComponent<ZoneSounds>();
            if (zones == null) zones = runs.gameObject.AddComponent<ZoneSounds>();
            GameplayTestSetup.Assign(zones, "rain", Clip("CanopyRain"));
        }
        private static AudioClip Clip(string name)
        {
            string path = Folder + name + ".ogg"; var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) throw new InvalidOperationException("Missing sound: " + path);
            var settings = importer.defaultSampleSettings;
            if (settings.loadType != AudioClipLoadType.Streaming || !importer.loadInBackground)
            {
                settings.loadType = AudioClipLoadType.Streaming; settings.compressionFormat = AudioCompressionFormat.Vorbis; settings.quality = .7f;
                importer.defaultSampleSettings = settings; importer.loadInBackground = true; importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
