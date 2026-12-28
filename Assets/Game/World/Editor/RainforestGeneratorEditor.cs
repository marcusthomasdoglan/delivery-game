using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    [CustomEditor(typeof(RainforestMapGenerator))]
    public sealed class RainforestGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector(); var g = (RainforestMapGenerator)target;
            EditorGUILayout.HelpBox("Gameplay calls Generate(hostSeed). The test seed is local and is not networking code. Generated children are transient.", MessageType.Info);
            if (GUILayout.Button("Generate by seed")) g.Generate(g.TestSeed);
            if (GUILayout.Button("Generate next seed")) { g.TestSeed = unchecked(g.TestSeed * 1664525 + 1013904223); g.Generate(g.TestSeed); EditorUtility.SetDirty(g); }
            if (GUILayout.Button("Clear generated map")) g.Clear();
            if (GUILayout.Button("Validate seed 1 and export previews")) RainforestSetup.Validate();
            if (GUILayout.Button("Check current layout") && g.LayoutData != null) Debug.Log(RainforestValidation.Check(g).ToString(), g);
            if (GUILayout.Button("Check play-mode hash against persisted baseline")) CheckBaseline(g);
            Summary(g);
        }
        private static void CheckBaseline(RainforestMapGenerator g)
        {
            if (!Application.isPlaying || g.LayoutData == null) { Debug.LogWarning("Enter play mode and generate seed 1 first."); return; }
            string path = $"Docs/Terrain/determinism-baseline-v{RainforestMapGenerator.GeneratorVersion}.txt";
            string entry = g.CurrentLayout.Seed + " " + g.LayoutHash;
            bool match = File.Exists(path) && System.Array.IndexOf(File.ReadAllLines(path), entry) >= 0;
            string result = "PLAY MODE " + entry + (match ? " PASS" : " FAIL / missing baseline");
            Directory.CreateDirectory("Docs/Terrain"); File.AppendAllText("Docs/Terrain/validation.txt", "\n" + result + "\n");
            Debug.Log(result, g);
        }
        public static void Summary(RainforestMapGenerator g)
        {
            if (g.LayoutData == null) return; var d = g.LayoutData; float length = 0; int near = 0;
            foreach (var t in d.Tracks) for (int i = 1; i < t.Points.Count; i++) length += Vector3.Distance(t.Points[i - 1], t.Points[i]);
            foreach (var h in d.HousePads)
            {
                float distance = float.MaxValue;
                foreach (var t in d.Tracks) foreach (var point in t.Points)
                { var q = Quaternion.Inverse(Quaternion.Euler(0, h.Yaw, 0)) * (point - h.Center); distance = Mathf.Min(distance, new Vector2(Mathf.Max(0, Mathf.Abs(q.x) - h.Size / 2), Mathf.Max(0, Mathf.Abs(q.z) - h.Size / 2)).magnitude); }
                if (distance <= g.Settings.TrackNearPadDistance) near++;
            }
            EditorGUILayout.SelectableLabel("Hash: " + g.LayoutHash, GUILayout.Height(20));
            EditorGUILayout.LabelField($"Houses {d.HousePads.Count}; near track {near}; monsters {d.MonsterSpawns.Count}");
            EditorGUILayout.LabelField($"Rivers {d.Rivers.Count}; crossings {d.Crossings.Count}; dead ends {d.Tracks.Count}");
            EditorGUILayout.LabelField($"Track {length:F1} m; generation {g.LastGenerationMilliseconds:F1} ms");
        }
        private void OnSceneGUI()
        {
            var g = (RainforestMapGenerator)target; if (!g.ShowOverlays || g.LayoutData == null) return; var d = g.LayoutData;
            void Lines(System.Collections.Generic.IEnumerable<LayoutPolyline> lines, Color color)
            {
                Handles.color = color;
                foreach (var line in lines)
                    for (int i = 1; i < line.Points.Count; i++)
                    {
                        var a = line.Points[i - 1] + Vector3.up * .2f; var b = line.Points[i] + Vector3.up * .2f;
                        var side = Vector3.Cross(Vector3.up, (b - a).normalized) * line.Width / 2;
                        Handles.DrawLine(a, b); Handles.DrawLine(a + side, b + side); Handles.DrawLine(a - side, b - side);
                    }
            }
            Lines(d.Tracks, new Color(.8f, .6f, .2f)); Lines(d.VanRoutes, Color.yellow); Lines(d.Approaches, Color.green);
            foreach (var river in d.Rivers) Lines(new[] { river.Centerline }, Color.cyan);
            foreach (var h in d.HousePads)
            {
                Handles.color = Color.white; using (new Handles.DrawingScope(Matrix4x4.TRS(h.Center, Quaternion.Euler(0, h.Yaw, 0), Vector3.one))) Handles.DrawWireCube(Vector3.zero, new Vector3(h.Size, .2f, h.Size));
                Handles.ArrowHandleCap(0, h.Center + Vector3.up, Quaternion.LookRotation(h.Forward), 6, EventType.Repaint); Handles.Label(h.Center + Vector3.up * 5, h.Label);
            }
            Handles.color = Color.magenta; foreach (var c in d.Crossings) { Handles.DrawWireDisc(c.Center + Vector3.up, Vector3.up, c.Width / 2); Handles.Label(c.Center + Vector3.up * 3, c.Type.ToString()); }
            Handles.color = Color.green; Handles.DrawWireDisc(d.StartCenter, Vector3.up, d.StartRadius);
            Handles.ArrowHandleCap(0, d.PlayerSpawn.position, d.PlayerSpawn.rotation, 4, EventType.Repaint); Handles.ArrowHandleCap(0, d.VehicleSpawn.position, d.VehicleSpawn.rotation, 5, EventType.Repaint);
            Handles.color = Color.red; foreach (var spawn in d.MonsterSpawns) Handles.ArrowHandleCap(0, spawn.position, spawn.rotation, 3, EventType.Repaint);
            if (g.ShowMasks)
                for (int z = 0; z < d.MaskResolution; z += 8) for (int x = 0; x < d.MaskResolution; x += 8)
                {
                    var mask = d.MaskAt(x, z); if (mask == LayoutMask.None) continue;
                    Vector3 q = new Vector3(x / (float)(d.MaskResolution - 1) * d.MapSize.x, d.HeightAtIndex(x, z) + .5f, z / (float)(d.MaskResolution - 1) * d.MapSize.y);
                    Handles.Label(q, ((byte)mask).ToString("X2"));
                }
        }
    }
    public sealed class RainforestGeneratorWindow : EditorWindow
    {
        private RainforestMapGenerator generator;
        [MenuItem("Delivery Game/World/Rainforest Generator")]
        public static void Open() => GetWindow<RainforestGeneratorWindow>("Rainforest Generator");
        private void OnGUI()
        {
            generator = (RainforestMapGenerator)EditorGUILayout.ObjectField("Generator", generator, typeof(RainforestMapGenerator), true);
            if (generator == null) generator = FindAnyObjectByType<RainforestMapGenerator>();
            if (GUILayout.Button("Build / reset test scene and placeholders")) RainforestSetup.Generate();
            if (generator == null) return;
            generator.TestSeed = EditorGUILayout.IntField("Seed", generator.TestSeed);
            if (GUILayout.Button("Generate")) generator.Generate(generator.TestSeed);
            if (GUILayout.Button("Next seed + generate")) { generator.TestSeed = unchecked(generator.TestSeed * 1664525 + 1013904223); generator.Generate(generator.TestSeed); }
            if (GUILayout.Button("Clear")) generator.Clear();
            generator.ShowOverlays = EditorGUILayout.Toggle("Layout overlays", generator.ShowOverlays); generator.ShowMasks = EditorGUILayout.Toggle("Mask bits", generator.ShowMasks);
            if (GUILayout.Button("Select generator for scene overlays")) Selection.activeGameObject = generator.gameObject;
            RainforestGeneratorEditor.Summary(generator);
            if (GUILayout.Button("Validate + save previews")) RainforestSetup.Validate();
        }
    }
}
