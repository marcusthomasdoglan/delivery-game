#if DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeliveryGame.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // How the bamboo stalker hunts someone who really runs, on the keyboard, through the trees. One player per map.
    public sealed partial class PlaytestBot
    {
        // The most open way to run that leads away from a point.
        private Vector3 AwayFrom(Vector3 danger)
        {
            var away = Vector3.ProjectOnPlane(Me.transform.position - danger, Vector3.up).normalized; if (away == Vector3.zero) away = Vector3.forward;
            for (int i = 0; i < 13; i++)
            {
                var way = Quaternion.Euler(0, (i + 1) / 2 * 22 * (i % 2 == 0 ? 1 : -1), 0) * away;
                if (Standable(OnLand(Me.transform.position + way * 5)) && Standable(OnLand(Me.transform.position + way * 10))) return Me.transform.position + way * 10;
            }
            return Me.transform.position + away * 10;
        }
        // What a player who knows it hunts by sight would do: round the next trunk that hides them.
        private Vector3 OutOfSight(BambooStalker s)
        {
            var me = Me.transform.position; float now = Flat(me, s.transform.position);
            for (int k = 0; k < 60; k++)
            {
                var p = OnLand(me + Quaternion.Euler(0, k * 37.5f, 0) * Vector3.forward * (4 + k / 5)); var line = p + Vector3.up * 1.15f - s.Observer;
                if (Flat(p, s.transform.position) < now || !Standable(p)) continue;
                if (Physics.RaycastAll(s.Observer, line.normalized, line.magnitude - .3f, ~0, QueryTriggerInteraction.Ignore).Any(h => h.collider.name != "Bamboo" && h.collider.GetComponentInParent<Unity.Netcode.NetworkObject>() == null)) return p;
            }
            return AwayFrom(s.transform.position);
        }
        private void Run(Vector3 target, bool sprint)
        {
            var way = Vector3.ProjectOnPlane(target - Me.transform.position, Vector3.up);
            float error = Turn(Steer(way.normalized, way.magnitude), false);
            Hold(Key.W, error < 60); Hold(Key.LeftShift, sprint);
        }

        private IEnumerator Chase()
        {
            // 1 to 6 hunt, 7 to 12 patrol the same six maps.
            int number = int.Parse(role.Substring(5)); bool patrol = number > 6;
            yield return OpenCoop();
            var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            runs.GetType().GetField("forceSeed", hidden).SetValue(runs, true);
            runs.GetType().GetField("fixedSeed", hidden).SetValue(runs, new[] { -1012136036, -1322505663, -2027522854, 639039360, 2114612723, -766055955 }[(number - 1) % 6]);
            Begin(true); yield return Until(() => Playing && Stalker != null, 60); Check("host starts", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(1); var s = Stalker; Time.timeScale = 2;
            Write("NOTE map " + runs.CurrentLayout.Seed);
            foreach (var p in FirstPersonPlayer.Active.ToArray()) p.StandUp(p.transform.position);
            var groves = runs.CurrentLayout.AmbushSpots.Select(g => g.position).OrderBy(g => (g.x * 7 + g.z * 13) % 10).ToList();
            // smart: keeps running to somewhere it cannot see, and waits there quietly.
            var plans = new[] { "smart", "walk", "sprint", "hide", "smart", "sprint", "hide", "smart", "freeze" };
            var caught = new Dictionary<string, List<bool>>(); float worst = 0; int asleep = 0, never = 0;
            for (int round = 0; round < plans.Length && !patrol; round++)
            {
                string plan = plans[round]; var grove = groves[(round + number) % groves.Count];
                s.StandAt(grove, 999); yield return new WaitForSeconds(.5f);
                yield return StandWhere(grove, 14, true, s); if (!ok) { Note($"{plan}: cannot get near this grove"); continue; }
                float began = Time.time;
                while (Time.time < began + 8 && s.Current == BambooStalker.Mood.Statue) { Run(grove, false); yield return null; }
                if (s.Current == BambooStalker.Mood.Statue) { asleep++; Note($"{plan}: it did not wake, {Flat(grove, Me.transform.position):F0} m away at {Me.transform.position}, sees them: {s.CanSee(Me)}"); Hold(Key.W, false); continue; }
                Hold(Key.W, false); Hold(Key.LeftShift, false); yield return new WaitForSeconds(.45f); // Time to understand what is going on.
                Vector3 cover = Vector3.zero, target = AwayFrom(s.transform.position);
                if (plan == "hide")
                    for (int k = 0; k < 90 && cover == Vector3.zero; k++)
                    {
                        // Behind something: a line at eye height from above the grove is blocked there.
                        var p = OnLand(Me.transform.position + Quaternion.Euler(0, k * 37.5f, 0) * Vector3.forward * (7 + k / 6));
                        if (Standable(p) && Flat(p, grove) > Flat(Me.transform.position, grove) + 3 && Physics.Linecast(s.Observer, p + Vector3.up * 1.15f, out var wall, ~0, QueryTriggerInteraction.Ignore) && wall.distance > 4 && wall.collider.name != "Bamboo") cover = p;
                    }
                float start = Time.time, thought = 0, stuck = 0, still = 0, ran = 0, nearest = 99; int lashes = 0; var mood = s.Current; Vector3 was = s.transform.position, stood = Me.transform.position;
                while (Time.time < start + 45 && Me.Life == FirstPersonPlayer.LifeStage.Alive && s.Current != BambooStalker.Mood.Statue && s.Current != BambooStalker.Mood.Roam)
                {
                    if (plan == "freeze") { }
                    else if (plan == "smart")
                    {
                        if (Time.time > thought) { thought = Time.time + .5f; if (s.Sees || s.CanSee(Me)) target = OutOfSight(s); else target = Me.transform.position; }
                        if (Flat(target, Me.transform.position) > .8f) Run(target, true); else { Hold(Key.W, false); Hold(Key.LeftShift, false); }
                    }
                    else if (cover != Vector3.zero) { if (Flat(cover, Me.transform.position) > .8f) Run(cover, true); else { Hold(Key.W, false); Hold(Key.LeftShift, false); } }
                    else { if (Time.time > thought) { thought = Time.time + .6f; target = AwayFrom(s.transform.position); } Run(target, plan != "walk"); }
                    yield return null;
                    float dt = Time.deltaTime, away = Flat(s.transform.position, Me.transform.position), speed = Flat(was, s.transform.position) / Mathf.Max(.001f, dt); was = s.transform.position;
                    ran += Flat(stood, Me.transform.position); stood = Me.transform.position; nearest = Mathf.Min(nearest, away);
                    if (s.Current != mood) { if (s.Current == BambooStalker.Mood.Lash) lashes++; mood = s.Current; }
                    // Sees someone out of reach and still does not get anywhere.
                    still = mood == BambooStalker.Mood.Hunt && s.Sees && away > 6 && speed < 1 ? still + dt : 0; if (still > 1) stuck += dt;
                }
                Hold(Key.W, false); Hold(Key.LeftShift, false);
                bool got = Me.Life != FirstPersonPlayer.LifeStage.Alive; bool ended = got || s.Current == BambooStalker.Mood.Statue || s.Current == BambooStalker.Mood.Roam; if (!ended) never++;
                if (!caught.TryGetValue(plan, out var list)) caught[plan] = list = new List<bool>(); list.Add(got); worst = Mathf.Max(worst, stuck);
                Note($"{plan}{(plan == "hide" && cover == Vector3.zero ? " (no cover, sprinted)" : "")}: {(got ? "caught" : ended ? "got away" : "still hunted")} after {Time.time - start:F1} s and {ran:F0} m, {lashes} lashes, ends {Flat(s.transform.position, Me.transform.position):F0} m apart, nearest {nearest:F1} m, stuck {stuck:F1} s");
                if (got) { Me.Revive(); s.StandAt(grove, 999); yield return new WaitForSeconds(.3f); }
            }
            if (!patrol)
            {
                bool All(string plan) => caught.TryGetValue(plan, out var l) && l.All(x => x);
                Check("it wakes for everyone who walks up to it", asleep == 0, asleep);
                Check("whoever stands still or walks is caught", (!caught.ContainsKey("freeze") || All("freeze")) && (!caught.ContainsKey("walk") || caught["walk"].Any(x => x)));
                Check("every hunt comes to an end", never == 0, never);
                Check("it never gets stuck", worst < 1.5f, $"{worst:F1} s");
                yield break;
            }
            // Walking from grove to grove with nobody near.
            Time.timeScale = 4; int arrived = 0, sent = 0, inside = 0; float deepest = 9; var solids = Forests.Dressing.Renderer.GetComponents<CapsuleCollider>();
            s.StandAt(groves[0], 999); yield return PutAt(OnLand(runs.CurrentLayout.PlayerSpawn.position), .2f); var at = groves[0];
            foreach (var next in groves.Skip(1).Where(g => Flat(g, Me.transform.position) > 30).Take(4))
            {
                s.SendTo(next); sent++; float started = Time.time;
                while (s.Current == BambooStalker.Mood.Roam && Time.time < started + 250)
                {
                    yield return null; var body = s.transform.position + Vector3.up * 3.6f;
                    foreach (var t in solids) if (Flat(t.center, body) < 8) { float gap = Vector3.Distance(t.ClosestPoint(body), body); deepest = Mathf.Min(deepest, gap); if (gap < .3f) inside++; }
                }
                if (groves.Any(g => Flat(s.transform.position, g) < 1)) arrived++;
                if (Flat(s.transform.position, next) >= 1) Note($"patrol stopped {Flat(s.transform.position, next):F0} m from {next}, {s.Current}");
            }
            Check("it walks from grove to grove and around the trunks", arrived == sent && inside == 0, $"{arrived} of {sent}, nearest bark {deepest:F2} m, frames inside {inside}");
        }
    }
}
#endif
