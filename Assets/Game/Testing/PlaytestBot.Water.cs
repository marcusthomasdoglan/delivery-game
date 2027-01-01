#if DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // drown: the river is deep, nobody can swim. Wading, slipping in at the bank, being saved by the boat and going under, seen by a second player.
    public sealed partial class PlaytestBot
    {
        private static float Deep(MapLayout layout, Vector3 p) => layout.WaterAt(p, out float level) ? level - BambooStalker.Ground(p) : -1;
        // A stretch of river bank that can be walked into: on land, and the direction of the water.
        private bool Bank(float wade, float deep, int skip, out Vector3 land, out Vector3 way)
        {
            Physics.SyncTransforms(); var line = River.Points; land = way = default;
            for (int i = 12; i < line.Length - 12; i++) foreach (int side in new[] { 1, -1 })
            {
                var ahead = line[i + 1] - line[i - 1]; ahead.y = 0; way = Vector3.Cross(Vector3.up, ahead.normalized) * side;
                for (float t = River.Width / 2 + 3; t > 3; t -= .2f)
                {
                    var p = line[i] - way * t; if (!runs.CurrentLayout.WaterAt(p, out _)) continue;
                    land = p - way * 1.2f; land.y = BambooStalker.Ground(land); var inside = p + way * wade;
                    if (land.y > River.Level && land.y < River.Level + .9f && Deep(runs.CurrentLayout, inside) > deep && Clear(land, inside, .5f) && skip-- <= 0) return true;
                    break;
                }
            }
            return false;
        }
        private IEnumerator DrownHost()
        {
            yield return OpenCoop(); var director = runs.GetComponent<MonsterDirector>(); director.enabled = true; director.Limit(0, 0); UseGivenMap(); Begin(true);
            yield return Until(() => Playing && Boat != null && Me.IsSeated, 60); Check("a run starts", ok, Status); if (!ok) yield break;
            Signal("d_up", LayoutText()); yield return Await("d_joined", 60);
            var layout = runs.CurrentLayout; var line = River.Points; var depths = new List<float>();
            for (int i = 8; i < line.Length - 8; i++) depths.Add(Deep(layout, line[i])); depths.Sort();
            Check("the river is far deeper than a player", depths[depths.Count / 20] > 4 && depths[depths.Count / 2] > 6, $"{depths[0]:F1} m at the shallowest, {depths[depths.Count / 2]:F1} m in the middle of the range, {depths.Last():F1} m at most");

            // Into the water at the bank and out again at once.
            Me.StandUp(Me.transform.position); yield return new WaitForSeconds(.4f); int tries = 0, back = 0; float deepest = 0;
            for (int n = 0; n < 6; n++)
            {
                if (!Bank(4.2f, 1.6f, n * 5, out var land, out var way)) break; tries++;
                yield return PutAt(land, .3f); yield return LookAt(() => Me.transform.position + way * 10 + Vector3.up); Hold(Key.W, true); yield return Until(() => Me.IsSwimming, 8); bool lost = ok; if (n == 0) yield return PlayerShot("paddling"); yield return new WaitForSeconds(.5f); deepest = Mathf.Max(deepest, River.Level - Me.transform.position.y);
                Hold(Key.W, false); yield return LookAt(() => Me.transform.position - way * 10 + Vector3.up, .3f); Hold(Key.W, true); yield return Until(() => Me.transform.position.y > River.Level - .3f, 14); Hold(Key.W, false);
                if (lost && ok && Me.IsAlive) back++; else { Note($"bank {V(land)}: lost the ground {lost}, back out {ok}, alive {Me.IsAlive}, now {V(Me.transform.position)}, {River.Level - Me.transform.position.y:F2} m deep"); if (!Me.IsAlive) { Me.Revive(); yield return new WaitForSeconds(.3f); } }
            }
            Check("who slips in at the bank can turn round and get out", tries >= 4 && back == tries, $"{back} of {tries}, feet {deepest:F2} m down");

            // Wading slows down, and is safe for as long as one likes.
            if (Bank(1.6f, .45f, 2, out var shore, out var into))
            {
                var spot = shore + into * 2.4f; for (float t = 1.2f; t < 6; t += .1f) { var p = shore + into * t; if (Deep(layout, p) > .8f) { spot = p; break; } }
                spot.y = BambooStalker.Ground(spot); yield return PutAt(spot, 6); Check("standing in water up to the chest is safe", Me.IsAlive && !Me.IsSwimming && !Me.IsSinking && Me.Breathless <= 0, $"{Deep(layout, Me.transform.position):F2} m deep, swimming {Me.IsSwimming}");
            }

            // In the middle of the river, beside the boat: F saves.
            int mid = line.Length / 2; for (int k = 0; k < 200 && Deep(layout, line[mid]) < 6; k++) mid++;
            yield return PutAt(Boat.transform.position + Vector3.up * 1.5f, .1f); var beside = Boat.transform.position + Boat.transform.right * 2.1f; beside.y = River.Level - 1; yield return PutAt(beside, .8f); bool wet = Me.IsSwimming || Me.IsSinking;
            yield return LookAt(() => Boat.transform.position + Vector3.up * .4f, .3f); string hint = Hands.BoatHint; yield return Tap(Key.F); yield return Until(() => Me.IsSeated, 2);
            Check("the boat saves whoever reaches it", wet && ok && Me.IsAlive && !Me.IsSwimming, $"in the water {wet}, hint '{hint}'"); Me.StandUp(Me.transform.position); yield return new WaitForSeconds(.4f);

            // Alone in the middle, with a package.
            var item = Items.First(); yield return PutAt(Boat.transform.position + Vector3.up * 2, .2f); typeof(DeliveryItem).GetMethod("Take", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(item, new object[] { Hands }); yield return Until(() => Hands.IsHoldingPackage, 2);
            var middle = line[mid]; middle.y = River.Level + 2; Signal("d_falls", V(middle)); yield return PutAt(middle, 0); float from = Time.time, up = 0, under = -1, gone = -1; var start = Me.transform.position; Hold(Key.W, true); bool shot = false;
            yield return Until(() => Me.IsSwimming || Me.IsSinking, 3); from = Time.time;
            while (Time.time < from + 25 && gone < 0)
            {
                float eyes = Me.EyesUnder; if (eyes <= 0 && under < 0 && Me.IsSwimming) up = Time.time - from; if (eyes > .1f && under < 0 && Me.IsSinking) under = Time.time - from; if (!Me.IsAlive) gone = Time.time - from;
                if (!shot && eyes > .8f) { shot = true; yield return ScreenShot("going-under"); }
                yield return null;
            }
            Hold(Key.W, false); float far = Flat(start, Me.transform.position);
            Check("the head stays up for three seconds, then it goes under", up > 2.3f && up < 3.6f && under > 2.8f && under < 4.6f, $"up for {up:F1} s, under after {under:F1} s");
            Check("a few seconds later the river has won", gone > under + 3.5f && gone < under + 7 && Me.Cause == FirstPersonPlayer.DeathCause.Drowned, $"after {gone:F1} s, {far:F1} m from where it began, cause {Me.Cause}");
            yield return new WaitForSeconds(1.2f); yield return ScreenShot("drowned"); yield return Until(() => Mathf.Abs(item.transform.position.y - River.Level) < .4f, 8);
            Check("the package floats on top", item != null && item.Mode == DeliveryItem.ItemMode.Loose && Mathf.Abs(item.transform.position.y - River.Level) < .5f, $"{item.Mode} {item.transform.position.y - River.Level:F2} m from the surface");
            yield return Await("d_seen", 20); int run = runs.RunNumber; var other = FirstPersonPlayer.Active.First(p => p != null && !p.IsOwner); other.StandUp(other.transform.position);
            Signal("d_together"); yield return Until(() => runs.RunNumber != run && Playing, 60); Check("with everyone gone a new run starts", ok && Me.IsAlive && Me.IsSeated, $"run {runs.RunNumber}"); Signal("d_done"); yield return Await("d_left", 20);
        }
        private IEnumerator DrownClient()
        {
            yield return OpenCoop(); var director = runs.GetComponent<MonsterDirector>(); director.enabled = true; director.Limit(0, 0); yield return Await("d_up", 60); Begin(false); yield return Until(() => Playing, 40); Check("second player joins", ok, Status); if (!ok) yield break; Signal("d_joined");
            FirstPersonPlayer Other() => FirstPersonPlayer.Active.FirstOrDefault(p => p != null && !p.IsOwner);
            yield return Await("d_falls", 200); yield return Until(() => Other() != null && Other().Life == FirstPersonPlayer.LifeStage.Dead, 30); Check("the other player is seen to drown", ok && Other().Cause == FirstPersonPlayer.DeathCause.Drowned); Signal("d_seen");
            yield return Await("d_together", 20); int run = runs.RunNumber; var line = River.Points; var middle = line[line.Length / 2]; middle.y = River.Level - 2; yield return Until(() => !Me.IsSeated, 5); yield return new WaitForSeconds(.4f);
            yield return PutAt(middle, .2f); yield return Until(() => !Me.IsAlive, 20); Check("the second player drowns too", ok, $"{V(Me.transform.position)} seated {Me.IsSeated}");
            yield return Await("d_done", 60); yield return Until(() => runs.RunNumber != run && Me.IsAlive && Me.IsSeated, 30); Check("and is back in the new run", ok, $"run {runs.RunNumber}, {Me.Life}, seated {Me.IsSeated}"); Signal("d_left");
        }

        // The own view with the water over it. There is no screen to take a picture of in a test, so the layers are laid on top here.
        private IEnumerator ScreenShot(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            const int w = 1280, h = 720; var camera = Me.PlayerCamera; camera.enabled = false; yield return null;
            var target = new RenderTexture(w, h, 24); DrawForest(camera, target); RenderTexture.active = target; GL.PushMatrix(); GL.LoadPixelMatrix(0, w, h, 0);
            foreach (var (texture, color) in Me.GetComponent<WaterView>().Layers()) Graphics.DrawTexture(new Rect(0, 0, w, h), texture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, color * .5f);
            GL.PopMatrix(); var image = new Texture2D(w, h, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, w, h), 0, 0); image.Apply(); RenderTexture.active = null; camera.enabled = true;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), image.EncodeToPNG()); Destroy(image); target.Release(); Destroy(target);
        }
    }
}
#endif
