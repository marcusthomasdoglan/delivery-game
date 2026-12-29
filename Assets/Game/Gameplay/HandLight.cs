using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay
{
    // The one light a player carries: first an oil lantern, then better and better flashlights.
    // Taking it out switches it on; putting it away switches it off. The owner decides that, the host decides the level.
    // How strong each one is lives on the Light inside its prefab.
    [RequireComponent(typeof(FirstPersonPlayer))]
    public sealed class HandLight : NetworkBehaviour
    {
        [Tooltip("Worst to best. Every player starts with the first. One with a spot light is held like a flashlight, any other hangs like a lantern.")]
        [SerializeField] private GameObject[] levels = new GameObject[0];
        [Header("Where it is held")]
        [Tooltip("In the player's own view, from the camera.")]
        [SerializeField] private Vector3 ownFlashlight = new Vector3(.2f, -.17f, .36f);
        [SerializeField] private Vector3 ownLantern = new Vector3(-.3f, -.02f, .6f);
        [Tooltip("Added while carrying a package, so that it does not block the beam.")]
        [SerializeField] private Vector3 whileCarrying = new Vector3(.08f, .16f, .16f);
        [Tooltip("As others see it, from the player's feet.")]
        [SerializeField] private Vector3 otherFlashlight = new Vector3(.36f, .74f, .34f);
        [SerializeField] private Vector3 otherLantern = new Vector3(-.5f, .76f, .42f);

        private readonly NetworkVariable<bool> lit = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<sbyte> aim = new NetworkVariable<sbyte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<byte> level = new NetworkVariable<byte>();

        private const float FullBeam = 7;
        private static readonly RaycastHit[] ahead = new RaycastHit[16];
        private FirstPersonPlayer player;
        private PlayerInteraction hands;
        private InputAction toggle;
        private GameObject shown, shownPrefab;
        private Light bulb;
        private float strength, pitch, seed, ease;

        public bool IsLit => lit.Value;
        public int Level => level.Value;
        public int LevelCount => levels.Length;
        public Light Bulb => bulb;

        private void Awake() { player = GetComponent<FirstPersonPlayer>(); hands = GetComponent<PlayerInteraction>(); }

        public override void OnNetworkSpawn()
        {
            seed = OwnerClientId * 37.7f;
            if (!IsOwner) return;
            toggle = new InputAction("Light", InputActionType.Button, "<Keyboard>/q");
            toggle.Enable();
        }

        // Host only. For upgrades: 0 is the lantern everyone starts with.
        public void SetLevel(int value)
        {
            if (IsSpawned && IsServer) level.Value = (byte)Mathf.Clamp(value, 0, Mathf.Max(0, levels.Length - 1));
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner || player.MenuOpen || !player.IsReadyForInteraction) return;
            if (toggle.WasPressedThisFrame()) lit.Value = !lit.Value;
        }

        // After the player and any boat seat have moved.
        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var prefab = lit.Value && levels.Length > 0 ? levels[Mathf.Min(level.Value, levels.Length - 1)] : null;
            if (prefab != shownPrefab) Show(prefab);
            if (shown == null) return;

            bool torch = bulb != null && bulb.type == LightType.Spot;
            var eye = player.PlayerCamera.transform;
            var lift = torch && hands != null && hands.IsHoldingPackage ? whileCarrying : Vector3.zero;
            if (IsOwner)
            {
                float angle = Mathf.DeltaAngle(0, eye.localEulerAngles.x);
                if (Mathf.Abs(angle - aim.Value) >= 2) aim.Value = (sbyte)Mathf.RoundToInt(Mathf.Clamp(angle, -90, 90));
                // A lantern hangs: it follows the view but stays upright.
                shown.transform.SetPositionAndRotation(eye.TransformPoint((torch ? ownFlashlight : ownLantern) + lift),
                    torch ? eye.rotation : Quaternion.Euler(Sway(1.1f), transform.eulerAngles.y, Sway(.8f)));
            }
            else
            {
                pitch = Mathf.Lerp(pitch, aim.Value, 1 - Mathf.Exp(-12 * Time.deltaTime));
                var hand = (torch ? otherFlashlight : otherLantern) + lift;
                hand.y -= player.StandingEye - eye.localPosition.y; // Lower when crouched or seated.
                shown.transform.SetPositionAndRotation(transform.TransformPoint(hand),
                    Quaternion.Euler(torch ? pitch : Sway(1.1f), transform.eulerAngles.y, torch ? 0 : Sway(.8f)));
            }
            if (bulb != null) bulb.intensity = strength * (torch ? Battery() * Ease() : Flame());
        }
        private float Sway(float speed) => Mathf.Sin((Time.time + seed) * speed) * 2.5f;
        private float Flame() => Mathf.Lerp(.82f, 1.08f, Mathf.PerlinNoise(Time.time * 3.1f, seed));
        // Only the first flashlight has a loose contact: a short dip every now and then.
        private float Battery()
        {
            if (level.Value > 1) return 1;
            float weak = Mathf.InverseLerp(.74f, .82f, Mathf.PerlinNoise(Time.time * .55f, seed + 9));
            return 1 - weak * Mathf.Lerp(.25f, .8f, Mathf.PerlinNoise(Time.time * 17, seed));
        }

        // Turns the beam down on things right in front of it, as eyes would. Otherwise every nearby wall is a white blot.
        private float Ease()
        {
            var from = bulb.transform; float distance = FullBeam;
            var held = hands != null ? hands.HeldPackage : null;
            int count = Physics.SphereCastNonAlloc(from.position, .4f, from.forward, ahead, FullBeam, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!ahead[i].transform.IsChildOf(transform) && (held == null || !ahead[i].transform.IsChildOf(held.transform)))
                    distance = Mathf.Min(distance, ahead[i].distance);
            // Other players have no collider on this machine.
            foreach (var other in FirstPersonPlayer.Active)
            {
                if (other == player || other == null || other.NetworkManager != NetworkManager) continue;
                var to = other.transform.position + Vector3.up * .7f - from.position;
                float along = Vector3.Dot(to, from.forward);
                if (along > 0 && (to - from.forward * along).magnitude < .5f + along * .2f) distance = Mathf.Min(distance, Mathf.Max(0, along - .4f));
            }
            float wanted = Mathf.Clamp(Mathf.Pow(distance / FullBeam, 1.6f), .04f, 1);
            return ease = Mathf.Lerp(ease, wanted, 1 - Mathf.Exp(-9 * Time.deltaTime));
        }

        private void Show(GameObject prefab)
        {
            if (shown != null) Destroy(shown);
            shownPrefab = prefab; shown = null; bulb = null;
            if (prefab == null) return;
            shown = Instantiate(prefab, transform);
            bulb = shown.GetComponentInChildren<Light>();
            if (bulb != null) strength = bulb.intensity;
            // Its own body would otherwise block the light inside it.
            foreach (var part in shown.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = ShadowCastingMode.Off;
            pitch = aim.Value; ease = 1;
        }

        public override void OnNetworkDespawn()
        {
            toggle?.Dispose(); toggle = null;
            Show(null);
            base.OnNetworkDespawn();
        }
    }
}
