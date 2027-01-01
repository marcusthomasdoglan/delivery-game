#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // The bamboo stalker: two players, one of them always on the menu.
    public sealed partial class PlaytestBot
    {
        private static BambooStalker Stalker => BambooStalker.Active.FirstOrDefault(s => s != null && s.IsSpawned);
        private static FirstPersonPlayer Mate => FirstPersonPlayer.Active.FirstOrDefault(p => p != null && p != Me);
        private static string FeetText(BambooStalker s) => string.Join(";", s.Feet.Select(V));
        private static float FeetApart(string a, string b) => a.Split(';').Zip(b.Split(';'), (x, y) => Vector3.Distance(V(x), V(y))).Max();
        private static Vector3 OnLand(Vector3 p) { p.y = BambooStalker.Ground(p); return p; }
        private bool Standable(Vector3 p) => !runs.CurrentLayout.WaterAt(p, out _) && p.x > 30 && p.z > 30 && p.x < Terrain.activeTerrain.terrainData.size.x - 30 && p.z < Terrain.activeTerrain.terrainData.size.z - 30 &&
            !Physics.OverlapCapsule(p + Vector3.up * 1.1f, p + Vector3.up * 2.4f, .6f, ~0, QueryTriggerInteraction.Ignore).Any(c => !(c is TerrainCollider));
        // Somewhere at this distance from a point, seen by the stalker or hidden from it.
        private IEnumerator StandWhere(Vector3 from, float distance, bool seen, BambooStalker s)
        {
            ok = false;
            for (int k = 0; k < 48 && !ok; k++)
            {
                var p = OnLand(from + Quaternion.Euler(0, k * 37.5f, 0) * Vector3.forward * (distance + k / 16));
                if (!Standable(p)) continue;
                yield return PutAt(p, .12f);
                ok = s.CanSee(Me) == seen;
            }
        }
        // Out of its sight, as near as this map allows. Around an open grove the nearest cover can be further off.
        private IEnumerator Hide(BambooStalker s)
        {
            foreach (float distance in new[] { 24f, 18, 30, 36, 42 }) { yield return StandWhere(s.transform.position, distance, false, s); if (ok) yield break; }
        }
        private IEnumerator PutAt(Vector3 spot, float wait)
        {
            var controller = Me.GetComponent<CharacterController>(); controller.enabled = false;
            Me.GetComponent<OwnerNetworkTransform>().Teleport(spot + Vector3.up * .06f, Me.transform.rotation, Me.transform.localScale);
            controller.enabled = true; Physics.SyncTransforms(); yield return new WaitForSeconds(wait);
        }

        // The stalker by itself on a plain background, to judge the model.
        // It never goes into the river, so only groves on the same bank count.
        private bool SameBank(Vector3 from, Vector3 to) { for (float t = 0; t <= 1; t += .02f) if (runs.CurrentLayout.WaterAt(Vector3.Lerp(from, to, t), out _)) return false; return true; }
        private void Portrait(string name, BambooStalker s, Vector3 from, Vector3 at, float fov)
        {
            const int layer = 31; var parts = s.GetComponentsInChildren<Renderer>(); var old = parts.Select(p => p.gameObject.layer).ToArray(); foreach (var p in parts) p.gameObject.layer = layer;
            var eye = new GameObject("Portrait").AddComponent<Camera>(); eye.cullingMask = 1 << layer; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(.62f, .68f, .7f); eye.fieldOfView = fov; eye.farClipPlane = 200;
            eye.transform.position = s.transform.TransformPoint(from); eye.transform.LookAt(s.transform.TransformPoint(at));
            var lamp = new GameObject("Lamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 80; lamp.intensity = 260; lamp.transform.position = eye.transform.position + Vector3.up * 2;
            bool fog = RenderSettings.fog; RenderSettings.fog = false;
            var target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); eye.targetTexture = target; eye.Render();
            RenderTexture.active = target; var image = new Texture2D(1600, 900, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Arg("-ptdir"), "portrait-" + name + ".png"), image.EncodeToPNG());
            RenderSettings.fog = fog; eye.targetTexture = null; Destroy(target); Destroy(image); Destroy(eye.gameObject); Destroy(lamp.gameObject); for (int i = 0; i < parts.Length; i++) parts[i].gameObject.layer = old[i];
        }

        private IEnumerator StalkerHost()
        {
            yield return OpenCoop();
            var director = runs.GetComponent<MonsterDirector>(); director.Limit(1, 2);
            Begin(true); yield return Until(() => Playing, 40); Check("host starts", ok, Status); if (!ok) yield break;
            Signal("s_up"); yield return Await("s_joined", 60);
            var spots = runs.CurrentLayout.AmbushSpots;
            Check("the map has bamboo groves", spots.Count >= 8, spots.Count);
            yield return Until(() => Stalker != null, 10); var s = Stalker; Check("one stalker comes with the run", ok && director.Spawned.Count == 1); if (!ok) yield break;
            yield return new WaitForSeconds(1);
            Check("it starts in a grove, far away, as a statue", s.Settled && spots.Any(p => Flat(p.position, s.transform.position) < 1) && Flat(s.transform.position, Me.transform.position) > 55, $"{Flat(s.transform.position, Me.transform.position):F0} m away");

            // Passing for bamboo.
            foreach (var p in FirstPersonPlayer.Active.ToArray()) p.StandUp(p.transform.position);
            yield return new WaitForSeconds(.4f);
            var grove = spots.OrderBy(p => Flat(p.position, runs.CurrentLayout.DeliveryPoints[0].DropOff.position)).First().position;
            var empty = spots.OrderByDescending(p => Flat(p.position, grove)).First().position;
            s.StandAt(grove, 999); yield return new WaitForSeconds(1.5f);
            yield return StandWhere(empty, 12, true, s); yield return StandWhere(empty, 12, false, s);
            yield return LookAt(() => empty + Vector3.up * 5); yield return PlayerShot("grove-empty");
            yield return StandWhere(grove, 13, true, s); Check("found a place to watch it from", ok);
            var ambience = runs.GetComponent<ForestAmbience>(); float beside = ambience.QuietAt(Me.transform.position), away = ambience.QuietAt(new Vector3(-500, 0, -500));
            Check("the forest falls silent near it and nowhere else", beside > .99f && away == 0, $"quiet {beside:F2} here, {away:F2} far away");
            string before = FeetText(s); var body = s.Stare;
            Portrait("statue", s, new Vector3(17, 5, 17), new Vector3(0, 8, 0), 46); Portrait("below", s, new Vector3(0, 2, -1), new Vector3(0, 12, -1.5f), 70); Portrait("face", s, new Vector3(1.2f, 7.5f, 3.2f), new Vector3(0, 12, .2f), 60);
            yield return LookAt(() => grove + Vector3.up * 1.5f); yield return PlayerShot("grove-stalker"); yield return LookAt(() => grove + Vector3.up * 11); yield return PlayerShot("grove-stalker-up");
            yield return Speed("beside the stalker", Me.PlayerCamera); Me.PlayerCamera.enabled = true;
            yield return new WaitForSeconds(2);
            Check("it stands perfectly still while someone watches from 13 m", s.Current == BambooStalker.Mood.Statue && FeetApart(before, FeetText(s)) < .001f && Vector3.Distance(body, s.Stare) < .001f, s.Current);
            Signal("s_statue", FeetText(s)); yield return Await("s_statue_ok", 20);

            // Waking up, and what it looks like from below.
            var item = Items.First(); item.GetType().GetMethod("Take", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(item, new object[] { Hands });
            yield return new WaitForSeconds(.3f); bool carrying = Hands.IsHoldingPackage;
            yield return StandWhere(grove, 6.5f, true, s); yield return LookAt(() => s.Stare, .3f);
            yield return Until(() => s.Current == BambooStalker.Mood.Wake, 2); Check("it wakes when someone comes close", ok, s.Current);
            float began = Time.time; yield return new WaitForSeconds(.9f); float lift = s.FootLift; yield return PlayerShot("wake-look-up");
            yield return LookAt(() => s.transform.position + Vector3.up * 2.5f, .1f); yield return PlayerShot("wake-leg");
            Check("the cane beside them lifts out of the ground first", lift > .5f && lift < 3, $"{lift:F1} m");
            yield return Until(() => s.Current == BambooStalker.Mood.Hunt, 4); Check("then it hunts", ok, $"{Time.time - began:F1} s after waking");
            Signal("s_hunt");
            yield return LookAt(() => s.Stare, .1f); yield return PlayerShot("hunt-look-up"); yield return new WaitForSeconds(.5f); Portrait("hunt", s, new Vector3(17, 5, 17), new Vector3(0, 7.5f, 0), 46); Portrait("foot", s, new Vector3(9, 2.2f, 9), new Vector3(3, 1.4f, 4), 40); Portrait("hips", s, new Vector3(5.5f, 4, 5.5f), new Vector3(0, 10, -1.5f), 62); Portrait("side", s, new Vector3(20, 7, 2), new Vector3(0, 9, -2), 46);
            yield return Until(() => s.Current == BambooStalker.Mood.Lash, 8); Check("the silk lashes at someone in reach", ok, s.Current);
            yield return LookAt(() => s.Stare, .1f); yield return new WaitForSeconds(.4f); yield return PlayerShot("lash");
            yield return Until(() => Me.Life == FirstPersonPlayer.LifeStage.Grabbed, 6); Check("standing still gets you grabbed", ok, Me.Life);
            float low = Me.transform.position.y; yield return new WaitForSeconds(2.2f); yield return PlayerShot("lift");
            yield return Until(() => Me.Life == FirstPersonPlayer.LifeStage.Dead, 6);
            Check("it lifts you up to its body and kills you", ok && Me.transform.position.y - low > 7, $"{Me.transform.position.y - low:F1} m up");
            Check("a carried package stays behind", carrying && !Hands.IsHoldingPackage && Items.Count == 3, $"{carrying}, {Items.Count} packages");
            yield return Tap(Key.Q); yield return Tap(Key.F); Check("the dead cannot do anything", !MyLight.IsLit && !Me.IsSeated && !Me.IsReadyForInteraction);
            yield return new WaitForSeconds(3); Check("then you watch your teammate", Me.Watching == Mate, Me.Watching); yield return PlayerShot("watching");
            yield return Until(() => s.Settled, 8); Check("it turns back into bamboo", ok, s.Current);

            // Everyone caught.
            string was = LayoutText(); Signal("s_yours", V(s.transform.position));
            yield return Await("s_dead", 60);
            yield return Until(() => Playing && LayoutText() != was && Mate != null && Mate.IsAlive, 45);
            Check("when nobody is left a new run starts and everyone is back", ok && Me.IsAlive, Me != null ? Me.Life.ToString() : "gone"); if (!ok) yield break;
            yield return Until(() => Stalker != null && Stalker.Settled, 15); s = Stalker; Check("with a new stalker", ok && director.Spawned.Count == 1); if (!ok) yield break;
            yield return new WaitForSeconds(1); spots = runs.CurrentLayout.AmbushSpots;

            // The boat is safe.
            var boat = Boat.transform.position; s.StandAt(boat + Boat.transform.forward * 7, 999); yield return new WaitForSeconds(4);
            Check("people sitting in the boat are left alone", Me.IsSeated && s.Current == BambooStalker.Mood.Statue, s.Current);

            // Breaking its line of sight.
            foreach (var p in FirstPersonPlayer.Active.ToArray()) p.StandUp(p.transform.position);
            Signal("s_aside"); yield return new WaitForSeconds(.5f);
            grove = spots.OrderBy(p => Flat(p.position, runs.CurrentLayout.DeliveryPoints[1].DropOff.position)).First().position;
            int escapes = 0, dodges = 0; var times = new List<float>();
            for (int round = 0; round < 3; round++)
            {
                s.StandAt(grove, 999); yield return new WaitForSeconds(.6f);
                yield return StandWhere(grove, 7, true, s); yield return Until(() => s.Current == BambooStalker.Mood.Hunt, 5);
                if (!ok) { Note("no hunt in round " + round + ": " + s.Current); continue; }
                yield return Hide(s); if (!ok) Note("no cover anywhere near"); float gone = Time.time;
                // Keep something in between, as a player circling a tree would.
                float until = Time.time + 25;
                while (Time.time < until && s.Current != BambooStalker.Mood.Statue) { if (s.CanSee(Me)) { yield return Hide(s); gone = Time.time; } yield return null; }
                if (s.Current == BambooStalker.Mood.Statue) { escapes++; times.Add(Time.time - gone); }
            }
            Check("out of sight for a few seconds, it gives up and becomes a statue", escapes == 3 && times.Max() < 5, $"{escapes} of 3, after {string.Join(", ", times.Select(t => t.ToString("F1")))} s");
            for (int round = 0; round < 3; round++)
            {
                s.StandAt(grove, 999); yield return new WaitForSeconds(.6f);
                yield return StandWhere(grove, 4.5f, true, s); yield return Until(() => s.Current == BambooStalker.Mood.Lash, 9);
                if (!ok) { Note("no lash in round " + round + ": " + s.Current); continue; }
                yield return new WaitForSeconds(.2f); yield return PutAt(OnLand(Me.transform.position + Me.transform.right * 2.2f), .1f);
                yield return Until(() => s.Current != BambooStalker.Mood.Lash, 2);
                if (Me.IsAlive && s.Current == BambooStalker.Mood.Hunt) dodges++; else { Note($"caught: {s.Current}"); break; }
            }
            Check("stepping aside in time dodges the silk", dodges == 3, $"{dodges} of 3");

            // Walking between groves.
            yield return StandWhere(runs.CurrentLayout.BoatSpawn.position, 20, false, s); s.StandAt(grove, 999); yield return new WaitForSeconds(.5f);
            Time.timeScale = 4; int arrived = 0, trunks = 0, wet = 0; float slip = 0, total = 0;
            var solids = Forests.Dressing.Renderer.GetComponents<CapsuleCollider>();
            foreach (var next in spots.Where(p => Flat(p.position, grove) > 30 && Flat(p.position, Me.transform.position) > 40 && SameBank(grove, p.position)).OrderBy(p => Flat(p.position, grove)).Take(4))
            {
                s.SendTo(next.position); float started = Time.time; var last = s.transform.position; var feet = s.Feet.ToArray();
                while (s.Current == BambooStalker.Mood.Roam && Time.time < started + 160)
                {
                    yield return null; total += Flat(last, s.transform.position); last = s.transform.position;
                    var middle = last + Vector3.up * 3.6f; if (solids.Any(t => Flat(t.center, last) < 8 && Vector3.Distance(t.ClosestPoint(middle), middle) < .3f)) trunks++;
                }
                yield return Until(() => s.Settled, 6);
                // When its way is blocked it may choose another grove, but it always has to end up in one.
                if (Flat(s.transform.position, next.position) < 1) arrived++;
                else { bool other = s.Current == BambooStalker.Mood.Statue && runs.CurrentLayout.AmbushSpots.Any(g => Flat(g.position, s.transform.position) < 1); if (other) arrived++; Note($"stopped {Flat(s.transform.position, next.position):F0} m from the grove it was sent to, {(other ? "in another grove" : "outside any grove")}, {s.Current}"); }
                if (runs.CurrentLayout.WaterAt(s.transform.position, out _)) wet++;
            }
            Check("it walks from grove to grove", arrived == 4 && trunks == 0 && wet == 0, $"{arrived} of 4, {total:F0} m, frames inside a trunk {trunks}");
            Signal("s_there", V(s.transform.position)); yield return Await("s_there_ok", 20);
            var here = s.transform.position; s.StandAt(here, 1); yield return Until(() => s.Current == BambooStalker.Mood.Roam, 12); Check("after a while it sets off by itself", ok, s.Current);
            Time.timeScale = 1;
            Clock.SkipAhead(); Clock.SkipAhead(); yield return Until(() => director.Spawned.Count == 2, 10); Check("a second one comes at night", ok, director.Spawned.Count);
            // Night portrait: lit from below by the best flashlight.
            yield return StandWhere(grove, 12, false, s); s.StandAt(grove, 999); MyLight.SetLevel(3); yield return new WaitForSeconds(.5f); yield return StandWhere(grove, 7.5f, true, s);
            yield return Tap(Key.Q); yield return LookAt(() => s.Stare, .8f); yield return PlayerShot("night-look-up");
            // A log or a rock where a leg belongs must not keep it shuffling.
            int calm = 0; string restless = ""; Time.timeScale = 4;
            foreach (var spot in spots)
            {
                if (Flat(Me.transform.position, spot.position) < 40) yield return PutAt(OnLand(spots.OrderByDescending(p => Flat(p.position, spot.position)).First().position + Vector3.right * 4), .3f);
                s.StandAt(spot.position, 999); yield return new WaitForSeconds(3); float until = Time.time + 2; bool rests = true; string why = "";
                while (Time.time < until) { if (!s.Settled) { rests = false; why = s.Restless(); } yield return null; }
                if (rests) calm++; else restless += $" [{V(spot.position)} {why}, nearest player {FirstPersonPlayer.Active.Min(p => Flat(p.transform.position, spot.position)):F0} m]";
            }
            Time.timeScale = 1; Check("it can stand still in every grove", calm == spots.Count, $"{calm} of {spots.Count}{restless}");
            Signal("s_end"); yield return Await("s_end_ok", 20);
        }

        private IEnumerator StalkerClient()
        {
            yield return OpenCoop(); yield return Await("s_up", 40); Begin(false);
            yield return Until(() => Playing && Mate != null, 40); Check("client joins", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(.5f); Signal("s_joined");
            yield return Await("s_statue", 90); yield return Until(() => Stalker != null && Stalker.Settled && FeetApart(FeetText(Stalker), Received("s_statue")) < .1f, 6);
            Check("client sees the same canes in the same places", ok, Stalker != null ? FeetApart(FeetText(Stalker), Received("s_statue")).ToString("F3") + " m apart" : "no stalker"); Signal("s_statue_ok");
            yield return Await("s_hunt", 40);
            // Watch the catch from the side.
            var side = Stalker.transform.position; for (int k = 0; k < 40; k++) { var p = OnLand(side + Quaternion.Euler(0, k * 40, 0) * Vector3.forward * (17 + k / 9)); if (Standable(p) && new[] { 1.5f, 6, 12 }.All(h => !Physics.SphereCast(p + Vector3.up, .6f, side + Vector3.up * h - p - Vector3.up, out _, 13, ~0, QueryTriggerInteraction.Ignore))) { yield return PutAt(p, .1f); break; } }
            yield return LookAt(() => Stalker.transform.position + Vector3.up * 7.5f); yield return PlayerShot("hunt-from-side");
            yield return Until(() => Mate.Life == FirstPersonPlayer.LifeStage.Grabbed, 12); Check("client sees the other player caught", ok, Mate.Life);
            yield return new WaitForSeconds(.9f); yield return LookAt(() => Stalker.transform.position + Vector3.up * 7.5f, .2f); yield return PlayerShot("lift-from-side");
            Check("client sees them hang from the silk", Vector3.Distance(Mate.transform.position + Vector3.up * Mate.Chest, Stalker.Grip) < .3f, Vector3.Distance(Mate.transform.position + Vector3.up * Mate.Chest, Stalker.Grip));
            yield return Until(() => Mate.Life == FirstPersonPlayer.LifeStage.Dead, 6); Check("and die", ok, Mate.Life);
            yield return Await("s_yours", 40); string was = LayoutText();
            var spot = V(Received("s_yours")); for (int k = 0; k < 30 && Me.IsAlive; k++) { var p = OnLand(spot + Quaternion.Euler(0, k * 40, 0) * Vector3.forward * 4); if (Standable(p)) { yield return PutAt(p, .1f); yield return Until(() => !Me.IsAlive, 14); } }
            yield return Until(() => Me.Life == FirstPersonPlayer.LifeStage.Dead, 8); Check("the client can be caught too", ok, Me.Life); Signal("s_dead");
            yield return Until(() => Playing && LayoutText() != was, 45); Check("client is back in the new run", ok && Me.IsAlive, Me != null ? Me.Life.ToString() : "gone");
            yield return Await("s_aside", 60); yield return PutAt(OnLand(runs.CurrentLayout.PlayerSpawn.position), .3f);
            yield return Await("s_there", 200); yield return Until(() => Stalker != null && Flat(Stalker.transform.position, V(Received("s_there"))) < .3f, 8); Check("client follows its walk", ok); Signal("s_there_ok");
            yield return Await("s_end", 90); Check("client saw the second one", BambooStalker.Active.Count() == 2, BambooStalker.Active.Count()); Signal("s_end_ok"); yield return new WaitForSeconds(.5f);
        }
    }
}
#endif
