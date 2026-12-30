using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DeliveryGame.Testing.EditorTools
{
    // Builds the development player used by PlaytestBot. Output stays in the ignored Logs folder.
    public static class PlaytestBuild
    {
        public static void SetupAndBuild()
        {
            if (Environment.GetEnvironmentVariable("REBUILD_BOAT") == "1") { Gameplay.Editor.RiverBoatSetup.Rebuild(); Gameplay.Editor.RowboatSetup.Rebuild(); }
            if (Environment.GetEnvironmentVariable("REBUILD_LIGHTS") == "1") Gameplay.Editor.HandLightSetup.Rebuild();
            Gameplay.Editor.RainforestCoopSetup.Apply();
            Build();
        }
        public static void Build() => Run(BuildOptions.Development);
        // Only valid after a full Build, when nothing but scripts changed.
        public static void BuildScripts() => Run(BuildOptions.Development | BuildOptions.BuildScriptsOnly);

        private static void Run(BuildOptions options)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Game/Scenes/GameplayTest.unity", "Assets/Game/World/Scenes/RainforestGeneratorTest.unity",
                    "Assets/Game/Scenes/RainforestCoop.unity" },
                locationPathName = "Logs/PlaytestBuild/DeliveryPlaytest.exe",
                target = BuildTarget.StandaloneWindows64,
                options = options
            });
            Debug.Log($"PLAYTEST BUILD {report.summary.result}, errors {report.summary.totalErrors}, {report.summary.totalTime}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            else if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Playtest build failed.");
        }
    }
}
