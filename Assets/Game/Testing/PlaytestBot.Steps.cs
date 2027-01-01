#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // Records what the player really hears, and keeps the speakers of this computer quiet.
    public sealed class EarRecorder : MonoBehaviour
    {
        private readonly List<float> heard = new List<float>(48000 * 200);
        private int channels = 2;
        public int Count { get { lock (heard) return heard.Count; } }
        private void OnAudioFilterRead(float[] data, int count)
        {
            lock (heard) { channels = count; heard.AddRange(data); }
            Array.Clear(data, 0, data.Length);
        }
        public float Loudness(int from)
        {
            lock (heard) { double sum = 0; for (int i = from; i < heard.Count; i++) sum += heard[i] * heard[i]; return heard.Count > from ? Mathf.Sqrt((float)(sum / (heard.Count - from))) : 0; }
        }
        public void Save(string path)
        {
            lock (heard) using (var w = new BinaryWriter(File.Create(path)))
            {
                int rate = AudioSettings.outputSampleRate, bytes = heard.Count * 2;
                w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)channels);
                w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(bytes);
                foreach (float f in heard) w.Write((short)(Mathf.Clamp(f, -1, 1) * 32767));
            }
        }
    }

    // steps: walks, runs, sneaks, jumps, wades and swims over every kind of ground while a second player listens.
    public sealed partial class PlaytestBot
    {
        private struct Tread { public Footsteps Who; public Footing Ground; public float Loud, At; public bool Landed; public string Clip; }
        private readonly List<Tread> treads = new List<Tread>();
        private EarRecorder ears;
        private void Listen()
        {
            Footsteps.Stepped += (who, ground, loud, landed) => treads.Add(new Tread { Who = who, Ground = ground, Loud = loud, Landed = landed, At = Time.time, Clip = who.LastClip != null ? who.LastClip.name : "" });
        }
        private static float Depth(MapLayout layout, Vector3 p) => layout.WaterAt(p, out float level) ? level - BambooStalker.Ground(p) : -1;

        // A straight stretch where every bit of the way passes the test and nothing stands in it.
        private bool Lane(float length, Func<Vector3, bool> good, out Vector3 from, out Vector3 way, float steep = .3f)
        {
            Physics.SyncTransforms(); var random = new System.Random(3);
            for (int n = 0; n < 200000; n++)
            {
                from = OnLand(new Vector3(25 + (float)random.NextDouble() * (Terrain.activeTerrain.terrainData.size.x - 50), 0, 25 + (float)random.NextDouble() * (Terrain.activeTerrain.terrainData.size.x - 50))); way = default;
                if (!good(from)) continue;
                for (int k = 0; k < 8; k++)
                {
                    way = Quaternion.Euler(0, k * 45 + n % 45, 0) * Vector3.forward; bool fine = true; float before = from.y;
                    for (float d = 0; fine && d <= length; d += .5f) { var p = OnLand(from + way * d); fine = good(p) && Mathf.Abs(p.y - before) <= steep; before = p.y; }
                    if (!fine) continue;
                    var end = OnLand(from + way * length);
                    if (Physics.CheckCapsule(from + Vector3.up, end + Vector3.up, .55f, Solid, QueryTriggerInteraction.Ignore)) continue;
                    return true;
                }
            }
            from = way = default; return false;
        }
        // Everything but the ground itself: a capsule one metre up is clear of gentle terrain.
        private const int Solid = ~0;

        private IEnumerator Go(string name, Vector3 from, Vector3 way, float seconds, Key? with, Footing expected, float least, Action<List<Tread>> also = null)
        {
            yield return PutAt(from, .8f); yield return LookAt(() => from + way * 40 + Vector3.up);
            int mark = treads.Count, sound = ears.Count;
            if (with.HasValue) Hold(with.Value, true); Hold(Key.W, true); yield return new WaitForSeconds(seconds); Hold(Key.W, false); if (with.HasValue) Hold(with.Value, false);
            yield return new WaitForSeconds(.35f);
            var mine = treads.Skip(mark).Where(t => t.Who.gameObject == Me.gameObject && !t.Landed).ToList(); float loud = ears.Loudness(sound);
            int right = mine.Count(t => t.Ground == expected && t.Clip.StartsWith("Step" + expected));
            Check($"{name} sounds like {expected}", mine.Count >= least && right >= mine.Count * .75f, $"{right} of {mine.Count} steps, heard at {20 * Mathf.Log10(loud + 1e-6f):F0} dB");
            Check($"{name} can be heard", loud > .001f);
            also?.Invoke(mine);
        }
        // Puddles splash and slow people down, and it rains there and nowhere else.
        private IEnumerator Swamp(MapLayout layout)
        {
            var sounds = runs.GetComponent<ZoneSounds>(); Check("no rain outside the swamp", sounds.RainVolume == 0, sounds.RainVolume);
            var pool = layout.Pools.Where(p => p.w > 3.4f).OrderByDescending(p => layout.Climate(p).y).FirstOrDefault(); Check("found a puddle", pool.w > 0, $"{layout.Pools.Count} puddles"); if (pool.w <= 0) yield break;
            Vector3 middle = OnLand(pool), way = Enumerable.Range(0, 12).Select(i => Quaternion.Euler(0, i * 30, 0) * Vector3.forward).FirstOrDefault(d => !Physics.CheckCapsule(middle - d * 2 + Vector3.up, middle + d * 3 + Vector3.up, .5f, ~0, QueryTriggerInteraction.Ignore));
            yield return Go("wading through a puddle", OnLand(middle - way * 2), way, 1.4f, null, Footing.Water, 1);
            yield return PutAt(OnLand(middle - way * 2), .5f); yield return LookAt(() => middle + way * 20 + Vector3.up); var from = Me.transform.position; Hold(Key.W, true); yield return new WaitForSeconds(1); Hold(Key.W, false);
            float wet = Flat(from, Me.transform.position); Check("a puddle slows people to about half", wet > 1.2f && wet < 2.7f, $"{wet:F1} m in a second instead of 4");
            yield return Until(() => sounds.RainVolume > .3f, 5); Check("rain can be heard in the swamp", ok, sounds.RainVolume); yield return PlayerShot("swamp-puddle");
        }
        // The Hedgegrin is never far, jumps out at whoever comes close, and hides again when it lost them.
        private IEnumerator Lurker(MapLayout layout)
        {
            var ambush = runs.GetComponent<HedgegrinAmbush>(); if (!ambush.enabled) yield break; Check("there are many places to lurk", layout.Lairs.Count > 150, layout.Lairs.Count);
            var far = layout.Lairs.Where(l => Flat(l.position, ambush.Lair.Value) > 200).OrderBy(l => l.position.x).First(); var stand = OnLand(far.position + far.rotation * Vector3.forward * 2); yield return PutAt(stand, .5f);
            // It goes to any of the players, so look at all of them.
            var old = ambush.Lair.Value; float[] Away() => FindObjectsByType<FirstPersonPlayer>().Select(p => Flat(ambush.Lair.Value, p.transform.position)).ToArray(); string before = string.Join(" and ", Away().Select(d => $"{d:F0}"));
            float until = Time.time + 25; yield return Until(() => { if (Time.time > until - 24) ambush.Hurry(); return Flat(ambush.Lair.Value, old) > 1; }, 25);
            var after = Away(); Check("it moves to a bush near a player", ok && after.Min() > 14 && after.Min() < 40 && ambush.Hiding, $"from the players: {before} m before, {string.Join(" and ", after.Select(d => $"{d:F0}"))} m after"); if (!ok) yield break;
            var lair = ambush.Lair.Value; var rest = layout.Lairs.OrderBy(l => Flat(l.position, lair)).First(); yield return new WaitForSeconds(1);
            yield return PutAt(OnLand(lair + rest.rotation * Vector3.forward * 3), .2f); yield return Until(() => !ambush.Hiding, 3); Check("it jumps out at someone close", ok); yield return LookAt(() => ambush.Lair.Value + Vector3.up, .3f); yield return PlayerShot("hedgegrin-jump");
            yield return PutAt(stand, .5f); yield return Until(() => ambush.Hiding, 20); Check("it hides again when it lost them", ok, $"{Flat(ambush.Lair.Value, Me.transform.position):F0} m away");
        }
        private static float Pace(List<Tread> steps) => steps.Count < 3 ? 0 : Enumerable.Range(1, steps.Count - 1).Select(i => steps[i].At - steps[i - 1].At).OrderBy(x => x).ElementAt((steps.Count - 1) / 2);

        private IEnumerator StepsHost()
        {
            yield return OpenCoop(); Listen(); Begin(true); yield return Until(() => Playing, 40); Check("host starts", ok, Status); if (!ok) yield break;
            Signal("w_up"); yield return Await("w_joined", 60); if (!ok) yield break;
            ears = Me.PlayerCamera.gameObject.AddComponent<EarRecorder>(); var layout = runs.CurrentLayout;
            Hold(Key.W, true); yield return new WaitForSeconds(2); Hold(Key.W, false);
            Check("nobody makes steps while sitting in the boat", treads.Count == 0, treads.Count);
            foreach (var p in FirstPersonPlayer.Active.ToArray()) p.StandUp(p.transform.position);
            yield return new WaitForSeconds(.5f); treads.Clear();

            int noises = 0; layout.Disturb += (_, _) => noises++;
            float walk = 0, run = 0, crouch = 0, walkGap = 0, runGap = 0; Vector3 from, way;
            bool Dry(Vector3 p, Footing g) => !layout.WaterAt(p, out _) && layout.GroundAt(p) == g;
            ok = Lane(13, p => Dry(p, Footing.Grass), out from, out way); Check("found a grass lane", ok);
            if (ok)
            {
                Signal("w_beside", V(OnLand(from + way * 4 + Vector3.Cross(Vector3.up, way) * 3))); yield return Await("w_there", 20);
                yield return Go("walking on grass", from, way, 2.4f, null, Footing.Grass, 4, s => { walk = s.Average(t => t.Loud); walkGap = Pace(s); });
                yield return Go("running on grass", from, way, 1.8f, Key.LeftShift, Footing.Grass, 4, s => { run = s.Average(t => t.Loud); runGap = Pace(s); });
                yield return Go("sneaking on grass", from, way, 3, Key.LeftCtrl, Footing.Grass, 2, s => crouch = s.Average(t => t.Loud));
                Check("running is louder than walking, sneaking is quieter", crouch < walk * .7f && walk < run * .8f && crouch > 0, $"sneak {crouch:F2}, walk {walk:F2}, run {run:F2}");
                Check("birds are told about every step", noises > 5, noises);
                Check("steps come at the pace of the feet", walkGap > .46f && walkGap < .7f && runGap > .32f && runGap < .52f, $"every {walkGap:F2} s walking, {runGap:F2} s running");
                int still = treads.Count; yield return new WaitForSeconds(1.5f); Check("standing still is silent", treads.Count == still, treads.Count - still);
                int jump = treads.Count; yield return Tap(Key.Space); yield return new WaitForSeconds(1.2f);
                Check("a jump makes one landing", treads.Skip(jump).Count(t => t.Landed && t.Who.gameObject == Me.gameObject) == 1 && treads.Skip(jump).Count(t => t.Who.gameObject == Me.gameObject) == 1, treads.Count - jump);
            }
            ok = Lane(6, p => Dry(p, Footing.Leaves), out from, out way); Check("found a lane of leaves", ok); if (ok) yield return Go("walking on leaves", from, way, 1.5f, null, Footing.Leaves, 2);
            ok = Lane(6, p => Dry(p, Footing.Mud), out from, out way); Check("found a lane of mud", ok); if (ok) yield return Go("walking on mud", from, way, 1.5f, null, Footing.Mud, 2);
            ok = Lane(4, p => Depth(layout, p) > .1f && Depth(layout, p) < .34f, out from, out way); Check("found shallow water", ok); if (ok) yield return Go("wading", from, way, 1.1f, null, Footing.Water, 2);
            yield return Swamp(layout); yield return Lurker(layout);
            // Nobody can swim: there is only time for a few strokes.
            ok = Lane(6, p => Depth(layout, p) > 3, out from, out way, 1); Check("found deep water", ok);
            if (ok && layout.WaterAt(from, out float surface)) { from.y = surface - 1.2f; yield return Go("paddling", from, way, 1.7f, null, Footing.Water, 1); }

            var bridge = Forests.LayoutData.Crossings.Where(c => c.Type != World.CrossingType.Ford).ToList();
            if (bridge.Count > 0)
            {
                var c = bridge[0]; way = c.Rotation * Vector3.forward; from = c.Center - way * (Forests.BridgeGap(c) + 6.6f);
                if (Physics.Raycast(from + Vector3.up * 6, Vector3.down, out var deck, 12, ~0, QueryTriggerInteraction.Ignore)) from = deck.point;
                yield return Go("walking on a bridge", from, way, 1.3f, null, Footing.Wood, 2);
            }
            else Note("no bridge on this map");
            foreach (var (thing, ground) in new[] { ("Stone", Footing.Stone), ("Log", Footing.Wood) })
            {
                // Its top may be narrow, so drop onto it instead of walking.
                bool landed = false; string on = "none found";
                foreach (var box in FindObjectsByType<BoxCollider>().Where(b => b.name == thing && !layout.WaterAt(b.bounds.center, out _)).OrderByDescending(b => b.bounds.size.x * b.bounds.size.z).Take(6))
                {
                    var above = box.bounds.center + Vector3.up * (box.bounds.extents.y + 2);
                    if (!Physics.Raycast(above, Vector3.down, out var top, 4, ~0, QueryTriggerInteraction.Ignore) || top.collider != box) continue;
                    int mark = treads.Count; yield return PutAt(top.point + Vector3.up * 1.6f, 1.2f);
                    var first = treads.Skip(mark).FirstOrDefault(t => t.Landed && t.Who.gameObject == Me.gameObject); on = first.Who != null ? $"{first.Ground}, {first.Clip}" : "no landing";
                    landed = first.Who != null && first.Ground == ground && first.Clip.StartsWith("Step" + ground); if (landed) break;
                }
                Check($"landing on a {thing} sounds like {ground}", landed, on);
            }
            yield return new WaitForSeconds(1);
            Check("the same recording never plays twice in a row", Enumerable.Range(1, Mathf.Max(0, treads.Count(t => t.Who.gameObject == Me.gameObject) - 1)).All(i => { var m = treads.Where(t => t.Who.gameObject == Me.gameObject).ToList(); return m[i].Clip != m[i - 1].Clip; }));
            ears.Save(Path.Combine(Arg("-ptdir"), "own-steps.wav"));
            Signal("w_end", string.Join(",", treads.Where(t => t.Who.gameObject == Me.gameObject).GroupBy(t => t.Ground).Select(g => $"{g.Key}:{g.Count()}"))); yield return Await("w_end_ok", 20);
        }

        private IEnumerator StepsClient()
        {
            yield return OpenCoop(); Listen(); yield return Await("w_up", 40); Begin(false);
            yield return Until(() => Playing && Mate != null, 40); Check("client joins", ok, Status); if (!ok) yield break;
            ears = Me.PlayerCamera.gameObject.AddComponent<EarRecorder>(); yield return new WaitForSeconds(1); Signal("w_joined");
            yield return Await("w_beside", 90); if (!ok) yield break;
            yield return Until(() => !Me.IsSeated, 5); treads.Clear(); yield return PutAt(V(Received("w_beside")), .8f); treads.Clear(); int sound = ears.Count; Signal("w_there");
            yield return Until(() => treads.Count(t => t.Who.gameObject == Mate.gameObject) >= 4, 15); yield return new WaitForSeconds(.3f);
            float near = ears.Loudness(sound);
            Check("a player beside you can be heard walking", ok && near > .0007f, $"{20 * Mathf.Log10(near + 1e-6f):F0} dB");
            yield return Await("w_end", 200); ears.Save(Path.Combine(Arg("-ptdir"), "other-steps.wav"));
            var told = Received("w_end").Split(',').Select(x => x.Split(':')).ToDictionary(x => x[0], x => int.Parse(x[1]));
            var seen = treads.Where(t => t.Who.gameObject == Mate.gameObject).GroupBy(t => t.Ground).ToDictionary(g => g.Key.ToString(), g => g.Count());
            Check("both players hear the same steps", told.All(t => seen.TryGetValue(t.Key, out int n) && Mathf.Abs(n - t.Value) <= Mathf.Max(2, t.Value * .3f)),
                $"made {Received("w_end")}, heard {string.Join(",", seen.Select(g => $"{g.Key}:{g.Value}"))}");
            Signal("w_end_ok"); yield return new WaitForSeconds(.5f);
        }
    }
}
#endif
