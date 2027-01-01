using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DeliveryGame.World
{
    // An invisible wall at the foot of the steep ridge around the map, so that nobody can jump up the slope. Where a river
    // cuts through the ridge the wall turns outwards and follows both banks, so that boats still fit through the gorge.
    public sealed partial class RainforestMapGenerator
    {
        internal const string BorderName = "MapBoundaryWall_Inner";
        // How far into the ridge the wall stands, and how much of the bank stays free in a gorge.
        internal const float BorderInset = .5f, GorgeBank = 2;
        private const float BorderLow = -5, BorderHigh = 90;

        // Above zero where players may be.
        internal static float BorderRoom(LayoutPlan plan, Vector3 p)
        {
            float room = plan.Edge(p) - plan.Settings.BoundaryBand + BorderInset;
            foreach (var river in plan.Rivers) room = Mathf.Max(room, GorgeBank - (LayoutGeometry.Distance(p, river.Centerline, out _) - river.Centerline.Width / 2));
            return room;
        }
        private void BuildBorder()
        {
            // The line where the room is zero, found square by square on a one metre grid.
            int wide = Mathf.RoundToInt(Settings.MapSize.x), deep = Mathf.RoundToInt(Settings.MapSize.y); float band = Settings.BoundaryBand + 2;
            bool Inside(int x, int z) => Mathf.Min(Mathf.Min(x, z), Mathf.Min(wide - x, deep - z)) > band;
            var room = new float[deep + 1, wide + 1];
            Parallel.For(0, deep + 1, z => { for (int x = 0; x <= wide; x++) room[z, x] = Inside(x, z) ? 1 : BorderRoom(Plan, new Vector3(x, 0, z)); });
            var points = new List<Vector3>(); var triangles = new List<int>();
            var cross = new Vector3[4]; var enters = new bool[4];
            for (int z = 0; z < deep; z++) for (int x = 0; x < wide; x++)
            {
                if (Inside(x, z) && Inside(x + 1, z + 1)) continue;
                int count = 0;
                for (int k = 0; k < 4; k++)
                {
                    int ax = x + (k == 1 || k == 2 ? 1 : 0), az = z + (k >= 2 ? 1 : 0), bx = x + (k <= 1 ? 1 : 0), bz = z + (k == 1 || k == 2 ? 1 : 0);
                    float a = room[az, ax], b = room[bz, bx]; if (a > 0 == b > 0) continue;
                    cross[count] = Vector3.Lerp(new Vector3(ax, 0, az), new Vector3(bx, 0, bz), a / (a - b)); enters[count++] = b > 0;
                }
                // Walking around the square, each way in is joined to the next way out.
                for (int k = 0; k < count; k++)
                {
                    if (!enters[k]) continue;
                    Vector3 from = cross[k], to = cross[(k + 1) % count]; if ((to - from).sqrMagnitude < 1e-6f) continue;
                    int first = points.Count; var low = Vector3.up * BorderLow; var high = Vector3.up * BorderHigh;
                    points.Add(from + low); points.Add(to + low); points.Add(to + high); points.Add(from + high);
                    triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
                }
            }
            var mesh = Own(new Mesh { name = BorderName }); if (points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(points); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            var go = new GameObject(BorderName); go.transform.SetParent(generated.transform, false); go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        // Walks outwards all around the map and sideways in every gorge. Nobody may get past the wall, and no wall may stand in the water.
        internal static void CheckBorder(RainforestValidationResult result, LayoutPlan p, Transform root)
        {
            var wall = root.Find(BorderName)?.GetComponent<MeshCollider>(); int asked = 0, open = 0, wet = 0; string where = "";
            if (wall == null) { result.Check("invisible wall at the foot of the ridge", false, "missing"); return; }
            Physics.SyncTransforms(); float width = p.Settings.MapSize.x, depth = p.Settings.MapSize.y, band = p.Settings.BoundaryBand;
            bool Stops(Vector3 from, Vector3 way, float reach)
            {
                foreach (float up in new[] { .5f, 12 })
                {
                    var eye = from; eye.y = p.Height(from) + up;
                    if (!wall.Raycast(new Ray(eye, way), out var hit, reach)) return false;
                }
                return true;
            }
            void Ask(Vector3 from, Vector3 way, float reach) { asked++; if (!Stops(from, way, reach)) { open++; if (open < 4) where += $" {from.x:F0},{from.z:F0}"; } }
            bool AtRiver(Vector3 q) { foreach (var r in p.Rivers) if (LayoutGeometry.Distance(q, r.Centerline, out _) - r.Centerline.Width / 2 < GorgeBank + 1) return true; return false; }
            for (float t = band + 3; t < width - band - 3; t += 1.3f)
                foreach (var (from, way) in new[] { (new Vector3(t, 0, band + 3), Vector3.back), (new Vector3(t, 0, depth - band - 3), Vector3.forward), (new Vector3(band + 3, 0, t), Vector3.left), (new Vector3(width - band - 3, 0, t), Vector3.right) })
                    if (from.z < depth - band && !AtRiver(from + way * 3.5f) && !AtRiver(from)) Ask(from, way, 4);
            foreach (var river in p.Rivers)
            {
                var line = river.Centerline;
                for (int i = 1; i < line.Points.Count - 1; i++)
                {
                    var q = line.Points[i]; if (p.Edge(q) > band - 6 || p.Edge(q) < 2) continue;
                    var side = Vector3.Cross(Vector3.up, line.Points[i + 1] - line.Points[i - 1]).normalized; side.y = 0;
                    foreach (int sign in new[] { -1, 1 })
                    {
                        q.y = river.WaterLevel + .5f; asked++;
                        if (!wall.Raycast(new Ray(q, side * sign), out var hit, line.HalfAt(i) + 25)) { open++; where += $" gorge {q.x:F0},{q.z:F0}"; }
                        else if (hit.distance < line.HalfAt(i) + .5f) wet++;
                    }
                }
            }
            result.Check("invisible wall at the foot of the ridge", asked > 500 && open == 0 && wet == 0, $"{asked} tries to get past it, {open} succeeded{where}, {wet} places in the water");
        }
    }
}
