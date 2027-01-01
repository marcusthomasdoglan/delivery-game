using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace DeliveryGame.World
{
    public interface IMapDressingStage { void Dress(RainforestLayoutData data); }
    public enum CrossingType { Bridge, Ford }
    public enum LayoutObjectType { House, BridgeDeck, BridgeRamp, Ford, Depot }
    [Flags] public enum LayoutMask : byte
    {
        None = 0, Start = 1, Boundary = 2, Water = 4, Riverbank = 8,
        HousePad = 16, Track = 32, VanRoute = 64, Approach = 128
    }
    public sealed class LayoutPolyline
    {
        public ReadOnlyCollection<Vector3> Points { get; }
        // Where the width changes along the line this is the widest place. HalfAt tells the rest.
        public float Width { get; }
        private readonly float[] halves;
        public LayoutPolyline(IList<Vector3> points, float width) { Points = new List<Vector3>(points).AsReadOnly(); Width = width; }
        public LayoutPolyline(IList<Vector3> points, IList<float> widths)
        {
            Points = new List<Vector3>(points).AsReadOnly(); halves = new float[widths.Count];
            for (int i = 0; i < halves.Length; i++) { halves[i] = widths[i] / 2; Width = Mathf.Max(Width, widths[i]); }
        }
        // Half the width at a point, or part of the way (t) along the piece that ends there.
        public float HalfAt(int point) => halves == null ? Width / 2 : halves[point];
        public float HalfAt(int end, float t) => halves == null ? Width / 2 : halves[end - 1] + (halves[end] - halves[end - 1]) * t;
        // How much nearer the edge is here than at the widest place. Distances to a line include it, so that taking off
        // Width / 2 always gives the distance to the edge.
        public float Slack(int end, float t) => halves == null ? 0 : Width / 2 - HalfAt(end, t);
    }
    public sealed class RiverLayout
    {
        public LayoutPolyline Centerline { get; }
        public bool Main { get; }
        public float WaterLevel { get; }
        public float Depth { get; }
        internal RiverLayout(LayoutPolyline line, bool main, float level, float depth)
        { Centerline = line; Main = main; WaterLevel = level; Depth = depth; }
    }
    public enum HouseKind { Legacy, Hobbit, Treehouse, Named }

    public sealed class HousePad
    {
        public Vector3 Center { get; }
        public float Yaw { get; }
        public float Size { get; }
        public int SlotIndex { get; }
        public HouseKind Kind { get; internal set; }
        public string Label { get; }
        // Where the doorstep ends: metres to the right and ahead of the middle.
        public Vector2 Door { get; internal set; } = new Vector2(0, LayoutPlan.HobbitScale * 2.34f);
        public Pose DropOff { get; internal set; }
        internal HousePad(Vector3 center, float yaw, float size, int slot, string label)
        { Center = center; Yaw = yaw; Size = size; SlotIndex = slot; Label = label; }
        public Vector3 Forward => Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
        // The level ground in front of the door, and where the way to it ends.
        public Vector3 Landing => At(Door.x, Door.y + 2.46f);
        public Vector3 Parking => At(Door.x, Size / 2 + 2f);
        private Vector3 At(float right, float ahead) => Center + Quaternion.Euler(0, Yaw, 0) * new Vector3(right, 0, ahead);
    }
    public sealed class CrossingLayout
    {
        public CrossingType Type { get; }
        public Vector3 Center { get; }
        public Quaternion Rotation { get; }
        public float Width { get; }
        public float Length { get; }
        public int RiverIndex { get; }
        internal CrossingLayout(CrossingType type, Vector3 center, Quaternion rotation, float width, float length, int river)
        { Type = type; Center = center; Rotation = rotation; Width = width; Length = length; RiverIndex = river; }
    }
    public sealed class PlacedLayoutObject
    {
        public LayoutObjectType Type { get; }
        public int SlotIndex { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public Vector3 Scale { get; }
        internal PlacedLayoutObject(LayoutObjectType type, int slot, Transform t)
        { Type = type; SlotIndex = slot; Position = t.position; Rotation = t.rotation; Scale = t.lossyScale; }
    }
    // Collections and grid storage are snapshots, never exposed as writable arrays.
    // Terrain is a Unity handle for dressing; callers must treat its TerrainData as read-only.
    public sealed class RainforestLayoutData
    {
        public int Seed { get; }
        public Terrain Terrain { get; }
        public Vector2 MapSize { get; }
        public Vector3 StartCenter { get; }
        public float StartRadius { get; }
        public float BoundaryBand { get; }
        public Pose PlayerSpawn { get; }
        public Pose VehicleSpawn { get; }
        public ReadOnlyCollection<RiverLayout> Rivers { get; }
        public ReadOnlyCollection<CrossingLayout> Crossings { get; }
        public ReadOnlyCollection<LayoutPolyline> Tracks { get; }
        public ReadOnlyCollection<LayoutPolyline> Approaches { get; }
        public ReadOnlyCollection<LayoutPolyline> VanRoutes { get; }
        public ReadOnlyCollection<HousePad> HousePads { get; }
        public ReadOnlyCollection<Pose> MonsterSpawns { get; }
        public ReadOnlyCollection<PlacedLayoutObject> PlacedObjects { get; }
        public int MaskResolution { get; }
        private readonly LayoutMask[] masks;
        private readonly float[,] heights;
        public int HeightResolution => heights.GetLength(0);
        public float HeightAtIndex(int x, int z) => heights[z, x];
        public LayoutMask MaskAt(int x, int z) => masks[z * MaskResolution + x];
        public LayoutMask MaskAt(Vector3 point)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(point.x / MapSize.x * (MaskResolution - 1)), 0, MaskResolution - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(point.z / MapSize.y * (MaskResolution - 1)), 0, MaskResolution - 1);
            return MaskAt(x, z);
        }
        internal RainforestLayoutData(LayoutPlan p, Terrain terrain, List<PlacedLayoutObject> objects, LayoutMask[] grid, int resolution)
        {
            Seed = p.Seed; Terrain = terrain; MapSize = p.Settings.MapSize; StartCenter = p.Start;
            StartRadius = p.Settings.StartRadius; BoundaryBand = p.Settings.BoundaryBand;
            PlayerSpawn = p.Player; VehicleSpawn = p.Vehicle;
            Rivers = new List<RiverLayout>(p.Rivers).AsReadOnly(); Crossings = new List<CrossingLayout>(p.Crossings).AsReadOnly(); Tracks = new List<LayoutPolyline>(p.Tracks).AsReadOnly();
            Approaches = new List<LayoutPolyline>(p.Approaches).AsReadOnly(); VanRoutes = new List<LayoutPolyline>(p.Routes).AsReadOnly();
            var houses = new List<HousePad>();
            foreach (var house in p.Houses)
                houses.Add(new HousePad(house.Center, house.Yaw, house.Size, house.SlotIndex, house.Label) { DropOff = house.DropOff, Kind = house.Kind, Door = house.Door });
            HousePads = houses.AsReadOnly();
            MonsterSpawns = new List<Pose>(p.Monsters).AsReadOnly(); PlacedObjects = new List<PlacedLayoutObject>(objects).AsReadOnly();
            masks = (LayoutMask[])grid.Clone(); MaskResolution = resolution; heights = (float[,])p.Heights.Clone();
        }
    }
}
