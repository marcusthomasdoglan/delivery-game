using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Shared
{
    [Serializable]
    public sealed class MapLayout
    {
        public int Seed;
        public Pose PlayerSpawn;
        public Pose VehicleSpawn;
        public List<DeliveryPoint> DeliveryPoints = new List<DeliveryPoint>();
        public List<Pose> MonsterSpawns = new List<Pose>();
    }

    [Serializable]
    public sealed class DeliveryPoint
    {
        public int Id;
        public Pose DropOff;
        public string HouseLabel;
    }

    public interface IMapGenerator
    {
        MapLayout Generate(int seed);
        event Action<MapLayout> MapReady;
    }
}
