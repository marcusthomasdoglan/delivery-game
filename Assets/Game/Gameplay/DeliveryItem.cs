using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class DeliveryItem : NetworkBehaviour, IInteractable
    {
        public enum ItemMode : byte { Loose, Held, Cargo, Delivered }
        public struct ItemState : INetworkSerializeByMemcpy
        {
            public ItemMode Mode;
            public ulong Holder;
            public int Slot;
            public ushort HolderBehaviour;
        }
        public struct Motion : INetworkSerializeByMemcpy
        {
            public Vector3 Position;
            public Quaternion Rotation;
        }
        [SerializeField] private DeliveryItemDefinition definition = null;
        [SerializeField] private Transform placeholderVisual = null;
        [SerializeField, Min(1)] private float interpolationRate = 18;
        [SerializeField] private Vector3 firstPersonOffset = new Vector3(0.22f, -0.55f, 0.65f);
        [SerializeField, Min(1)] private float snapshotsPerSecond = 30;
        public readonly NetworkVariable<int> Target = new NetworkVariable<int>();
        private readonly NetworkVariable<ItemState> state = new NetworkVariable<ItemState>();
        private readonly NetworkVariable<Motion> motion = new NetworkVariable<Motion>();
        private static readonly HashSet<DeliveryItem> active = new HashSet<DeliveryItem>();
        public static IEnumerable<DeliveryItem> Active => active;
        public DeliveryItemDefinition Definition => definition;
        public int TargetId => Target.Value;
        public ulong LastActor { get; private set; } = ulong.MaxValue;
        public ItemMode Mode => state.Value.Mode;
        public ulong HolderId => state.Value.Holder;
        public int CargoSlot => state.Value.Slot;
        public ushort HolderBehaviour => state.Value.HolderBehaviour;
        public Rigidbody Body { get; private set; }
        public string HouseLabel { get; private set; } = "";
        private Collider itemCollider;
        private Transform display;
        private DeliveryLabel packageLabel, backLabel;
        private RunSession runs;
        private float nextSnapshot;

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            itemCollider = GetComponent<Collider>();
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.isKinematic = true;
        }
        public override void OnNetworkSpawn()
        {
            active.Add(this);
            runs = GameplaySceneObjects.First<RunSession>();
            if (runs != null) runs.LayoutReady += LayoutReady;
            display = placeholderVisual;
            if (definition.VisualPrefab != null)
            {
                if (placeholderVisual != null) placeholderVisual.gameObject.SetActive(false);
                display = Instantiate(definition.VisualPrefab, transform).transform;
                // Definition visuals are presentation only; the package owns physics and networking.
                foreach (var c in display.GetComponentsInChildren<Collider>()) c.enabled = false;
                foreach (var rb in display.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;
            }
            Transform marker = null;
            if (display != null)
                foreach (var t in display.GetComponentsInChildren<Transform>(true))
                    if (t.name == "ItemTag") { marker = t; break; }
            if (marker == null)
            {
                marker = new GameObject("ItemTag").transform;
                marker.SetParent(display != null ? display : transform, false);
                marker.localPosition = new Vector3(0, 0.21f, 0.205f);
            }
            packageLabel = DeliveryLabels.Create(marker, 0.48f, 0.26f);
            // The carrier looks at the back of the package, so it needs the house name too, high enough to stay on screen.
            var back = new GameObject("ItemTagBack").transform;
            back.SetParent(marker.parent, false);
            back.localPosition = Vector3.Scale(marker.localPosition, new Vector3(-1, 1, -1)) + Vector3.up * 0.11f;
            back.localRotation = Quaternion.Euler(0, 180, 0) * marker.localRotation;
            backLabel = DeliveryLabels.Create(back, 0.48f, 0.26f);
            Target.OnValueChanged += TargetChanged;
            state.OnValueChanged += StateChanged;
            if (IsServer)
            {
                NetworkManager.OnClientDisconnectCallback += Disconnected;
                PublishPose();
            }
            else transform.SetPositionAndRotation(motion.Value.Position, motion.Value.Rotation);
            ApplyState();
            RefreshLabel();
        }
        private void LayoutReady(DeliveryGame.Shared.MapLayout layout) => RefreshLabel();
        private void TargetChanged(int oldValue, int newValue) => RefreshLabel();
        private void RefreshLabel()
        {
            HouseLabel = "";
            if (runs?.CurrentLayout != null)
                foreach (var point in runs.CurrentLayout.DeliveryPoints)
                    if (point.Id == TargetId) { HouseLabel = point.HouseLabel; break; }
            if (packageLabel != null) packageLabel.text = HouseLabel;
            if (backLabel != null) backLabel.text = HouseLabel;
        }
        private void StateChanged(ItemState oldValue, ItemState newValue) => ApplyState();
        private void ApplyState()
        {
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.isKinematic = !IsServer || Mode != ItemMode.Loose;
            if (!Body.isKinematic) Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.interpolation = IsServer && Mode == ItemMode.Loose ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            Body.mass = Mathf.Max(0.01f, definition.Weight);
            itemCollider.enabled = Mode != ItemMode.Held && Mode != ItemMode.Delivered;
            // Cargo remains raycastable but contributes no contact forces to a vehicle.
            itemCollider.isTrigger = Mode == ItemMode.Cargo;
            if (display != null) display.gameObject.SetActive(true);
        }
        internal CargoHolder Cargo
        {
            get
            {
                if (Mode != ItemMode.Cargo || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(HolderId, out var obj)) return null;
                foreach (var holder in obj.GetComponentsInChildren<CargoHolder>(true))
                    if (holder.NetworkObject == obj && holder.NetworkBehaviourId == HolderBehaviour) return holder;
                return null;
            }
        }
        internal PlayerInteraction Carrier => Mode == ItemMode.Held &&
            NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(HolderId, out var obj)
            ? obj.GetComponent<PlayerInteraction>() : null;
        internal bool Take(PlayerInteraction player)
        {
            if (!IsServer || !IsSpawned || player.HeldPackage != null ||
                (Mode != ItemMode.Loose && Mode != ItemMode.Cargo)) return false;
            if (Mode == ItemMode.Cargo && (Cargo == null || !Cargo.Detach(this))) return false;
            StopPhysics();
            state.Value = new ItemState { Mode = ItemMode.Held, Holder = player.NetworkObjectId };
            LastActor = player.OwnerClientId;
            DeliveryEvents.Pickup(this, player.OwnerClientId);
            return true;
        }
        internal bool Attach(CargoHolder holder, int slot)
        {
            if (!IsServer || !IsSpawned || Mode != ItemMode.Loose) return false;
            StopPhysics();
            state.Value = new ItemState { Mode = ItemMode.Cargo, Holder = holder.NetworkObjectId, HolderBehaviour = holder.NetworkBehaviourId, Slot = slot };
            return true;
        }
        internal void DetachToLoose()
        {
            if (!IsServer) return;
            var holder = Cargo;
            if (holder != null)
            {
                var pose = holder.SlotPose(CargoSlot);
                transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            PublishPose();
            state.Value = new ItemState { Mode = ItemMode.Loose };
        }
        private void StopPhysics()
        {
            if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
        }
        internal void Release(Vector3 position, Vector3 direction, float forward, float upward, ulong actor, bool thrown)
        {
            if (!IsServer || Mode != ItemMode.Held) return;
            var facing = Vector3.ProjectOnPlane(direction, Vector3.up);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing.sqrMagnitude > 0.001f ? facing : transform.forward));
            PublishPose();
            state.Value = new ItemState { Mode = ItemMode.Loose };
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            if (thrown) Body.AddForce(direction * forward + Vector3.up * upward, ForceMode.Impulse);
            LastActor = actor;
            DeliveryEvents.Drop(this, actor, thrown);
        }
        internal bool Deliver(ulong actor, bool remove)
        {
            if (!IsServer || Mode == ItemMode.Delivered || Mode == ItemMode.Cargo) return false;
            StopPhysics();
            PublishPose();
            state.Value = new ItemState { Mode = ItemMode.Delivered };
            DeliveryEvents.Deliver(this, actor);
            if (remove && IsSpawned) NetworkObject.Despawn();
            return true;
        }
        private void Disconnected(ulong client)
        {
            var carrier = Carrier;
            if (Mode == ItemMode.Held && (carrier == null || carrier.OwnerClientId == client))
                Release(transform.position, transform.forward, 0, 0, client, false);
        }
        private void PublishPose() => motion.Value = new Motion { Position = transform.position, Rotation = transform.rotation };
        // Packages float, so one that falls overboard can be fished out.
        private void Float()
        {
            var layout = runs != null ? runs.CurrentLayout : null;
            if (layout == null || layout.Rivers.Count == 0 || Body.position.y > layout.Rivers[0].Level || !layout.WaterAt(Body.position, out float level)) return;
            float depth = level - 0.15f - Body.position.y;
            if (depth < -0.1f) return;
            var v = Body.linearVelocity * Mathf.Exp(-1.8f * Time.fixedDeltaTime);
            v.y = Mathf.MoveTowards(v.y, Mathf.Clamp(depth * 4, -0.4f, 1.6f), 32 * Time.fixedDeltaTime);
            Body.linearVelocity = v;
            Body.angularVelocity *= Mathf.Exp(-3 * Time.fixedDeltaTime);
        }
        private void FixedUpdate()
        {
            if (IsSpawned && IsServer && Mode == ItemMode.Loose) Float();
            if (!IsSpawned || !IsServer || Mode != ItemMode.Loose || Time.unscaledTime < nextSnapshot) return;
            nextSnapshot = Time.unscaledTime + 1f / snapshotsPerSecond;
            PublishPose();
        }
        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var carrier = Carrier;
            var cargo = Cargo;
            if (carrier != null)
            {
                var pose = carrier.CarryPose;
                transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            else if (cargo != null)
            {
                var pose = cargo.SlotPose(CargoSlot);
                transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            else if (!IsServer)
            {
                float t = 1 - Mathf.Exp(-interpolationRate * Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, motion.Value.Position, t),
                    Quaternion.Slerp(transform.rotation, motion.Value.Rotation, t));
            }
            if (display == null) return;
            display.localPosition = Vector3.zero;
            display.localRotation = Quaternion.identity;
            if (carrier != null && carrier.IsOwner && !carrier.Player.IsClimbing)
            {
                var camera = carrier.Player.PlayerCamera.transform;
                display.SetPositionAndRotation(camera.TransformPoint(firstPersonOffset), camera.rotation);
            }
        }
        // Where the hands of whoever carries it take hold, in the own view: at both sides, near the top, where they can be seen.
        internal void Grips(Transform eye, out Vector3 left, out Vector3 right)
        {
            var box = (BoxCollider)itemCollider; var half = Vector3.Scale(box.size, transform.lossyScale) * .5f; var middle = Vector3.Scale(box.center, transform.lossyScale);
            Vector3 At(float side) => eye.TransformPoint(firstPersonOffset + middle + new Vector3(side * (half.x + .02f), half.y * .55f, -half.z * .35f));
            left = At(-1); right = At(1);
        }
        public string PromptKey(PlayerInteraction player) => player.HeldPackage == null ? "hud.prompt.pickup" : Mode == ItemMode.Cargo ? "hud.prompt.load" : "";
        public string PromptText(PlayerInteraction player) => player.HeldPackage == null ? "Pick up package" : Mode == ItemMode.Cargo ? "Load package" : "";
        public void InteractOnHost(PlayerInteraction player)
        {
            if (player.HeldPackage != null && Cargo != null) Cargo.InteractOnHost(player);
            else if (!Take(player)) player.Refuse(this, "hud.feedback.unavailable", "Package unavailable");
        }
        public override void OnNetworkDespawn()
        {
            if (IsServer && Cargo != null) Cargo.NotifyRemoved(this);
            if (runs != null) runs.LayoutReady -= LayoutReady;
            NetworkManager.OnClientDisconnectCallback -= Disconnected;
            Target.OnValueChanged -= TargetChanged;
            state.OnValueChanged -= StateChanged;
            active.Remove(this);
            base.OnNetworkDespawn();
        }
    }
}
