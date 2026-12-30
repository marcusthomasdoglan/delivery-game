using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Keeps the roots of trees on the ground when they stand on a hill.
    public sealed partial class ForestDressing
    {
        // Steeper than this and crowns would look bent. What is left over is sunk into the ground, up to a share of the trunk.
        private const float MaxSlant = 1.05f, MaxSink = .5f, RootDepth = .02f;
        private readonly Dictionary<int, Vector3[]> rootTips = new Dictionary<int, Vector3[]>();
        // Placed models with measured roots: where they went, for the validation.
        private readonly List<(int Id, Matrix4x4 Matrix, float Sink)> rooted = new List<(int, Matrix4x4, float)>();

        private void ReadRoots()
        {
            foreach (var shape in s.RootShapes)
                if (shape.Tips != null && shape.Tips.Length > 0) rootTips[shape.Slot] = shape.Tips;
        }

        // The trunk stays upright. The model is slanted (a shear, y grows with x and z) so that its foot lies along the hill,
        // and then lowered until the last root tip is in the ground. Nothing moves sideways, so all distances stay as planned.
        private Vector3 SeatRoots(int id, Vector3 p, Quaternion rotation, float scale, out Vector2 slant)
        {
            var tips = rootTips[id];
            float center = Ground(p), mean = 0, xx = 0, zz = 0, xz = 0, xh = 0, zh = 0, mx = 0, mz = 0;
            foreach (var tip in tips) { var q = rotation*tip*scale; mx += q.x/tips.Length; mz += q.z/tips.Length; mean += Ground(p+new Vector3(q.x,0,q.z))/tips.Length; }
            foreach (var tip in tips)
            {
                var q = rotation*tip*scale; float x = q.x-mx, z = q.z-mz, h = Ground(p+new Vector3(q.x,0,q.z))-mean;
                xx += x*x; zz += z*z; xz += x*z; xh += x*h; zh += z*h;
            }
            float det = xx*zz-xz*xz;
            slant = det > 1e-4f ? Vector2.ClampMagnitude(new Vector2((xh*zz-zh*xz)/det,(zh*xx-xh*xz)/det),MaxSlant) : Vector2.zero;
            float low = center;
            foreach (var tip in tips)
            {
                var q = rotation*tip*scale;
                low = Mathf.Min(low,Ground(p+new Vector3(q.x,0,q.z))-slant.x*q.x-slant.y*q.z-q.y-RootDepth);
            }
            float trunk = ForestKit.Kind(id) == ForestKind.Tree ? kit[id].CrownBase : kit[id].Height;
            p.y = Mathf.Max(low,center-MaxSink*trunk*scale);
            return p;
        }
        private static Matrix4x4 Slanted(Vector2 slant)
        {
            var m = Matrix4x4.identity; m.m10 = slant.x; m.m12 = slant.y; return m;
        }

        // How far the highest root tip of each placed model hangs above the ground, by model. Ridge: the steep rim around the map.
        public string RootReport(bool ridge, out float worst, out int hanging)
        {
            var gaps = new SortedDictionary<int, List<(float Gap, float Sink)>>(); worst = 0; hanging = 0;
            foreach (var (id,matrix,sink) in rooted)
            {
                float edge = Mathf.Min(Mathf.Min(matrix.m03,matrix.m23),Mathf.Min(data.MapSize.x-matrix.m03,data.MapSize.y-matrix.m23));
                if (edge < s.BoundaryBand+1 != ridge) continue;
                float gap = float.MinValue;
                foreach (var tip in rootTips[id]) { var q = matrix.MultiplyPoint3x4(tip); gap = Mathf.Max(gap,q.y-Ground(q)); }
                if (!gaps.TryGetValue(id,out var list)) gaps[id] = list = new List<(float,float)>();
                list.Add((gap,sink)); worst = Mathf.Max(worst,gap); if (gap > .1f) hanging++;
            }
            var lines = new List<string>();
            foreach (var pair in gaps)
            {
                var list = pair.Value; int over = 0; float top = 0, sunk = 0, deepest = 0;
                foreach (var (gap,sink) in list) { if (gap > .1f) over++; top = Mathf.Max(top,gap); sunk += sink/list.Count; deepest = Mathf.Max(deepest,sink); }
                lines.Add(FormattableString.Invariant($"{ForestKit.Slots[pair.Key]}: {over} of {list.Count} hang, worst {top:F2} m, sunk {sunk:F2} m on average, {deepest:F2} m at most"));
            }
            return string.Join("; ",lines);
        }
    }
}
