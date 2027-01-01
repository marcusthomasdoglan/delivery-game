using System.Collections.Generic;
using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The host moves the boat; NetworkTransform shows it to everyone else. Seat 0 drives.
    // Who sits where lives on each player (FirstPersonPlayer.Seat), so a player who leaves frees the seat.
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody))]
    public sealed class RiverBoat : NetworkBehaviour, IInteractable
    {
        [SerializeField] private Transform[] seats = new Transform[0];
        [SerializeField] private CargoHolder cargo = null;
        [Tooltip("Only for a boat that is rowed.")]
        [SerializeField] private RowingOars oars = null;
        [SerializeField] private Vector2 hullHalfSize = new Vector2(0.95f, 3.4f);
        [Header("Driving")]
        [SerializeField, Min(0)] private float topSpeed = 7.5f;
        [SerializeField, Min(0)] private float reverseSpeed = 3;
        [SerializeField, Min(0)] private float acceleration = 3;
        [SerializeField, Min(0)] private float coasting = 1.6f;
        [SerializeField, Min(0)] private float turnDegrees = 62;
        [Header("Banks")]
        [Tooltip("How far above the water the ground may rise under the middle and under the ends of the hull.")]
        [SerializeField, Min(0)] private float sideBeaching = 0.08f;
        [SerializeField, Min(0)] private float endBeaching = 0.4f;
        [SerializeField, Min(0)] private float endClearance = 11;
        [SerializeField, Min(0)] private float getOutReach = 2.1f;

        private static readonly List<RiverBoat> active = new List<RiverBoat>();
        private static readonly Collider[] hits = new Collider[64];
        private RunSession runs;
        private Vector3 position, velocity;
        private float yaw, turning, pitch, pinned;

        public CargoHolder Cargo => cargo;
        public RowingOars Oars => oars;
        public float WaterLevel { get; private set; }
        public int SeatCount => seats.Length;
        public float Speed => velocity.magnitude;
        public static RiverBoat Find(NetworkManager manager)
        {
            foreach (var boat in active) if (boat != null && boat.IsSpawned && boat.NetworkManager == manager) return boat;
            return null;
        }
        public Pose SeatPose(int seat) => new Pose(seats[seat].position, seats[seat].rotation);
        public FirstPersonPlayer Occupant(int seat)
        {
            foreach (var player in FirstPersonPlayer.Active)
                if (player != null && player.IsSpawned && player.NetworkManager == NetworkManager &&
                    player.Seat.Boat == NetworkObjectId && player.Seat.Index == seat) return player;
            return null;
        }
        public bool HasFreeSeat => FreeSeat() >= 0;
        private int FreeSeat()
        {
            for (int i = 0; i < seats.Length; i++) if (Occupant(i) == null) return i;
            return -1;
        }

        public override void OnNetworkSpawn()
        {
            active.Add(this);
            runs = GameplaySceneObjects.First<RunSession>();
            position = transform.position; yaw = transform.eulerAngles.y; WaterLevel = position.y;
        }
        public override void OnNetworkDespawn()
        {
            if (IsServer)
                foreach (var player in FirstPersonPlayer.Active)
                    if (player != null && player.IsSpawned && player.Seat.Boat == NetworkObjectId) player.StandUp(player.transform.position);
            active.Remove(this);
            base.OnNetworkDespawn();
        }

        // ---------- getting in and out (host) ----------
        internal bool TryBoard(FirstPersonPlayer player)
        {
            if (!IsServer) return false;
            int seat = FreeSeat();
            if (player.Seat.Boat == NetworkObjectId && seat != 0) return true; // Already aboard; only the wheel is worth moving to.
            if (seat < 0) return false;
            player.SitDown(this, seat);
            return true;
        }
        internal bool TryLeave(FirstPersonPlayer player)
        {
            if (!IsServer || player.Seat.Boat != NetworkObjectId || !FindShore(SeatPose(player.Seat.Index).position, out var spot)) return false;
            player.StandUp(spot);
            return true;
        }
        internal bool CanLeave(FirstPersonPlayer player) => player.Seat.Boat == NetworkObjectId && FindShore(SeatPose(player.Seat.Index).position, out _);
        // The closest dry, open place to stand beside the hull.
        private bool FindShore(Vector3 seat, out Vector3 spot)
        {
            spot = default; float best = float.MaxValue;
            var heading = Quaternion.Euler(0, yaw, 0);
            Physics.SyncTransforms();
            for (float out_ = 0.6f; out_ <= getOutReach; out_ += 0.5f)
            {
                float x = hullHalfSize.x + out_, z = hullHalfSize.y + out_;
                for (int i = 0; i < 40; i++)
                {
                    // Walk around a rectangle this far outside the hull.
                    float t = i / 10f; int side = (int)t; t = (t - side) * 2 - 1;
                    var local = side == 0 ? new Vector3(x, 0, z * t) : side == 1 ? new Vector3(-x, 0, z * t) :
                        side == 2 ? new Vector3(x * t, 0, z) : new Vector3(x * t, 0, -z);
                    var p = position + heading * local;
                    float score = Vector3.Distance(p, seat) + out_ * 2;
                    if (score >= best || Taken(p) || !DryGround(p, out var ground)) continue;
                    // The bank rather than the shallows on the river side, where the boat would be in the way.
                    if (runs?.CurrentLayout != null && runs.CurrentLayout.WaterAt(ground, out float level)) score += Mathf.Max(0, level - ground.y) * 15;
                    if (score >= best) continue;
                    best = score; spot = ground + Vector3.up * 0.05f;
                }
            }
            return best < float.MaxValue;
        }
        private bool Taken(Vector3 p)
        {
            foreach (var player in FirstPersonPlayer.Active)
            {
                if (player == null || !player.IsSpawned || player.NetworkManager != NetworkManager || player.IsSeated) continue;
                // Someone who has only just got out may not have reported the new position yet.
                foreach (var at in new[] { player.transform.position, player.Seat.Exit })
                    if (new Vector2(at.x - p.x, at.z - p.z).sqrMagnitude < 0.8f) return true;
            }
            return false;
        }
        private bool DryGround(Vector3 p, out Vector3 ground)
        {
            ground = default; float height = float.NegativeInfinity; var normal = Vector3.up;
            int count = 0;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, position.y + 2.3f, p.z), Vector3.down, 5, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NetworkObject>() != null || hit.point.y <= height) continue;
                height = hit.point.y; ground = hit.point; normal = hit.normal; count++;
            }
            if (count == 0 || normal.y < 0.72f) return false;
            if (runs?.CurrentLayout != null && runs.CurrentLayout.WaterAt(ground, out float level) && height < level - 0.35f) return false;
            count = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * 0.6f, ground + Vector3.up * 1.05f, 0.4f, hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!(hits[i] is TerrainCollider) && hits[i].GetComponentInParent<NetworkObject>() == null) return false;
            return true;
        }

        // ---------- driving (host) ----------
        private void Update()
        {
            if (IsSpawned && !IsServer) ReadLevel();
            if (!IsSpawned || !IsServer || runs == null || runs.CurrentLayout == null) return;
            var river = NearestRiver(position, out var center, out var along);
            if (river == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var driver = Occupant(0);
            Vector2 input = driver != null ? Vector2.ClampMagnitude(driver.Steering, 1.5f) : Vector2.zero;
            input.x = Mathf.Clamp(input.x, -1, 1); input.y = Mathf.Clamp(input.y, -1, 1);
            // Rowing takes both hands, so a package in them goes with the others.
            if (oars != null && input != Vector2.zero && cargo.FreeSlotCount > 0)
            {
                var hands = driver.GetComponent<PlayerInteraction>();
                if (hands.HeldPackage != null) cargo.InteractOnHost(hands);
            }

            var heading = Quaternion.Euler(0, yaw, 0);
            float forward = Vector3.Dot(velocity, heading * Vector3.forward), sideways = Vector3.Dot(velocity, heading * Vector3.right);
            float wanted = input.y > 0 ? input.y * topSpeed : input.y * reverseSpeed;
            float rate = Mathf.Abs(input.y) > 0.01f ? acceleration : driver != null ? coasting : coasting * 2;
            forward = Mathf.MoveTowards(forward, wanted, rate * dt);
            sideways *= Mathf.Exp(-2.2f * dt);
            velocity = heading * new Vector3(sideways, 0, forward);
            float swing = input.x * turnDegrees * Mathf.Lerp(0.55f, 1, Mathf.Abs(forward) / Mathf.Max(0.1f, topSpeed));
            turning = Mathf.MoveTowards(turning, swing, turnDegrees * 2.5f * dt);

            var inward = center - position; inward.y = 0;
            inward = inward.sqrMagnitude > 0.01f ? inward.normalized : Vector3.zero;
            float now = Blocked(position, yaw);
            var before = position; float facing = yaw;
            bool Free(Vector3 p, float angle) { float then = Blocked(p, angle); return then < 0.001f || then <= now; }
            if (Mathf.Abs(turning) > 0.01f)
            {
                float next = yaw + turning * dt; var pushed = position + inward * (2.4f * dt);
                if (Free(position, next)) yaw = next;
                else if (Free(pushed, next)) { position = pushed; yaw = next; } // Swing the hull off the bank.
                else if (Free(pushed, yaw)) position = pushed; // No room to turn yet, so make some first.
                else turning = 0;
                now = Blocked(position, yaw);
            }
            if (velocity.sqrMagnitude > 0.0001f)
            {
                var step = position + velocity * dt;
                var slide = along * Vector3.Dot(velocity, along);
                bool glancing = slide.magnitude > 0.5f * velocity.magnitude; // Head-on, the bow digs in and stays put.
                if (Free(step, yaw)) position = step;
                else if (!glancing) velocity *= Mathf.Exp(-12 * dt);
                else if (Free(position + slide * dt, yaw)) { position += slide * dt; velocity = Vector3.Lerp(velocity, slide, 6 * dt) * Mathf.Exp(-0.8f * dt); }
                else if (Free(position + (slide + inward) * dt, yaw)) { position += (slide + inward) * dt; velocity = slide * Mathf.Exp(-1.5f * dt); }
                else if (Free(position + (slide - inward) * dt, yaw)) { position += (slide - inward) * dt; velocity = slide * Mathf.Exp(-1.5f * dt); } // Round a trunk in the middle.
                else velocity *= Mathf.Exp(-9 * dt);
            }
            // Steering or reversing without moving means the hull is wedged: work it free towards open water.
            // Pushing straight ahead does not count, so a boat can be held against the bank.
            bool trying = input.y < -0.1f || Mathf.Abs(input.x) > 0.1f;
            bool moved = Apart(before, position) > 0.15f * dt || Mathf.Abs(Mathf.DeltaAngle(facing, yaw)) > 2 * dt;
            pinned = !trying ? 0 : pinned > 1 ? (Apart(position, center) < 1 && Blocked(position, yaw) < 0.001f ? 0 : pinned) : moved ? 0 : pinned + dt;
            if (pinned > 1)
            {
                var open = OpenWater(river, center);
                position = Vector3.MoveTowards(position, new Vector3(open.x, position.y, open.z), 1.5f * dt);
                float flow = Quaternion.LookRotation(along).eulerAngles.y;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, flow)) > 90) flow += 180;
                yaw = Mathf.MoveTowardsAngle(yaw, flow, 30 * dt);
                velocity = Vector3.zero; turning = 0;
                if (Apart(position, open) < 0.05f) pinned = 0;
            }
            // The end that touches the bank rides up on it.
            heading = Quaternion.Euler(0, yaw, 0);
            float Rise(float z) => Mathf.Max(0, Ground(position + heading * new Vector3(0, 0, z), river.Level) + 0.12f - river.Level);
            float tilt = (Rise(-hullHalfSize.y) - Rise(hullHalfSize.y)) / hullHalfSize.y * Mathf.Rad2Deg;
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(tilt, -6, 6), 1 - Mathf.Exp(-5 * dt));
            position.y = river.Level; WaterLevel = river.Level;
            float bob = Mathf.Sin(Time.time * 1.4f) * 0.02f;
            // Lift the hull as it tilts, so the other end does not dip under water.
            float lift = Mathf.Sin(Mathf.Abs(pitch) * Mathf.Deg2Rad) * hullHalfSize.y * 0.9f;
            transform.SetPositionAndRotation(position + Vector3.up * (bob + lift), Quaternion.Euler(pitch, yaw, 0));
        }
        private void ReadLevel()
        {
            if (runs == null || runs.CurrentLayout == null || runs.CurrentLayout.Rivers.Count == 0) return;
            WaterLevel = NearestRiver(transform.position, out _, out _).Level;
        }
        // The closest point on the free lane that is clear of the closed ends.
        private Vector3 OpenWater(Waterway river, Vector3 center)
        {
            var points = river.Points; bool main = river == runs.CurrentLayout.Rivers[0]; float margin = endClearance + 2;
            bool Clear(Vector3 p) => (!main || Apart(p, points[0]) > margin) && Apart(p, points[points.Length - 1]) > margin;
            var best = river.Lane[points.Length / 2];
            foreach (var p in river.Lane) if (Clear(p) && Apart(p, position) < Apart(best, position)) best = p;
            return best;
        }
        private Waterway NearestRiver(Vector3 p, out Vector3 closest, out Vector3 along)
        {
            Waterway best = null; float nearest = float.MaxValue; closest = p; along = Vector3.forward;
            foreach (var river in runs.CurrentLayout.Rivers)
            {
                float distance = river.Distance(p, out var q, out var direction) - river.Width / 2;
                if (distance >= nearest) continue;
                nearest = distance; best = river; closest = q; along = direction;
            }
            return best;
        }
        private static float Ground(Vector3 p, float fallback)
        {
            var terrain = Terrain.activeTerrain;
            return terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : fallback - 1;
        }
        private static float Apart(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        // Zero when the hull fits here; otherwise how badly it is stuck, so it can always back out the way it came.
        private float Blocked(Vector3 p, float angle)
        {
            var river = NearestRiver(p, out _, out _);
            float level = river.Level, amount = Mathf.Max(0, river.Distance(p, out _, out _) - river.Width / 2);
            // Keep out of the dead ends where the river meets the map edge. Side streams start inside the main river.
            var ends = river.Points;
            if (river == runs.CurrentLayout.Rivers[0]) amount += Mathf.Max(0, endClearance - Apart(p, ends[0]));
            amount += Mathf.Max(0, endClearance - Apart(p, ends[ends.Length - 1]));
            var heading = Quaternion.Euler(0, angle, 0);
            for (int i = -2; i <= 2; i++)
            for (int side = -1; side <= 1; side += 2)
            {
                bool end = i == -2 || i == 2;
                var local = new Vector3(side * hullHalfSize.x * (end ? 0.35f : 0.9f), 0, i * 0.5f * hullHalfSize.y);
                amount += Mathf.Max(0, Ground(p + heading * local, level) - level - (end ? endBeaching : sideBeaching));
            }
            var middle = new Vector3(p.x, level + 0.35f, p.z);
            int count = Physics.OverlapBoxNonAlloc(middle, new Vector3(hullHalfSize.x * 0.9f, 0.2f, hullHalfSize.y * 0.95f), hits, heading, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                // The ground is handled above; players and packages do not stop a boat.
                if (hits[i] is TerrainCollider || hits[i].GetComponentInParent<NetworkObject>() != null) continue;
                amount += 0.01f + Mathf.Max(0, 6 - Vector3.Distance(middle, hits[i].bounds.ClosestPoint(middle)));
            }
            return amount;
        }

        // ---------- interaction ----------
        private string Offer(PlayerInteraction player)
        {
            if (player.HeldPackage != null && cargo.FreeSlotCount > 0) return "Load package";
            int seat = FreeSeat();
            if (player.Player.Seat.Boat == NetworkObjectId) return seat == 0 ? oars != null ? "Take the oars" : "Take the wheel" : "";
            return seat == 0 ? oars != null ? "Row the boat" : "Drive the boat" : seat > 0 ? "Get in the boat" : "";
        }
        public string PromptText(PlayerInteraction player) => Offer(player);
        public string PromptKey(PlayerInteraction player)
        {
            switch (Offer(player))
            {
                case "Load package": return "hud.prompt.load";
                case "Take the wheel": return "hud.prompt.boat_wheel";
                case "Take the oars": return "hud.prompt.boat_oars";
                case "Row the boat": return "hud.prompt.boat_row";
                case "Drive the boat": return "hud.prompt.boat_drive";
                case "Get in the boat": return "hud.prompt.boat_board";
                default: return "";
            }
        }
        public void InteractOnHost(PlayerInteraction player)
        {
            if (!IsServer) return;
            if (player.HeldPackage != null && cargo.FreeSlotCount > 0) cargo.InteractOnHost(player);
            else if (!TryBoard(player.Player)) player.Tell("hud.feedback.boat_full", "The boat is full");
        }
    }
}
