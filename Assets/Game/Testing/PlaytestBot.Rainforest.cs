#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DeliveryGame.Gameplay;
using DeliveryGame.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryGame.Testing
{
    // Co-op in the generated rainforest, a survey of random maps, and ground color comparisons.
    public sealed partial class PlaytestBot
    {
        private IEnumerator Open(int scene)
        {
            // The co-op session survives scene loads; remove it before opening another scene.
            if (Net != null) Destroy(Net.gameObject);
            yield return null;
            SceneManager.LoadScene(scene);
            yield return null; yield return null;
        }
        private static RainforestMapGenerator Forests => FindAnyObjectByType<RainforestMapGenerator>();
        private static float AboveGround(Vector3 p)
        {
            float best = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(p + Vector3.up, Vector3.down, 20, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<NetworkObject>() == null) best = Mathf.Min(best, hit.distance - 1);
            return best;
        }
        private IEnumerator OpenCoop()
        {
            yield return Open(2);
            session = FindAnyObjectByType<CoopSession>();
            runs = FindAnyObjectByType<RunSession>();
            // The other tests are about something else, and their robots do not run away.
            if (role != "shost" && role != "sclient" && !role.StartsWith("chase") && !role.StartsWith("film")) runs.GetComponent<MonsterDirector>().enabled = false;
            yield return new WaitForSeconds(0.5f);
        }
        private void CheckSpawn(string who)
        {
            float distance = Boat != null ? Flat(Boat.transform.position, runs.CurrentLayout.BoatSpawn.position) : -1;
            Check(who + " arrives by boat at the river mouth", Boat != null && Me.IsSeated && distance < 3, $"{distance:F1} m from the arrival point");
            Check(who + " camera shows the forest", Camera.main == Me.PlayerCamera, Camera.main != null ? Camera.main.name : "no main camera");
        }

        // One given map (-ptseeds) for the first run instead of a random one.
        private void UseGivenMap()
        {
            string wanted = Arg("-ptseeds"); if (wanted == null) return;
            Force("forceSeed", true); Force("fixedSeed", int.Parse(wanted, CultureInfo.InvariantCulture));
        }
        private void AnyMap() { if (Arg("-ptseeds") != null) Force("forceSeed", false); }
        private void Force(string field, object value) =>
            typeof(RunSession).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(runs, value);

        private void CheckMonsters(string who)
        {
            int Count(string name) => FindObjectsByType<Transform>().Count(t => t.name == name && t.parent != null && t.parent.name == "Rainforest_Generated");
            var squad = GameObject.Find("Gnome Squad");
            int gnomes = squad != null ? squad.transform.childCount - 1 : 0; // One child is the light.
            Check(who + " has the gnomes and the Bellringer, and the Hedgegrin only when it is switched on", gnomes == GnomeSquad.Names.Length && Count("Bellringer") == 1 && Count("Hedgegrin") == (FindAnyObjectByType<HedgegrinAmbush>().enabled ? 1 : 0),
                $"{gnomes} gnomes, {Count("Bellringer")} Bellringer, {Count("Hedgegrin")} Hedgegrin");
        }

        private IEnumerator ForestHost()
        {
            int delivered = 0;
            DeliveryEvents.Delivered += (item, value, target, actor) => delivered++;
            yield return OpenCoop();
            UseGivenMap();
            Begin(true);
            yield return Until(() => Playing, 40);
            Check("host starts in the rainforest", ok, Status);
            if (!ok) yield break;
            yield return new WaitForSeconds(1);
            Note($"map seed {runs.CurrentLayout.Seed}, generated in {Forests.LastGenerationMilliseconds:F0} ms");
            CheckSpawn("host");
            Check("sixteen named houses", runs.CurrentLayout.DeliveryPoints.Select(p => p.HouseLabel).Distinct().Count() == 16, string.Join(",", runs.CurrentLayout.DeliveryPoints.Select(p => p.HouseLabel)));
            Check("three packages start in the boat", Items.Count == 3 && Boat.Cargo.AttachedPackages.Count == 3, string.Join(",", Items.Select(i => i.HouseLabel)));
            CheckMonsters("host");
            yield return PlayerShot("coop-start");
            Signal("f_up", LayoutText());
            yield return Await("f_aboard", 60);
            // Bring the client as close as the river gets to the house nearest the water.
            var stop = Items.Select(i => DropOff(i.TargetId)).OrderBy(p => River.Distance(p, out _, out _)).First();
            float away = River.Distance(stop, out var landing, out _), along = 0;
            for (int i = 1; i < River.Points.Length && Flat(River.Points[i - 1], landing) > 5; i++) along += Vector3.Distance(River.Points[i - 1], River.Points[i]);
            yield return DriveTo(along, 30 + along / 6);
            Check("host drives to the stop", ok, $"{along:F0} m along the river, house {away:F0} m inland");
            yield return Park(stop);
            // Trees stand in the water here and there. Where one is in the way, land a little further on.
            for (int i = 1; i <= 4 && !Boat.CanLeave(Me); i++)
            {
                Note($"no way ashore from {V(Boat.transform.position)}, going on");
                Hold(UnityEngine.InputSystem.Key.S, true); yield return new WaitForSeconds(3); Hold(UnityEngine.InputSystem.Key.S, false); yield return DriveTo(along + i * 14, 25); yield return Park(stop);
            }
            Check("host parks at the bank", ok && Boat.CanLeave(Me), $"{Flat(Boat.transform.position, stop):F0} m from the house");
            Signal("f_parked", V(stop));
            StartCoroutine(Trace("other player as seen by host", () => Net.ConnectedClientsList.Where(c => c.ClientId != Net.LocalClientId && c.PlayerObject != null).Select(c => c.PlayerObject.transform.position).FirstOrDefault()));
            yield return Await("f_delivered", 200);
            Check("delivery in the rainforest counted once", delivered == 1, delivered);
            Check("the delivery paid the crew", CrewWallet.Find(Net) != null && CrewWallet.Find(Net).Money == 25 * delivered && delivered > 0, CrewWallet.Find(Net)?.Money);
            // Standing in a bush beside a house: the picture must show the house through the leaves.
            if (Me.IsSeated) yield return GetOut();
            var home = Forests.LayoutData.HousePads[0].Center; var bush = Forests.Dressing.PreviewBush(home, out float reach); var back = bush - home; back.y = 0; back.Normalize();
            foreach (float part in new[] { 1.25f, .3f })
            {
                yield return PutAt(OnLand(bush + back * (reach * part))); yield return LookAt(() => home + Vector3.up * 2);
                float off = Flat(Me.transform.position, bush) / reach;
                if (part < 1) Check("the host stands inside a bush", off < .65f, $"{off:F2} of its reach {reach:F1} m");
                yield return PlayerShot(part < 1 ? "coop-in-bush" : "coop-before-bush");
            }
            AnyMap();
            string before = LayoutText();
            runs.StartNewRun();
            yield return Until(() => Playing && LayoutText() != before && Items.Count == 3, 40);
            yield return new WaitForSeconds(1);
            Check("New Run makes a new rainforest", ok, $"seed {runs.CurrentLayout?.Seed}");
            CheckSpawn("host after New Run");
            CheckMonsters("host after New Run");
            Check("only one forest exists after New Run", FindObjectsByType<ForestRenderer>().Length == 1, FindObjectsByType<ForestRenderer>().Length);
            Signal("f_new", LayoutText());
            yield return Await("f_client_done", 60);
        }

        private IEnumerator ForestClient()
        {
            yield return OpenCoop();
            yield return Await("f_up", 60);
            Begin(false);
            yield return Until(() => Playing && Items.Count == 3, 40);
            Check("client joins in the rainforest", ok, Status);
            if (!ok) yield break;
            Check("client forest matches the host", LayoutText() == Received("f_up"), LayoutText());
            yield return new WaitForSeconds(1);
            CheckSpawn("client");
            CheckMonsters("client");
            StartCoroutine(Trace("client itself", () => Me != null ? Me.transform.position : Vector3.zero));
            Signal("f_aboard");
            yield return Await("f_parked", 300);
            var nearest = Items.OrderBy(i => Flat(DropOff(i.TargetId), V(Received("f_parked")))).First();
            yield return LookAt(() => nearest.transform.position + Vector3.up * 0.3f);
            yield return Tap(UnityEngine.InputSystem.Key.E); yield return Until(() => Hands.IsHoldingPackage, 1);
            Check("client can take a package while seated", ok && Me.IsSeated, Hands.HeldPackageHouseLabel);
            var taken = Hands.HeldPackage;
            yield return new WaitForSeconds(0.3f);
            yield return Tap(UnityEngine.InputSystem.Key.G); yield return Until(() => !Hands.IsHoldingPackage, 1);
            Check("putting it down stows it in the boat", ok && taken != null && taken.Mode == DeliveryItem.ItemMode.Cargo);
            yield return new WaitForSeconds(0.3f);
            yield return GetOut();
            float bankSide = Vector3.Dot(Me.transform.position - Boat.transform.position, V(Received("f_parked")) - Boat.transform.position), deep = River.Level - Me.transform.position.y;
            Check("client gets out at the bank", !Me.IsSeated, FormattableString.Invariant($"{V(Me.transform.position)}, boat {V(Boat.transform.position)} heading {Boat.transform.eulerAngles.y:F0}, {deep:F2} m of water, {(bankSide > 0 ? "house" : "river")} side"));
            for (int i = 0; i < 5 && !Hands.IsHoldingPackage; i++)
            {
                yield return WalkTo(() => nearest.transform.position, 1.5f, 3, false, false);
                yield return LookAt(() => nearest.transform.position + Vector3.up * 0.3f);
                string offered = Hands.InteractionPromptText; Vector3 stand = Boat.transform.InverseTransformPoint(Me.PlayerCamera.transform.position), lies = Boat.transform.InverseTransformPoint(nearest.transform.position);
                yield return Tap(UnityEngine.InputSystem.Key.E); yield return Until(() => Hands.IsHoldingPackage, 1);
                if (!Hands.IsHoldingPackage) Note($"no package yet, offered '{offered}' with the eye at {stand:F2} and the package at {lies:F2} in the boat, {Flat(Me.transform.position, nearest.transform.position):F1} m away, seated {Me.IsSeated}, prompt '{Hands.InteractionPromptText}'");
                if (!Hands.IsHoldingPackage && Me.IsSeated) yield return GetOut();
            }
            Check("client takes a package out of the boat", Hands.IsHoldingPackage && !Me.IsSeated, Hands.HeldPackageHouseLabel);
            if (Hands.IsHoldingPackage)
            {
                var item = Hands.HeldPackage; int id = item.TargetId;
                var goal = DropOff(id);
                // Plan a path around the real colliders, then walk all of it with the keyboard.
                // Beside the boat it can stand too close to a log to begin; then it plans from the house back to the boat.
                var path = FindPath(Me.transform.position, goal);
                if (path == null)
                {
                    Note("no path from here: " + pathReport); path = FindPath(goal, Me.transform.position, 6);
                    if (path != null) path.Reverse();
                }
                Check("a walkable path to the house exists", path != null, path != null ? $"{path.Count} m" : "none: " + pathReport);

                float started = Time.time, metres = 0, limit = Time.time + 170; var last = Me.transform.position; int stuck = 0;
                for (int i = 4; path != null && i < path.Count && Time.time < limit && stuck < 8; i += 2)
                {
                    var point = path[i];
                    yield return WalkTo(() => point, 1, 2.5f, true, false);
                    if (!ok) yield return WalkTo(() => point, 1, 5); // Leaning on a root: step round it.
                    if (!ok) stuck++;
                    metres += Flat(last, Me.transform.position); last = Me.transform.position;
                }
                yield return WalkTo(() => goal, 0.6f, 8, true, false);
                Check("client walks from the boat to the house", ok, $"{runs.CurrentLayout.DeliveryPoints.First(p => p.Id == id).HouseLabel}, {metres:F0} m in {Time.time - started:F0} s, {stuck} missed waypoints, ended {Flat(Me.transform.position, goal):F1} m away");
                var house = runs.CurrentLayout.DeliveryPoints.First(p => p.Id == id).DropOff;
                yield return LookAt(() => house.position + house.rotation * Vector3.forward * 3 + Vector3.up);
                yield return PlayerShot("coop-at-house");
                Check("deliver prompt shows at a real house", Hands.InteractionPromptText == "Deliver package", $"prompt '{Hands.InteractionPromptText}'");
                yield return Tap(UnityEngine.InputSystem.Key.E);
                yield return Until(() => item == null || !item.IsSpawned, 4);
                Check("client delivers at a real house", ok);
            }
            Signal("f_delivered");
            yield return Await("f_new", 60);
            yield return Until(() => Playing && LayoutText() == Received("f_new") && Items.Count == 3, 30);
            Check("client follows to the new rainforest", ok, $"seed {runs.CurrentLayout?.Seed}");
            yield return new WaitForSeconds(1);
            if (ok) CheckSpawn("client after New Run");
            Check("money is shared and kept for the next run", CrewWallet.Find(Net) != null && CrewWallet.Find(Net).Money == 25, CrewWallet.Find(Net)?.Money);
            Signal("f_client_done");
        }

        private static readonly Collider[] touching = new Collider[16];
        // A* over 1 m cells using the same colliders and slopes the player has to deal with.
        private static string pathReport = "";
        private static List<Vector3> FindPath(Vector3 from, Vector3 to, int reach = 1)
        {
            var data = Forests.LayoutData;
            Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
            Vector2Int start = Cell(from), goal = Cell(to);
            var height = new Dictionary<Vector2Int, float> { [start] = from.y };
            var cost = new Dictionary<Vector2Int, float> { [start] = 0 };
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            var done = new HashSet<Vector2Int>();
            var open = new SortedSet<(float, int, int)> { (0, start.x, start.y) };
            var nearest = start; pathReport = "";
            while (open.Count > 0 && done.Count < 120000)
            {
                var first = open.Min; open.Remove(first);
                var c = new Vector2Int(first.Item2, first.Item3);
                if (!done.Add(c)) continue;
                if ((c - goal).sqrMagnitude < (nearest - goal).sqrMagnitude) nearest = c;
                if ((c - goal).sqrMagnitude <= reach)
                {
                    var path = new List<Vector3>();
                    for (var p = c; ; p = parent[p]) { path.Add(new Vector3(p.x, height[p], p.y)); if (p == start) break; }
                    path.Reverse(); return path;
                }
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                {
                    var n = c + new Vector2Int(dx, dz);
                    if (n == c || done.Contains(n)) continue;
                    float step = Mathf.Sqrt(dx * dx + dz * dz);
                    if (!Physics.Raycast(new Vector3(n.x, height[c] + 1.2f, n.y), Vector3.down, out var hit, 3, ~0, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<RiverBoat>() != null || hit.collider.name == "Roots") continue; // Round the roots, not over them.
                    if (Mathf.Abs(hit.point.y - height[c]) > 0.65f * step || hit.normal.y < 0.75f) continue;
                    int count = Physics.OverlapCapsuleNonAlloc(hit.point + Vector3.up * 0.8f, hit.point + Vector3.up * 0.95f, 0.5f, touching, ~0, QueryTriggerInteraction.Ignore);
                    bool blocked = false;
                    for (int i = 0; i < count; i++)
                        if (!(touching[i] is TerrainCollider) && touching[i] != hit.collider && (touching[i].GetComponentInParent<NetworkObject>() == null || touching[i].GetComponentInParent<RiverBoat>() != null)) blocked = true;
                    // Low roots, and thin ones between two places.
                    var half = (hit.point + new Vector3(c.x, height[c], c.y)) / 2;
                    foreach (var at in new[] { hit.point, half })
                        blocked |= Physics.OverlapCapsule(at + Vector3.up * .85f, at + Vector3.up * .95f, .55f, ~0, QueryTriggerInteraction.Ignore).Any(t => t.name == "Roots");
                    if (blocked) continue;
                    float total = cost[c] + step * ((data.MaskAt(hit.point) & LayoutMask.Water) != 0 && hit.point.y < data.Rivers[0].WaterLevel ? 6 : 1);
                    if (cost.TryGetValue(n, out float known) && known <= total) continue;
                    cost[n] = total; height[n] = hit.point.y; parent[n] = c;
                    open.Add((total + Vector2Int.Distance(n, goal), n.x, n.y));
                }
            }
            var around = Physics.OverlapSphere(new Vector3(nearest.x, height[nearest] + 1, nearest.y), 2.5f, ~0, QueryTriggerInteraction.Ignore).Select(o => o.name).Distinct();
            pathReport = FormattableString.Invariant($"looked at {done.Count} places from {V(from)}, came within {Vector2Int.Distance(nearest, goal):F0} m of {V(to)} at {nearest.x},{height[nearest]:F1},{nearest.y}, next to {string.Join(", ", around)}");
            return null;
        }

        private IEnumerator Trace(string who, Func<Vector3> position)
        {
            for (int i = 0; i < 14; i++)
            {
                Note(FormattableString.Invariant($"{DateTime.Now:mm:ss.f} {who} {V(position())} server time {Net.ServerTime.Time:F2} local time {Net.LocalTime.Time:F2}"));
                yield return new WaitForSeconds(1);
            }
        }

        private IEnumerator PlayerShot(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var camera = Me.PlayerCamera;
            yield return FrameShot(name, camera);
            camera.enabled = true;
        }

        // Each process checks its own fixed set of pseudo-random seeds, like the ones New Run picks.
        private IEnumerator Seeds()
        {
            yield return Open(1);
            yield return Until(() => Forests != null && Forests.CurrentLayout != null, 60);
            var generator = Forests; var random = new System.Random(role[role.Length - 1] * 7919);
            var picked = new[] { 1, 2, 4, -7, -1322505663, -1299396619, -1362890775 }; bool chosen = role == "seeds7";
            // Run-Playtest.ps1 -Mode pool hands out its own list.
            string list = Arg("-ptseeds"); if (list != null) { picked = list.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray(); chosen = true; }
            int good = 0, broken = 0, total = chosen ? picked.Length : 8; double slowest = 0;
            for (int i = 0; i < total; i++)
            {
                int seed = chosen ? picked[i] : random.Next(int.MinValue, int.MaxValue);
                string error = null; RainforestValidationResult result = null;
                try { generator.Generate(seed); result = RainforestValidation.Check(generator); generator.Dressing.Validate(result); CheckClearWater(result, generator.CurrentLayout.Rivers[0]); slowest = Math.Max(slowest, generator.LastGenerationMilliseconds); }
                catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                if (error != null) { broken++; Note($"seed {seed} could not be generated: {error}"); }
                else if (result.Passed) { good++; Write("GOOD " + seed); }
                else Note($"seed {seed}: " + string.Join(" / ", result.Checks.Where(c => c.StartsWith("FAIL")).Take(4)));
                yield return null; yield return null;
            }
            Check("every random map can be generated", broken == 0, $"{good} of {total} pass every check, {broken} failed to generate, slowest {slowest:F0} ms");
        }

        // Slides a hull-sized box down the lane of the river to find logs, rocks and bridge posts in the way.
        private static void CheckClearWater(RainforestValidationResult result, DeliveryGame.Shared.Waterway river)
        {
            Physics.SyncTransforms();
            int blocked = 0; string first = "clear";
            for (int i = 4; i < river.Lane.Length - 4; i++)
            {
                var ahead = river.Lane[i + 1] - river.Lane[i - 1];
                foreach (var hit in Physics.OverlapBox(river.Lane[i] + Vector3.up * 0.8f, new Vector3(1.7f, 0.8f, 3.6f), Quaternion.LookRotation(ahead), ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit is TerrainCollider) continue;
                    if (blocked++ == 0) first = $"{hit.name} at {V(river.Lane[i])}";
                }
            }
            result.Check("clear water for the boat", blocked == 0, first);
        }

        private IEnumerator Colors()
        {
            yield return Open(1);
            yield return Until(() => Forests != null && Forests.CurrentLayout != null, 60);
            yield return new WaitForSeconds(1);
            var fly = FindAnyObjectByType<RainforestFlyCamera>(); fly.enabled = false;
            var camera = fly.GetComponentInChildren<Camera>();
            var materials = Forests.Settings.GroundCoverMaterials;
            var start = new Pose(camera.transform.position, camera.transform.rotation);
            var house = Forests.LayoutData.HousePads.First(h => h.Kind != HouseKind.Treehouse);
            var options = new (string, Color, Color)[] {
                ("before", Color.white, Color.white),
                ("current", materials[0].GetColor("_BaseColor"), materials[0].GetColor("_EmissionColor"))
            };
            foreach (var (name, tint, glow) in options)
            {
                foreach (var m in materials) { m.SetColor("_BaseColor", tint); m.SetColor("_EmissionColor", glow); }
                Forests.Generate(1); // The map draws with copies of these materials.
                camera.transform.SetPositionAndRotation(start.position, start.rotation);
                yield return FrameShot("color-" + name + "-start", camera);
                var eye = house.DropOff.position + house.Forward * 8 + Vector3.up * 3.2f;
                camera.transform.position = eye; camera.transform.LookAt(house.Center + Vector3.up * 1.5f);
                yield return FrameShot("color-" + name + "-house", camera);
            }
        }
    }
}
#endif
