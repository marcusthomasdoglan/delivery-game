using System;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class FlatTestMapGenerator : MonoBehaviour, IMapGenerator
    {
        [SerializeField] private Vector3 playerSpawn = new Vector3(0, 0.1f, -10);
        [SerializeField] private Vector3 vehicleSpawn = new Vector3(6, 0.1f, -10);
        [SerializeField, Min(1)] private int deliveryCount = 4;
        public event Action<MapLayout> MapReady;

        public MapLayout Generate(int seed)
        {
            var random = new System.Random(seed);
            var layout = new MapLayout
            {
                Seed = seed,
                PlayerSpawn = new Pose(playerSpawn, Quaternion.identity),
                VehicleSpawn = new Pose(vehicleSpawn, Quaternion.identity)
            };
            // Keep points clear of the obstacle course on the north side of the floor.
            for (int i = 0; i < deliveryCount; i++)
            {
                var position = new Vector3(random.Next(-35, 36), 0, random.Next(20, 36));
                layout.DeliveryPoints.Add(new DeliveryPoint
                {
                    Id = i + 1, HouseLabel = $"House {i + 1}", DropOff = new Pose(position, Quaternion.identity)
                });
            }
            MapReady?.Invoke(layout);
            return layout;
        }
    }
}
