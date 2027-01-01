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
        [SerializeField] private string[] names = { "Oil lantern", "Old flashlight", "Work flashlight", "Expedition flashlight" };
        [Tooltip("Paid from the crew's shared money, at the boat.")]
        [SerializeField] private int[] prices = { 0, 40, 80, 160 };
        [SerializeField, Min(0)] private float shopReach = 5;
        [Header("Where it is held")]
        [Tooltip("In the player's own view, from the camera.")]
        [SerializeField] private Vector3 ownFlashlight = new Vector3(.2f, -.17f, .36f);
        [SerializeField] private Vector3 ownLantern = new Vector3(-.3f, -.02f, .6f);
        [Tooltip("Added while carrying a package, so that it does not block the beam.")]
        [SerializeField] private Vector3 whileCarrying = new Vector3(.08f, .16f, .16f);
        [Tooltip("As others see it, from the player's feet.")]
        [SerializeField] private Vector3 otherFlashlight = new Vector3(.45f, .93f, .43f);
        [SerializeField] private Vector3 otherLantern = new Vector3(-.63f, .96f, .53f);
        [Tooltip("On the belt, while both hands are on a vine: in the own view and for the others.")]
        [SerializeField] private Vector3 ownBelt = new Vector3(-.34f, -.5f, .5f), otherBelt = new Vector3(-.36f, .62f, .2f);
        [Tooltip("Where the hand takes hold of it, from its own middle.")]
        [SerializeField] private Vector3 flashlightGrip = new Vector3(0, -.02f, -.03f), lanternGrip = new Vector3(0, .02f, 0);

        private readonly NetworkVariable<bool> lit = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<sbyte> aim = new NetworkVariable<sbyte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<byte> level = new NetworkVariable<byte>();

        private const float FullBeam = 7;
        private static readonly RaycastHit[] ahead = new RaycastHit[16];
        private FirstPersonPlayer player;
        private PlayerInteraction hands;
        private InputAction toggle, buy;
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
            buy = new InputAction("BuyLight", InputActionType.Button, "<Keyboard>/b");
            buy.Enable();
        }

        // Host only. For upgrades: 0 is the lantern everyone starts with.
        public void SetLevel(int value)
        {
            if (IsSpawned && IsServer) level.Value = (byte)Mathf.Clamp(value, 0, Mathf.Max(0, levels.Length - 1));
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            Offer = "";
            if (player.MenuOpen || !player.IsReadyForInteraction) return;
            if (toggle.WasPressedThisFrame()) lit.Value = !lit.Value;
            if (!CanShop(transform.position, out var wallet)) return;
            int price = prices[level.Value + 1];
            Offer = wallet.Money >= price ? $"B: buy {names[level.Value + 1]} for ${price}" : $"{names[level.Value + 1]}: ${price}  (crew has ${wallet.Money})";
            if (buy.WasPressedThisFrame()) BuyRpc(level.Value + 1);
        }

        // What the boat has to sell this player right now, or nothing.
        public string Offer { get; private set; } = "";
        private bool CanShop(Vector3 from, out CrewWallet wallet)
        {
            wallet = null;
            int next = level.Value + 1;
            if (next >= levels.Length || next >= prices.Length || next >= names.Length) return false;
            var boat = RiverBoat.Find(NetworkManager);
            if (boat == null || !(player.IsSeated || Vector3.Distance(from, boat.transform.position) <= shopReach)) return false;
            wallet = CrewWallet.Find(NetworkManager);
            return wallet != null;
        }
        [Rpc(SendTo.Server)]
        private void BuyRpc(int next, RpcParams rpc = default)
        {
            // Naming the level keeps a double press from buying two.
            if (rpc.Receive.SenderClientId != OwnerClientId || next != level.Value + 1 ||
                !CanShop(GetComponent<OwnerNetworkTransform>().GetSpaceRelativePosition(true), out var wallet)) return;
            if (!wallet.Spend(prices[next])) { hands.Tell("hud.feedback.no_money", "Not enough money yet"); return; }
            SetLevel(next);
            hands.Tell("hud.feedback.light_bought", names[next] + " bought");
        }

        // After the player and any boat seat have moved.
        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var prefab = lit.Value && player.Life != FirstPersonPlayer.LifeStage.Dead && levels.Length > 0 ? levels[Mathf.Min(level.Value, levels.Length - 1)] : null;
            if (prefab != shownPrefab) Show(prefab);
            if (shown == null) return;

            bool torch = IsTorch;
            if (IsOwner)
            {
                float angle = Mathf.DeltaAngle(0, player.PlayerCamera.transform.localEulerAngles.x);
                if (Mathf.Abs(angle - aim.Value) >= 2) aim.Value = (sbyte)Mathf.RoundToInt(Mathf.Clamp(angle, -90, 90));
            }
            else pitch = Mathf.Lerp(pitch, aim.Value, 1 - Mathf.Exp(-12 * Time.deltaTime));
            var pose = Held(torch);
            // Whoever rows hangs the lantern on the bow, where it lights the way.
            var lamp = !torch && player.IsRowing ? player.Boat.Oars.Lamp : null;
            if (lamp != null) pose = new Pose(lamp.position, Quaternion.Euler(Sway(1.1f), lamp.eulerAngles.y, Sway(.8f)));
            shown.transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (bulb != null) bulb.intensity = strength * (torch ? Battery() * Ease() : Flame());
        }
        private bool IsTorch => bulb != null && bulb.type == LightType.Spot;
        private Pose Held(bool torch)
        {
            var eye = player.PlayerCamera.transform; var lift = torch && hands != null && hands.IsHoldingPackage ? whileCarrying : Vector3.zero;
            // A lantern hangs: it follows the view but stays upright.
            if (IsOwner) return new Pose(player.IsClimbing && !torch ? transform.TransformPoint(eye.localPosition + ownBelt) : eye.TransformPoint((torch ? ownFlashlight : ownLantern) + lift),
                torch ? eye.rotation : Quaternion.Euler(Sway(1.1f), transform.eulerAngles.y, Sway(.8f)));
            var hand = player.IsClimbing ? otherBelt : (torch ? otherFlashlight : otherLantern) + lift;
            hand.y -= player.StandingEye - eye.localPosition.y; // Lower when crouched or seated.
            return new Pose(transform.TransformPoint(hand), Quaternion.Euler(torch ? pitch : Sway(1.1f), transform.eulerAngles.y, torch ? 0 : Sway(.8f)));
        }
        // Where the hand goes that carries the light: the right one for a flashlight, the left one for the lantern. False if it is out of hand.
        internal bool Grip(out Vector3 at, out bool right)
        {
            at = default; right = IsTorch;
            if (shown == null || player.IsClimbing || player.IsRowing) return false;
            var pose = Held(right); at = pose.position + pose.rotation * (right ? flashlightGrip : lanternGrip); return true;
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
                var to = other.transform.position + Vector3.up * other.Chest - from.position;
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
            toggle?.Dispose(); buy?.Dispose(); toggle = buy = null; Offer = "";
            Show(null);
            base.OnNetworkDespawn();
        }
    }
}
