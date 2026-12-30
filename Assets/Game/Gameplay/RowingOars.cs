using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Rows the two oars of a boat. Every copy of the game works it out from what the driver steers, so it costs no network traffic.
    // An oar turns around its rope: +X of its transform points to the blade.
    [DefaultExecutionOrder(-5)] // After players took their seats, before the rower's hands follow the handles.
    public sealed class RowingOars : MonoBehaviour
    {
        [SerializeField] private RiverBoat boat = null;
        [SerializeField] private Transform right = null, left = null;
        [SerializeField] private ParticleSystem splash = null;
        [Tooltip("Where the lantern of whoever rows hangs, so both hands are free.")]
        [SerializeField] private Transform lamp = null;
        [Header("One stroke")]
        [SerializeField, Min(0.1f)] private float strokeSeconds = 1.35f;
        [Tooltip("Degrees the blade trails behind the rope halfway through a stroke, and how far it swings to either side.")]
        [SerializeField] private float trail = 20, swing = 15;
        [Tooltip("Degrees below level while pulling, and while swinging back above the water.")]
        [SerializeField] private float pullDip = 27, liftDip = 14;
        [Header("Put away")]
        [SerializeField] private float restTrail = 68, restDip = 9;
        [Header("Oar")]
        [SerializeField] private float grip = 0.56f, bladeMiddle = 1.7f, bladeEnd = 2.08f;

        private readonly Oar rightOar = new Oar(1), leftOar = new Oar(-1);
        private float phase;
        private sealed class Oar
        {
            public readonly int Side;
            public float Effort, Trail, Dip, Roll;
            public bool Wet;
            public Oar(int side) { Side = side; }
        }

        public Transform Lamp => lamp;
        // How often a blade went into the water, for tests.
        public int Strokes { get; private set; }
        // From 0, both blades lifted, to 1, pulling.
        public float Pull { get; private set; }
        public Vector3 Grip(bool rightHand) => (rightHand ? right : left).TransformPoint(Vector3.left * grip);
        public Vector3 Blade(bool rightSide) => (rightSide ? right : left).TransformPoint(Vector3.right * bladeMiddle);
        public Vector3 HandleAxis(bool rightHand) => (rightHand ? right : left).right;

        private void OnEnable()
        {
            foreach (var oar in new[] { rightOar, leftOar }) { oar.Trail = restTrail; oar.Dip = restDip; oar.Roll = 90; }
            Apply(right, rightOar); Apply(left, leftOar);
        }

        private void LateUpdate()
        {
            if (boat == null || !boat.IsSpawned) return;
            var driver = boat.Occupant(0);
            Row(driver != null, driver != null ? driver.Steering : Vector2.zero, Mathf.Min(Time.deltaTime, 0.1f));
        }

        // Also used by editor pictures.
        public void Row(bool manned, Vector2 steer, float dt)
        {
            // Turning pulls harder on the outer oar; turning on the spot backs the inner one.
            float ahead = Mathf.Abs(steer.y) > 0.01f ? Mathf.Sign(steer.y) : 0, turn = Mathf.Abs(steer.x) > 0.01f ? Mathf.Sign(steer.x) : 0;
            float outer = Mathf.Clamp(ahead + Mathf.Abs(turn), -1, 1), inner = Mathf.Clamp(ahead - Mathf.Abs(turn), -1, 1);
            float forRight = turn > 0 ? inner : turn < 0 ? outer : ahead, forLeft = turn > 0 ? outer : turn < 0 ? inner : ahead;
            if (!manned) forRight = forLeft = 0;
            bool rowing = forRight != 0 || forLeft != 0;
            // Start with the blades forward, going in. When stopping, finish the swing back and wait there.
            float next = phase + dt * 2 * Mathf.PI / strokeSeconds;
            if (rowing) phase = next % (2 * Mathf.PI);
            else if (phase > 0) phase = next >= 2 * Mathf.PI ? 0 : next;
            Pull = 0;
            Turn(right, rightOar, forRight, manned, dt); Turn(left, leftOar, forLeft, manned, dt);
        }

        private void Turn(Transform oar, Oar state, float wanted, bool manned, float dt)
        {
            state.Effort = Mathf.MoveTowards(state.Effort, wanted, 3.5f * dt);
            float effort = Mathf.Abs(state.Effort);
            // First half of the circle pulls through the water, second half swings back through the air.
            float water = Mathf.SmoothStep(0, 1, Mathf.Sin(phase) * 2.4f) * Mathf.SmoothStep(0, 1, effort * 2);
            float aimTrail = manned ? trail - swing * state.Effort * Mathf.Cos(phase) : restTrail;
            float aimDip = manned ? Mathf.Lerp(liftDip, pullDip, water) : restDip;
            float aimRoll = manned ? 90 * (1 - water) : 90;
            // Taking the oars out or putting them away is slower than rowing.
            float quick = manned ? 400 : 90;
            state.Trail = Mathf.MoveTowards(state.Trail, aimTrail, Mathf.Max(quick * 0.25f, Mathf.Abs(state.Trail - aimTrail) * 6) * dt);
            state.Dip = Mathf.MoveTowards(state.Dip, Mathf.Min(aimDip, OverGround(oar, state)), quick * 0.6f * dt);
            state.Roll = Mathf.MoveTowards(state.Roll, aimRoll, 700 * dt);
            Apply(oar, state);
            Pull = Mathf.Max(Pull, water);
            bool wet = water > 0.55f;
            if (wet != state.Wet)
            {
                state.Wet = wet;
                if (wet) Strokes++;
                if (splash != null && boat != null && boat.IsSpawned)
                {
                    var at = Blade(state.Side > 0); at.y = boat.WaterLevel + 0.03f;
                    splash.Emit(new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true }, wet ? 9 : 5);
                }
            }
        }

        private static void Apply(Transform oar, Oar state)
        {
            // The left oar is the right one turned around the boat's middle.
            float yaw = state.Side > 0 ? state.Trail : 180 - state.Trail;
            oar.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, -state.Dip) * Quaternion.Euler(state.Side * -state.Roll, 0, 0);
        }

        // The steepest angle that keeps the blade out of the bank. Hardly above level, or the handle would sink out of the rower's reach.
        private float OverGround(Transform oar, Oar state)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return 90;
            var outward = oar.right; outward.y = 0; outward.Normalize();
            float steepest = 90;
            foreach (float reach in new[] { bladeMiddle, bladeEnd })
            {
                float ground = terrain.SampleHeight(oar.position + outward * reach * 0.93f) + terrain.transform.position.y + 0.12f;
                steepest = Mathf.Min(steepest, Mathf.Asin(Mathf.Clamp((oar.position.y - ground) / reach, -0.1f, 1)) * Mathf.Rad2Deg);
            }
            return steepest;
        }
    }
}
