using System;
using System.Collections.Generic;
using System.Text;
using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class RunSession : NetworkBehaviour
    {
        [SerializeField] private MonoBehaviour mapGenerator;
        [SerializeField] private bool forceSeed = false;
        [SerializeField] private int fixedSeed = 1;
        [Tooltip("When filled, New Run picks from these checked maps instead of any random seed.")]
        [SerializeField] private int[] seedPool = new int[0];
        [SerializeField] private bool logLayouts = true;
        [SerializeField, Min(0)] private float readyTimeout = 60;
        [SerializeField, Range(1, 2.8f)] private float spawnSpacing = 2;

        // One server-written snapshot so the number and seed always arrive together.
        private readonly NetworkVariable<Vector2Int> run = new NetworkVariable<Vector2Int>();
        private readonly HashSet<ulong> ready = new HashSet<ulong>();
        private IMapGenerator generator;
        private Action<MapLayout> pending;
        private double deadline;
        private bool released, reported;
        public int RunNumber => run.Value.x;
        public MapLayout CurrentLayout { get; private set; }
        public event Action<MapLayout> LayoutReady;
        public event Action RunStarting;
        // Host only: everyone is placed and the run is under way.
        public event Action PlayersReleased;
        public MonoBehaviour Map => mapGenerator;

        public override void OnNetworkSpawn()
        {
            run.OnValueChanged += Changed;
            if (IsHost)
            {
                NetworkManager.OnClientDisconnectCallback += Disconnected;
                run.Value = default;
                StartNewRun();
            }
            else if (RunNumber != 0) Changed(default, run.Value);
        }

        public void StartNewRun()
        {
            if (!IsSpawned || !IsHost || NetworkManager.ShutdownInProgress || !ResolveGenerator()) return;
            int seed = forceSeed ? fixedSeed : PickSeed();
            run.Value = new Vector2Int(RunNumber + 1, seed);
        }

        private int PickSeed()
        {
            if (seedPool.Length == 0) return Guid.NewGuid().GetHashCode();
            int index = UnityEngine.Random.Range(0, seedPool.Length);
            // Never the same map twice in a row.
            if (seedPool.Length > 1 && seedPool[index] == run.Value.y) index = (index + 1) % seedPool.Length;
            return seedPool[index];
        }

        private bool ResolveGenerator()
        {
            if (mapGenerator == null)
            {
                // Scene order, then hierarchy and component order, independent of instance IDs.
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (var root in scene.GetRootGameObjects())
                    foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (!(component is IMapGenerator)) continue;
                        if (mapGenerator != null)
                        {
                            Debug.LogWarning($"Several IMapGenerators found. Using {mapGenerator.name}.", this);
                            return true;
                        }
                        mapGenerator = component;
                    }
                }
            }
            if (mapGenerator is IMapGenerator) return true;
            Debug.LogError("RunSession needs a MonoBehaviour implementing IMapGenerator. Run stopped.", this);
            return false;
        }

        private void Changed(Vector2Int previous, Vector2Int next)
        {
            CurrentLayout = null;
            RunStarting?.Invoke();
            ready.Clear();
            released = reported = false;
            deadline = Time.realtimeSinceStartupAsDouble + readyTimeout;
            if (next.x != 0 && pending == null && ResolveGenerator()) Generate(next);
        }

        private void Generate(Vector2Int request)
        {
            // MapReady has no run ID. Serialize calls, even for repeated fixed seeds.
            generator = (IMapGenerator)mapGenerator;
            void Complete(MapLayout layout)
            {
                if (pending != Complete) return;
                if (!IsSpawned) return;
                if (request != run.Value)
                {
                    CancelSubscription();
                    if (RunNumber != 0 && ResolveGenerator()) Generate(run.Value);
                    return;
                }
                CancelSubscription();
                if (layout == null || layout.Seed != request.y)
                {
                    Debug.LogWarning($"Run {request.x} expected seed {request.y}, received {layout?.Seed}.", this);
                    return;
                }
                // Every peer (including late joiners) has the same run number, seed and point order.
                // Keep addresses independent of terrain generation and package selection.
                var addresses = new HashSet<int>();
                var random = new System.Random(unchecked(request.y ^ (request.x * 73856093)));
                foreach (var point in layout.DeliveryPoints)
                {
                    int code;
                    do code = random.Next(1000, 10000); while (!addresses.Add(code));
                    point.Address = code.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                CurrentLayout = layout;
                if (logLayouts)
                {
                    var line = new StringBuilder($"Run {request.x} seed {request.y}");
                    foreach (var point in layout.DeliveryPoints)
                        line.Append($" | {point.Id} {point.DropOff.position.ToString("F3")}");
                    Debug.Log(line.ToString(), this);
                }
                LayoutReady?.Invoke(layout);
            }
            pending = Complete;
            generator.MapReady += pending;
            generator.Generate(request.y);
        }

        private void CancelSubscription()
        {
            if (pending != null) generator.MapReady -= pending;
            pending = null;
            generator = null;
        }

        private void Update()
        {
            if (!IsSpawned || CurrentLayout == null || NetworkManager.ShutdownInProgress) return;
            if (!reported && NetworkManager.LocalClient?.PlayerObject != null)
            {
                reported = true;
                ReadyRpc(RunNumber);
            }
            if (!IsHost || released) return;
            var clients = NetworkManager.ConnectedClients;
            if (Time.realtimeSinceStartupAsDouble < deadline)
            {
                foreach (var id in clients.Keys)
                    if (!ready.Contains(id)) return;
            }

            // After timeout, slow clients stay frozen and are placed by their own ready RPC.
            released = true;
            var order = new List<ulong>(ready); order.Sort(); // The host gets the wheel.
            foreach (var id in order)
                if (clients.TryGetValue(id, out var client) && client.PlayerObject != null)
                    Place(client.PlayerObject);
            PlayersReleased?.Invoke();
        }

        private void Place(NetworkObject obj)
        {
            var player = obj.GetComponent<FirstPersonPlayer>();
            // Maps entered by river start aboard. Late players join their friends, wherever the boat is by then.
            var boat = CurrentLayout.ArrivesByRiver ? RiverBoat.Find(NetworkManager) : null;
            if (boat != null && boat.TryBoard(player))
            {
                var seat = boat.SeatPose(player.Seat.Index);
                player.Place(RunNumber, seat.position, seat.rotation);
                return;
            }
            int slot = player.Slot.Value;
            var offset = new Vector3(slot % 2 - 0.5f, 0, slot / 2 - 0.5f) * spawnSpacing;
            var spawn = CurrentLayout.PlayerSpawn;
            player.Place(RunNumber, OnGround(spawn.position + spawn.rotation * offset), spawn.rotation);
        }

        // Generated ground is not flat, so each slot gets its own height.
        private static Vector3 OnGround(Vector3 position)
        {
            Physics.SyncTransforms();
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(position + Vector3.up * 1.5f, Vector3.down, 6, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<NetworkObject>() == null) best = Mathf.Max(best, hit.point.y);
            if (!float.IsNegativeInfinity(best)) position.y = best + 0.05f;
            return position;
        }

        [Rpc(SendTo.Server)]
        private void ReadyRpc(int number, RpcParams rpc = default)
        {
            ulong id = rpc.Receive.SenderClientId;
            if (number != RunNumber || number == 0 ||
                !NetworkManager.ConnectedClients.TryGetValue(id, out var client) ||
                client.PlayerObject == null || client.PlayerObject.OwnerClientId != id) return;
            if (ready.Add(id) && released) Place(client.PlayerObject);
        }

        private void Disconnected(ulong id) => ready.Remove(id);

        public override void OnNetworkDespawn()
        {
            run.OnValueChanged -= Changed;
            NetworkManager.OnClientDisconnectCallback -= Disconnected;
            CancelSubscription();
            ready.Clear();
            CurrentLayout = null;
            released = reported = false;
            base.OnNetworkDespawn();
        }
    }
}
