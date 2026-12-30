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
        // Groves where the bamboo stalker can pass for bamboo, and leafy tops that hide players from it (radius in w).
        public List<Pose> AmbushSpots = new List<Pose>();
        public List<Vector4> LowCrowns = new List<Vector4>();
        // Optional water. When ArrivesByRiver is set, BoatSpawn is on the water, facing into the map.
        public List<Waterway> Rivers = new List<Waterway>();
        public bool ArrivesByRiver;
        public Pose BoatSpawn;
        // What the bare ground is like at a point. Optional: without it everything is grass.
        [NonSerialized] public Func<Vector3, Footing> GroundAt;
        // Somebody made a noise there, from 0 to 1. Birds fly up; monsters do not listen to this.
        [NonSerialized] public Action<Vector3, float> Disturb;

        public bool WaterAt(Vector3 point, out float level)
        {
            foreach (var river in Rivers)
                if (river.Distance(point, out _, out _) <= river.Width / 2) { level = river.Level; return true; }
            level = 0; return false;
        }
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
