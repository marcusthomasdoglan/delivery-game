using DeliveryGame.Shared;
using DeliveryGame.World;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(RunSession))]
    public sealed class HedgegrinAmbush : NetworkBehaviour
    {
        public RainforestMapGenerator World;
        public GameObject Monster, Bush, Stump;
        [Min(.5f)] public float TriggerRadius = 4;
        [Min(.1f)] public float Speed = 5;
        private const float Leap = .72f;
        internal struct State : INetworkSerializeByMemcpy
        {
            public int Run;
            public double Start;
            public Vector3 Position;
            public float Yaw;
        }
        private readonly NetworkVariable<State> snapshot = new();
        private RunSession runs;
        private Terrain terrain;
        private Transform root, body, cover;
        private NetworkObject target;
        private Vector3 home;
        private float stride;
        private Light fill;
        // Where it hides or runs right now.
        internal Vector3? Lair => root ? root.position : (Vector3?)null;
        private readonly RaycastHit[] hits = new RaycastHit[12];

        public override void OnNetworkSpawn()
        {
            runs = GetComponent<RunSession>();
            runs.LayoutReady += Place;
            if (runs.CurrentLayout != null) Place(runs.CurrentLayout);
        }

        public override void OnNetworkDespawn()
        {
            runs.LayoutReady -= Place;
            if (root) Destroy(root.gameObject);
            target = null;
            base.OnNetworkDespawn();
        }

        private void Place(MapLayout layout)
        {
            var data = World.LayoutData;
            terrain = data.Terrain;
            var trail = data.Tracks[0];
            var points = trail.Points;
            int i = 1;
            while (i < points.Count - 1 && Vector3.Distance(points[i], data.StartCenter) < data.StartRadius + 12) i++;
            var forward = Vector3.ProjectOnPlane(points[i] - points[i-1], Vector3.up).normalized;
            home = Ground(points[i] + Vector3.Cross(Vector3.up, forward) * trail.Width * .48f);
            root = new GameObject("Hedgegrin").transform;
            root.SetParent(terrain.transform.parent, false);
            root.SetPositionAndRotation(home, Quaternion.LookRotation(-forward));
            body = Instantiate(Monster, root).transform;
            // Soft fill under the canopy. Keep the dormant bush unlit.
            fill = new GameObject("Canopy fill").AddComponent<Light>();
            fill.transform.SetParent(body, false);
            fill.transform.localPosition = new Vector3(.28f, 1.65f, 1.35f);
            fill.type = LightType.Point;
            fill.color = new Color(.86f, .93f, 1);
            fill.range = 2.6f;
            fill.intensity = 4.5f;
            cover = new GameObject("Disguise").transform;
            cover.SetParent(root, false);
            Plant(Stump, .16f, -.04f);
            Plant(Bush, 1.02f, .07f);
            target = null;
            stride = 0;
            if (IsServer) snapshot.Value = default;
            Pose(-1, 0);
        }

        private void Plant(GameObject prefab, float height, float bottom)
        {
            var plant = Instantiate(prefab, cover).transform;
            foreach (var col in plant.GetComponentsInChildren<Collider>()) col.enabled = false;
            var parts = plant.GetComponentsInChildren<Renderer>();
            var bounds = parts[0].bounds;
            foreach (var part in parts) bounds.Encapsulate(part.bounds);
            float scale = height / bounds.size.y;
            plant.localScale *= scale;
            plant.position += Vector3.up * (bottom - (bounds.min.y - home.y) * scale);
        }

        private Vector3 Ground(Vector3 p)
        {
            p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
            return p;
        }

        private void Update()
        {
            if (!IsSpawned || !root || runs.CurrentLayout == null || NetworkManager.ShutdownInProgress) return;
            double now = NetworkManager.ServerTime.Time;
            if (IsServer) Simulate(now);
            var state = snapshot.Value;
            if (state.Run != runs.RunNumber)
            {
                root.position = home;
                Pose(-1, 0);
                return;
            }
            float age = (float)(now - state.Start);
            float blend = IsServer ? 1 : 1 - Mathf.Exp(-22 * Time.deltaTime);
            var previous = root.position;
            root.position = Vector3.Lerp(previous, state.Position, blend);
            root.rotation = Quaternion.Euler(0, state.Yaw, 0);
            Pose(Mathf.Max(0, age), Vector3.Distance(root.position, previous));
        }

        private void Simulate(double now)
        {
            var state = snapshot.Value;
            if (!CanChase(target))
            {
                target = null;
                float best = TriggerRadius;
                foreach (var client in NetworkManager.ConnectedClientsList)
                {
                    var obj = client.PlayerObject;
                    if (!CanChase(obj)) continue;
                    float distance = Vector3.Distance(home, obj.transform.position);
                    if (distance > best) continue;
                    target = obj;
                    best = distance;
                }
                if (!target) { if (state.Run != 0) snapshot.Value = default; return; }
                state = new State { Run = runs.RunNumber, Start = now, Position = home };
            }
            var delta = Vector3.ProjectOnPlane(target.transform.position - state.Position, Vector3.up);
            if (delta.sqrMagnitude > .01f) state.Yaw = Quaternion.LookRotation(delta).eulerAngles.y;
            if (now - state.Start >= Leap && delta.magnitude > 1.05f)
            {
                float step = Mathf.Min(Speed * Time.deltaTime, delta.magnitude - 1.05f);
                var dir = delta.normalized;
                // Slide around solid scenery, ignoring the player and ground.
                if (Blocked(state.Position, dir, step, out var normal))
                {
                    var side = Vector3.Cross(Vector3.up, normal).normalized;
                    if (Vector3.Dot(side, dir) < 0) side = -side;
                    dir = Blocked(state.Position, side, step, out _) ? Vector3.zero : side;
                }
                state.Position = Ground(state.Position + dir * step);
            }
            snapshot.Value = state;
        }

        // Nobody who is in the boat, held by the bamboo stalker or already caught.
        private static bool CanChase(NetworkObject obj) => obj && obj.IsSpawned &&
            obj.TryGetComponent(out FirstPersonPlayer player) && player.IsAlive && !player.IsSeated;

        private bool Blocked(Vector3 origin, Vector3 dir, float step, out Vector3 normal)
        {
            int count = Physics.SphereCastNonAlloc(origin + Vector3.up * .66f, .29f, dir, hits,
                step + .05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider is TerrainCollider or CharacterController || hit.normal.y > .65f) continue;
                normal = hit.normal;
                return true;
            }
            normal = default;
            return false;
        }

        private void Pose(float age, float distance)
        {
            // Leave the crown just above the soil inside the ordinary forest shrub.
            cover.gameObject.SetActive(age < .09f);
            fill.enabled = age >= .09f;
            if (age < 0)
            {
                body.SetLocalPositionAndRotation(Vector3.down * 1.69f, Quaternion.identity);
                return;
            }
            float t = Mathf.Clamp01(age / Leap);
            float rise = 1 - Mathf.Pow(1 - Mathf.Min(1, t * 3), 2);
            float jump = -1.69f * (1 - rise) + 3.2f * t * (1 - t);
            stride += distance * 4;
            float moving = Mathf.Clamp01(distance / Mathf.Max(.001f, Time.deltaTime * Speed));
            body.localPosition = Vector3.up * (jump + moving * .105f * Mathf.Abs(Mathf.Sin(stride)));
            body.localRotation = Quaternion.Euler(9 * moving - 12 * Mathf.Sin(t * Mathf.PI), 0, 6 * moving * Mathf.Sin(stride));
        }
    }
}
