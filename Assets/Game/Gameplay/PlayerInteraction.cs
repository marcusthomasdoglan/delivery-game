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
        // Where the held package is: in the arms, or strapped to the back while both hands are on a vine.
        public Pose CarryPose => Player.IsClimbing ? new Pose(transform.TransformPoint(onBack), transform.rotation) : new Pose(CarryPoint.position, CarryPoint.rotation);
        [SerializeField] private Vector3 onBack = new Vector3(0, .62f, -.46f);
        private InputAction interact, drop, throwItem, getOut, board;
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
            getOut = new InputAction("GetOut", InputActionType.Button, "<Keyboard>/space");
            interact.Enable(); drop.Enable(); throwItem.Enable(); getOut.Enable();
            board = new InputAction("Board", InputActionType.Button, "<Keyboard>/f");
            board.Enable();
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
            BoatHint = "";
            if (Player.IsClimbing && !Player.MenuOpen) BoatHint = "W/S: climb   Shift: faster   Space: let go";
            else if (!Player.MenuOpen && Player.IsReadyForInteraction)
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
                            string offer = target.PromptKey(this);
                            // A cargo area with nothing to offer lets the vehicle it belongs to answer.
                            if (focused != null && offer.Length == 0) continue;
                            key = offer; text = target.PromptText(this); focused = component;
                            if (key.Length > 0) break;
                        }
                    // Ignore non-interactable triggers, but solid geometry blocks the query.
                    if (focused != null || !hit.collider.isTrigger) break;
                }
                // Reach over the side for a package that lies behind the planks. Getting in has its own key.
                if (held == null && focused is RiverBoat hull)
                    foreach (var hit in hits)
                    {
                        var item = hit.collider.GetComponentInParent<DeliveryItem>();
                        if (item == null || item.Cargo != hull.Cargo) continue;
                        key = item.PromptKey(this); text = item.PromptText(this); focused = item;
                        break;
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
                // The boat has its own key, so packages lying in the way never block getting in.
                var boat = RiverBoat.Find(NetworkManager);
                if (Player.IsSeated)
                {
                    BoatHint = Player.Seat.Index == 0 ? (boat != null && boat.Oars != null ? "W/S: row" : "W/S: drive") + "   A/D: steer   F or Space: get out at the bank" : "F or Space: get out at the bank";
                    if (getOut.WasPressedThisFrame() || board.WasPressedThisFrame()) GetOutRpc(runs.RunNumber);
                }
                else if (boat != null && boat.HasFreeSeat && Reaches(boat, camera.position, interactionRange))
                {
                    BoatHint = boat.Occupant(0) == null ? boat.Oars != null ? "F: row the boat" : "F: drive the boat" : "F: get in the boat";
                    if (board.WasPressedThisFrame()) BoardRpc(runs.RunNumber);
                }
                // Nothing else to do here, but a vine overhead.
                if (key.Length == 0 && Player.VineInReach(out int vine, out float at))
                {
                    key = "hud.prompt.vine"; text = "Grab the vine"; focused = null;
                    if (interact.WasPressedThisFrame()) Player.GrabVine(vine, at);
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
        public string BoatHint { get; private set; } = "";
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
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || runs == null || !Player.IsAlive ||
                runs.CurrentLayout == null || runs.RunNumber != run ||
                !NetworkManager.ConnectedClients.TryGetValue(OwnerClientId, out var client) || client.PlayerObject != NetworkObject ||
                Time.unscaledTimeAsDouble < nextRequest) return false;
            nextRequest = Time.unscaledTimeAsDouble + requestInterval;
            return true;
        }
        private bool InReach(Component target)
        {
            // The smoothed transform can trail the player by a second after a map load. Use the newest received position.
            var boat = Player.Boat;
            Vector3 feet = boat != null ? boat.SeatPose(Player.Seat.Index).position : GetComponent<OwnerNetworkTransform>().GetSpaceRelativePosition(true);
            Vector3 eye = feet + Vector3.up * Player.StandingEye;
            return Reaches(target, eye, interactionRange + hostDistanceTolerance);
        }
        private static bool Reaches(Component target, Vector3 eye, float limit)
        {
            foreach (var collider in target.GetComponentsInChildren<Collider>())
                if (collider.enabled && Vector3.Distance(eye, collider.ClosestPoint(eye)) <= limit) return true;
            return Vector3.Distance(eye, target.transform.position) <= limit;
        }
        [Rpc(SendTo.Server)]
        private void BoardRpc(int run, RpcParams rpc = default)
        {
            if (!Validate(run, rpc) || Player.IsSeated) return;
            var boat = RiverBoat.Find(NetworkManager);
            if (boat != null && InReach(boat) && !boat.TryBoard(Player)) Tell("hud.feedback.boat_full", "The boat is full");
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
            // Putting a package down in the boat stows it, so it cannot slide off.
            var boat = Player.Boat;
            if (!thrown && boat != null && boat.Cargo.FreeSlotCount > 0) { boat.Cargo.InteractOnHost(this); return; }
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            Vector3 forward = transform.forward;
            float distance = 0.95f;
            // Avoid releasing through a nearby wall. Ignore the carrier's own collider.
            foreach (var hit in Physics.SphereCastAll(origin, 0.3f, forward, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform)) distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - 0.03f));
            HeldPackage.Release(origin + forward * distance, direction, throwForwardImpulse, throwUpwardImpulse, OwnerClientId, thrown);
        }
        [Rpc(SendTo.Server)]
        private void GetOutRpc(int run, RpcParams rpc = default)
        {
            if (!Validate(run, rpc) || Player.Boat == null) return;
            if (!Player.Boat.TryLeave(Player)) Tell("hud.feedback.boat_deep", "Too deep here - steer to the bank");
        }
        internal void Tell(string key, string text) { if (IsServer) FeedbackRpc(key, text); }
        internal void Refuse(DeliveryItem item, string key, string text)
        {
            if (!IsServer) return;
            DeliveryEvents.Refuse(item, OwnerClientId, key);
            FeedbackRpc(key, text);
        }
        internal void DeliveredFeedback(int value) { if (IsServer) FeedbackRpc("hud.feedback.delivered", $"Package delivered: +${value}"); }
        [Rpc(SendTo.Owner)]
        private void FeedbackRpc(string key, string text) => LocalFeedback?.Invoke(key, text);
        public override void OnNetworkDespawn()
        {
            interact?.Dispose(); drop?.Dispose(); throwItem?.Dispose(); getOut?.Dispose(); board?.Dispose();
            InteractionPromptKey = InteractionPromptText = BoatHint = "";
            previousHeld = null; previousLabel = "";
            InteractionChanged?.Invoke(); HeldPackageChanged?.Invoke();
            base.OnNetworkDespawn();
        }
    }
}
