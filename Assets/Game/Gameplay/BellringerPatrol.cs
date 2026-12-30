using System;
using System.Collections.Generic;
using DeliveryGame.World;
using Unity.Netcode;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class BellringerPatrol : MonoBehaviour, IMapDressingStage
    {
        public GameObject Prefab;
        public AnimationClip Walk;
        private const float Speed = 1.5f;
        private const float TurnSeconds = 6f;
        private const float StartDistance = 30f;
        private Transform giant;
        private GameObject visual;
        private BoxCollider[] feet;
        private Terrain terrain;
        private IReadOnlyList<Vector3> trail;
        private float[] distances;
        private float travelSeconds;

        public void Dress(RainforestLayoutData data)
        {
            // The generated parent is discarded with the map, including on a restart.
            terrain = data.Terrain;
            trail = data.Tracks[0].Points;
            distances = new float[trail.Count];
            for (int i = 1; i < trail.Count; i++)
                distances[i] = distances[i - 1] + Vector3.ProjectOnPlane(trail[i] - trail[i - 1], Vector3.up).magnitude;
            travelSeconds = (distances[^1] - StartDistance) / Speed;
            giant = Instantiate(Prefab, terrain.transform.parent).transform;
            giant.name = "Bellringer";
            visual = giant.Find("Visual").gameObject;
            feet = giant.GetComponentsInChildren<BoxCollider>();
            PoseAt(0);
        }

        private void Update()
        {
            if (!giant) return;
            // Use the synchronized clock so late joiners see the same patrol and stride.
            var network = NetworkManager.Singleton;
            PoseAt(network && network.IsListening ? network.ServerTime.Time : Time.timeAsDouble);
        }

        private Vector3 Point(float distance)
        {
            int i = Array.BinarySearch(distances, distance);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 1, trail.Count - 1);
            return Vector3.Lerp(trail[i - 1], trail[i],
                Mathf.InverseLerp(distances[i - 1], distances[i], distance));
        }

        internal void PoseAt(double seconds)
        {
            float half = travelSeconds + TurnSeconds;
            float time = (float)(seconds % (2 * half));
            bool returning = time >= half;
            if (returning) time -= half;
            float distance = Mathf.Min(time, travelSeconds) * Speed;
            float along = returning ? distances[^1] - distance : StartDistance + distance;
            Vector3 position = Point(along);
            Vector3 direction = Point(along + 4) - Point(along - 4);
            direction.y = 0;
            float turn = Mathf.SmoothStep(0, 180, (time - travelSeconds) / TurnSeconds);
            Quaternion facing = Quaternion.LookRotation(direction) * Quaternion.Euler(0, (returning ? 180 : 0) + turn, 0);
            position.y = terrain.SampleHeight(position) + terrain.transform.position.y;
            giant.SetPositionAndRotation(position, facing);
            Walk.SampleAnimation(visual, (float)(seconds % Walk.length));
            // Preserve the authored foot lift while following the ground under each sole.
            foreach (var foot in feet)
            {
                var sole = foot.transform.TransformPoint(foot.center);
                float delta = terrain.SampleHeight(sole) + terrain.transform.position.y - position.y;
                var shin = foot.transform.parent;
                shin.position += Vector3.up * Mathf.Clamp(delta, -.85f, .85f);
            }
        }
    }
}
