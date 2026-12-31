using System.Collections.Generic;
using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // A creature as tall as the canopy whose legs pass for bamboo. The host decides everything here;
    // BambooStalker.Body.cs draws the legs and body, BambooStalker.Face.cs the jaws and silk, on every machine from what the host decided.
    // Statue: stands in a grove and waits. Roam: walks to another grove. Wake: has noticed someone, first leg lifts.
    // Hunt: follows whoever its eye can see. Lash: silk shoots down at a spot. Lift: it hit someone.
    [DefaultExecutionOrder(-20)]
    public sealed partial class BambooStalker : NetworkBehaviour
    {
        public enum Mood { Statue, Roam, Wake, Hunt, Lash, Lift }
        public struct Act : INetworkSerializeByMemcpy
        {
            public Mood Mood;
            public ulong Prey;
            public Vector3 At;
        }

        [Header("Waiting")]
        [Tooltip("How close someone has to come before it wakes, in metres.")]
        [SerializeField, Min(0)] private float wakeRange = 9;
        [SerializeField, Min(0)] private float wakeSeconds = 1.5f;
        [Tooltip("Shortest and longest wait before it walks to another grove.")]
        [SerializeField] private Vector2 waitSeconds = new Vector2(55, 120);
        [Tooltip("It never sets off while someone is this close: they would see bamboo walk away for no reason.")]
        [SerializeField, Min(0)] private float shyRange = 24;
        [Header("Walking")]
        [SerializeField, Min(0)] private float roamSpeed = 2.6f;
        [Tooltip("Players walk at 4 and sprint at 7.")]
        [SerializeField, Min(0)] private float huntSpeed = 5.3f;
        [Tooltip("As long as it sees its prey it gets faster, up to this. Running straight on does not save anyone.")]
        [SerializeField, Min(0)] private float chargeSpeed = 7.9f;
        [SerializeField, Min(.1f)] private float chargeSeconds = 7;
        [Tooltip("Out of its sight it slows down and searches where it last saw them. That is the way to escape.")]
        [SerializeField, Min(0)] private float searchSpeed = 1.8f;
        [Tooltip("How close someone has to be to be noticed while it walks.")]
        [SerializeField, Min(0)] private float noticeRange = 13;
        [Header("Hunting")]
        [SerializeField, Min(0)] private float sightRange = 36;
        [Tooltip("Without seeing its prey for this long it gives up and turns back into bamboo.")]
        [SerializeField, Min(0)] private float loseSeconds = 3.2f;
        [Tooltip("It also gives up when it has not come closer for this long.")]
        [SerializeField, Min(0)] private float boredSeconds = 14;
        [Tooltip("The longest a hunt can last. Whoever holds out this long has earned it.")]
        [SerializeField, Min(0)] private float tiredSeconds = 40;
        [Tooltip("After giving up it notices nobody for this long.")]
        [SerializeField, Min(0)] private float calmSeconds = 5;
        [Header("Catching")]
        [SerializeField, Min(0)] private float lashRange = 5;
        [Tooltip("Time to dodge.")]
        [SerializeField, Min(0)] private float lashSeconds = .7f;
        [SerializeField, Min(0)] private float lashRadius = 1.35f;
        [SerializeField, Min(0)] private float missSeconds = 1.4f;
        [SerializeField, Min(0)] private float liftSeconds = 3.4f;

        private readonly NetworkVariable<Act> act = new NetworkVariable<Act>();
        private static readonly RaycastHit[] hits = new RaycastHit[48];
        private static readonly HashSet<BambooStalker> active = new HashSet<BambooStalker>();
        public static IEnumerable<BambooStalker> Active => active;
        public Mood Current => act.Value.Mood;

        // Host only.
        private readonly Dictionary<ulong, (Vector3 At, Vector3 Speed)> tracks = new Dictionary<ulong, (Vector3, Vector3)>();
        private RunSession runs;
        private Vector3 velocity, lastSeen, goal;
        private float since, calmUntil, leaveAt, seenAt, busyUntil, lookAt, closest, closerAt;
        private float charge, huntFrom, roundUntil, goalNear, goalNearAt;
        private int round = 1;
        private bool sees, atHome;
        internal bool Sees => sees;
        internal float MoodSeconds => Time.time - since;

        public override void OnNetworkSpawn()
        {
            active.Add(this);
            runs = GameplaySceneObjects.First<RunSession>();
            Build();
            if (!IsServer) return;
            atHome = true; Become(Mood.Statue);
        }
        public override void OnNetworkDespawn()
        {
            active.Remove(this);
            if (IsServer && Current == Mood.Lift) Find(act.Value.Prey)?.Revive();
            TearDown();
            base.OnNetworkDespawn();
        }

        private void Become(Mood mood, FirstPersonPlayer prey = null, Vector3 at = default)
        {
            since = goalNearAt = Time.time; goalNear = float.MaxValue;
            if (mood == Mood.Statue)
            {
                velocity = Vector3.zero; sees = false;
                leaveAt = Time.time + (atHome ? Random.Range(waitSeconds.x, waitSeconds.y) : Random.Range(waitSeconds.x, waitSeconds.y) * .4f);
            }
            act.Value = new Act { Mood = mood, Prey = prey != null ? prey.NetworkObjectId : 0, At = at };
        }
        private void GiveUp()
        {
            calmUntil = Time.time + calmSeconds; atHome = false;
            // Bamboo does not grow in rivers: wade out first.
            if (runs.CurrentLayout.WaterAt(transform.position, out _) && PickGrove(0, out var dry)) { goal = dry; Become(Mood.Roam); }
            else Become(Mood.Statue);
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || runs == null || runs.CurrentLayout == null || NetworkManager.ShutdownInProgress) return;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            Track();
            var prey = Find(act.Value.Prey);
            switch (Current)
            {
                case Mood.Statue:
                    if (Time.time > calmUntil && Notice(wakeRange) is FirstPersonPlayer near) { Become(Mood.Wake, near); break; }
                    if (Time.time < leaveAt) break;
                    if (Nearest(shyRange) != null || !PickGrove(18, out goal)) { leaveAt = Time.time + 6; break; }
                    Become(Mood.Roam); break;

                case Mood.Roam:
                    if (Time.time > calmUntil && Notice(noticeRange) is FirstPersonPlayer met) { Become(Mood.Wake, met); break; }
                    Walk(goal, roamSpeed, dt);
                    // No way through to that grove: go and stand in another one.
                    float left = Flat(goal - transform.position);
                    if (left < goalNear - 1) { goalNear = left; goalNearAt = Time.time; }
                    else if (Time.time - goalNearAt > 10 && PickGrove(8, out var other)) { goal = other; goalNear = Flat(goal - transform.position); goalNearAt = Time.time; }
                    if (Flat(goal - transform.position) < .4f) { atHome = true; Become(Mood.Statue); }
                    else if (MoodSeconds > 240) { atHome = false; Become(Mood.Statue); }
                    break;

                case Mood.Wake:
                    velocity = Vector3.MoveTowards(velocity, Vector3.zero, 6 * dt);
                    if (MoodSeconds < wakeSeconds) break;
                    if (!CanHunt(prey)) { GiveUp(); break; }
                    seenAt = closerAt = Time.time; closest = float.MaxValue; lastSeen = prey.transform.position; busyUntil = 0; charge = 0; huntFrom = Time.time;
                    Become(Mood.Hunt, prey); break;

                case Mood.Hunt: Hunt(prey, dt); break;

                case Mood.Lash:
                    Face(act.Value.At, 160, dt);
                    velocity = Vector3.MoveTowards(velocity, Vector3.zero, 14 * dt);
                    if (MoodSeconds < lashSeconds) break;
                    if (CanHunt(prey) && Flat(prey.transform.position - act.Value.At) < lashRadius)
                    {
                        prey.Grab(NetworkObject);
                        Become(Mood.Lift, prey, act.Value.At);
                    }
                    else
                    {
                        busyUntil = Time.time + missSeconds; closerAt = Time.time; closest = float.MaxValue;
                        Become(Mood.Hunt, prey);
                    }
                    break;

                case Mood.Lift:
                    velocity = Vector3.zero;
                    if (prey == null) { GiveUp(); break; }
                    if (MoodSeconds > liftSeconds && prey.Life == FirstPersonPlayer.LifeStage.Grabbed) prey.Kill();
                    if (MoodSeconds > liftSeconds + 1.6f) GiveUp();
                    break;
            }
        }

        private void Hunt(FirstPersonPlayer prey, float dt)
        {
            if (Time.time >= lookAt)
            {
                lookAt = Time.time + .1f;
                // Anyone clearly closer becomes the new prey.
                var other = Notice(sightRange);
                if (other != null && other != prey && (!CanHunt(prey) || Away(other) < Away(prey) - 4)) { prey = other; act.Value = new Act { Mood = Mood.Hunt, Prey = prey.NetworkObjectId }; closest = float.MaxValue; }
                sees = CanHunt(prey) && Away(prey) < sightRange && CanSee(prey);
                if (sees) { seenAt = Time.time; lastSeen = prey.transform.position; }
            }
            if (!CanHunt(prey) || Time.time - seenAt > loseSeconds || Time.time - closerAt > boredSeconds || Time.time - huntFrom > tiredSeconds) { GiveUp(); return; }
            float away = Away(prey);
            if (away < closest - .5f) { closest = away; closerAt = Time.time; }
            bool busy = Time.time < busyUntil;
            if (sees && !busy && away < lashRange)
            {
                // Aims where the prey will be, so running straight on does not help. Changing direction does.
                var at = prey.transform.position + Speed(prey) * (lashSeconds * .92f); at.y = Ground(at);
                charge = 0;
                Become(Mood.Lash, prey, at);
                return;
            }
            // Where it last saw them, and no further: it has no idea where they went from there.
            // A trunk flashing by between them does not count as out of sight.
            bool lost = Time.time - seenAt > .4f;
            charge = lost ? 0 : Mathf.MoveTowards(charge, busy ? 0 : 1, dt / chargeSeconds);
            Walk(lastSeen, busy ? huntSpeed * .3f : lost ? searchSpeed : Mathf.Lerp(huntSpeed, chargeSpeed, charge), dt, sees ? 2.5f : .8f);
        }

        // ---------- senses ----------
        private bool CanHunt(FirstPersonPlayer player) => player != null && player.IsSpawned && player.IsAlive && !player.IsSeated;
        private float Away(FirstPersonPlayer player) => Flat(player.transform.position - transform.position);
        private FirstPersonPlayer Find(ulong id)
        {
            if (id == 0) return null;
            foreach (var player in FirstPersonPlayer.Active)
                if (player != null && player.IsSpawned && player.NetworkManager == NetworkManager && player.NetworkObjectId == id) return player;
            return null;
        }
        private FirstPersonPlayer Nearest(float range)
        {
            FirstPersonPlayer best = null;
            foreach (var player in FirstPersonPlayer.Active)
                if (player != null && player.NetworkManager == NetworkManager && CanHunt(player) && Away(player) < range) { best = player; range = Away(player); }
            return best;
        }
        private FirstPersonPlayer Notice(float range)
        {
            FirstPersonPlayer best = null;
            foreach (var player in FirstPersonPlayer.Active)
                if (player != null && player.NetworkManager == NetworkManager && CanHunt(player) && Away(player) < range && CanSee(player)) { best = player; range = Away(player); }
            return best;
        }
        // The observer: straight lines from under its body to the head and the chest.
        // Trunks, rocks, houses and hills are in the way, and so are the low leafy tops of palms and small trees.
        internal bool CanSee(FirstPersonPlayer player)
        {
            var feet = player.transform.position;
            return Clear(player, feet + Vector3.up * (player.Height * .85f)) || Clear(player, feet + Vector3.up * (player.Height * .41f));
        }
        private bool Clear(FirstPersonPlayer player, Vector3 point)
        {
            var eye = Observer; var line = point - eye; float length = line.magnitude;
            foreach (var crown in runs.CurrentLayout.LowCrowns)
            {
                var center = new Vector3(crown.x, crown.y, crown.z);
                float along = Mathf.Clamp(Vector3.Dot(center - eye, line) / (length * length), 0, 1);
                if ((eye + line * along - center).sqrMagnitude < crown.w * crown.w) return false;
            }
            int count = Physics.RaycastNonAlloc(eye, line / length, hits, length - .1f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (Blocks(hits[i].collider)) return false;
            return true;
        }
        // Players, packages, the boat, bamboo canes and its own legs are no cover and no obstacle.
        private static bool Blocks(Collider collider) =>
            collider.name != "Bamboo" && collider.GetComponentInParent<NetworkObject>() == null;

        // It strides over roots. They still hide people from it.
        private static bool InTheWay(Collider collider) => !(collider is TerrainCollider) && collider.name != "Roots" && Blocks(collider);

        private void Track()
        {
            foreach (var player in FirstPersonPlayer.Active)
            {
                if (player == null || player.NetworkManager != NetworkManager) continue;
                var now = player.transform.position;
                if (!tracks.TryGetValue(player.NetworkObjectId, out var old)) old = (now, Vector3.zero);
                var step = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(now - old.At, Vector3.up) / Mathf.Max(.001f, Time.deltaTime), 8);
                tracks[player.NetworkObjectId] = (now, Vector3.Lerp(old.Speed, step, 1 - Mathf.Exp(-8 * Time.deltaTime)));
            }
        }
        private Vector3 Speed(FirstPersonPlayer player) => tracks.TryGetValue(player.NetworkObjectId, out var t) ? t.Speed : Vector3.zero;

        // ---------- moving ----------
        private bool PickGrove(float notCloserThan, out Vector3 spot)
        {
            // Any grove will do that nobody is standing in, where no other stalker stands, and that isn't this one.
            var options = new List<Vector3>();
            foreach (var pose in runs.CurrentLayout.AmbushSpots)
            {
                bool free = Flat(pose.position - transform.position) > notCloserThan;
                foreach (var player in FirstPersonPlayer.Active)
                    if (player != null && player.NetworkManager == NetworkManager && player.IsAlive) free &= Flat(player.transform.position - pose.position) > shyRange;
                foreach (var other in active)
                    if (other != this && other.NetworkManager == NetworkManager)
                        free &= Flat(other.transform.position - pose.position) > 12 && Flat(other.goal - pose.position) > 12;
                if (free) options.Add(pose.position);
            }
            spot = options.Count > 0 ? options[Random.Range(0, options.Count)] : default;
            // Half of the time it prefers one of the nearer ones, so that it is not always crossing the whole map.
            if (options.Count > 3 && Random.value < .5f)
            {
                options.Sort((a, b) => Flat(a - transform.position).CompareTo(Flat(b - transform.position)));
                spot = options[Random.Range(0, 3)];
            }
            return options.Count > 0;
        }

        private void Walk(Vector3 target, float speed, float dt, float stop = 0)
        {
            var to = target - transform.position; to.y = 0; float distance = to.magnitude;
            Vector3 wanted = Vector3.zero;
            if (distance > stop + .02f)
            {
                var way = Way(to / distance, Mathf.Min(distance, 5));
                wanted = way * Mathf.Min(speed, distance * 1.5f + .2f);
                Face(transform.position + way, speed > 4 ? 120 : 60, dt);
            }
            velocity = Vector3.MoveTowards(velocity, wanted, (speed > 4 ? 7 : 2.5f) * dt);
            // Momentum must not carry it into a trunk either.
            int near = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 3.6f + velocity * dt, .95f, touching, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < near; i++)
            {
                if (!InTheWay(touching[i])) continue;
                var into = Towards(touching[i], transform.position + Vector3.up * 3.6f);
                velocity -= into * Mathf.Max(0, Vector3.Dot(velocity, into));
            }
            var next = transform.position + velocity * dt;
            next.y = Mathf.Lerp(transform.position.y, Around(next), 1 - Mathf.Exp(-2.5f * dt));
            transform.position = next;
        }
        // The level direction from a point to the nearest bark. Trunks lean, so their middle can be somewhere else.
        private static Vector3 Towards(Collider collider, Vector3 from)
        {
            bool simple = !(collider is MeshCollider mesh) || mesh.convex; var to = (simple ? collider.ClosestPoint(from) : collider.bounds.center) - from; to.y = 0;
            if (to.sqrMagnitude < .0001f) { to = collider.bounds.center - from; to.y = 0; }
            return to.normalized;
        }
        private void Face(Vector3 point, float speed, float dt)
        {
            var to = point - transform.position; to.y = 0;
            if (to.sqrMagnitude > .01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), speed * dt);
        }
        // The open direction closest to the wanted one. It steps over plants, rocks and logs, not through trunks or houses.
        private Vector3 Way(Vector3 wanted, float reach)
        {
            if (Open(wanted, reach)) return wanted;
            // Once it goes round something on one side it stays on that side for a while instead of dithering.
            bool committed = Time.time < roundUntil;
            for (int i = 1; i < 13; i++)
                foreach (int side in new[] { round, -round })
                {
                    int step = side == round || !committed ? i : i - 4; if (step < 1 || step > 9) continue;
                    var way = Quaternion.Euler(0, step * 18 * side, 0) * wanted;
                    if (!Open(way, reach)) continue;
                    if (side != round || !committed) roundUntil = Time.time + 4;
                    round = side; return way;
                }
            return wanted;
        }
        private bool Open(Vector3 way, float reach)
        {
            var from = transform.position + Vector3.up * 3.6f;
            int count = Physics.SphereCastNonAlloc(from, 1.1f, way, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!InTheWay(hits[i].collider)) continue;
                // Already touching it: any way that does not lead further in will do.
                if (hits[i].distance > 0 || Vector3.Dot(Towards(hits[i].collider, from), way) > 0) return false;
            }
            // The front doors face away from the middle of the houses, so people there can still be reached.
            var at = transform.position + way * Mathf.Min(reach, 2.5f);
            foreach (var house in runs.CurrentLayout.DeliveryPoints)
            {
                var middle = house.DropOff.position + house.DropOff.rotation * Vector3.forward * 5.5f;
                float now = Flat(transform.position - middle), then = Flat(at - middle);
                if (then < 8 && then < now) return false;
            }
            return true;
        }
        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        internal static float Ground(Vector3 p)
        {
            var terrain = Terrain.activeTerrain;
            return terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0;
        }
        private static float Around(Vector3 p)
        {
            float sum = Ground(p);
            for (int i = 0; i < 6; i++) sum += Ground(p + Quaternion.Euler(0, i * 60, 0) * Vector3.forward * 4.5f);
            return sum / 7;
        }

        // For the test robots, on the host.
        internal void StandAt(Vector3 spot, float wait)
        {
            spot.y = Around(spot); velocity = Vector3.zero; calmUntil = 0; atHome = true;
            transform.position = spot; GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(spot, transform.rotation, transform.localScale);
            Become(Mood.Statue); leaveAt = Time.time + wait;
        }
        internal void SendTo(Vector3 spot) { goal = spot; Become(Mood.Roam); }
    }
}
