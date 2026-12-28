using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(FirstPersonPlayer))]
    public sealed class PlayerInteraction : NetworkBehaviour
    {
        [SerializeField, Min(0)] private float interactionRange = 2.5f;
        [SerializeField, Min(0)] private float hostDistanceTolerance = 0.5f;
        [SerializeField, Min(0)] private float throwForwardImpulse = 5;
        [SerializeField, Min(0)] private float throwUpwardImpulse = 2;
        [SerializeField, Min(0)] private float requestInterval = 0.1f;
        public FirstPersonPlayer Player { get; private set; }
        public DeliveryItem HeldPackage
        {
            get
            {
                foreach (var item in DeliveryItem.Active)
                    if (item != null && item.IsSpawned && item.NetworkManager == NetworkManager &&
                        item.Mode == DeliveryItem.ItemMode.Held && item.HolderId == NetworkObjectId) return item;
                return null;
            }
        }
        public bool IsHoldingPackage => HeldPackage != null;
        public string HeldPackageName => HeldPackage != null ? HeldPackage.Definition.DisplayName : "";
        public string HeldPackageHouseLabel => HeldPackage != null ? HeldPackage.HouseLabel : "";
        public bool HasInteractionPrompt => !string.IsNullOrEmpty(InteractionPromptKey);
        public string InteractionPromptKey { get; private set; } = "";
        public string InteractionPromptText { get; private set; } = "";
        public string InteractionAction => "Interact";
        public bool InteractionIsHold => false;
        public float InteractionHoldProgress => 0;
        public event Action InteractionChanged;
        public event Action HeldPackageChanged;
        public event Action<string, string> LocalFeedback;
        public Transform CarryPoint { get; private set; }
        private InputAction interact, drop, throwItem;
        private readonly Collider[] standingIn = new Collider[16];
        private Component focused;
        private RunSession runs;
        private double nextRequest;
        private DeliveryItem previousHeld;
        private string previousLabel = "";
        private void Awake()
        {
            Player = GetComponent<FirstPersonPlayer>();
            var visual = transform.Find("Visual");
            if (visual != null)
                foreach (var child in visual.GetComponentsInChildren<Transform>(true))
                    if (child.name == "CarrySocket") { CarryPoint = child; break; }
            if (CarryPoint == null) CarryPoint = transform.Find("CarrySocket");
            if (CarryPoint == null)
            {
                CarryPoint = new GameObject("CarrySocket").transform;
                CarryPoint.SetParent(transform, false);
                CarryPoint.localPosition = new Vector3(0, 0.5f, 0.45f);
            }
        }
        public override void OnNetworkSpawn()
        {
            runs = GameplaySceneObjects.First<RunSession>();
            if (!IsOwner) return;
            interact = new InputAction("Interact", InputActionType.Button, "<Keyboard>/e");
            drop = new InputAction("Drop", InputActionType.Button, "<Keyboard>/g");
            throwItem = new InputAction("Throw", InputActionType.Button, "<Mouse>/leftButton");
            interact.Enable(); drop.Enable(); throwItem.Enable();
        }
        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            var held = HeldPackage;
            if (previousHeld != held || previousLabel != HeldPackageHouseLabel)
            {
                previousHeld = held; previousLabel = HeldPackageHouseLabel; HeldPackageChanged?.Invoke();
            }
            focused = null;
            string key = "", text = "";
            if (!Player.MenuOpen && Player.IsReadyForInteraction)
            {
                var camera = Player.PlayerCamera.transform;
                var hits = Physics.RaycastAll(camera.position, camera.forward, interactionRange, ~0, QueryTriggerInteraction.Collide);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var hit in hits)
                {
                    if (hit.transform.IsChildOf(transform)) continue;
                    var ownItem = hit.collider.GetComponentInParent<DeliveryItem>();
                    if (ownItem == held && held != null) continue;
                    foreach (var component in hit.collider.GetComponentsInParent<MonoBehaviour>())
                        if (component is IInteractable target)
                        {
                            key = target.PromptKey(this); text = target.PromptText(this); focused = component; break;
                        }
                    // Ignore non-interactable triggers, but solid geometry blocks the query.
                    if (focused != null || !hit.collider.isTrigger) break;
                }
                // Rays ignore a trigger they start inside, so a carrier standing on a drop-off needs an overlap test.
                if (focused == null && held != null)
                {
                    int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.5f, 0.1f, standingIn, ~0, QueryTriggerInteraction.Collide);
                    for (int i = 0; i < count; i++)
                        if (standingIn[i].TryGetComponent<DeliveryZone>(out var zone))
                        {
                            key = zone.PromptKey(this); text = zone.PromptText(this); focused = zone; break;
                        }
                }
                if (interact.WasPressedThisFrame() && focused != null && key.Length > 0) RequestInteraction(focused);
                if (held != null && (drop.WasPressedThisFrame() || throwItem.WasPressedThisFrame()))
                    ReleaseRpc(runs.RunNumber, throwItem.WasPressedThisFrame(), camera.forward);
            }
            if (key != InteractionPromptKey || text != InteractionPromptText)
            {
                InteractionPromptKey = key; InteractionPromptText = text; InteractionChanged?.Invoke();
            }
        }
        // Networked future interactables (seats, etc.) can reuse this request path.
        public void RequestInteraction(Component target)
        {
            if (!IsOwner || !IsSpawned || runs?.CurrentLayout == null) return;
            if (target is DeliveryZone zone) InteractRpc(runs.RunNumber, true, zone.TargetId, 0, 0);
            else
            {
                if (target is NetworkBehaviour behaviour && behaviour.IsSpawned)
                    InteractRpc(runs.RunNumber, false, 0, behaviour.NetworkObjectId, behaviour.NetworkBehaviourId);
            }
        }
        private bool Validate(int run, RpcParams rpc)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || runs == null ||
                runs.CurrentLayout == null || runs.RunNumber != run ||
                !NetworkManager.ConnectedClients.TryGetValue(OwnerClientId, out var client) || client.PlayerObject != NetworkObject ||
                Time.unscaledTimeAsDouble < nextRequest) return false;
            nextRequest = Time.unscaledTimeAsDouble + requestInterval;
            return true;
        }
        private bool InReach(Component target)
        {
            // The smoothed transform can trail the player by a second after a map load. Use the newest received position.
            Vector3 eye = GetComponent<OwnerNetworkTransform>().GetSpaceRelativePosition(true) + Vector3.up * 1.02f;
            float limit = interactionRange + hostDistanceTolerance;
            foreach (var collider in target.GetComponentsInChildren<Collider>())
                if (collider.enabled && Vector3.Distance(eye, collider.ClosestPoint(eye)) <= limit) return true;
            return Vector3.Distance(eye, target.transform.position) <= limit;
        }
        [Rpc(SendTo.Server)]
        private void InteractRpc(int run, bool isZone, int zoneId, ulong targetId, ushort behaviourId, RpcParams rpc = default)
        {
            if (!Validate(run, rpc)) return;
            Component target = null;
            if (isZone)
            {
                foreach (var zone in GameplaySceneObjects.All<DeliveryZone>())
                    if (zone.gameObject.activeInHierarchy && zone.TargetId == zoneId) { target = zone; break; }
            }
            else if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out var obj))
                foreach (var component in obj.GetComponentsInChildren<NetworkBehaviour>(true))
                    if (component.NetworkObject == obj && component.NetworkBehaviourId == behaviourId && component is IInteractable)
                    { target = component; break; }
            if (target is IInteractable interactable && InReach(target)) interactable.InteractOnHost(this);
        }
        [Rpc(SendTo.Server)]
        private void ReleaseRpc(int run, bool thrown, Vector3 direction, RpcParams rpc = default)
        {
            if (!Validate(run, rpc) || HeldPackage == null || !float.IsFinite(direction.x) ||
                !float.IsFinite(direction.y) || !float.IsFinite(direction.z) || direction.sqrMagnitude < 0.5f) return;
            direction.Normalize();
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            Vector3 forward = transform.forward;
            float distance = 0.95f;
            // Avoid releasing through a nearby wall. Ignore the carrier's own collider.
            foreach (var hit in Physics.SphereCastAll(origin, 0.3f, forward, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform)) distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - 0.03f));
            HeldPackage.Release(origin + forward * distance, direction, throwForwardImpulse, throwUpwardImpulse, OwnerClientId, thrown);
        }
        internal void Refuse(DeliveryItem item, string key, string text)
        {
            if (!IsServer) return;
            DeliveryEvents.Refuse(item, OwnerClientId, key);
            FeedbackRpc(key, text);
        }
        internal void DeliveredFeedback() { if (IsServer) FeedbackRpc("hud.feedback.delivered", "Package delivered"); }
        [Rpc(SendTo.Owner)]
        private void FeedbackRpc(string key, string text) => LocalFeedback?.Invoke(key, text);
        public override void OnNetworkDespawn()
        {
            interact?.Dispose(); drop?.Dispose(); throwItem?.Dispose();
            InteractionPromptKey = InteractionPromptText = "";
            previousHeld = null; previousLabel = "";
            InteractionChanged?.Invoke(); HeldPackageChanged?.Invoke();
            base.OnNetworkDespawn();
        }
    }
}
