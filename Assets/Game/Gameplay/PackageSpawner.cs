using System;
using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    public sealed class PackageSpawner : MonoBehaviour
    {
        [SerializeField] private RunSession runs;
        [SerializeField] private DeliveryItem packagePrefab = null;
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Maps entered by river start with this boat, packages aboard.")]
        [SerializeField] private RiverBoat boatPrefab = null;
        [Tooltip("For generated maps: place packages relative to the run's player spawn instead of a fixed point.")]
        [SerializeField] private bool followPlayerSpawn = false;
        [SerializeField] private Vector3 playerSpawnOffset = new Vector3(0, 0, 3.5f);
        [SerializeField] private bool autoSpawn = true;
        [SerializeField, Min(0)] private int packageCount = 3;
        [SerializeField, Min(0.6f)] private float spacing = 0.7f;
        [SerializeField, Min(0)] private float groundRayHeight = 1;
        [SerializeField, Min(0)] private float groundRayDistance = 3;
        [SerializeField, Min(0.1f)] private float deliveryRadius = 1.5f;
        [SerializeField, Min(1)] private float deliveryHeight = 3;
        [SerializeField] private bool automaticDelivery = true;
        [SerializeField] private bool removeDelivered = true;
        [SerializeField, Min(0)] private float restSpeed = 0.12f;
        [SerializeField, Min(0)] private float restSeconds = 0.5f;
        [SerializeField, Min(0)] private float houseMatchDistance = 3;
        private readonly List<DeliveryItem> packages = new List<DeliveryItem>();
        private readonly List<GameObject> generated = new List<GameObject>();
        private readonly HashSet<int> loggedMissingSigns = new HashSet<int>();
        private RiverBoat boat;
        private bool bound, hadRun;
        public Transform SpawnPoint { get => spawnPoint; set => spawnPoint = value; }
        public IReadOnlyList<DeliveryItem> Packages => packages.AsReadOnly();
        private void OnEnable() => Bind();
        private void Bind()
        {
            if (bound) return;
            if (runs == null) runs = GameplaySceneObjects.First<RunSession>();
            if (runs == null) return;
            bound = true;
            runs.RunStarting += RunStarting;
            runs.LayoutReady += LayoutReady;
            if (runs.CurrentLayout != null) LayoutReady(runs.CurrentLayout);
        }
        private void Update()
        {
            Bind();
            if (hadRun && runs != null && !runs.IsSpawned) { ClearGenerated(); hadRun = false; }
        }
        private void RunStarting() { ClearPackages(); ClearBoat(); ClearGenerated(); }
        private void LayoutReady(MapLayout layout)
        {
            ClearGenerated();
            hadRun = true;
            foreach (var point in layout.DeliveryPoints)
            {
                var zone = new GameObject($"DeliveryZone_{point.Id}");
                zone.transform.SetPositionAndRotation(point.DropOff.position, point.DropOff.rotation);
                zone.AddComponent<DeliveryZone>().Configure(point.Id, deliveryRadius, deliveryHeight, automaticDelivery, removeDelivered, restSpeed, restSeconds);
                generated.Add(zone);
                CreateSign(point);
            }
            if (runs.IsServer) SpawnBoat(layout);
            if (autoSpawn && runs.IsServer) SpawnPackages(packageCount);
        }
        private void SpawnBoat(MapLayout layout)
        {
            ClearBoat();
            if (boatPrefab == null || !layout.ArrivesByRiver) return;
            boat = Instantiate(boatPrefab, layout.BoatSpawn.position, layout.BoatSpawn.rotation);
            boat.NetworkObject.Spawn();
        }
        private void ClearBoat()
        {
            if (runs != null && runs.IsServer && boat != null && boat.IsSpawned) boat.NetworkObject.Despawn();
            boat = null;
        }
        private void CreateSign(DeliveryPoint point)
        {
            Transform nearest = null;
            float best = houseMatchDistance * houseMatchDistance;
            foreach (var marker in GameplaySceneObjects.All<Transform>())
            {
                if (marker.name != "DeliveryPoint" || marker.parent == null) continue;
                float distance = (marker.position - point.DropOff.position).sqrMagnitude;
                if (distance > best) continue;
                nearest = marker.parent; best = distance;
            }
            Transform sign = null;
            if (nearest != null)
                foreach (var child in nearest.GetComponentsInChildren<Transform>(true))
                    if (child.name == "HouseSign") { sign = child; break; }
            if (sign == null)
            {
                var placeholder = new GameObject($"PlaceholderHouseSign_{point.Id}");
                placeholder.transform.SetPositionAndRotation(point.DropOff.position + Vector3.up * 1.2f, point.DropOff.rotation);
                sign = placeholder.transform;
                generated.Add(placeholder);
                if (loggedMissingSigns.Add(point.Id)) Debug.Log($"House {point.Id} has no nearby HouseSign; created a placeholder at {point.DropOff.position}.", this);
            }
            var label = DeliveryLabels.Create(sign, 1.2f, 0.5f);
            label.color = Color.white;
            label.text = point.HouseLabel;
            generated.Add(label.gameObject);
        }
        public void SpawnPackages(int count)
        {
            if (runs == null || !runs.IsSpawned || !runs.IsServer || runs.CurrentLayout == null || packagePrefab == null) return;
            var points = new List<DeliveryPoint>(runs.CurrentLayout.DeliveryPoints);
            if (points.Count == 0) return;
            ClearPackages();
            var random = new System.Random(unchecked(runs.CurrentLayout.Seed ^ 0x3A71C529));
            for (int i = points.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1); var point = points[i]; points[i] = points[j]; points[j] = point;
            }
            Pose origin;
            if (boat != null) origin = new Pose(boat.Cargo.transform.position + Vector3.up * 0.3f, boat.transform.rotation);
            else if (followPlayerSpawn)
            {
                var player = runs.CurrentLayout.PlayerSpawn;
                origin = new Pose(player.position + player.rotation * playerSpawnOffset, player.rotation);
            }
            else
            {
                var point = spawnPoint != null ? spawnPoint : GameplaySceneObjects.Named("PackageSpawnPoint");
                if (point == null) point = transform;
                origin = new Pose(point.position, point.rotation);
            }
            count = Mathf.Clamp(count, 0, 256);
            int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
            int rows = Mathf.CeilToInt(count / (float)columns);
            Physics.SyncTransforms();
            for (int i = 0; i < count; i++)
            {
                Vector3 position = origin.position + origin.rotation * new Vector3((i % columns - (columns - 1) * 0.5f) * spacing, 0,
                    (i / columns - (rows - 1) * 0.5f) * spacing);
                var hits = Physics.RaycastAll(position + Vector3.up * groundRayHeight, Vector3.down,
                    groundRayDistance, ~0, QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var hit in hits)
                {
                    if (hit.collider.GetComponentInParent<DeliveryItem>() != null || hit.collider.GetComponentInParent<FirstPersonPlayer>() != null) continue;
                    if (boat != null) break; // Stowed in the cargo area below.
                    position.y = hit.point.y + 0.015f; break;
                }
                var item = Instantiate(packagePrefab, position, origin.rotation);
                item.Target.Reset(points[i % points.Count].Id);
                item.NetworkObject.Spawn();
                packages.Add(item);
                if (boat != null) boat.Cargo.Attach(item);
            }
        }
        public void ClearPackages()
        {
            if (runs == null || !runs.IsServer) return;
            foreach (var item in packages) if (item != null && item.IsSpawned) item.NetworkObject.Despawn();
            packages.Clear();
        }
        private void ClearGenerated()
        {
            foreach (var obj in generated) if (obj != null) { obj.SetActive(false); Destroy(obj); }
            generated.Clear();
        }
        private void OnDisable()
        {
            if (bound && runs != null) { runs.RunStarting -= RunStarting; runs.LayoutReady -= LayoutReady; }
            bound = false;
            ClearPackages(); ClearBoat(); ClearGenerated();
        }
    }
}
