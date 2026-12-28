using System;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class FlatTestMapGenerator : MonoBehaviour, IMapGenerator
    {
        [SerializeField] private Vector3 playerSpawn = new Vector3(0, 0.1f, -10);
        [SerializeField] private Vector3 vehicleSpawn = new Vector3(6, 0.1f, -10);
        public event Action<MapLayout> MapReady;

        public MapLayout Generate(int seed)
        {
            // The fixed test floor intentionally requires no random state.
            var layout = new MapLayout
            {
                Seed = seed,
                PlayerSpawn = new Pose(playerSpawn, Quaternion.identity),
                VehicleSpawn = new Pose(vehicleSpawn, Quaternion.identity)
            };
            MapReady?.Invoke(layout);
            return layout;
        }
    }
}
