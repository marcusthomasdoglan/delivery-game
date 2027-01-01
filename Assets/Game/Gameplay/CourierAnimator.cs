using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Animates the courier from how far the player really moved, so every copy of the game shows it without extra network traffic.
    [RequireComponent(typeof(Animator))]
    public sealed partial class CourierAnimator : MonoBehaviour
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed"), DirectionId = Animator.StringToHash("Direction");
        [SerializeField] private int carryLayer = 1;
        [SerializeField, Min(0.1f)] private float speedChange = 30, carryChange = 6;
        private Animator animator;
        private FirstPersonPlayer player;
        private PlayerInteraction hands;
        private Vector3 last;
        private float speed, carry;

        public float Speed => speed;
        public float Carry => carry;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            player = GetComponentInParent<FirstPersonPlayer>();
            hands = GetComponentInParent<PlayerInteraction>();
            FindBones();
        }

        private void OnEnable() => last = player != null ? player.transform.position : transform.position;

        private void LateUpdate()
        {
            if (player == null || Time.deltaTime <= 0) return;
            var body = player.transform;
            Vector3 moved = (body.position - last) / Time.deltaTime;
            last = body.position;
            moved.y = 0;
            float target = moved.magnitude;
            // Teleports are not running, and a passenger rides without walking.
            if (target > 15 || player.IsSeated || player.IsClimbing) target = 0;
            speed = Mathf.MoveTowards(speed, target, speedChange * Time.deltaTime);
            animator.SetFloat(SpeedId, speed);
            if (target > 0.2f) animator.SetFloat(DirectionId, (Vector3.Dot(moved, body.forward) < -0.1f * target ? -1 : 1) / (transform.localScale.x / ownPlace.y)); // Longer legs take slower steps.
            carry = Mathf.MoveTowards(carry, player.IsSpawned && hands != null && hands.IsHoldingPackage && !player.IsClimbing ? 1 : 0, carryChange * Time.deltaTime);
            animator.SetLayerWeight(carryLayer, carry);
            Unstretch(); StepBack();
            Seated();
            Climbing();
            HoldThings();
        }
    }
}
