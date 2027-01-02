using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay
{
    // Seated players are positioned before packages follow their hands in LateUpdate.
    [DefaultExecutionOrder(-10), RequireComponent(typeof(CharacterController))]
    public sealed partial class FirstPersonPlayer : NetworkBehaviour
    {
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener playerListener;
        [SerializeField] private Transform visual;
        [SerializeField] private Renderer body;
        [SerializeField] private float walkSpeed = 4;
        [SerializeField] private float sprintSpeed = 7;
        [SerializeField] private float crouchSpeed = 2;
        [SerializeField] private float standingHeight = 1.7f;
        [SerializeField] private float crouchingHeight = 1.2f;
        [SerializeField] private float standingEye = 1.45f;
        [SerializeField] private float crouchingEye = 0.98f;
        [SerializeField] private float jumpHeight = 1.1f;
        [SerializeField] private float gravity = -22;
        [SerializeField] private float mouseSensitivity = 0.12f;
        [SerializeField] private float pitchLimit = 85;
        [SerializeField] private float staminaSeconds = 5;
        [SerializeField] private float staminaRecovery = 0.7f;
        [SerializeField] private LayerMask clearanceMask = ~0;
        [SerializeField] private Color[] colors = { Color.cyan, new Color(1, 0.5f, 0.1f), Color.magenta, Color.green };

        public readonly NetworkVariable<int> Slot = new NetworkVariable<int>();
        private readonly NetworkVariable<bool> crouched = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public struct Placement : INetworkSerializeByMemcpy
        {
            public int Run;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private readonly NetworkVariable<Placement> placement = new NetworkVariable<Placement>(
            default, NetworkVariableReadPermission.Owner);
        // Written by the host. Boat 0 means on foot; Exit is where the player was put when getting out.
        public struct SeatState : INetworkSerializeByMemcpy
        {
            public ulong Boat;
            public int Index;
            public Vector3 Exit;
        }
        private readonly NetworkVariable<SeatState> seat = new NetworkVariable<SeatState>();
        // Written by the host. A grabbed player hangs from the monster named by By.
        public enum LifeStage { Alive, Grabbed, Dead }
        public struct LifeState : INetworkSerializeByMemcpy
        {
            public LifeStage Stage;
            public ulong By;
        }
        private readonly NetworkVariable<LifeState> life = new NetworkVariable<LifeState>();
        public LifeStage Life => life.Value.Stage;
        public bool IsAlive => Life == LifeStage.Alive;
        private readonly NetworkVariable<Vector2> steering = new NetworkVariable<Vector2>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private static readonly HashSet<FirstPersonPlayer> active = new HashSet<FirstPersonPlayer>();
        private const float SwimDepth = 0.75f, SwimSpeed = 2.4f;
        private Vector3? exit;
        private float seatYaw, slopeLimit, standingStep;
        private bool sitting;
        public static IEnumerable<FirstPersonPlayer> Active => active;
        public SeatState Seat => seat.Value;
        public Vector2 Steering => steering.Value;
        public bool IsSeated => seat.Value.Boat != 0;
        public bool IsSwimming { get; private set; }
        public RiverBoat Boat => IsSeated && IsSpawned && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(seat.Value.Boat, out var obj)
            ? obj.GetComponent<RiverBoat>() : null;
        // At the oars with both hands free.
        public bool IsRowing
        {
            get
            {
                if (!IsSeated || !IsAlive || seat.Value.Index != 0) return false;
                var boat = Boat; var hands = boat != null && boat.Oars != null ? GetComponent<PlayerInteraction>() : null;
                return hands != null && !hands.IsHoldingPackage;
            }
        }

        private RunSession runs;
        private int appliedRun;
        private CharacterController controller;

        private InputAction move, look, jump, sprint, crouch, menu;
        private float pitch, verticalSpeed, stamina;
        private bool exhausted;
        private readonly Collider[] clearanceHits = new Collider[32];
        public float StaminaFraction => stamina / Mathf.Max(0.01f, staminaSeconds);
        public bool MenuOpen { get; private set; }
        public Camera PlayerCamera => playerCamera;
        public float StandingEye => standingEye;
        public float Height => standingHeight;
        // Where monsters aim and hold.
        public float Chest => standingHeight * .555f;
        // Up to the ankles in a puddle of the swamp. Known on every copy of the game.
        public bool IsWading => runs != null && runs.CurrentLayout != null && !IsSeated && runs.CurrentLayout.PoolAt(transform.position, out _);
        public bool IsReadyForInteraction => IsSpawned && runs != null && runs.CurrentLayout != null && appliedRun == runs.RunNumber && IsAlive;
        [SerializeField, Min(0)] private float carriedWeightSlowdown = 0.08f;
        [Tooltip("Share of the usual speed that is left in a puddle.")]
        [SerializeField, Range(.1f, 1)] private float wadingSpeed = .5f;

        internal void Place(int number, Vector3 position, Quaternion rotation)
        {
            Revive();
            if (IsServer && placement.Value.Run != number)
                placement.Value = new Placement { Run = number, Position = position, Rotation = rotation };
        }

        internal void Grab(NetworkObject by)
        {
            if (!IsServer || !IsAlive) return;
            StandUp(transform.position);
            var hands = GetComponent<PlayerInteraction>();
            var item = hands != null ? hands.HeldPackage : null;
            if (item != null) item.Release(transform.position + Vector3.up * 0.6f, transform.forward, 0, 0, OwnerClientId, false);
            life.Value = new LifeState { Stage = LifeStage.Grabbed, By = by.NetworkObjectId };
        }
        internal void Kill() { if (IsServer) life.Value = new LifeState { Stage = LifeStage.Dead }; }
        internal void Revive() { if (IsServer && !IsAlive) life.Value = default; }

        internal void SitDown(RiverBoat boat, int index)
        {
            if (IsServer) seat.Value = new SeatState { Boat = boat.NetworkObjectId, Index = index };
        }
        internal void StandUp(Vector3 position)
        {
            if (IsServer && IsSeated) seat.Value = new SeatState { Exit = position };
        }
        private void SeatChanged(SeatState previous, SeatState next)
        {
            if (next.Boat != 0) { exit = null; if (previous.Boat == 0) seatYaw = 0; }
            else if (previous.Boat != 0) exit = next.Exit;
        }

        private bool CanMove()
        {
            if (runs == null) runs = GameplaySceneObjects.First<RunSession>();
            if (runs == null || !runs.IsSpawned || runs.CurrentLayout == null ||
                placement.Value.Run != runs.RunNumber)
            {
                controller.enabled = false;
                return false;
            }
            if (!IsAlive) { controller.enabled = false; return false; }
            if (appliedRun != runs.RunNumber)
            {
                var target = placement.Value;
                controller.enabled = false;
                pitch = verticalSpeed = 0;
                playerCamera.transform.localRotation = Quaternion.identity;
                crouched.Value = false;
                GetComponent<OwnerNetworkTransform>().Teleport(target.Position, target.Rotation, transform.localScale);
                controller.enabled = true;
                exit = null; // A new run places everyone; leaving the old boat no longer matters.
                appliedRun = target.Run;
            }
            return true;
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            slopeLimit = controller.slopeLimit;
            standingStep = controller.stepOffset;
            controller.enabled = false;
            playerCamera.enabled = false;
            playerListener.enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", colors[Slot.Value % colors.Length]);
            body.SetPropertyBlock(block);
            body.shadowCastingMode = IsOwner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            appliedRun = 0;
            active.Add(this);
            seat.OnValueChanged += SeatChanged;
            playerCamera.enabled = IsOwner;
            playerListener.enabled = IsOwner;
            if (!IsOwner) return;
            stamina = staminaSeconds;
            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            look = new InputAction("Look", InputActionType.Value, "<Mouse>/delta");
            jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            crouch = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/leftCtrl");
            menu = new InputAction("Menu", InputActionType.Button, "<Keyboard>/escape");
            foreach (var action in new[] { move, look, jump, sprint, crouch, menu }) action.Enable();
            SetMenu(false);
        }

        public void SetMenu(bool open)
        {
            MenuOpen = open;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (IsSpawned && IsOwner && !focused) SetMenu(true);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner)
            {
                if (menu.WasPressedThisFrame()) SetMenu(!MenuOpen);
                bool ready = CanMove();
                if (ready && IsSeated) TickSeated();
                else
                {
                    Steer(Vector2.zero);
                    if (ready) TickMovement();
                }
            }
            bool low = crouched.Value && !IsSeated; // Seated bodies fold their legs instead: CourierAnimator.Seated.cs
            float height = low ? crouchingHeight : standingHeight;
            if (visual.gameObject.activeSelf == (Life == LifeStage.Dead)) visual.gameObject.SetActive(Life != LifeStage.Dead);
            visual.localScale = new Vector3(1, height / standingHeight, 1);
            playerCamera.transform.localPosition = new Vector3(0, crouched.Value && !IsSeated ? crouchingEye : standingEye, 0);
        }

        private void Steer(Vector2 value) { if (steering.Value != value) steering.Value = value; }
        private void TickSeated()
        {
            controller.enabled = false;
            sitting = true; verticalSpeed = 0; IsSwimming = false;
            if (crouched.Value) crouched.Value = false;
            if (!MenuOpen)
            {
                Vector2 delta = look.ReadValue<Vector2>() * mouseSensitivity;
                seatYaw += delta.x;
                transform.Rotate(0, delta.x, 0);
                pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
                playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            Steer(MenuOpen || seat.Value.Index != 0 ? Vector2.zero : move.ReadValue<Vector2>());
        }
        // Every copy of the game keeps seated players exactly on their seat, however late their own position arrives.
        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (!IsAlive) { Taken(); return; }
            SeeNear();
            var boat = Boat;
            if (boat == null) return;
            var pose = boat.SeatPose(seat.Value.Index);
            transform.position = pose.position;
            if (IsOwner) transform.rotation = Quaternion.Euler(0, pose.rotation.eulerAngles.y + seatYaw, 0);
        }

        private void TickMovement()
        {
            if (sitting)
            {
                sitting = false;
                if (exit.HasValue) GetComponent<OwnerNetworkTransform>().Teleport(exit.Value, Quaternion.Euler(0, transform.eulerAngles.y, 0), transform.localScale);
                exit = null;
                controller.enabled = true;
            }
            if (!controller.enabled) controller.enabled = true;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!MenuOpen)
            {
                Vector2 delta = look.ReadValue<Vector2>() * mouseSensitivity;
                transform.Rotate(0, delta.x, 0);
                pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
                playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            bool wantsCrouch = !MenuOpen && crouch.IsPressed();
            if (wantsCrouch || !crouched.Value || CanStand()) crouched.Value = wantsCrouch;
            // Unity raises the capsule during its step test, even on a flat approach to a low ceiling.
            controller.stepOffset = crouched.Value ? Mathf.Min(standingStep, 0.05f) : standingStep;
            controller.height = crouched.Value ? crouchingHeight : standingHeight;
            controller.center = Vector3.up * (controller.height * 0.5f);
            Vector2 input = MenuOpen ? Vector2.zero : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1);
            bool running = !MenuOpen && sprint.IsPressed() && input.sqrMagnitude > 0.01f &&
                           !crouched.Value && !exhausted && controller.isGrounded;
            stamina = Mathf.Clamp(stamina + (running ? -1 : staminaRecovery) * dt, 0, staminaSeconds);
            if (stamina <= 0) exhausted = true;
            if (stamina >= staminaSeconds * 0.25f) exhausted = false;
            // Float with the head above water instead of walking along the riverbed.
            float surface = 0;
            bool wet = transform.position.y < WaterTop && runs.CurrentLayout.WaterAt(transform.position, out surface);
            IsSwimming = wet && transform.position.y < surface - SwimDepth + 0.06f;
            controller.slopeLimit = wet ? 70 : slopeLimit;
            float speed = IsSwimming ? SwimSpeed : crouched.Value ? crouchSpeed : running ? sprintSpeed : walkSpeed;
            if (!IsSwimming && IsWading) speed *= wadingSpeed;
            var held = GetComponent<PlayerInteraction>()?.HeldPackage;
            if (held != null) speed /= 1 + held.Definition.Weight * carriedWeightSlowdown;
            if (controller.isGrounded && verticalSpeed < 0) verticalSpeed = -2;
            if (!MenuOpen && jump.WasPressedThisFrame() && (controller.isGrounded || IsSwimming) && !crouched.Value)
                verticalSpeed = Mathf.Sqrt(-2 * gravity * jumpHeight);
            if (IsSwimming && verticalSpeed < 3)
                verticalSpeed = Mathf.MoveTowards(verticalSpeed, Mathf.Clamp((surface - SwimDepth - transform.position.y) * 5, -1, 2.5f), 40 * dt);
            else verticalSpeed += gravity * dt;
            Vector3 velocity = (transform.right * input.x + transform.forward * input.y) * speed;
            var collision = controller.Move((velocity + Vector3.up * verticalSpeed) * dt);
            if ((collision & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        }

        private float WaterTop
        {
            get
            {
                float top = float.NegativeInfinity;
                foreach (var river in runs.CurrentLayout.Rivers) top = Mathf.Max(top, river.Level);
                return top;
            }
        }

        private bool CanStand()
        {
            // Query only the extra head space, ignoring the owner's own colliders.
            float radius = controller.radius - controller.skinWidth;
            int count = Physics.OverlapCapsuleNonAlloc(transform.position + Vector3.up * (crouchingHeight - radius),
                transform.position + Vector3.up * (standingHeight - radius), radius, clearanceHits,
                clearanceMask, QueryTriggerInteraction.Ignore);
            if (count == clearanceHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!clearanceHits[i].transform.IsChildOf(transform)) return false;
            return true;
        }

        public override void OnNetworkDespawn()
        {
            active.Remove(this);
            seat.OnValueChanged -= SeatChanged;
            sitting = false; exit = null;
            controller.enabled = false;
            playerCamera.enabled = false;
            playerListener.enabled = false;
            if (move != null)
            {
                foreach (var action in new[] { move, look, jump, sprint, crouch, menu }) action.Dispose();
                move = null;
                SetMenu(true);
            }
            base.OnNetworkDespawn();
        }
    }
}
