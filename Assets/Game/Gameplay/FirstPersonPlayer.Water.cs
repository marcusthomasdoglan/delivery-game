using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Nobody can swim. Who loses the ground under the feet paddles for a moment and then goes down.
    // The bank, a boat or the shallow water save a player at any time; holding the breath only lasts so long.
    public sealed partial class FirstPersonPlayer
    {
        [Header("Water")]
        [Tooltip("How long a player stays up without ground under the feet.")]
        [SerializeField, Min(0)] private float paddleSeconds = 3;
        [SerializeField, Min(0)] private float paddleSpeed = 1.5f;
        [SerializeField, Min(0)] private float sinkSpeed = .9f;
        [SerializeField, Min(0)] private float sinkingSpeed = .9f;
        [Tooltip("From the moment the head goes under.")]
        [SerializeField, Min(.5f)] private float breathSeconds = 5;
        // How deep the feet are while the chin is still above the water. Less than this can be waded.
        internal const float Afloat = 1.2f;
        private float outOfDepth, heldBreath;
        private bool drowning;

        // Without ground under the feet, with the head still up.
        public bool IsSwimming { get; private set; }
        public bool IsSinking { get; private set; }
        // 0 with a fresh breath, 1 when it is over.
        public float Breathless => Mathf.Clamp01(heldBreath / breathSeconds);
        // How far the eyes of this player are below the water, or less than 0. Known on every copy of the game.
        public float EyesUnder
        {
            get
            {
                if (runs == null || runs.CurrentLayout == null) return -1;
                var eye = playerCamera.transform.position; return eye.y < WaterTop && runs.CurrentLayout.WaterAt(eye, out float top) ? top - eye.y : -1;
            }
        }

        // Before the player moves: whether the river carries, slows or swallows him. Returns false on dry land.
        private bool TickWater(float dt, out float surface)
        {
            surface = 0; var feet = transform.position;
            bool wet = feet.y < WaterTop && runs.CurrentLayout.WaterAt(feet, out surface); float deep = wet ? surface - feet.y : 0;
            bool lost = wet && deep > Afloat - .08f && (!controller.isGrounded || deep > Afloat + .05f);
            outOfDepth = lost ? outOfDepth + dt : Mathf.MoveTowards(outOfDepth, 0, 2 * dt);
            IsSinking = lost && outOfDepth > paddleSeconds; IsSwimming = lost && !IsSinking;
            heldBreath = wet && deep > standingEye ? heldBreath + dt : Mathf.MoveTowards(heldBreath, 0, 4 * dt);
            if (heldBreath >= breathSeconds && !drowning) { drowning = true; DrownRpc(runs.RunNumber); }
            return wet;
        }
        // Wading gets slower the deeper the water is.
        private float WaterPace(bool wet, float surface, float speed) =>
            IsSwimming ? paddleSpeed : IsSinking ? sinkingSpeed : wet ? Mathf.Lerp(speed, Mathf.Min(speed, 1.8f), Mathf.InverseLerp(.25f, Afloat, surface - transform.position.y)) : speed;

        private void DryOff() { outOfDepth = heldBreath = 0; IsSwimming = IsSinking = drowning = false; }

        [Rpc(SendTo.Server)]
        private void DrownRpc(int run, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || !IsAlive || IsSeated || runs == null || runs.CurrentLayout == null || runs.RunNumber != run) return;
            var feet = GetComponent<OwnerNetworkTransform>().GetSpaceRelativePosition(true);
            if (!runs.CurrentLayout.WaterAt(feet, out float top) || top - feet.y < Afloat) return;
            LosePackage(); life.Value = new LifeState { Stage = LifeStage.Dead, Cause = DeathCause.Drowned };
        }
        // Packages float, so the others can still fish it out.
        private void LosePackage()
        {
            var hands = GetComponent<PlayerInteraction>(); var item = hands != null ? hands.HeldPackage : null;
            if (item != null) item.Release(transform.position + Vector3.up * 0.6f, transform.forward, 0, 0, OwnerClientId, false);
        }
    }
}
