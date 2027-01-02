#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DeliveryGame.Gameplay;
using DeliveryGame.Shared;
using DeliveryGame.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeliveryGame.Testing
{
    // Development-build test driver. Does nothing unless -ptrole and -ptdir are passed.
    // Plays through real processes, a real UDP connection and simulated keyboard/mouse devices.
    public sealed partial class PlaytestBot : MonoBehaviour
    {
        private const float Sensitivity = 0.12f;
        private static string role, dir;
        private Keyboard keyboard;
        private Mouse mouse;
        private readonly HashSet<Key> keys = new HashSet<Key>();
        private CoopSession session;
        private RunSession runs;
        private int problems;
        private bool ok;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            role = Arg("-ptrole"); dir = Arg("-ptdir");
            if (role == null || dir == null) return;
            var go = new GameObject("PlaytestBot");
            DontDestroyOnLoad(go);
            go.AddComponent<PlaytestBot>();
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        // ---------- reporting and cross-process signals ----------
        private void Write(string line) => File.AppendAllText(Path.Combine(dir, role + ".txt"), line + "\n");
        private void Check(string name, bool pass, object detail = null) => Write($"{(pass ? "PASS" : "FAIL")} {name} | {detail}");
        private void Note(string text) => Write("NOTE " + text);
        private static void Signal(string name, string content = "")
        {
            string temp = Path.Combine(dir, $"{name}.{role}.tmp");
            File.WriteAllText(temp, content);
            File.Move(temp, Path.Combine(dir, name + ".sig"));
        }
        private static string Received(string name) => File.ReadAllText(Path.Combine(dir, name + ".sig"));
        private IEnumerator Await(string name, float timeout = 60)
        {
            string path = Path.Combine(dir, name + ".sig");
            yield return Until(() => File.Exists(path), timeout);
            if (!ok) Check("reached step " + name, false, $"no signal after {timeout}s");
        }
        private IEnumerator Until(Func<bool> condition, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (!condition() && Time.realtimeSinceStartup < end) yield return null;
            ok = condition();
        }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            // Only the footstep test listens, and it keeps the speakers quiet itself.
            if (role != "whost" && role != "wclient") AudioListener.volume = 0;
            Application.logMessageReceived += (text, stack, type) =>
            {
                if (type == LogType.Log) return;
                if (++problems <= 25) Write($"LOG {type}: {text.Replace('\n', ' ')} @ {stack.Split('\n').FirstOrDefault()}");
            };
        }

        private IEnumerator Start()
        {
            StartCoroutine(Watchdog());
            // Isolate the bot from the person's real keyboard and mouse.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            foreach (var device in InputSystem.devices.ToArray()) InputSystem.RemoveDevice(device);
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            if (role == "forest") yield return Forest();
            else if (role == "fhost") yield return ForestHost();
            else if (role == "fclient") yield return ForestClient();
            else if (role == "bhost") yield return BoatHost();
            else if (role.StartsWith("beach")) yield return Beach();
            else if (role.StartsWith("brider")) yield return BoatRider();
            else if (role == "nhost") yield return NightHost();
            else if (role == "nclient" || role == "nlate") yield return NightClient();
            else if (role == "shost") yield return StalkerHost();
            else if (role == "sclient") yield return StalkerClient();
            else if (role.StartsWith("chase")) yield return Chase();
            else if (role.StartsWith("film")) yield return Film();
            else if (role == "lhost") yield return LightHost();
            else if (role == "lclient") yield return LightClient();
            else if (role == "whost") yield return StepsHost();
            else if (role == "wclient") yield return StepsClient();
            else if (role == "colors") yield return Colors();
            else if (role == "limits") yield return Limits();
            else if (role.StartsWith("seeds")) yield return Seeds();
            else
            {
                session = FindAnyObjectByType<CoopSession>();
                runs = FindAnyObjectByType<RunSession>();
                yield return new WaitForSeconds(0.5f);
                if (role == "host") yield return Host();
                else if (role == "client") yield return Client();
                else yield return Extra();
            }
            Write($"DONE warnings-and-errors={problems}");
            Application.Quit();
        }

        private IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(role.StartsWith("b") ? 640 : role.StartsWith("f") || role == "shost" || role == "sclient" ? 560 : 280);
            Check("finished in time", false, "watchdog stopped the run");
            Application.Quit();
        }

        // ---------- game access ----------
        private static NetworkManager Net => NetworkManager.Singleton;
        private static FirstPersonPlayer Me => Net != null && Net.LocalClient?.PlayerObject != null
            ? Net.LocalClient.PlayerObject.GetComponent<FirstPersonPlayer>() : null;
        private static PlayerInteraction Hands => Me != null ? Me.GetComponent<PlayerInteraction>() : null;
        private static bool Playing => Me != null && Me.IsReadyForInteraction;
        private static List<DeliveryItem> Items => DeliveryItem.Active.Where(i => i != null && i.IsSpawned).ToList();
        // Same private method the Host and Join buttons call.
        private void Begin(bool host)
        {
            // Separate ports let different test modes run at the same time.
            int port = role == "limits" ? 7786 : role.StartsWith("film") ? 7820 + role[role.Length - 1] - '0' : role.StartsWith("chase") ? 7800 + int.Parse(role.Substring(5)) : role.StartsWith("beach") ? 7790 + role[role.Length - 1] - '0' : role.StartsWith("b") ? 7781 : role.StartsWith("f") ? 7782 : role.StartsWith("n") ? 7783 : role.StartsWith("l") ? 7784 : role.StartsWith("s") ? 7785 : 7777;
            typeof(CoopSession).GetField("port", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(session, (ushort)port);
            typeof(CoopSession)
            .GetMethod("StartSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, new object[] { host });
        }
        private string Status => (string)typeof(CoopSession)
            .GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
        private string LayoutText()
        {
            var layout = runs.CurrentLayout;
            if (layout == null) return "none";
            var text = new StringBuilder($"run {runs.RunNumber} seed {layout.Seed}");
            foreach (var p in layout.DeliveryPoints)
                text.Append(FormattableString.Invariant($" {p.Id}:{p.HouseLabel}:{p.Address}:{p.DropOff.position.x:F2},{p.DropOff.position.y:F2},{p.DropOff.position.z:F2}"));
            return text.ToString();
        }
        private Vector3 DropOff(int id) => runs.CurrentLayout.DeliveryPoints.First(p => p.Id == id).DropOff.position;
        private void CheckAddresses()
        {
            var points = runs.CurrentLayout.DeliveryPoints;
            Check("unique four-digit house addresses", points.All(p => p.Address?.Length == 4 && p.Address.All(c => c >= '0' && c <= '9')) &&
                points.Select(p => p.Address).Distinct().Count() == points.Count, string.Join(", ", points.Select(p => p.Address)));
            Check("package labels match their assigned addresses", Items.Count == 3 &&
                Items.All(i => points.Any(p => p.Id == i.TargetId && p.Address == i.HouseLabel)), string.Join(", ", Items.Select(i => i.HouseLabel)));
        }
        private static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3}", v.x, v.y, v.z);
        private static Vector3 V(string s)
        {
            var p = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            return new Vector3(p[0], p[1], p[2]);
        }
        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        // ---------- simulated input ----------
        private void SendKeys() => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.ToArray()));
        private void Hold(Key key, bool down)
        {
            if (down ? keys.Add(key) : keys.Remove(key)) SendKeys();
        }
        private IEnumerator Tap(Key key)
        {
            Hold(key, true); yield return null; yield return null;
            Hold(key, false); yield return null; yield return null;
        }
        private IEnumerator Click()
        {
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left)); yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState()); yield return null; yield return null;
        }
        private float Turn(Vector3 direction, bool pitchToo)
        {
            var angles = Quaternion.LookRotation(direction).eulerAngles;
            float yaw = Mathf.DeltaAngle(Me.transform.eulerAngles.y, angles.y);
            float pitch = pitchToo ? Mathf.DeltaAngle(Me.PlayerCamera.transform.localEulerAngles.x, angles.x)
                : -Mathf.DeltaAngle(0, Me.PlayerCamera.transform.localEulerAngles.x);
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(yaw, -pitch) / Sensitivity });
            return Mathf.Abs(yaw) + Mathf.Abs(pitch);
        }
        private IEnumerator LookAt(Func<Vector3> point, float seconds = 0.35f)
        {
            float end = Time.time + seconds;
            while (Time.time < end && Me != null)
            {
                Turn(point() - Me.PlayerCamera.transform.position, true);
                yield return null;
            }
        }
        // Low roots stop the feet without showing up below. After half a second on the spot it goes round, first on one side, then the other.
        private Vector3 steeredFrom; private float steeredAt, movedAt, detourUntil; private int detours;
        private Vector3 Steer(Vector3 wanted, float distance)
        {
            if (Time.time > steeredAt + .3f || Flat(steeredFrom, Me.transform.position) > .4f)
            {
                if (Time.time > detourUntil + 2) detours = 0;
                steeredFrom = Me.transform.position; movedAt = Time.time;
            }
            steeredAt = Time.time;
            if (Time.time > movedAt + .5f && distance > 1) { detours++; detourUntil = Time.time + .6f + .2f * detours; movedAt = Time.time; }
            if (Time.time < detourUntil) wanted = Quaternion.Euler(0, (60 + 25 * (detours % 4)) * (detours % 2 == 0 ? 1 : -1), 0) * wanted;
            for (int i = 0; i < 15; i++)
            {
                float angle = (i + 1) / 2 * 20 * (i % 2 == 0 ? 1 : -1);
                var direction = Quaternion.Euler(0, angle, 0) * wanted;
                var p = Me.transform.position;
                bool blocked = Physics.CapsuleCastAll(p + Vector3.up * 0.8f, p + Vector3.up * 0.9f, 0.4f, direction,
                        Mathf.Min(3, distance), ~0, QueryTriggerInteraction.Ignore)
                    
                    // Walkable slopes are not obstacles.
                    .Any(h => h.normal.y < 0.6f && h.collider.GetComponentInParent<NetworkObject>() == null);
                if (!blocked) return direction;
            }
            return wanted;
        }
        private IEnumerator WalkTo(Func<Vector3> target, float stop, float timeout = 40, bool sprint = true, bool avoid = true)
        {
            float end = Time.time + timeout;
            while (Me != null && Time.time < end && Flat(Me.transform.position, target()) > stop)
            {
                if (Me.MenuOpen) Me.SetMenu(false);
                var direction = Vector3.ProjectOnPlane(target() - Me.transform.position, Vector3.up);
                float error = Turn(avoid ? Steer(direction.normalized, direction.magnitude) : direction, false);
                Hold(Key.W, error < 60);
                Hold(Key.LeftShift, sprint && direction.magnitude > 4);
                yield return null;
            }
            Hold(Key.W, false); Hold(Key.LeftShift, false);
            yield return null; yield return null;
            ok = Me != null && Flat(Me.transform.position, target()) <= stop + 0.3f;
        }
        private IEnumerator PickUp()
        {
            var item = Items.Where(i => i.Mode == DeliveryItem.ItemMode.Loose)
                .OrderBy(i => Flat(i.transform.position, Me.transform.position)).FirstOrDefault();
            if (item == null) { ok = false; yield break; }
            yield return WalkTo(() => item.transform.position, 1.3f);
            yield return LookAt(() => item.transform.position + Vector3.up * 0.2f);
            string prompt = Hands.InteractionPromptText;
            yield return Tap(Key.E);
            yield return Until(() => Hands != null && Hands.IsHoldingPackage, 3);
            if (!ok) Note($"pickup failed: prompt '{prompt}', distance {Flat(item.transform.position, Me.transform.position):F2}, mode {item.Mode}");
        }

        // ---------- scenarios ----------
        private IEnumerator Host()
        {
            int delivered = 0, refused = 0; ulong lastActor = 999;
            DeliveryEvents.Delivered += (item, value, target, actor) => { delivered++; lastActor = actor; };
            DeliveryEvents.Refused += (item, actor, key) => refused++;
            UseGivenMap();
            Begin(true);
            yield return Until(() => Playing, 25);
            AnyMap();
            Check("host starts and spawns", ok, Status);
            if (!ok) yield break;
            yield return new WaitForSeconds(0.5f);
            Check("host stands at spawn on the ground", Flat(Me.transform.position, new Vector3(0, 0, -10)) < 3 && Mathf.Abs(Me.transform.position.y) < 0.2f, V(Me.transform.position));
            Check("three packages spawn with different houses", Items.Count == 3 && Items.Select(i => i.TargetId).Distinct().Count() == 3, string.Join(",", Items.Select(i => i.HouseLabel)));
            CheckAddresses();
            Signal("host_up", LayoutText());

            yield return Await("c_joined");
            Check("both players are connected", Net.ConnectedClientsIds.Count == 2, Net.ConnectedClientsIds.Count);
            ulong clientId = Net.ConnectedClientsIds.FirstOrDefault(i => i != Net.LocalClientId);
            FirstPersonPlayer Other() => Net.ConnectedClients.TryGetValue(clientId, out var c) && c.PlayerObject != null ? c.PlayerObject.GetComponent<FirstPersonPlayer>() : null;
            yield return Await("c_moved");
            if (ok)
            {
                var expected = V(Received("c_moved"));
                yield return Until(() => Other() != null && Vector3.Distance(Other().transform.position, expected) < 0.3f, 3);
                Check("host sees the other player where they really are", ok, Other() != null ? $"{V(Other().transform.position)} vs {V(expected)}" : "missing");
                Shot("two-players");
            }
            Signal("h_seen");
            yield return Await("c_picked");
            var held = Items.FirstOrDefault(i => i.Mode == DeliveryItem.ItemMode.Held);
            Check("host agrees the other player holds a package", held != null && Other() != null && held.HolderId == Other().NetworkObjectId, held != null ? held.HouseLabel : "none held");
            Shot("other-player-carrying");
            Shot("other-player-carrying-front", null, 3.5f);
            Signal("h_pick_seen");
            yield return Await("c_delivered", 70);
            Check("other player's delivery counted once", delivered == 1 && lastActor == clientId, $"count {delivered}, actor {lastActor}");

            yield return PickUp();
            Check("host picks up a package", ok);
            if (Hands.IsHoldingPackage)
            {
                var item = Hands.HeldPackage; int id = item.TargetId;
                yield return WalkTo(() => DropOff(id), 0.5f);
                Check("host walks to the house", ok, V(Me.transform.position));
                yield return LookAt(() => DropOff(id) + new Vector3(0, 0, 1.2f), 0.4f);
                Check("deliver prompt shows while standing on the drop-off", Hands.InteractionPromptText == "Deliver package", $"prompt '{Hands.InteractionPromptText}'");
                yield return WalkTo(() => DropOff(id) + new Vector3(0, 0, -2.7f), 0.4f, 10, false);
                yield return LookAt(() => DropOff(id) + Vector3.up, 0.4f);
                Check("deliver prompt shows when facing the drop-off from outside", Hands.InteractionPromptText == "Deliver package", $"prompt '{Hands.InteractionPromptText}'");
                yield return Tap(Key.E);
                yield return Until(() => delivered == 2, 3);
                Check("host delivers with E", ok, $"count {delivered}");
            }
            Signal("h_delivered");

            yield return Await("c_wrong", 70);
            Check("wrong house is refused and not counted", refused >= 1 && delivered <= 2, $"refused {refused}, delivered {delivered}");
            Signal("h_wrong_seen");
            yield return Await("c_cargo");
            var cargo = Items.FirstOrDefault(i => i.Mode == DeliveryItem.ItemMode.Cargo);
            Check("package is loaded on the moving platform", cargo != null);
            if (cargo != null)
            {
                Vector3 a = cargo.transform.position; float moved = 0, end = Time.time + 3;
                while (Time.time < end) { moved = Mathf.Max(moved, Vector3.Distance(a, cargo.transform.position)); yield return null; }
                Check("loaded package rides along", moved > 0.5f, $"{moved:F2} m");
            }
            Signal("h_cargo_seen");
            yield return Await("c_thrown");

            string before = LayoutText();
            runs.StartNewRun();
            yield return Until(() => Playing && LayoutText() != before && Items.Count == 3, 25);
            yield return new WaitForSeconds(0.5f);
            Check("New Run makes a new map, three packages and returns the host to spawn", ok && Flat(Me.transform.position, new Vector3(0, 0, -10)) < 3, $"{LayoutText()} at {V(Me.transform.position)}");
            Signal("new_run", LayoutText());
            yield return Await("c_left", 70);
            yield return Until(() => Net.ConnectedClientsIds.Count == 1, 20);
            Check("host notices a player leaving", ok, Net.ConnectedClientsIds.Count);
            yield return new WaitForSeconds(0.5f);
            Check("package held by the leaver is dropped, not lost", Items.Count == 3 && Items.All(i => i.Mode == DeliveryItem.ItemMode.Loose), string.Join(",", Items.Select(i => i.Mode + "@" + V(i.transform.position))));
            Signal("h_left_seen");
            yield return Await("c_rejoined");
            Signal("cap_open");
            for (int i = 1; i <= 3; i++) yield return Await("extra" + i + "_result", 40);
            int joined = Enumerable.Range(1, 3).Count(i => File.Exists(Path.Combine(dir, $"extra{i}_result.sig")) && Received($"extra{i}_result") == "joined");
            Check("game stops at 4 players", joined == 2 && Net.ConnectedClientsIds.Count == 4, $"{joined} of 3 extras joined, {Net.ConnectedClientsIds.Count} connected");
            Net.Shutdown();
            Signal("host_left");
            yield return Until(() => !Net.IsListening && !Net.ShutdownInProgress, 10);
            yield return new WaitForSeconds(1);
            Begin(true);
            yield return Until(() => Playing && Items.Count == 3, 25);
            Check("host can leave and host again", ok, Status);
        }

        private IEnumerator Client()
        {
            yield return Await("host_up", 60);
            Begin(false);
            yield return Until(() => Playing, 30);
            Check("client joins and spawns", ok, Status);
            if (!ok) yield break;
            Check("client map matches the host", LayoutText() == Received("host_up"), LayoutText());
            yield return Until(() => Items.Count == 3 && Items.All(i => i.HouseLabel != ""), 5);
            Check("client sees three labelled packages", ok, string.Join(",", Items.Select(i => i.HouseLabel)));
            CheckAddresses();
            Signal("c_joined");

            // Movement, measured on open floor west of the spawn.
            yield return WalkTo(() => new Vector3(-20, 0, -20), 0.5f);
            yield return LookAt(() => Me.transform.position + new Vector3(0, Me.StandingEye, 10));
            Vector3 a = Me.transform.position; float t = Time.time;
            Hold(Key.W, true); yield return new WaitForSeconds(1.5f);
            float walk = Flat(a, Me.transform.position) / (Time.time - t);
            Hold(Key.LeftShift, true); yield return new WaitForSeconds(0.2f);
            a = Me.transform.position; t = Time.time;
            yield return new WaitForSeconds(1.5f);
            float sprint = Flat(a, Me.transform.position) / (Time.time - t);
            Hold(Key.LeftShift, false); Hold(Key.W, false);
            Check("walking and sprinting speeds", Mathf.Abs(walk - 4) < 0.5f && Mathf.Abs(sprint - 7) < 0.7f, $"walk {walk:F2} m/s, sprint {sprint:F2} m/s");
            Check("sprinting uses stamina", Me.StaminaFraction < 0.95f, Me.StaminaFraction.ToString("P0"));
            yield return new WaitForSeconds(0.3f);
            float ground = Me.transform.position.y, top = ground;
            yield return Tap(Key.Space);
            for (t = Time.time; Time.time < t + 1; ) { top = Mathf.Max(top, Me.transform.position.y); yield return null; }
            Check("jumping", top - ground > 0.8f && Mathf.Abs(Me.transform.position.y - ground) < 0.1f, $"{top - ground:F2} m high");
            yield return WalkTo(() => new Vector3(10, 0, -7), 0.5f);
            Hold(Key.LeftCtrl, true);
            yield return WalkTo(() => new Vector3(10, 0, -2), 0.5f, 10, false, false);
            Check("crouching under a low ceiling", ok, V(Me.transform.position));
            Hold(Key.LeftCtrl, false); yield return new WaitForSeconds(0.4f);
            float eye = Me.PlayerCamera.transform.localPosition.y;
            Check("cannot stand up through the ceiling", eye < 1.2f, $"eye height {eye:F2}");
            yield return WalkTo(() => new Vector3(10, 0, -7), 0.5f, 10, false, false);
            yield return new WaitForSeconds(0.3f);
            Check("stands up again in the open", Me.PlayerCamera.transform.localPosition.y > 1, Me.PlayerCamera.transform.localPosition.y);
            Signal("c_moved", V(Me.transform.position));
            yield return Await("h_seen", 20);

            yield return PickUp();
            Check("client picks up a package with E", ok);
            Signal("c_picked");
            yield return Await("h_pick_seen", 20);
            if (Hands.IsHoldingPackage)
            {
                var item = Hands.HeldPackage; int id = item.TargetId;
                yield return WalkTo(() => DropOff(id), 0.3f);
                yield return LookAt(() => DropOff(id) + new Vector3(0, 0, 1));
                yield return Tap(Key.G);
                yield return Until(() => item == null || !item.IsSpawned, 6);
                Check("client delivers by dropping the package at its house", ok);
            }
            Signal("c_delivered");
            yield return Await("h_delivered", 90);

            yield return PickUp();
            Check("client picks up the last package", ok);
            if (Hands.IsHoldingPackage)
            {
                int right = Hands.HeldPackage.TargetId;
                var wrong = runs.CurrentLayout.DeliveryPoints.Where(p => p.Id != right)
                    .OrderByDescending(p => Flat(p.DropOff.position, DropOff(right))).First();
                string feedback = null;
                Action<string, string> listener = (key, text) => feedback = text;
                Hands.LocalFeedback += listener;
                yield return WalkTo(() => wrong.DropOff.position + new Vector3(0, 0, -2.7f), 0.4f);
                yield return LookAt(() => wrong.DropOff.position + Vector3.up);
                yield return Tap(Key.E);
                yield return Until(() => feedback != null, 3);
                Check("wrong house says so and the package stays in hand", feedback == "Wrong house" && Hands.IsHoldingPackage, $"feedback '{feedback}'");
                Hands.LocalFeedback -= listener;
            }
            Signal("c_wrong");
            yield return Await("h_wrong_seen", 20);
            var holder = FindAnyObjectByType<CargoHolder>();
            yield return WalkTo(() => holder.transform.position, 1.7f);
            for (int i = 0; i < 4 && Hands.IsHoldingPackage; i++)
            {
                yield return WalkTo(() => holder.transform.position, 1.7f, 10);
                yield return LookAt(() => holder.transform.position + Vector3.up * 0.1f);
                yield return Tap(Key.E); yield return new WaitForSeconds(0.3f);
            }
            var loaded = holder.AttachedPackages.FirstOrDefault();
            Check("client loads the moving platform", loaded != null);
            Signal("c_cargo");
            yield return Await("h_cargo_seen", 20);
            if (loaded != null)
            {
                for (int i = 0; i < 4 && !Hands.IsHoldingPackage; i++)
                {
                    yield return WalkTo(() => loaded.transform.position, 1.4f, 10);
                    yield return LookAt(() => loaded.transform.position + Vector3.up * 0.2f);
                    yield return Tap(Key.E); yield return new WaitForSeconds(0.3f);
                }
                Check("client unloads the moving platform", Hands.IsHoldingPackage);
            }
            if (Hands.IsHoldingPackage)
            {
                var item = Hands.HeldPackage;
                yield return LookAt(() => Me.PlayerCamera.transform.position + Vector3.back * 5);
                Vector3 from = Me.transform.position;
                yield return Click();
                yield return new WaitForSeconds(2);
                Check("throwing with left mouse", item.Mode == DeliveryItem.ItemMode.Loose && Flat(from, item.transform.position) > 1.5f, $"{Flat(from, item.transform.position):F2} m, {item.Mode}");
            }
            Signal("c_thrown");

            yield return Await("new_run");
            yield return Until(() => Playing && LayoutText() == Received("new_run") && Items.Count == 3, 10);
            Check("client follows the new run", ok, LayoutText());
            yield return new WaitForSeconds(0.5f);
            Check("client returns to spawn", Flat(Me.transform.position, new Vector3(0, 0, -10)) < 3, V(Me.transform.position));
            yield return PickUp();
            Check("client picks up in the new run", ok);
            Net.Shutdown();
            yield return Until(() => !Net.IsListening && !Net.ShutdownInProgress, 10);
            Signal("c_left");
            yield return Await("h_left_seen", 40);
            Begin(false);
            yield return Until(() => Playing && Items.Count == 3, 30);
            Check("client rejoins mid-run with the same map and packages", ok && LayoutText() == Received("new_run"), LayoutText());
            Signal("c_rejoined");
            yield return Await("host_left", 90);
            yield return Until(() => !Net.IsListening, 40);
            Check("client is returned to the menu when the host leaves", ok && Me == null, Status);
        }

        private IEnumerator Extra()
        {
            yield return Await("cap_open", 270);
            if (!ok) yield break;
            Begin(false);
            yield return Until(() => Playing, 12);
            Note($"{(ok ? "joined" : "not joined")}: {Status}");
            Signal(role + "_result", ok ? "joined" : "rejected");
            yield return Await("host_left", 90);
        }

        // Rainforest scene: timing, several seeds and pictures. Needs a graphics device.
        private IEnumerator Forest()
        {
            yield return Open(1);
            RainforestMapGenerator generator = null;
            yield return Until(() => (generator = FindAnyObjectByType<RainforestMapGenerator>()) != null && generator.CurrentLayout != null, 90);
            Check("rainforest generates in a built game", ok, generator != null ? $"{generator.LastGenerationMilliseconds:F0} ms" : "no generator");
            if (!ok) yield break;
            Note("ms: " + string.Join(", ", generator.Steps) + " | " + string.Join(", ", generator.Dressing.Timings.OrderByDescending(t => t.Milliseconds).Select(t => $"{t.Name} {t.Milliseconds:F0}")));
            yield return new WaitForSeconds(2);
            var camera = FindAnyObjectByType<RainforestFlyCamera>().GetComponentInChildren<Camera>();
            FindAnyObjectByType<RainforestFlyCamera>().enabled = false;
            var terrain = FindAnyObjectByType<Terrain>();
            var shader = terrain != null && terrain.materialTemplate != null ? terrain.materialTemplate.shader : null;
            Check("rainforest ground can be drawn", shader != null && shader.isSupported && shader.name == "Delivery Game/Forest Ground", shader != null ? shader.name : "no terrain shader in the build");
            Check("rainforest fog is on", RenderSettings.fog, $"density {RenderSettings.fogDensity}");
            yield return FrameShot("forest-start", camera);
            yield return Speed("start clearing", camera);
            var point = generator.CurrentLayout.DeliveryPoints[0].DropOff;
            camera.transform.position = point.position + Vector3.up * 2.2f + point.rotation * Vector3.forward * 9;
            camera.transform.LookAt(point.position + Vector3.up * 1.5f);
            yield return FrameShot("forest-house", camera);
            yield return Speed("first house", camera);
            // Deep in a bush, where the leaves all around are mixed.
            var home = generator.LayoutData.HousePads[0].Center; var bush = generator.Dressing.PreviewBush(home, out float reach); var out_ = bush - home; out_.y = 0;
            var eye = bush + out_.normalized * (reach * .4f); eye.y = generator.Dressing.Ground(eye) + 1.45f;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(-out_));
            yield return FrameShot("forest-in-bush", camera);
            yield return Speed("in a bush", camera);
            // On the water, where the mirror costs the most; then a tiny picture, which leaves only the work of the processor.
            var spawn = generator.CurrentLayout.BoatSpawn; camera.transform.SetPositionAndRotation(spawn.position + Vector3.up * 1.6f, spawn.rotation);
            yield return FrameShot("forest-river", camera);
            yield return Speed("on the river", camera); yield return Speed("on the river, tiny picture", camera, 320, 180);
            var look = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); if (look != null) look.renderPostProcessing = false;
            yield return Speed("on the river without grading", camera); if (look != null) look.renderPostProcessing = true;
            yield return Wildlife(generator, camera);
            foreach (int seed in new[] { 1 }) // The only map in play until it is approved.
            {
                string error = null; RainforestValidationResult result = null;
                try { generator.Generate(seed); result = RainforestValidation.Check(generator); generator.Dressing.Validate(result); }
                catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                Check($"rainforest seed {seed}", error == null && result.Passed, error ?? $"{generator.LastGenerationMilliseconds:F0} ms, {generator.CurrentLayout.DeliveryPoints.Count} houses");
                if (error == null && !result.Passed)
                    foreach (var line in result.ToString().Split('\n').Where(l => l.IndexOf("FAIL", StringComparison.Ordinal) >= 0).Take(8)) Note("  " + line.Trim());
                yield return null; yield return null;
            }
        }

        // Batch mode never draws cameras by itself, so queue the foliage and render explicitly.
        private static void DrawForest(Camera camera, RenderTexture target)
        {
            foreach (var forest in FindObjectsByType<ForestRenderer>()) forest.Draw(camera, false);
            camera.targetTexture = target; camera.Render(); camera.targetTexture = null;
        }
        private IEnumerator FrameShot(string name, Camera camera)
        {
            camera.enabled = false;
            var target = new RenderTexture(1280, 720, 24);
            yield return null;
            DrawForest(camera, target);
            RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG());
            var colors = image.GetPixels32();
            brightness = colors.Average(c => (c.r + c.g + c.b) / 3f);
            Check("picture " + name + " is not blank", colors.Select(c => c.r / 16 * 256 + c.g / 16 * 16 + c.b / 16).Distinct().Count() > (name.EndsWith("dark") ? 3 : 20)); // Night without a light is almost black.
        }
        // Times drawing plus a readback that waits for the graphics card, so this is a cautious estimate.
        private IEnumerator Speed(string place, Camera camera, int width = 1920, int height = 1080)
        {
            var target = new RenderTexture(width, height, 24); var pixel = new Texture2D(1, 1); var times = new List<double>();
            Application.targetFrameRate = -1;
            for (int i = 0; i < 180; i++)
            {
                yield return null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                DrawForest(camera, target);
                RenderTexture.active = target; pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null;
                if (i >= 60) times.Add(watch.Elapsed.TotalMilliseconds);
            }
            Application.targetFrameRate = 60; times.Sort();
            Note(FormattableString.Invariant($"{place}: {times[60]:F1} ms per frame typical, {times[114]:F1} ms slow frames, {width}x{height}, {SystemInfo.graphicsDeviceName}"));
        }

        private void Shot(string name, Camera camera = null, float side = -3.5f)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            GameObject temporary = null;
            if (camera == null)
            {
                temporary = new GameObject("Shot"); camera = temporary.AddComponent<Camera>();
                var focus = FindObjectsByType<FirstPersonPlayer>(FindObjectsInactive.Exclude).FirstOrDefault(p => !p.IsOwner);
                Vector3 at = focus != null ? focus.transform.position : new Vector3(0, 0, -10);
                camera.transform.position = at + new Vector3(2.5f, 2.2f, side);
                camera.transform.LookAt(at + Vector3.up * 0.8f);
            }
            var target = new RenderTexture(1280, 720, 24);
            var old = camera.targetTexture;
            camera.targetTexture = target; camera.Render(); camera.targetTexture = old;
            RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG());
            if (temporary != null) Destroy(temporary);
        }
    }
}
#endif
