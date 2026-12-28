using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // May live on CargoArea beneath the truck NetworkObject; no nested NetworkObject is needed.
    public sealed class CargoHolder : NetworkBehaviour, IInteractable
    {
        [SerializeField, Min(1)] private int columns = 2;
        [SerializeField, Min(1)] private int rows = 3;
        [SerializeField] private Vector2 spacing = new Vector2(0.7f, 0.7f);
        [SerializeField] private Vector3 slotOrigin = new Vector3(0, 0.15f, 0);
        [SerializeField] private Pose[] customSlots = Array.Empty<Pose>();
        public event Action<DeliveryItem> PackageAttached;
        public event Action<DeliveryItem> PackageDetached;
        public int Capacity => customSlots.Length > 0 ? customSlots.Length : Mathf.Max(1, columns) * Mathf.Max(1, rows);
        public IReadOnlyList<DeliveryItem> AttachedPackages
        {
            get
            {
                var items = new List<DeliveryItem>();
                foreach (var item in DeliveryItem.Active)
                    if (item != null && item.IsSpawned && item.NetworkManager == NetworkManager &&
                        item.Mode == DeliveryItem.ItemMode.Cargo && item.HolderId == NetworkObjectId && item.HolderBehaviour == NetworkBehaviourId) items.Add(item);
                return items.AsReadOnly();
            }
        }
        public int FreeSlotCount => Capacity - AttachedPackages.Count;
        public Pose SlotPose(int slot)
        {
            var local = customSlots.Length > 0 && slot >= 0 && slot < customSlots.Length
                ? customSlots[slot]
                : new Pose(slotOrigin + new Vector3((slot % Mathf.Max(1, columns) - (columns - 1) * 0.5f) * spacing.x,
                    0, (slot / Mathf.Max(1, columns) - (rows - 1) * 0.5f) * spacing.y), Quaternion.identity);
            return new Pose(transform.TransformPoint(local.position), transform.rotation * local.rotation);
        }
        public bool Attach(DeliveryItem package)
        {
            if (!IsServer || !IsSpawned || package == null || !package.IsSpawned || package.Mode != DeliveryItem.ItemMode.Loose) return false;
            var occupied = new HashSet<int>();
            foreach (var item in AttachedPackages) occupied.Add(item.CargoSlot);
            for (int slot = 0; slot < Capacity; slot++)
            {
                if (occupied.Contains(slot)) continue;
                if (!package.Attach(this, slot)) return false;
                PackageAttached?.Invoke(package);
                DeliveryEvents.Attach(package, this);
                return true;
            }
            return false;
        }
        public bool Detach(DeliveryItem package)
        {
            if (!IsServer || package == null || package.Mode != DeliveryItem.ItemMode.Cargo || package.HolderId != NetworkObjectId || package.HolderBehaviour != NetworkBehaviourId) return false;
            package.DetachToLoose();
            NotifyRemoved(package);
            return true;
        }
        internal void NotifyRemoved(DeliveryItem package)
        {
            PackageDetached?.Invoke(package);
            DeliveryEvents.Detach(package, this);
        }
        public string PromptKey(PlayerInteraction player) => player.HeldPackage != null ? "hud.prompt.load" : "";
        public string PromptText(PlayerInteraction player) => player.HeldPackage != null ? "Load package" : "";
        public void InteractOnHost(PlayerInteraction player)
        {
            if (!IsServer || player.HeldPackage == null) return;
            var item = player.HeldPackage;
            if (FreeSlotCount <= 0) { player.Refuse(item, "hud.feedback.cargo_full", "Cargo full"); return; }
            // The request runs atomically on the host: release then reserve a known free slot.
            item.DetachToLoose();
            if (!Attach(item)) item.Take(player);
        }
        public override void OnNetworkDespawn()
        {
            if (IsServer) foreach (var item in AttachedPackages) Detach(item);
            base.OnNetworkDespawn();
        }
    }
}
