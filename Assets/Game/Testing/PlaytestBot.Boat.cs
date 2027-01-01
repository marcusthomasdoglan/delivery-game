#if DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Testing
{
    // The river boat: one host and three riders, driven with the keyboard along the whole river.
    public sealed partial class PlaytestBot
    {
        private static RiverBoat Boat => Net != null ? RiverBoat.Find(Net) : null;
        private Waterway River => runs.CurrentLayout.Rivers[0];
        private string Seats() => string.Join(",", Enumerable.Range(0, Boat.SeatCount).Select(i => Boat.Occupant(i) != null ? "P" + Boat.Occupant(i).Slot.Value : "-"));
        private static float BoatYawTo(Vector3 p)
        {
            var d = p - Boat.transform.position; d.y = 0;
            return Vector3.SignedAngle(Vector3.ProjectOnPlane(Boat.transform.forward, Vector3.up), d, Vector3.up);
        }
        private void Helm(float turn, bool forward)
        {
            Hold(Key.D, turn > 5); Hold(Key.A, turn < -5); Hold(Key.W, forward);
        }
        private void LetGo() { foreach (var key in new[] { Key.W, Key.A, Key.S, Key.D }) Hold(key, false); }
        private float longestStop, topSpeed;
        // Steers for a point a little further along the free lane until the given distance along the river.
        private IEnumerator DriveTo(float goal, float timeout)
        {
            var points = River.Lane; var at = new float[points.Length];
            for (int i = 1; i < at.Length; i++) at[i] = at[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            float end = Time.time + timeout, stopped = 0; longestStop = topSpeed = 0; var last = Boat.transform.position;
            float Along()
            {
                int best = 0; for (int i = 1; i < points.Length; i++) if (Flat(points[i], Boat.transform.position) < Flat(points[best], Boat.transform.position)) best = i;
                return at[best];
            }
            goal = Mathf.Min(goal, at[at.Length - 1] - 14);
            while (Time.time < end && Along() < goal)
            {
                float ahead = Along() + 9; int next = 0; while (next < at.Length - 1 && at[next] < ahead) next++;
                float turn = BoatYawTo(points[next]);
                Helm(turn, Mathf.Abs(turn) < 55);
                yield return null;
                float speed = Flat(Boat.transform.position, last) / Mathf.Max(.001f, Time.deltaTime); last = Boat.transform.position;
                topSpeed = Mathf.Max(topSpeed, Boat.Speed);
                stopped = speed < 0.3f ? stopped + Time.deltaTime : 0; longestStop = Mathf.Max(longestStop, stopped);
            }
            LetGo(); yield return null;
            ok = Along() >= goal;
        }
        // Points the bow at the bank and drives until it rests there.
        private IEnumerator Park(Vector3 towards)
        {
            float end = Time.time + 25, still = 0; var last = Boat.transform.position;
            while (Time.time < end && still < 1)
            {
                float turn = BoatYawTo(towards); Helm(turn, Mathf.Abs(turn) < 25);
                yield return null;
                still = Mathf.Abs(turn) < 25 && Flat(last, Boat.transform.position) < 0.2f * Time.deltaTime ? still + Time.deltaTime : 0; last = Boat.transform.position;
            }
            LetGo(); yield return new WaitForSeconds(0.5f);
            ok = still >= 1;
        }
        private IEnumerator GetOut()
        {
            yield return Tap(Key.Space);
            yield return Until(() => Me != null && !Me.IsSeated, 2);
            yield return new WaitForSeconds(0.6f);
        }
        private IEnumerator Board()
        {
            for (int i = 0; i < 4 && !Me.IsSeated; i++)
            {
                Note($"boarding from {Flat(Me.transform.position, Boat.transform.position):F1} m, hint '{Hands.BoatHint}'");
                yield return WalkTo(() => Boat.transform.position, 2.6f, 3, false, false);
                yield return Tap(Key.F); yield return Until(() => Me.IsSeated, 1);
            }
            ok = Me.IsSeated;
        }
        private Vector3 BankPoint(bool right)
        {
            River.Distance(Boat.transform.position, out var center, out var along);
            return center + along * 5 + Vector3.Cross(Vector3.up, along) * (right ? 1 : -1) * (River.HalfWidth(center) + 8);
        }
        private IEnumerator BoatShot(string name, Vector3 local, Vector3 look)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var camera = new GameObject("BoatShot").AddComponent<Camera>();
            camera.fieldOfView = 60; Forests.Dressing.Renderer.ShowSky(camera); camera.farClipPlane = 300;
            var frame = Quaternion.Euler(0, Boat.transform.eulerAngles.y, 0);
            camera.transform.position = Boat.transform.position + frame * local; camera.transform.LookAt(Boat.transform.position + frame * look);
            yield return FrameShot(name, camera);
            Destroy(camera.gameObject);
        }

        private CourierAnimator Body(FirstPersonPlayer player) => player.GetComponentInChildren<CourierAnimator>(true);
        // Both blades go in once a stroke, and the rower holds on to both handles. The boat may already have moved this frame while the hands follow at its end.
        private void CheckRowing(int strokes, float seconds)
        {
            var rower = Boat.Occupant(0); var bones = Body(rower).GetComponent<Animator>(); float off = 0;
            foreach (bool right in new[] { true, false }) off = Mathf.Max(off, Vector3.Distance(bones.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand).position, Boat.Oars.Grip(right)));
            Check("the oars row and the rower holds them", rower.IsRowing && strokes >= seconds && off < .12f + Boat.Speed * Time.deltaTime, $"{strokes} dips in {seconds:F0} s, hands {off:F2} m from the grips");
        }
        private IEnumerator BoatHost()
        {
            yield return OpenCoop(); UseGivenMap();
            Begin(true);
            yield return Until(() => Playing && Boat != null && Me.IsSeated, 40);
            Check("host starts on the water in the driver's seat", ok && Me.Seat.Index == 0, Status);
            if (!ok) { Signal("b_up"); yield break; }
            yield return new WaitForSeconds(1);
            Note($"map seed {runs.CurrentLayout.Seed}, river up to {River.Width:F1} m wide");
            Check("at least four seats", Boat.SeatCount >= 4, Boat.SeatCount);
            Check("all packages start aboard", Items.Count == 3 && Boat.Cargo.AttachedPackages.Count == 3, $"{Boat.Cargo.AttachedPackages.Count} of {Items.Count}, room for {Boat.Cargo.Capacity}");
            Signal("b_up", LayoutText());
            for (int i = 1; i <= 3; i++) yield return Await($"b_in{i}", 90);
            Check("four players sit in four different seats", Enumerable.Range(0, 4).All(i => Boat.Occupant(i) != null), Seats());
            yield return PlayerShot("boat-driver-view");
            yield return BoatShot("boat-side", new Vector3(5.5f, 2.6f, 3.5f), new Vector3(0, .5f, 0));
            yield return BoatShot("boat-front", new Vector3(-2.6f, 2.2f, 7.5f), new Vector3(0, .5f, 0));
            Signal("b_go");
            int strokes = Boat.Oars != null ? Boat.Oars.Strokes : 0; float rowed = Time.time;
            yield return DriveTo(60, 25);
            if (Boat.Oars != null) CheckRowing(Boat.Oars.Strokes - strokes, Time.time - rowed);
            if (Boat.Oars != null)
            {
                Hold(Key.W, true);
                yield return LookAt(() => (Boat.Oars.Grip(true) + Boat.Oars.Grip(false)) * .5f + Boat.transform.forward * .1f);
                for (int i = 0; i < 3; i++) { yield return new WaitForSeconds(.4f); yield return PlayerShot("row-hands-" + i); yield return BoatShot("row-near-" + i, new Vector3(-1.7f, 1.35f, 2.4f), new Vector3(0, .7f, .7f)); }
                yield return LookAt(() => Boat.transform.position + Boat.transform.forward * 9 + Vector3.up); yield return PlayerShot("row-ahead");
                LetGo();
                // Rowing takes both hands: a package in them is stowed first.
                var near = Boat.Cargo.AttachedPackages.OrderBy(i => Flat(i.transform.position, Me.transform.position)).First();
                yield return LookAt(() => near.transform.position + Vector3.up * .3f); yield return Tap(Key.E); yield return Until(() => Hands.IsHoldingPackage, 2);
                bool took = ok; bool free = !Me.IsRowing; Hold(Key.W, true); yield return Until(() => !Hands.IsHoldingPackage, 2); LetGo();
                Check("starting to row stows the package in the hands", took && free && ok && Me.IsRowing && Boat.Cargo.AttachedPackages.Count == 3, $"took {took}, stowed {ok}, {Boat.Cargo.AttachedPackages.Count} aboard");
            }
            Hold(Key.S, true); yield return Until(() => Boat.Speed < 0.3f, 8); LetGo();
            yield return Tap(Key.Space); yield return new WaitForSeconds(0.5f);
            River.Distance(Boat.transform.position, out var middle, out _);
            // Where the river is narrow the bank can be within reach. Stepping onto it, or into its shallows, is fine.
            Check("nobody can step out into deep water", Me.IsSeated || River.Level - Me.transform.position.y < .4f, $"{Flat(middle, Boat.transform.position):F1} m from the middle of the river, " + (Me.IsSeated ? "seated" : $"out at {Flat(middle, Me.transform.position):F1} m, {River.Level - Me.transform.position.y:F2} m deep"));
            if (!Me.IsSeated) { yield return Board(); if (!Me.IsSeated || Me.Seat.Index != 0) { Check("host gets back to the oars", false, Seats()); Net.Shutdown(); yield break; } }
            float started = Time.time;
            yield return DriveTo(9999, 330);
            Check("boat drives the whole river", ok && longestStop < 2, $"{Time.time - started:F0} s, top speed {topSpeed:F1} m/s, longest stop {longestStop:F1} s");
            Check("everyone and everything is still aboard", Enumerable.Range(0, 4).All(i => Boat.Occupant(i) != null) && Boat.Cargo.AttachedPackages.Count == 3, Seats());
            // The river ends in a gorge with hardly any ground. Continue on an ordinary bank halfway up the river.
            var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            int half = River.Points.Length * 55 / 100;
            typeof(RiverBoat).GetField("position", hidden).SetValue(Boat, River.Lane[half]);
            typeof(RiverBoat).GetField("velocity", hidden).SetValue(Boat, Vector3.zero);
            typeof(RiverBoat).GetField("yaw", hidden).SetValue(Boat, Quaternion.LookRotation(River.Lane[half + 1] - River.Lane[half]).eulerAngles.y);
            yield return new WaitForSeconds(1);
            var bank = BankPoint(false);
            yield return Park(bank);
            Check("boat parks at the bank", ok, $"{Flat(Boat.transform.position, bank):F1} m from the target");
            yield return BoatShot("boat-parked", new Vector3(6, 3.2f, -5), new Vector3(0, .4f, 1));
            Signal("b_parked");
            yield return GetOut();
            Check("host gets out onto dry ground", !Me.IsSeated && Mathf.Abs(AboveGround(Me.transform.position)) < 0.3f && Me.transform.position.y > River.Level - 0.4f, $"{V(Me.transform.position)}, water {River.Level:F1}");
            for (int i = 1; i <= 3; i++) yield return Await($"b_out{i}", 30);
            var place = Boat.transform.position;
            yield return new WaitForSeconds(2);
            Check("parked boat stays where it was left", Vector3.Distance(place, Boat.transform.position) < 0.2f && Boat.Cargo.AttachedPackages.Count == 3, $"{Vector3.Distance(place, Boat.transform.position):F2} m");
            Signal("b_swap");
            yield return Await("b_wheel", 30);
            Check("another player takes the wheel", Boat.Occupant(0) != null && !Boat.Occupant(0).IsOwner, Seats());
            yield return Board();
            Check("host gets back in as a passenger", ok && Me.Seat.Index != 0, Seats());
            place = Boat.transform.position;
            Signal("b_client_drive");
            yield return Await("b_client_drove", 30);
            Check("the other player can drive", Flat(place, Boat.transform.position) > 5, $"{Flat(place, Boat.transform.position):F1} m");
            Signal("b_quit");
            yield return Until(() => Boat.Occupant(0) == null, 20);
            Check("a driver who quits frees the wheel", ok, Seats());
            yield return Until(() => Boat.Speed < 0.05f, 10);
            Check("boat without a driver stops", ok, $"{Boat.Speed:F2} m/s");
            yield return LookAt(() => Boat.transform.position + Boat.transform.forward + Vector3.up * 0.1f);
            string prompt = Hands.InteractionPromptText;
            for (int i = 0; i < 4 && Me.Seat.Index != 0; i++)
            {
                // Aim at the bench rather than at a package.
                yield return LookAt(() => Boat.transform.position + Boat.transform.rotation * new Vector3(i % 2 == 0 ? 0.85f : -0.85f, 0.5f, -0.2f + i * 0.3f));
                prompt = Hands.InteractionPromptText; yield return Tap(Key.E); yield return new WaitForSeconds(0.4f);
                if (Hands.IsHoldingPackage) { yield return Tap(Key.G); yield return new WaitForSeconds(0.4f); }
            }
            Check("a passenger can take over the wheel", Me.Seat.Index == 0, $"prompt '{prompt}', {Seats()}");
            string before = LayoutText();
            runs.StartNewRun();
            yield return Until(() => Playing && LayoutText() != before && Boat != null && Me.IsSeated && Items.Count == 3, 40);
            Signal("b_new", LayoutText());
            yield return Await("b_again2", 40); yield return Await("b_again3", 40);
            Check("New Run starts everyone aboard a fresh boat", FindObjectsByType<RiverBoat>().Length == 1 && Boat.Cargo.AttachedPackages.Count == 3 && Enumerable.Range(0, 3).All(i => Boat.Occupant(i) != null), Seats());
            Signal("b_end");
        }

        // Rams the bank at many places and angles, then checks that a player could get out and drive away again.
        private IEnumerator Beach()
        {
            int me = role[role.Length - 1] - '0';
            yield return OpenCoop();
            var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Set(object on, string field, object value) => on.GetType().GetField(field, hidden).SetValue(on, value);
            Set(runs, "forceSeed", true); Set(runs, "fixedSeed", new[] { 748932516, 1, -2027522854, 639039360, -1322505663, -1299396619, -1362890775, 1806401511 }[(me - 1) % 8]);
            Begin(true);
            yield return Until(() => Playing && Boat != null && Me.IsSeated, 40);
            if (!ok) { Check("started", false, Status); yield break; }
            Application.targetFrameRate = 200; Time.timeScale = 4;
            var random = new System.Random(me); var points = River.Lane;
            int stuck = 0, noExit = 0, trips = 0, slips = 0, stranded = 0, landings = 0, tries = 18;
            for (int t = 0; t < tries; t++)
            {
                // A third of the tries go to each closed end of the river, where there is least room.
                int at = t % 3 == 0 ? 3 + t / 3 % 4 : t % 3 == 1 ? points.Length - 5 - t / 3 % 4 : 8 + (points.Length - 17) * t / tries; float angle = random.Next(-180, 180);
                var ahead = points[at + 1] - points[at];
                Set(Boat, "position", points[at]); Set(Boat, "velocity", Vector3.zero);
                Set(Boat, "yaw", Quaternion.LookRotation(ahead).eulerAngles.y + angle * 0.45f);
                // Full throttle with some steering until it has come to rest or slid along for a while.
                int steer = random.Next(3);
                Hold(Key.W, true); Hold(Key.A, steer == 1); Hold(Key.D, steer == 2);
                yield return new WaitForSeconds(5);
                LetGo(); yield return new WaitForSeconds(1);
                var rest = Boat.transform.position; float heading = Boat.transform.eulerAngles.y;
                River.Distance(rest, out var center, out _);
                // The bow or a side is at the bank when the hull is this far off the middle.
                bool landed = t % 3 == 2 && Flat(rest, center) > River.HalfWidth(center) - 3; if (landed) landings++;
                if (!Boat.CanLeave(Me)) { if (landed) noExit++; Note($"no way out at {V(rest)} heading {heading:F0}, {Flat(rest, center):F1} m from the middle, end or gorge {t % 3 != 2}"); }
                // Out, up the bank, back and in again, twice, wherever it stopped.
                if (landed && Boat.CanLeave(Me))
                    for (int trip = 0; trip < 2 && Me.IsSeated; trip++)
                    {
                        trips++;
                        // The host drops requests that come faster than a person can press keys, and time runs four times faster here.
                        yield return new WaitForSecondsRealtime(.4f);
                        yield return GetOut(); yield return new WaitForSeconds(1);
                        var stood = Me.transform.position;
                        if (Me.IsSeated || Me.IsSwimming || stood.y < River.Level - .3f) { slips++; Note($"slipped at {V(stood)}, swimming {Me.IsSwimming}, seated {Me.IsSeated}, boat {V(rest)}"); }
                        River.Distance(stood, out var bankSide, out _); var inland = stood + Vector3.ProjectOnPlane(stood - bankSide, Vector3.up).normalized * 5;
                        yield return WalkTo(() => inland, 1, 4, false);
                        float climbed = Me.transform.position.y - stood.y, walked = Flat(stood, Me.transform.position);
                        yield return WalkTo(() => stood, .8f, 5, false);
                        yield return Board();
                        if (!ok) { stranded++; Note($"could not get back in from {V(Me.transform.position)}, boat {V(rest)}, had walked {walked:F1} m and climbed {climbed:F1} m"); break; }
                    }
                if (!Me.IsSeated) { Boat.TryBoard(Me); yield return Until(() => Me.IsSeated, 2); }
                // Leave like a player would: back off, then turn for the middle and go.
                float best = 0;
                for (int round = 0; round < 3 && best < 8; round++)
                {
                    Hold(Key.S, true); yield return new WaitForSeconds(2.5f); Hold(Key.S, false);
                    float end = Time.time + 6;
                    while (Time.time < end && best < 8)
                    {
                        River.Distance(Boat.transform.position, out var c, out var way);
                        if (at > points.Length / 2) way = -way; // Away from the nearest end.
                        float turn = BoatYawTo(c + way * 9); Helm(turn, Mathf.Abs(turn) < 50);
                        yield return null;
                        best = Mathf.Max(best, Flat(rest, Boat.transform.position));
                    }
                    LetGo();
                }
                if (best < 8) { stuck++; Note($"stuck at {V(rest)} heading {heading:F0}, moved {best:F1} m, {Flat(rest, center):F1} m from the middle"); }
            }
            Time.timeScale = 1;
            Check("boat always gets away from the bank", stuck == 0, $"{tries - stuck} of {tries}");
            Check("players can get out wherever it lands along the river", noExit == 0, $"{landings - noExit} of {landings} landings, not counting the gorges at both ends");
            Check("getting out and back in works at every bank", trips > 0 && slips == 0 && stranded == 0, $"{trips} round trips, {slips} slipped into the water, {stranded} could not get back in");
        }

        private IEnumerator BoatRider()

        {
            int me = role[role.Length - 1] - '0';
            yield return OpenCoop();
            yield return Await("b_up", 60);
            if (me > 1) yield return Await($"b_in{me - 1}", 60);
            Begin(false);
            yield return Until(() => Playing && Boat != null && Me.IsSeated && Items.Count == 3, 40);
            yield return new WaitForSeconds(0.5f);
            Check("rider joins in a passenger seat", ok && Me.Seat.Index > 0, ok ? Seats() : Status);
            Signal($"b_in{me}");
            if (!ok) yield break;
            yield return Await("b_go", 90);
            var speeds = new System.Collections.Generic.List<float>(); float worst = 0, skip = 0, loose = 0, travelled = 0; var last = Boat.transform.position; string parked = System.IO.Path.Combine(dir, "b_parked.sig");
            bool pictured = false; int dips = -1; float set = Time.time;
            while (!System.IO.File.Exists(parked) && Boat != null && travelled < 5000)
            {
                yield return new WaitForEndOfFrameOrNext();
                float step = Vector3.Distance(last, Boat.transform.position); last = Boat.transform.position;
                travelled += step;
                // Taking a picture stalls that process, so ignore the moments around one and around long frames.
                if (Time.deltaTime > 0.05f) skip = Time.time + 1;
                if (Time.time > skip && travelled > 100 && travelled < 600) speeds.Add(step / Time.deltaTime);
                if (Boat.Oars != null && dips < 0) dips = Boat.Oars.Strokes;
                worst = Mathf.Max(worst, Vector3.Distance(Me.transform.position, Boat.SeatPose(Me.Seat.Index).position));
                if (travelled > 200) foreach (var item in Items) if (item.Cargo != null) loose = Mathf.Max(loose, Vector3.Distance(item.transform.position, item.Cargo.SlotPose(item.CargoSlot).position));
                if (!pictured && travelled > 120) { pictured = true; yield return PlayerShot("boat-rider-view"); yield return BoatShot("boat-on-river", new Vector3(-7, 5, -12), new Vector3(0, 0, 6)); last = Boat.transform.position; skip = Time.time + 1.5f; }
            }
            if (Boat == null || speeds.Count == 0) { Check("ride finished", false, $"{travelled:F0} m"); yield break; }
            speeds.Sort(); float At(float part) => speeds[Mathf.Min(speeds.Count - 1, (int)(speeds.Count * part))];
            Check("rider stays on the seat and packages stay in place", travelled > 300 && worst < 0.25f && loose < 0.25f, $"{travelled:F0} m, off seat {worst:F2} m, packages off {loose:F2} m");
            if (Boat.Oars != null) CheckRowing(Boat.Oars.Strokes - dips, (Time.time - set) * .5f);
            Check("rider sees the boat move smoothly", At(.99f) < 11 && At(.05f) > 2.5f, $"boat speed on screen: slowest 5% {At(.05f):F1}, typical {At(.5f):F1}, fastest 1% {At(.99f):F1}, peak {At(1):F1} m/s over {speeds.Count} frames");
            yield return new WaitForSeconds(me * 0.4f);
            yield return GetOut();
            Check("rider gets out onto dry ground", !Me.IsSeated && Mathf.Abs(AboveGround(Me.transform.position)) < 0.3f, V(Me.transform.position));
            Signal($"b_out{me}");
            yield return Await("b_swap", 40);
            if (me == 1)
            {
                yield return Board();
                Check("first back in gets the wheel", ok && Me.Seat.Index == 0, Seats());
                Signal("b_wheel");
                yield return Await("b_client_drive", 30);
                Hold(Key.S, true); yield return new WaitForSeconds(4); LetGo();
                River.Distance(Boat.transform.position, out var c, out var along);
                float end = Time.time + 8;
                while (Time.time < end) { float turn = BoatYawTo(c - along * 30); Helm(turn, Mathf.Abs(turn) < 60); yield return null; }
                Signal("b_client_drove");
                yield return Await("b_quit", 30);
                Net.Shutdown(); // Quits with the keys still held.
                yield return new WaitForSeconds(1); LetGo();
                yield break;
            }
            yield return Await("b_new", 120);
            yield return Until(() => Playing && LayoutText() == Received("b_new") && Boat != null && Me.IsSeated, 40);
            Check("rider starts the new run aboard", ok, ok ? Seats() : Status);
            Signal($"b_again{me}");
            yield return Await("b_end", 60);
        }
        // Lets LateUpdate place players and packages before measuring them.
        private sealed class WaitForEndOfFrameOrNext : CustomYieldInstruction
        {
            private readonly int frame = Time.frameCount;
            public override bool keepWaiting => Time.frameCount == frame;
        }
    }
}
#endif
