using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The crew's shared money. Every delivery pays into it at once; it is spent at the boat.
    // It lasts as long as the host keeps the session open, across runs.
    [RequireComponent(typeof(RunSession))]
    public sealed class CrewWallet : NetworkBehaviour
    {
        private readonly NetworkVariable<int> money = new NetworkVariable<int>();
        public int Money => money.Value;
        private static CrewWallet open;
        public static CrewWallet Find(NetworkManager manager) =>
            open != null && open.IsSpawned && open.NetworkManager == manager ? open : null;

        public override void OnNetworkSpawn()
        {
            open = this;
            if (!IsServer) return;
            money.Value = 0;
            DeliveryEvents.Delivered += Paid;
        }
        private void Paid(DeliveryItem item, int value, int target, ulong actor) => Add(value);

        // Host only.
        internal void Add(int amount) { if (IsSpawned && IsServer && amount > 0) money.Value += amount; }
        internal bool Spend(int amount)
        {
            if (!IsSpawned || !IsServer || amount < 0 || money.Value < amount) return false;
            money.Value -= amount;
            return true;
        }

        public override void OnNetworkDespawn()
        {
            DeliveryEvents.Delivered -= Paid;
            if (open == this) open = null;
            base.OnNetworkDespawn();
        }
    }
}
