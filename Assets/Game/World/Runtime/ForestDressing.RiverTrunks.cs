using System.Collections.Generic;
using DeliveryGame.Shared;
using UnityEngine;

namespace DeliveryGame.World
{
    // Trees of the same kinds as on land stand in the water where the river runs through the dark forest. They carry the roof of
    // leaves there. Their roots reach down to the bed.
    // They keep out of the boat lane, see ForestDressing.Debris.cs.
    public sealed partial class ForestDressing
    {
        internal const string RiverTrunk = "River trunk";
        // TrunkSpacing: between two of them. TrunkSunk: how deep their foot is under water at most.
        private const float TrunkSpacing = 10, TrunkSunk = 1.2f;
        private readonly List<Vector3> riverTrunks = new List<Vector3>();

        private void RiverTrunks()
        {
            riverTrunks.Clear();
            var rng = new LayoutRandom(data.Seed,138);
            foreach (var river in data.Rivers)
            {
                var line = river.Centerline; float left = 4;
                for (int i = 1; i < line.Points.Count; i++)
                {
                    Vector3 a = line.Points[i-1], b = line.Points[i]; float length = LayoutGeometry.Distance(a,b); var side = Vector3.Cross(Vector3.up,b-a); side.y = 0; side.Normalize();
                    for (; left < length; left += 4.5f)
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            float t = left/Mathf.Max(.01f,length), luck = rng.Unit(), across = rng.Unit(), yaw = rng.Unit()*360, pick = rng.Unit(); int id = pick < .6f ? Env.CanopyB : Env.Fig; float scale = TreeSize(rng,id,1);
                            float outer = line.HalfAt(i,t)-1.1f; if (luck > .7f || outer < 1) continue;
                            var p = Vector3.Lerp(a,b,t)+side*(sign*outer*across);
                            PlantInRiver(id,p,Quaternion.Euler(0,yaw,0),scale,river.WaterLevel);
                        }
                    left -= length;
                }
            }
        }
        private void PlantInRiver(int id, Vector3 p, Quaternion rotation, float scale, float level)
        {
            var model = kit[id]; float girth = Mathf.Max(model.Trunk.extents.x,model.Trunk.extents.z)*scale;
            p = SeatRoots(id,p,rotation,scale,out var slant); p.y = Mathf.Max(p.y,level-TrunkSunk+roots[id].Lift*scale);
            var matrix = Matrix4x4.Translate(p)*Slanted(slant)*Matrix4x4.Translate(-p)*Matrix4x4.TRS(p,rotation,Vector3.one*scale);
            var axis = matrix.MultiplyPoint3x4(model.Trunk.center); var middle = axis; axis.y = level;
            // On the steepest parts of the bed roots cannot lie down all the way.
            if (slant.magnitude > MaxSlant*.99f || !TrunkFits(axis,girth,level)) return;
            rooted.Add((id,matrix,scale)); foreach (var part in model.Parts) Renderer.Add(p,matrix,part); riverTrunks.Add(axis);
            var body = new GameObject(RiverTrunk).AddComponent<CapsuleCollider>(); body.transform.SetParent(Renderer.transform,false); body.transform.position = middle;
            body.radius = girth; body.height = model.Trunk.size.y*scale;
            Mix(id); Mix(Mathf.RoundToInt(p.x*1000)); Mix(Mathf.RoundToInt(p.z*1000));
        }
        private bool TrunkFits(Vector3 p, float girth, float level)
        {
            if (p.x < 3 || p.z < 3 || p.x > data.MapSize.x-3 || p.z > data.MapSize.y-3 || Zone(p) < .5f || (data.MaskAt(p)&LayoutMask.Water) == 0 || GroundAt(p.x,p.z) > level-.3f) return false;
            foreach (var other in riverTrunks) if (LayoutGeometry.Distance(other,p) < TrunkSpacing) return false;
            if (VineGap(p) < girth+2.2f || StandGap(p) < girth+1) return false;
            foreach (var trunk in axes.Near(p,4)) if (LayoutGeometry.Distance(p,trunk.Center) < trunk.Radius+girth+3) return false;
            // The foot is wider than the trunk.
            if (LaneDistance(p) < LaneHalf+girth*1.6f) return false;
            foreach (var c in data.Crossings) if (LayoutGeometry.Distance(p,c.Center) < c.Length/2+5) return false;
            return true;
        }

        private void ValidateRiverTrunks(RainforestValidationResult result)
        {
            float lane = float.MaxValue, apart = float.MaxValue; int central = 0, spots = 0, bare = 0, dry = 0;
            for (int i = 0; i < riverTrunks.Count; i++)
            {
                var p = riverTrunks[i]; if (GroundAt(p.x,p.z) > p.y) dry++;
                lane = Mathf.Min(lane,LaneDistance(p)); LayoutGeometry.Distance(p,data.Rivers[0].Centerline,out var middle); if (LayoutGeometry.Distance(p,middle) < 4) central++;
                for (int j = 0; j < i; j++) apart = Mathf.Min(apart,LayoutGeometry.Distance(p,riverTrunks[j]));
            }
            // No long stretch of the main river may have leaves overhead and nothing that carries them.
            var line = data.Rivers[0].Centerline;
            for (int i = 1; i < line.Points.Count; i++)
            {
                var p = line.Points[i]; if (Zone(p) < .8f || line.HalfAt(i) < 8) continue;
                bool bridge = false; foreach (var c in data.Crossings) bridge |= LayoutGeometry.Distance(p,c.Center) < c.Length/2+20; if (bridge) continue;
                spots++; bool near = false; foreach (var trunk in riverTrunks) near |= LayoutGeometry.Distance(p,trunk) < 24; if (!near) bare++;
            }
            result.Check("trunks under the leaves over the river",dry == 0 && bare == 0 && (riverTrunks.Count == 0 || lane >= LaneHalf && apart >= TrunkSpacing-.1f),
                riverTrunks.Count == 0 ? $"no dark water, {spots} spots" : $"{riverTrunks.Count} trunks, {central} of them in the middle, {lane:F1} m from the boat lane, {apart:F1} m apart, {bare} of {spots} spots without one");
        }
    }
}
