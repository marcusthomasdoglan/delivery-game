#if DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeliveryGame.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // Films the bamboo stalker, picture by picture, to judge how it moves. film1: walking, film2: hunting, film3: what the player sees.
    public sealed partial class PlaytestBot
    {
        private const int StudioLayer = 31, FilmRate = 30;
        private Vector2 strain; private readonly List<string> strained = new List<string>(); private Camera studio; private RenderTexture reel; private Texture2D frame; private int shot;
        private readonly List<GameObject> marks = new List<GameObject>();
        private void Roll(Camera camera, string name, bool forest = false)
        {
            if (reel == null) { reel = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; frame = new Texture2D(1280, 720, TextureFormat.RGB24, false); }
            if (forest) DrawForest(camera, reel);
            else { var old = camera.targetTexture; camera.targetTexture = reel; camera.Render(); camera.targetTexture = old; }
            RenderTexture.active = reel; frame.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); RenderTexture.active = null;
            if (Stalker != null)
            {
                var now = Stalker.Strain; strain = Vector2.Max(strain, now);
                if (now.x > 4.5f || now.y > .04f) strained.Add($"{shot} {Stalker.Current} foot {now.x:F1} stretch {now.y:P0}");
            }
            string folder = Path.Combine(dir, name); Directory.CreateDirectory(folder); File.WriteAllBytes(Path.Combine(folder, $"{++shot:0000}.jpg"), frame.EncodeToJPG(88));
        }
        // Only the monster, on a plain background, with stones on the ground every two metres to see whether its feet slide.
        private void Studio(BambooStalker s, Vector3 from, Vector3 at, float fov, bool turnWithIt)
        {
            if (studio == null)
            {
                studio = new GameObject("Studio").AddComponent<Camera>(); studio.enabled = false; studio.cullingMask = 1 << StudioLayer; studio.clearFlags = CameraClearFlags.SolidColor; studio.backgroundColor = new Color(.62f, .68f, .7f); studio.farClipPlane = 200;
                var lamp = new GameObject("StudioLamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 90; lamp.intensity = 420; lamp.transform.SetParent(studio.transform, false); lamp.transform.localPosition = new Vector3(3, 5, 0); lamp.cullingMask = 1 << StudioLayer;
            }
            foreach (var part in s.GetComponentsInChildren<Renderer>()) part.gameObject.layer = StudioLayer;
            var middle = s.transform.position; middle.x = Mathf.Round(middle.x / 2) * 2; middle.z = Mathf.Round(middle.z / 2) * 2; int n = 0;
            for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++)
            {
                if (n == marks.Count) { var m = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(m.GetComponent<Collider>()); m.layer = StudioLayer; m.GetComponent<Renderer>().sharedMaterial = StalkerLimbs.Fur; m.transform.localScale = new Vector3(.3f, .12f, .3f); marks.Add(m); }
                marks[n++].transform.position = OnLand(middle + new Vector3(x * 2, 0, z * 2));
            }
            var turn = turnWithIt ? Quaternion.Euler(0, s.transform.eulerAngles.y, 0) : Quaternion.identity;
            studio.fieldOfView = fov; studio.transform.position = s.transform.position + turn * from; studio.transform.LookAt(s.transform.position + turn * at);
        }

        private IEnumerator Film()
        {
            yield return OpenCoop();
            var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            runs.GetType().GetField("forceSeed", hidden).SetValue(runs, true); runs.GetType().GetField("fixedSeed", hidden).SetValue(runs, 639039360);
            Begin(true); yield return Until(() => Playing && Stalker != null, 60); Check("host starts", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(1); var s = Stalker; foreach (var p in FirstPersonPlayer.Active.ToArray()) p.StandUp(p.transform.position);
            var groves = runs.CurrentLayout.AmbushSpots.Select(g => g.position).OrderBy(g => (g.x * 7 + g.z * 13) % 10).ToList();
            Time.captureFramerate = FilmRate; var end = new WaitForEndOfFrame();
            if (role == "film1")
            {
                var next = groves.Skip(1).First(g => Flat(g, groves[0]) > 40); s.StandAt(groves[0], 999); yield return PutAt(OnLand(runs.CurrentLayout.PlayerSpawn.position), .5f);
                for (int i = 0; i < 20; i++) { yield return end; Studio(s, new Vector3(23, 7, 3), new Vector3(0, 7.5f, -1.5f), 46, true); Roll(studio, "walk"); }
                s.SendTo(next);
                for (int i = 0; i < 300; i++) { yield return end; Studio(s, i < 170 ? new Vector3(23, 7, 3) : new Vector3(9, 5, 21), new Vector3(0, 7.5f, -1.5f), 46, true); Roll(studio, "walk"); }
            }
            else
            {
                s.StandAt(groves[2], 999); yield return new WaitForSeconds(.5f); yield return StandWhere(groves[2], 12, true, s);
                bool studioShot = role == "film2"; string name = studioShot ? "hunt" : "eyes"; float thought = 0; Vector3 target = groves[2]; int frames = 0, after = 0; bool ran = false;
                while (frames++ < 620 && after < 70)
                {
                    yield return end;
                    if (studioShot) Studio(s, new Vector3(16, 6, 17), new Vector3(0, 7, -1), 50, frames < 100); 
                    Roll(studioShot ? studio : Me.PlayerCamera, name, !studioShot);
                    if (Me.Life != FirstPersonPlayer.LifeStage.Alive) { Hold(Key.W, false); Hold(Key.LeftShift, false); if (Me.Life == FirstPersonPlayer.LifeStage.Dead) after++; continue; }
                    if (s.Current == BambooStalker.Mood.Statue && !ran) Run(groves[2], false);
                    else if (s.Current == BambooStalker.Mood.Wake) { ran = true; Hold(Key.W, false); Turn(s.Stare - Me.PlayerCamera.transform.position, true); }
                    else if (studioShot || frames < 230) { if (Time.time > thought) { thought = Time.time + .6f; target = AwayFrom(s.transform.position); } Run(target, true); }
                    else { Hold(Key.W, false); Hold(Key.LeftShift, false); Turn(s.Stare - Me.PlayerCamera.transform.position, true); }
                }
            }
            Time.captureFramerate = 0; Check("filmed", shot > 100, shot); Note($"worst foot {strain.x:F1} m from its place, worst stretch {strain.y:P0}; pictures with strain: {strained.Count}: {string.Join(", ", strained.Where((_, i) => i % 4 == 0))}");
        }
    }
}
#endif
