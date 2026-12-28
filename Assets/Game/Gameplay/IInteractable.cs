using System;
namespace DeliveryGame.Gameplay
{
    public interface IInteractable
    {
        string PromptKey(PlayerInteraction player);
        string PromptText(PlayerInteraction player);
        void InteractOnHost(PlayerInteraction player);
    }

    // These events are raised only on the host. Subscribe/unsubscribe with the consumer lifetime.
    public static class DeliveryEvents
    {
        public static event Action<DeliveryItem, ulong> PickedUp;
        public static event Action<DeliveryItem, ulong, bool> Dropped;
        public static event Action<DeliveryItem, CargoHolder> Attached;
        public static event Action<DeliveryItem, CargoHolder> Detached;
        public static event Action<DeliveryItem, int, int, ulong> Delivered;
        public static event Action<DeliveryItem, ulong, string> Refused;
        internal static void Pickup(DeliveryItem item, ulong actor) => PickedUp?.Invoke(item, actor);
        internal static void Drop(DeliveryItem item, ulong actor, bool thrown) => Dropped?.Invoke(item, actor, thrown);
        internal static void Attach(DeliveryItem item, CargoHolder holder) => Attached?.Invoke(item, holder);
        internal static void Detach(DeliveryItem item, CargoHolder holder) => Detached?.Invoke(item, holder);
        internal static void Deliver(DeliveryItem item, ulong actor) => Delivered?.Invoke(item, item.Definition.Value, item.TargetId, actor);
        internal static void Refuse(DeliveryItem item, ulong actor, string key) => Refused?.Invoke(item, actor, key);
    }
}
