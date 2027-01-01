using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Shared
{
    // A vine that carries a person: a line of points from one end to the other.
    public sealed class Vine
    {
        public readonly Vector3[] Points;
        public readonly float Length;
        // Spans the river between two decks.
        public bool Crossing;
        // How much of either end cannot be reached, because a trunk is in the way.
        public float Near, Far;
        // For a loose end: the vine it hangs from, and where. Its own first point is the top.
        public int Above = -1;
        public float AboveAt;
        private readonly float[] along;
        public Vine(Vector3[] points)
        {
            Points = points; along = new float[points.Length];
            for (int i = 1; i < points.Length; i++) along[i] = along[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            Length = along[points.Length - 1];
        }
        public Vector3 At(float metres)
        {
            int i = Piece(metres); return Vector3.Lerp(Points[i - 1], Points[i], (metres - along[i - 1]) / Mathf.Max(.0001f, along[i] - along[i - 1]));
        }
        public Vector3 Way(float metres) { int i = Piece(metres); return (Points[i] - Points[i - 1]).normalized; }
        private int Piece(float metres) { int i = 1; while (i < Points.Length - 1 && along[i] < metres) i++; return i; }
        // The place on the vine that is closest to a point, in metres from the first end.
        public float Closest(Vector3 p, out float distance)
        {
            float best = float.MaxValue, at = 0;
            for (int i = 1; i < Points.Length; i++)
            {
                Vector3 a = Points[i - 1], d = Points[i] - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(.0001f, d.sqrMagnitude)), far = (p - a - d * t).sqrMagnitude;
                if (far < best) { best = far; at = Mathf.Lerp(along[i - 1], along[i], t); }
            }
            distance = Mathf.Sqrt(best); return at;
        }
        public float Clamp(float metres) => Mathf.Clamp(metres, Mathf.Min(Near, Length / 2), Mathf.Max(Length - Far, Length / 2));
    }

    // All vines of a map, with a quick way to find the ones around a player.
    public sealed class VineField
    {
        private const float Side = 8;
        private readonly List<Vine> vines = new List<Vine>();
        private readonly Dictionary<Vector2Int, List<int>> squares = new Dictionary<Vector2Int, List<int>>();
        private static readonly List<int> none = new List<int>();
        public int Count => vines.Count;
        public Vine this[int index] => index >= 0 && index < vines.Count ? vines[index] : null;
        public int Add(Vine vine)
        {
            int index = vines.Count; vines.Add(vine); var b = new Bounds(vine.Points[0], Vector3.zero); foreach (var p in vine.Points) b.Encapsulate(p);
            for (int z = Mathf.FloorToInt((b.min.z - 3) / Side); z <= Mathf.FloorToInt((b.max.z + 3) / Side); z++)
                for (int x = Mathf.FloorToInt((b.min.x - 3) / Side); x <= Mathf.FloorToInt((b.max.x + 3) / Side); x++)
                { var key = new Vector2Int(x, z); if (!squares.TryGetValue(key, out var list)) squares.Add(key, list = new List<int>()); list.Add(index); }
            return index;
        }
        // Every vine that comes within three metres of the point, and some more.
        public List<int> Around(Vector3 p) => squares.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x / Side), Mathf.FloorToInt(p.z / Side)), out var list) ? list : none;
    }
}
