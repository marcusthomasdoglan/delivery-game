using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Hanging on a vine, hand over hand: the way over the river without the boat.
    // The owner moves along the line that the map gives for the vine. The others only have to know which vine it is.
    public sealed partial class FirstPersonPlayer
    {
        [Header("Vines")]
        [SerializeField, Min(.2f)] private float climbSpeed = 2;
        [SerializeField, Min(.2f)] private float climbSprint = 3.2f;
        [Tooltip("From the eyes to the vine.")]
        [SerializeField, Min(.5f)] private float vineReach = 1.9f;
        // From the hands down to the feet, from a vine that hangs straight down to the middle of the body, and one pull of an arm.
        public const float HangBelow = 1.82f, HangBeside = .36f, Pull = .62f;

        private readonly NetworkVariable<int> vine = new NetworkVariable<int>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private Vector3 settleFrom;
        private float along, settled, climbed, grabAgain;
        // Has had nothing below the feet since grabbing the vine.
        private bool aloft;

        public Vine Vine => runs != null && runs.CurrentLayout != null && IsAlive && !IsSeated ? runs.CurrentLayout.Vines[vine.Value] : null;
        public bool IsClimbing => Vine != null;
        // Metres from the first end of the vine to the hands. The others find it from where the body is.
        public float VineAt
        {
            get
            {
                if (IsOwner || Vine == null) return along;
                var hands = transform.position + Vector3.up * HangBelow; float at = Vine.Closest(hands, out _);
                return Vine.Closest(hands + transform.forward * (HangBeside * Steep(Vine, at)), out _);
            }
        }
        // 0 for a vine across, 1 for one that hangs down.
        public static float Steep(Vine vine, float at) => Mathf.InverseLerp(.55f, .9f, Mathf.Abs(vine.Way(at).y));
        private Vector3 Hanging(Vine vine, float at) => vine.At(at) - Vector3.up * HangBelow - transform.forward * (HangBeside * Steep(vine, at));

        // The best vine for somebody who reaches up here.
        internal bool VineInReach(out int index, out float at)
        {
            index = -1; at = 0;
            if (runs == null || runs.CurrentLayout == null || IsSeated || IsClimbing || !IsAlive || Time.time < grabAgain) return false;
            var eye = playerCamera.transform; var field = runs.CurrentLayout.Vines; float best = float.MaxValue;
            foreach (int i in field.Around(eye.position))
            {
                var each = field[i]; float t = each.Clamp(each.Closest(eye.position, out _)); var p = each.At(t); float far = Vector3.Distance(p, eye.position);
                if (far > vineReach || p.y < transform.position.y + .9f) continue;
                float cost = far - .6f * Vector3.Dot(eye.forward, (p - eye.position).normalized) - (each.Crossing ? .5f : 0);
                if (cost >= best || Walled(eye.position, p)) continue;
                best = cost; index = i; at = t;
            }
            return index >= 0;
        }
        private bool Walled(Vector3 from, Vector3 to)
        {
            var way = to - from;
            foreach (var hit in Physics.RaycastAll(from, way.normalized, way.magnitude - .1f, clearanceMask, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<NetworkObject>() == null) return true;
            return false;
        }
        internal void GrabVine(int index, float at)
        {
            if (!IsOwner || IsSeated || !IsAlive || runs == null || runs.CurrentLayout == null || runs.CurrentLayout.Vines[index] == null) return;
            if (crouched.Value) { if (!CanStand()) return; crouched.Value = false; }
            vine.Value = index; along = at; settleFrom = transform.position; settled = climbed = verticalSpeed = 0; aloft = false;
        }
        internal void LetGo(float upwards)
        {
            if (vine.Value < 0) return;
            vine.Value = -1; verticalSpeed = upwards; grabAgain = Time.time + .45f;
        }

        // False if the player does not hang on anything.
        private bool TickClimbing()
        {
            var held = Vine; if (held == null) { if (vine.Value >= 0) LetGo(0); return false; }
            controller.enabled = false; DryOff(); sitting = false; exit = null;
            float dt = Mathf.Min(Time.deltaTime, .05f); Look();
            var input = MenuOpen ? Vector2.zero : Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1);
            // Towards wherever the player looks. On a vine that hangs down, forward is up.
            var way = held.Way(along); float steep = Steep(held, along); var level = new Vector3(way.x, 0, way.z).normalized;
            float push = Mathf.Lerp(Vector3.Dot(transform.right * input.x + transform.forward * input.y, level), input.y * Mathf.Sign(way.y), steep);
            push = Mathf.Abs(push) < .25f ? 0 : Mathf.Clamp(push * 1.3f, -1, 1);
            bool fast = !MenuOpen && sprint.IsPressed() && push != 0 && !exhausted; Tire(fast, dt);
            // Every pull starts strong and ends slowly, until the other hand has a grip.
            float beat = Mathf.Repeat(along / Pull, 1), speed = (fast ? climbSprint : climbSpeed) * (.5f + .8f * Mathf.Sin(Mathf.PI * beat));
            var package = GetComponent<PlayerInteraction>()?.HeldPackage; if (package != null) speed /= 1 + package.Definition.Weight * carriedWeightSlowdown;
            float next = held.Clamp(along + push * speed * dt); bool end = push != 0 && Mathf.Abs(next - along) < .0001f;
            if (end && held.Above >= 0 && push * way.y > 0 && runs.CurrentLayout.Vines[held.Above] is Vine above)
            {
                // From the loose end up to the vine it hangs from.
                vine.Value = held.Above; along = above.Clamp(held.AboveAt); settleFrom = transform.position; settled = 0; held = above;
            }
            else
            {
                if (settled >= 1 && Stuck(Hanging(held, next)) && !Stuck(Hanging(held, along))) next = along;
                climbed += Mathf.Abs(next - along); along = next;
            }
            settled = Mathf.MoveTowards(settled, 1, dt / .28f);
            var to = Hanging(held, along); float floor = Floor(to);
            // Low vines: the feet stay on top of the ground.
            if (to.y < floor) to.y = floor;
            transform.position = Vector3.Lerp(settleFrom, to, Mathf.SmoothStep(0, 1, settled)); aloft |= floor < to.y - 1.2f;
            if (!MenuOpen && jump.WasPressedThisFrame()) LetGo(3.2f);
            else if (!MenuOpen && crouch.WasPressedThisFrame()) LetGo(0);
            // Back on solid ground at the other side.
            else if (settled >= 1 && push != 0 && (aloft && floor > to.y - .95f && Floor(to + level * (Mathf.Sign(push) * .5f)) > to.y - .95f || end && floor > to.y - 1.5f)) LetGo(0);
            return true;
        }
        private bool Stuck(Vector3 feet)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * .5f, feet + Vector3.up * 1.3f, .24f, clearanceHits, clearanceMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (!clearanceHits[i].transform.IsChildOf(transform) && clearanceHits[i].GetComponentInParent<NetworkObject>() == null) return true;
            return false;
        }
        // The height of the ground below the feet, or far down.
        private float Floor(Vector3 feet)
        {
            float top = float.NegativeInfinity;
            foreach (var hit in Physics.SphereCastAll(feet + Vector3.up * 1.2f, .2f, Vector3.down, 3.2f, clearanceMask, QueryTriggerInteraction.Ignore))
                if (hit.distance > 0 && hit.point.y > top && !hit.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<NetworkObject>() == null) top = hit.point.y;
            return top;
        }
        // What the swing does to the view, in metres and degrees.
        private float SwingAside => IsClimbing ? Mathf.Sin(Mathf.PI * along / Pull) * settled : 0;
    }
}
