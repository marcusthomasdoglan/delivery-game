using Unity.Netcode;
using UnityEngine;
namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(CargoHolder))]
    public sealed class TestCargoMotion : NetworkBehaviour
    {
        [SerializeField] private float pathLength = 6;
        [SerializeField] private float period = 10;
        [SerializeField] private float turnDegrees = 35;
        [SerializeField, Min(1)] private float interpolationRate = 18;
        private readonly NetworkVariable<DeliveryItem.Motion> motion = new NetworkVariable<DeliveryItem.Motion>();
        private Vector3 origin;
        private Quaternion facing;
        private void Awake()
        {
            origin = transform.position; facing = transform.rotation;
            // This fixture supplies its own interpolation; CargoHolder never controls truck motion.
            var body = GetComponent<Rigidbody>();
            if (body != null) body.interpolation = RigidbodyInterpolation.None;
        }
        public override void OnNetworkSpawn()
        {
            if (IsServer) Publish();
            else transform.SetPositionAndRotation(motion.Value.Position, motion.Value.Rotation);
        }
        private void Publish() => motion.Value = new DeliveryItem.Motion { Position = transform.position, Rotation = transform.rotation };
        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            float phase = (float)NetworkManager.ServerTime.Time * Mathf.PI * 2 / Mathf.Max(1, period);
            transform.SetPositionAndRotation(origin + Vector3.right * (Mathf.Sin(phase) * pathLength * 0.5f),
                facing * Quaternion.Euler(0, Mathf.Sin(phase) * turnDegrees, 0));
            Publish();
        }
        private void Update()
        {
            if (!IsSpawned || IsServer) return;
            float blend = 1 - Mathf.Exp(-interpolationRate * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, motion.Value.Position, blend),
                Quaternion.Slerp(transform.rotation, motion.Value.Rotation, blend));
        }
    }
}
