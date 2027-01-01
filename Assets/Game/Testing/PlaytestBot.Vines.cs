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
    // vines: one player walks up to the decks, grabs the vines and climbs over the river with a package, while a second one watches.
    public sealed partial class PlaytestBot
    {
        private VineField Vines => runs.CurrentLayout.Vines;
        private float WaterTop => River.Level;
        // Somewhere to stand below an end of a crossing: where the vine comes over the deck.
        private Vector3 DeckUnder(Vine vine, bool far)
        {
            for (float t = far ? vine.Length - vine.Far : vine.Near; t > 0 && t < vine.Length; t += far ? -.3f : .3f)
            {
                var p = vine.At(t); if (Physics.SphereCast(p - Vector3.up * .3f, .3f, Vector3.down, out var hit, 3, ~0, QueryTriggerInteraction.Ignore) && !(hit.collider is TerrainCollider) && p.y - hit.point.y < 2.75f) return hit.point;
            }
            return Vector3.zero;
        }
        // From one deck to the other. Counts the seconds and how deep the feet came down.
        private float crossSeconds, lowestFeet; private int wetFrames;
        private IEnumerator Cross(Vine vine, bool back, bool fast = false)
        {
            Vector3 start = DeckUnder(vine, back), goal = DeckUnder(vine, !back); wetFrames = 0; lowestFeet = float.MaxValue; crossSeconds = 0;
            if (start == Vector3.zero || goal == Vector3.zero) { Note($"no deck below the vine: {V(start)} {V(goal)}"); ok = false; yield break; }
            if (Me.IsClimbing) Me.LetGo(0);
            yield return PutAt(start, .5f); var ahead = goal + Vector3.ProjectOnPlane(goal - start, Vector3.up).normalized * 8 + Vector3.up * 2;
            yield return LookAt(() => vine.At(back ? vine.Length * .4f : vine.Length * .6f));
            string prompt = Hands.InteractionPromptText;
            yield return Tap(Key.E); yield return Until(() => Me.IsClimbing, 1);
            if (!ok) { Note($"did not grab: prompt '{prompt}' at {V(Me.transform.position)}, deck {V(start)}"); yield break; }
            float from = Time.time; Hold(Key.W, true); Hold(Key.LeftShift, fast);
            while (Me.IsClimbing && Time.time < from + 60)
            {
                Turn(ahead - Me.PlayerCamera.transform.position, true); lowestFeet = Mathf.Min(lowestFeet, Me.transform.position.y); yield return null;
            }
            crossSeconds = Time.time - from; Hold(Key.W, false); Hold(Key.LeftShift, false); yield return new WaitForSeconds(.5f);
            if (Me.transform.position.y < WaterTop) wetFrames++;
            ok = !Me.IsClimbing && Flat(Me.transform.position, goal) < 3.2f && Me.transform.position.y > goal.y - .4f;
            if (!ok) Note($"ended at {V(Me.transform.position)}, climbing {Me.IsClimbing}, other deck {V(goal)}");
        }

        private IEnumerator VineHost()
        {
            yield return OpenCoop(); UseGivenMap(); Begin(true);
            yield return Until(() => Playing && Boat != null && Me.IsSeated, 60); Check("a run starts", ok, Status); if (!ok) yield break;
            Signal("v_up", LayoutText()); yield return Await("v_joined", 60);
            Me.StandUp(Me.transform.position); yield return new WaitForSeconds(.5f);

            var crossings = Enumerable.Range(0, Vines.Count).Select(i => Vines[i]).Where(v => v.Crossing).ToList(); int loose = Enumerable.Range(0, Vines.Count).Count(i => Vines[i].Above >= 0);
            Check("vines hang over the river", crossings.Count >= 6, $"{crossings.Count} over the river, {Vines.Count} in all, {loose} loose ends");

            // On foot up the ramp of every crossing, both sides.
            int up = 0, ramps = 0; var late = new List<string>();
            foreach (var deck in FindObjectsByType<BoxCollider>().Where(c => c.name == "Vine deck"))
            {
                var planks = FindObjectsByType<CapsuleCollider>().Where(c => c.name == "Vine ramp").OrderBy(c => Flat(c.transform.position, deck.transform.position)).First();
                Vector3 a = planks.transform.position + planks.transform.forward * (planks.height / 2), b = planks.transform.position - planks.transform.forward * (planks.height / 2), foot = a.y < b.y ? a : b, top = a.y < b.y ? b : a;
                var start = foot + Vector3.ProjectOnPlane(foot - top, Vector3.up).normalized * .6f; start.y = BambooStalker.Ground(start); ramps++;
                yield return PutAt(start, .25f); var middle = deck.transform.position;
                yield return WalkTo(() => top, .6f, 8, false, false); yield return WalkTo(() => middle, .8f, 4, false, false);
                if (ok && Me.transform.position.y > middle.y - .2f) up++; else late.Add($"{V(Me.transform.position)} for {V(middle)}");
                if (ramps == 3) yield return PlayerShot("on-the-deck");
            }
            Check("every ramp can be walked up", up == ramps && ramps > 8, $"{up} of {ramps} {string.Join(" / ", late.Take(4))}");

            // Over and back, then every other one once.
            int over = 0; var times = new List<float>(); float low = float.MaxValue; int wet = 0;
            for (int i = 0; i < crossings.Count; i++)
            {
                if (i == 1) { Signal("v_first", FormattableString.Invariant($"{i}")); }
                yield return Cross(crossings[i], i % 2 == 1, i % 3 == 2); if (ok) { over++; times.Add(crossings[i].Length / crossSeconds); }
                low = Mathf.Min(low, lowestFeet - WaterTop); wet += wetFrames;
            }
            Check("every vine over the river can be climbed from deck to deck", over == crossings.Count && wet == 0, $"{over} of {crossings.Count}, {(times.Count > 0 ? times.Min() : 0):F1} to {(times.Count > 0 ? times.Max() : 0):F1} m/s, feet never below {low:F1} m over the water");
            yield return Await("v_seen", 30);

            // Hanging still, letting go over the water, and a second try in the air.
            var vine = crossings[1]; var deckAt = DeckUnder(vine, false); yield return PutAt(deckAt, .5f); yield return LookAt(() => vine.At(vine.Length * .6f));
            yield return Tap(Key.E); yield return Until(() => Me.IsClimbing, 1); Hold(Key.W, true); yield return new WaitForSeconds(3.2f); Hold(Key.W, false); yield return new WaitForSeconds(.3f);
            var hung = Me.transform.position; yield return PlayerShot("hanging"); yield return new WaitForSeconds(1.5f);
            Check("a player who stops keeps hanging there", Me.IsClimbing && Vector3.Distance(hung, Me.transform.position) < .05f, $"{V(hung)} {V(Me.transform.position)}");
            yield return LookAt(() => Me.PlayerCamera.transform.position + Vector3.down * 5 + (vine.At(vine.Length * .6f) - Me.transform.position)); yield return PlayerShot("hanging-looking-down");
            yield return Tap(Key.Space); yield return null; bool free = !Me.IsClimbing; yield return Until(() => Me.transform.position.y < WaterTop - .2f, 4);
            Check("Space lets go and the player falls into the river", free && ok, V(Me.transform.position));

            // With a package, which then sits on the back.
            yield return PutAt(Boat.transform.position + Vector3.up * 2, .5f); var item = Items.First(); typeof(DeliveryItem).GetMethod("Take", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(item, new object[] { Hands });
            yield return Until(() => Hands.IsHoldingPackage, 2); yield return Cross(crossings[1], false);
            Check("a package comes along on the back", ok && Hands.IsHoldingPackage, $"{crossSeconds:F1} s, holding {Hands.IsHoldingPackage}");

            // A loose end: up it, and onto the vine it hangs from.
            int tried = 0, climbed = 0;
            for (int i = 0; i < Vines.Count && tried < 5; i++)
            {
                var end = Vines[i]; if (end.Above < 0) continue; var tip = end.At(end.Length); var ground = tip; ground.y = BambooStalker.Ground(tip); if (tip.y - ground.y > 2.9f || tip.y - ground.y < 1.2f || runs.CurrentLayout.WaterAt(ground, out _)) continue;
                tried++; yield return PutAt(ground + Vector3.right * .5f, .4f); yield return LookAt(() => end.At(end.Length - .2f)); yield return Tap(Key.E); yield return Until(() => Me.IsClimbing, .5f); if (!ok) { Note($"loose end not grabbed at {V(tip)}, prompt '{Hands.InteractionPromptText}'"); continue; }
                var on = Me.Vine; Hold(Key.W, true); yield return Until(() => !Me.IsClimbing || Me.Vine.Above < 0, 9); Hold(Key.W, false); if (Me.IsClimbing && Me.Vine.Above < 0) climbed++; else Note($"stayed on the loose end at {V(Me.transform.position)}, {end.Length:F1} m long");
                if (tried == 1) yield return PlayerShot("up-a-loose-end"); yield return Tap(Key.Space); yield return new WaitForSeconds(.6f);
            }
            Check("a loose end leads up to the vine above", tried == 0 || climbed >= tried - 1, $"{climbed} of {tried}");
            Signal("v_done"); yield return Await("v_left", 20);
        }

        private IEnumerator VineClient()
        {
            yield return OpenCoop(); yield return Await("v_up", 60); Begin(false); yield return Until(() => Playing, 40); Check("second player joins", ok, Status); if (!ok) yield break;
            Check("both have the same map", LayoutText() == Received("v_up")); Signal("v_joined");
            yield return Await("v_first", 300); var vine = Enumerable.Range(0, Vines.Count).Select(i => Vines[i]).Where(v => v.Crossing).ElementAt(1);
            FirstPersonPlayer Other() => FirstPersonPlayer.Active.FirstOrDefault(p => p != null && !p.IsOwner);
            yield return Until(() => Other() != null && Other().IsClimbing, 30); Check("the other player is seen on a vine", ok);
            float worst = 0; int frames = 0; var shot = false; float at = Other().VineAt, moved = 0;
            while (Other() != null && Other().IsClimbing && frames < 3000)
            {
                frames++; var on = Other().Vine; var hands = Other().transform.position + Vector3.up * FirstPersonPlayer.HangBelow; on.Closest(hands, out float off); if (frames > 30) worst = Mathf.Max(worst, off); moved += Mathf.Abs(Other().VineAt - at); at = Other().VineAt;
                if (!shot && frames > 150)
                {
                    shot = true; var eye = new GameObject("Eye").AddComponent<Camera>(); eye.fieldOfView = 50; eye.transform.position = hands + Other().transform.right * 3.4f - Vector3.up * .5f; eye.transform.LookAt(hands - Vector3.up * .8f); yield return FrameShot("other-on-the-vine", eye); Destroy(eye.gameObject); Me.PlayerCamera.enabled = true;
                }
                yield return null;
            }
            Check("the other player follows the vine hand over hand", frames > 100 && worst < .35f && moved > 8, $"{frames} frames, at most {worst:F2} m off the vine, {moved:F1} m moved");
            Signal("v_seen"); yield return Await("v_done", 300); Signal("v_left");
        }
    }
}
#endif
