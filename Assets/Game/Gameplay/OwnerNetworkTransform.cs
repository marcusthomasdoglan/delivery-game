using Unity.Netcode.Components;

namespace DeliveryGame.Gameplay
{
    public sealed class OwnerNetworkTransform : NetworkTransform
    {
        // Prototype movement trusts the owner. Server validation is a future concern.
        protected override bool OnIsServerAuthoritative() => false;
    }
}
