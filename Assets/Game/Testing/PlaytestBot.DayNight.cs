#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Globalization;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Testing
{
    // The whole day in a few seconds: a host, a client from the start and a client who joins at dusk.
    public sealed partial class PlaytestBot
    {
        private float brightness;
        private DayNightClock Clock => runs != null ? runs.GetComponent<DayNightClock>() : null;
        private ForestAmbience Sounds => runs.GetComponent<ForestAmbience>();
        // The run's clock minus the computer's clock. Equal on every machine that agrees about the time of day.
        private double Drift => Clock.Elapsed - DateTime.UtcNow.TimeOfDay.TotalSeconds;
        private void SignalTime(string name) => Signal(name, Drift.ToString("R", CultureInfo.InvariantCulture));
        private void CheckTime(string what, string signal, DayPhase phase)
        {
            double apart = Drift - double.Parse(Received(signal), CultureInfo.InvariantCulture);
            Check(what, Clock.Phase == phase && Math.Abs(apart) < 0.4, $"{Clock.Phase} {Clock.Progress:P0}, {apart * 1000:F0} ms from the host");
        }
        private IEnumerator TimeShot(string name)
        {
            yield return PlayerShot("time-" + name);
            yield return BoatShot("time-" + name + "-boat", new Vector3(-5, 2.4f, -7), new Vector3(0, 1, 6));
        }

        private IEnumerator NightHost()
        {
            yield return OpenCoop();
            Check("clock waits in the lobby", Clock != null && Clock.Phase == DayPhase.Day && Clock.Elapsed == 0);
            Begin(true);
            yield return Until(() => Playing, 40);
            Check("run starts by day", ok && Clock.Phase == DayPhase.Day && Clock.Elapsed < 5, Clock.Elapsed);
            if (!ok) yield break;
            Signal("n_up"); yield return Await("n_joined", 60);
            double was = Clock.Elapsed; yield return new WaitForSeconds(2);
            Check("time passes", Math.Abs(Clock.Elapsed - was - 2) < .5, Clock.Elapsed - was);
            var skipped = (Unity.Netcode.NetworkVariable<double>)typeof(DayNightClock).GetField("skipped", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(Clock);
            SignalTime("n_day"); yield return Await("n_day_ok", 20);
            yield return TimeShot("day"); float day = brightness;
            if (Sounds.enabled) { yield return Until(() => Sounds.Playing && Sounds.Volumes.x > .2f, 8); Check("birds and wind by day, no crickets", ok && Sounds.Volumes.y == 0 && Sounds.Volumes.z > .1f, Sounds.Volumes.ToString("F2")); }
            skipped.Value += 480 * .97 - Clock.Elapsed; yield return new WaitForSeconds(.5f);
            yield return TimeShot("golden");
            Clock.SkipAhead(); yield return new WaitForSeconds(.5f);
            Check("skipping ahead from day brings dusk", Clock.Phase == DayPhase.Dusk && Clock.Progress < .05f, Clock.Phase);
            skipped.Value += 150 * .5; yield return new WaitForSeconds(.5f);
            yield return TimeShot("dusk"); float dusk = brightness;
            SignalTime("n_dusk"); yield return Await("n_dusk_ok", 20); yield return Await("n_late_ok", 60);
            // Let nightfall arrive by itself.
            skipped.Value += (1 - Clock.Progress) * 150 - 2;
            yield return new WaitForSeconds(.5f); Check("still dusk just before night", Clock.Phase == DayPhase.Dusk, $"{Clock.Progress:P1}");
            yield return Until(() => Clock.IsNight, 5); Check("night falls by itself", ok);
            SignalTime("n_night"); yield return Await("n_night_ok", 20);
            yield return new WaitForSeconds(.5f);
            yield return TimeShot("night"); float night = brightness;
            if (Sounds.enabled) { yield return Until(() => Sounds.Volumes.x == 0 && Sounds.Volumes.y > .2f, 6); Check("crickets and wind at night, no birds", ok && Sounds.Playing && Sounds.Volumes.z > .1f, Sounds.Volumes.ToString("F2")); }
            // The night is meant to average about 12; how much sky a map shows moves that a little.
            Check("each part is darker than the one before", day > dusk * 1.5f && dusk > night * 2 && night < 14, $"average brightness of 255: day {day:F1}, dusk {dusk:F1}, night {night:F1}");
            Clock.SkipAhead(); yield return new WaitForSeconds(.5f); Check("dawn follows night", Clock.Phase == DayPhase.Dawn, Clock.Phase);
            skipped.Value += 30; yield return new WaitForSeconds(.5f); yield return TimeShot("dawn");
            Clock.SkipAhead(); yield return new WaitForSeconds(.5f); Check("day returns after dawn", Clock.Phase == DayPhase.Day, Clock.Phase);
            Clock.SkipAhead(); Clock.SkipAhead(); yield return new WaitForSeconds(.5f);
            Check("night again", Clock.IsNight, Clock.Phase);
            string before = LayoutText(); runs.StartNewRun();
            yield return Until(() => Playing && LayoutText() != before && Clock.Elapsed > 0, 40);
            Check("New Run starts by day again", ok && Clock.Phase == DayPhase.Day && Clock.Elapsed < 5, $"{Clock.Phase} {Clock.Elapsed:F1} s");
            yield return new WaitForSeconds(1);
            SignalTime("n_new"); yield return Await("n_new_ok", 60);
        }

        private IEnumerator NightClient()
        {
            bool late = role == "nlate";
            yield return OpenCoop();
            int nights = 0; Clock.PhaseChanged += p => { if (p == DayPhase.Night) nights++; };
            yield return Await(late ? "n_dusk" : "n_up", late ? 90 : 40); if (!ok) yield break;
            Begin(false);
            yield return Until(() => Playing, 40);
            Check("client joins", ok, Status); if (!ok) yield break;
            yield return new WaitForSeconds(1);
            if (late) { CheckTime("a player who joins at dusk sees dusk", "n_dusk", DayPhase.Dusk); Signal("n_late_ok"); }
            else
            {
                Signal("n_joined");
                yield return Await("n_day", 30); CheckTime("client has the host's daytime", "n_day", DayPhase.Day); Signal("n_day_ok");
                yield return Await("n_dusk", 60); yield return new WaitForSeconds(.3f);
                CheckTime("client has the host's dusk", "n_dusk", DayPhase.Dusk); Signal("n_dusk_ok");
            }
            yield return Await("n_night", 90); yield return new WaitForSeconds(.3f);
            CheckTime("night falls for the client too", "n_night", DayPhase.Night);
            Check("night is announced once", nights == 1, nights);
            if (!late) Signal("n_night_ok");
            yield return Await("n_new", 90);
            yield return Until(() => Playing && Clock.Phase == DayPhase.Day && Clock.Elapsed > 0, 20);
            // Building the map stops both games for some seconds. The shared clock may need a moment to line up again.
            float since = Time.unscaledTime, first = (float)(Drift - double.Parse(Received("n_new"), CultureInfo.InvariantCulture));
            yield return Until(() => Math.Abs(Drift - double.Parse(Received("n_new"), CultureInfo.InvariantCulture)) < .2, 5);
            Note($"clock after New Run: {first * 1000:F0} ms from the host at first, in step after {Time.unscaledTime - since:F1} s");
            CheckTime("client starts the new run by day", "n_new", DayPhase.Day);
            if (!late) Signal("n_new_ok"); else yield return Await("n_new_ok", 20);
        }
    }
}
#endif
