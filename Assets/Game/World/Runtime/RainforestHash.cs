using System;
using System.Text;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    public static class RainforestHash
    {
        private sealed class Fnv
        {
            public ulong Value = 14695981039346656037UL;
            public void Byte(byte b) { unchecked { Value = (Value ^ b) * 1099511628211UL; } }
            public void Int(int value) { unchecked { uint n = (uint)value; for (int i = 0; i < 4; i++) { Byte((byte)n); n >>= 8; } } }
            public void Float(float value, double scale) => Int(checked((int)Math.Round(value * scale, MidpointRounding.AwayFromZero)));
            public void Vector(Vector3 v, double scale) { Float(v.x, scale); Float(v.y, scale); Float(v.z, scale); }
            public void Rotation(Quaternion q) { Vector(q.eulerAngles, 100); }
            public void Pose(Pose p) { Vector(p.position, 1000); Rotation(p.rotation); }
            public void Text(string value) { byte[] data = Encoding.UTF8.GetBytes(value ?? ""); Int(data.Length); foreach (byte b in data) Byte(b); }
        }
        public static string Compute(RainforestLayoutData data, MapLayout layout)
        {
            var h = new Fnv(); h.Int(RainforestMapGenerator.GeneratorVersion); h.Int(data.Seed); h.Int(data.HeightResolution);
            for (int z = 0; z < data.HeightResolution; z++) for (int x = 0; x < data.HeightResolution; x++) h.Float(data.HeightAtIndex(x, z), 1000);
            h.Int(data.PlacedObjects.Count);
            foreach (var o in data.PlacedObjects) { h.Int((int)o.Type); h.Int(o.SlotIndex); h.Vector(o.Position, 1000); h.Rotation(o.Rotation); h.Vector(o.Scale, 1000); }
            h.Int(layout.Seed); h.Pose(layout.PlayerSpawn); h.Pose(layout.VehicleSpawn); h.Pose(layout.BoatSpawn); h.Int(layout.DeliveryPoints.Count);
            foreach (var pad in data.HousePads) h.Int((int)pad.Kind);
            foreach (var d in layout.DeliveryPoints) { h.Int(d.Id); h.Pose(d.DropOff); h.Text(d.HouseLabel); }
            h.Int(layout.MonsterSpawns.Count); foreach (var p in layout.MonsterSpawns) h.Pose(p);
            // Include masks and polylines as well: changes to reserved corridors matter to dressing.
            foreach (var r in data.Rivers) { h.Int(r.Main ? 1 : 0); h.Float(r.WaterLevel, 1000); h.Float(r.Depth, 1000); Line(h, r.Centerline); }
            foreach (var l in data.Tracks) Line(h, l); foreach (var l in data.Approaches) Line(h, l); foreach (var l in data.VanRoutes) Line(h, l);
            for (int z = 0; z < data.MaskResolution; z++) for (int x = 0; x < data.MaskResolution; x++) h.Int((int)data.MaskAt(x, z));
            return h.Value.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }
        private static void Line(Fnv h, LayoutPolyline line)
        { h.Int(line.Points.Count); h.Float(line.Width, 1000); for (int i = 0; i < line.Points.Count; i++) { h.Vector(line.Points[i], 1000); if (line.HalfAt(i) != line.Width / 2) h.Float(line.HalfAt(i), 1000); } }
    }
}
