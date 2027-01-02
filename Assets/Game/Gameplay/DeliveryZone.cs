using System.Collections.Generic;
using DeliveryGame.Shared;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class DeliveryZone : MonoBehaviour, IInteractable
    {
        public int TargetId { get; private set; }
        private bool automatic, removeDelivered;
        private float restSpeed, restSeconds;
        private BoxCollider trigger;
        private readonly Dictionary<DeliveryItem, float> resting = new Dictionary<DeliveryItem, float>();
        private readonly HashSet<DeliveryItem> refused = new HashSet<DeliveryItem>();
        private string address;
        private bool Matches(DeliveryItem item) => item.TargetId == TargetId && !string.IsNullOrEmpty(address) && item.HouseLabel == address;
        internal void Configure(DeliveryPoint point, float radius, float height, bool autoDeliver, bool remove, float speed, float seconds)
        {
            TargetId = point.Id;
            address = point.Address;
            automatic = autoDeliver; removeDelivered = remove; restSpeed = speed; restSeconds = seconds;
            trigger = gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.up * (height * 0.5f);
            trigger.size = new Vector3(radius * 2, height, radius * 2);
        }
        public string PromptKey(PlayerInteraction player) => player.HeldPackage != null ? "hud.prompt.deliver" : "";
        public string PromptText(PlayerInteraction player) => player.HeldPackage != null ? "Deliver package" : "";
        public void InteractOnHost(PlayerInteraction player)
        {
            if (!player.IsServer || player.HeldPackage == null) return;
            var item = player.HeldPackage;
            if (!Matches(item)) { player.Refuse(item, "hud.feedback.wrong_house", "Wrong house"); return; }
            if (item.Deliver(player.OwnerClientId, removeDelivered)) player.DeliveredFeedback(item.Definition.Value);
        }
        private void FixedUpdate()
        {
            if (!automatic || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
            // Poll even sleeping rigidbodies (OnTriggerStay may stop once a body sleeps).
            var items = new List<DeliveryItem>(DeliveryItem.Active);
            foreach (var item in items)
            {
                if (item == null || !item.IsSpawned || item.Mode != DeliveryItem.ItemMode.Loose ||
                    !Contains(item.Body.worldCenterOfMass))
                { resting.Remove(item); refused.Remove(item); continue; }
                if (item.Body.linearVelocity.sqrMagnitude > restSpeed * restSpeed || item.Body.angularVelocity.sqrMagnitude > 0.1f)
                { resting.Remove(item); continue; }
                if (!resting.TryGetValue(item, out float since)) { resting[item] = Time.time; continue; }
                if (Time.time - since < restSeconds) continue;
                var actor = item.LastActor;
                PlayerInteraction player = null;
                if (NetworkManager.Singleton.ConnectedClients.TryGetValue(actor, out var client) && client.PlayerObject != null)
                    player = client.PlayerObject.GetComponent<PlayerInteraction>();
                if (Matches(item))
                {
                    if (item.Deliver(actor, removeDelivered) && player != null) player.DeliveredFeedback(item.Definition.Value);
                    resting.Remove(item);
                }
                else if (refused.Add(item))
                {
                    if (player != null) player.Refuse(item, "hud.feedback.wrong_house", "Wrong house");
                    else DeliveryEvents.Refuse(item, actor, "hud.feedback.wrong_house");
                }
            }
            // Despawned entries are not in Active anymore.
            foreach (var item in new List<DeliveryItem>(resting.Keys))
                if (item == null || !item.IsSpawned) { resting.Remove(item); refused.Remove(item); }
        }
        private bool Contains(Vector3 position)
        {
            var point = transform.InverseTransformPoint(position) - trigger.center;
            var half = trigger.size * 0.5f;
            return Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y && Mathf.Abs(point.z) <= half.z;
        }
    }
}
