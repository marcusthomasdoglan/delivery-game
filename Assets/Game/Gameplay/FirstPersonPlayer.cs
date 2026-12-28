using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonPlayer : NetworkBehaviour
    {
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener playerListener;
        [SerializeField] private Transform visual;
        [SerializeField] private Renderer body;
        [SerializeField] private float walkSpeed = 4;
        [SerializeField] private float sprintSpeed = 7;
        [SerializeField] private float crouchSpeed = 2;
        [SerializeField] private float standingHeight = 1.35f;
        [SerializeField] private float crouchingHeight = 1;
        [SerializeField] private float standingEye = 1.02f;
        [SerializeField] private float crouchingEye = 0.75f;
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
        public bool IsReadyForInteraction => IsSpawned && runs != null && runs.CurrentLayout != null && appliedRun == runs.RunNumber;
        [SerializeField, Min(0)] private float carriedWeightSlowdown = 0.08f;

        internal void Place(int number, Vector3 position, Quaternion rotation)
        {
            if (IsServer && placement.Value.Run != number)
                placement.Value = new Placement { Run = number, Position = position, Rotation = rotation };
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
            if (appliedRun != runs.RunNumber)
            {
                var target = placement.Value;
                controller.enabled = false;
                pitch = verticalSpeed = 0;
                playerCamera.transform.localRotation = Quaternion.identity;
                crouched.Value = false;
                GetComponent<OwnerNetworkTransform>().Teleport(target.Position, target.Rotation, transform.localScale);
                controller.enabled = true;
                appliedRun = target.Run;
            }
            return true;
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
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
                if (CanMove()) TickMovement();
            }
            float height = crouched.Value ? crouchingHeight : standingHeight;
            visual.localScale = new Vector3(1, height / standingHeight, 1);
            playerCamera.transform.localPosition = new Vector3(0, crouched.Value ? crouchingEye : standingEye, 0);
        }

        private void TickMovement()
        {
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
            controller.height = crouched.Value ? crouchingHeight : standingHeight;
            controller.center = Vector3.up * (controller.height * 0.5f);
            Vector2 input = MenuOpen ? Vector2.zero : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1);
            bool running = !MenuOpen && sprint.IsPressed() && input.sqrMagnitude > 0.01f &&
                           !crouched.Value && !exhausted && controller.isGrounded;
            stamina = Mathf.Clamp(stamina + (running ? -1 : staminaRecovery) * dt, 0, staminaSeconds);
            if (stamina <= 0) exhausted = true;
            if (stamina >= staminaSeconds * 0.25f) exhausted = false;
            float speed = crouched.Value ? crouchSpeed : running ? sprintSpeed : walkSpeed;
            var held = GetComponent<PlayerInteraction>()?.HeldPackage;
            if (held != null) speed /= 1 + held.Definition.Weight * carriedWeightSlowdown;
            if (controller.isGrounded && verticalSpeed < 0) verticalSpeed = -2;
            if (!MenuOpen && jump.WasPressedThisFrame() && controller.isGrounded && !crouched.Value)
                verticalSpeed = Mathf.Sqrt(-2 * gravity * jumpHeight);
            verticalSpeed += gravity * dt;
            Vector3 velocity = (transform.right * input.x + transform.forward * input.y) * speed;
            var collision = controller.Move((velocity + Vector3.up * verticalSpeed) * dt);
            if ((collision & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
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
