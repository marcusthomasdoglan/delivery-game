using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.World
{
    // Lianas strung from trunk to trunk, some across the river, with loose ends hanging off them.
    // They have no colliders, so every one stays above heads, the van track and the boat.
    public sealed partial class ForestDressing
    {
        private struct Liana
        {
            public int From, To, Shape;
            public Vector3 A, B;
            public float Sag;
            public bool River;
            public Matrix4x4 Matrix;
        }
        private const float HeadRoom = 2.3f, TrailRoom = 3.4f, BoatRoom = 3.3f, Hanging = .4f, Aside = 1.1f;
        private readonly List<Liana> lianas = new List<Liana>();
        private readonly List<(int Shape, Matrix4x4 Matrix)> lianaDrops = new List<(int,Matrix4x4)>();
        private Mesh[] ropes, drops, coils;
        private Mesh vinePiece;
        private float vinePieceLength;
        private Material[] lianaMaterials;
        private long coilTriangles;

        private void ReadLianas()
        {
            var piece = s.LianaPiece;
            float length = piece ? s.LianaPieceLength : LianaKit.PieceLength;
            if (piece)
            {
                var copy = owner.Own(new Material(s.LianaMaterial) { enableInstancing = true });
                copy.SetColor("_BaseColor",copy.GetColor("_BaseColor")*s.NightTint);
                // A faint share of the texture, as on the low plants, keeps bark and moss visible against the fog.
                copy.SetTexture("_EmissionMap",copy.GetTexture("_BaseMap"));
                copy.SetColor("_EmissionColor",new Color(.1f,.13f,.09f));
                GroundCoverKit.EnableGlow(copy);
                lianaMaterials = new[] { copy };
            }
            else
            {
                piece = owner.Own(LianaKit.Piece());
                lianaMaterials = new Material[LianaKit.PieceColors.Length];
                for (int i = 0; i < lianaMaterials.Length; i++)
                {
                    var m = lianaMaterials[i] = owner.Own(new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    m.SetColor("_BaseColor",ForestKit.Tint(LianaKit.PieceColors[i]));
                    m.SetFloat("_Smoothness",.05f);
                    m.SetFloat("_Cull",0);
                    m.enableInstancing = true;
                }
            }
            foreach (var m in lianaMaterials) ForestWind.Made(m,ForestSkin.Liana);
            vinePiece = piece; vinePieceLength = length;
            ropes = new Mesh[LianaKit.Spans.Length];
            for (int i = 0; i < ropes.Length; i++) ropes[i] = owner.Own(LianaKit.Rope(piece,length,i));
            drops = new Mesh[LianaKit.Drops.Length];
            for (int i = 0; i < drops.Length; i++) drops[i] = owner.Own(LianaKit.Drop(piece,length,i));
            coils = new Mesh[LianaKit.Coils.Length];
            for (int i = 0; i < coils.Length; i++) coils[i] = owner.Own(LianaKit.Coil(piece,length,i));
        }

        private void Lianas()
        {
            ReadLianas(); CrossingVines(); dropFrom.Clear();
            var parts = new Dictionary<Mesh,ForestRenderer.Part[]>();
            foreach (var set in new[] { ropes,drops,coils })
            foreach (var mesh in set)
            {
                var list = parts[mesh] = new ForestRenderer.Part[Mathf.Min(mesh.subMeshCount,lianaMaterials.Length)];
                for (int i = 0; i < list.Length; i++)
                    list[i] = new ForestRenderer.Part { Local = Matrix4x4.identity, Mesh = mesh, Submesh = i,
                        Material = lianaMaterials[i], Far = s.LianaDistance, Shadow = 42 };
            }
            void Draw(Mesh mesh, Vector3 p, Matrix4x4 matrix)
            {
                foreach (var part in parts[mesh]) Renderer.Add(p,matrix,part);
            }

            var rng = new LayoutRandom(data.Seed,116);
            var links = new int[trees.Count];
            var used = new HashSet<(int,int)>();
            var river = new List<Vector3>();
            var near = new List<int>();
            void Around(int i, float from, float to)
            {
                near.Clear(); var at = trees[i].Axis;
                foreach (var neighbour in treeNeighbours.Near(at,to))
                {
                    int j = neighbour.Index;
                    float dx = trees[j].Axis.x-at.x; if (dx > to || dx < -to) continue;
                    float d = LayoutGeometry.Distance(trees[i].Axis,trees[j].Axis);
                    if (j != i && d >= from && d <= to) near.Add(j);
                }
            }
            bool Link(int i, int j, bool overWater)
            {
                var pair = (Mathf.Min(i,j),Mathf.Max(i,j));
                if (used.Contains(pair) || !TryLiana(rng,i,j,overWater,out var liana)) return false;
                used.Add(pair);
                links[i]++; links[j]++;
                lianas.Add(liana);
                Draw(ropes[liana.Shape],(liana.A+liana.B)*.5f,liana.Matrix);
                Mix(liana.Shape);
                foreach (var p in new[] { liana.A,liana.B })
                {
                    Mix(Mathf.RoundToInt(p.x*1000));
                    Mix(Mathf.RoundToInt(p.y*1000));
                    Mix(Mathf.RoundToInt(p.z*1000));
                }
                Mix(Mathf.RoundToInt(liana.Sag*1000));
                Wrap(i,liana.A,liana.B-liana.A,Draw);
                Wrap(j,liana.B,liana.A-liana.B,Draw);
                LooseEnds(rng,liana,Draw);
                return true;
            }

            // The river first: it is the way in, and its gaps are the hardest to span.
            for (int i = 0; i < trees.Count; i++)
            {
                if (Sample(water,trees[i].Axis) > 16 || links[i] > 1) continue;
                Around(i,8,33);
                for (int tries = 0; tries < 90 && near.Count > 0; tries++)
                {
                    int j = near[rng.Range(0,near.Count)];
                    var middle = (trees[i].Axis+trees[j].Axis)*.5f;
                    if ((data.MaskAt(middle)&LayoutMask.Water) == 0) continue;
                    if (river.Exists(p => LayoutGeometry.Distance(p,middle) < s.RiverLianaSpacing)) continue;
                    if (!Link(i,j,true)) continue;
                    river.Add(middle);
                    break;
                }
            }
            for (int i = 0; i < trees.Count; i++)
            {
                float chance = s.LianaChance*(.8f+.45f*Zone(trees[i].Point));
                Around(i,4,15.5f);
                for (int wanted = 0; wanted < 2; wanted++)
                {
                    if (rng.Unit() > chance) break;
                    for (int tries = 0; tries < 6 && near.Count > 0; tries++)
                    {
                        int j = near[rng.Range(0,near.Count)];
                        if (links[i] < 4 && links[j] < 4 && Link(i,j,false)) break;
                    }
                }
            }
        }

        // The middle of the wood at a height above the tree's foot, including curve and lean.
        private Vector3 TrunkAt(Placement tree, float height) => TrunkAt(tree,height,out _);
        private Vector3 TrunkAt(Placement tree, float height, out float radius)
        {
            var c = kit[tree.Id].Trunk.center*tree.Scale;
            radius = tree.Girth;
            foreach (var shape in s.TrunkShapes)
            {
                if (shape.Slot != tree.Id) continue;
                float at = Mathf.Clamp01(height/(shape.Height*tree.Scale))*(shape.Rings.Length-1);
                int i = Mathf.Min((int)at,shape.Rings.Length-2);
                var ring = Vector3.Lerp(shape.Rings[i],shape.Rings[i+1],at-i)*tree.Scale;
                c = new Vector3(ring.x,0,ring.y);
                radius = ring.z;
                break;
            }
            return tree.Point+Quaternion.Euler(tree.Pitch,tree.Yaw,tree.Roll)*new Vector3(c.x,height,c.z);
        }

        private bool TryLiana(LayoutRandom rng, int i, int j, bool overWater, out Liana result)
        {
            result = default;
            float distance = LayoutGeometry.Distance(trees[i].Axis,trees[j].Axis);
            float High(Placement tree)
            {
                float top = kit[tree.Id].Trunk.max.y*tree.Scale;
                return top*rng.Range(overWater ? .72f : .45f,.98f);
            }
            for (int tries = 0; tries < 6; tries++)
            {
                var a = TrunkAt(trees[i],High(trees[i]));
                var b = TrunkAt(trees[j],High(trees[j]));
                if (Mathf.Abs(a.y-b.y) > distance*.6f) continue;
                float sag = distance*(overWater ? rng.Range(.08f,.15f) : rng.Range(.1f,.29f));
                int shape = 0;
                float best = float.MaxValue;
                for (int k = 0; k < LianaKit.Spans.Length; k++)
                {
                    var span = LianaKit.Spans[k];
                    float score = 2*Mathf.Abs(Mathf.Log(distance/span.Length))+Mathf.Abs(Mathf.Log(sag/span.Sag));
                    if (score < best) { best = score; shape = k; }
                }
                // Sag also scales the vine's thickness, so it only stretches a little.
                float scale = Mathf.Clamp(sag/LianaKit.Spans[shape].Sag,.75f,1.35f);
                sag = scale*LianaKit.Spans[shape].Sag;
                if (!LianaClear(i,j,a,b,sag)) continue;
                var across = b-a;
                across.y = 0;
                var side = Vector3.Cross(Vector3.up,across).normalized;
                var matrix = Matrix4x4.identity;
                matrix.SetColumn(0,side*scale);
                matrix.SetColumn(1,Vector3.up*scale);
                Vector4 along = (b-a)/LianaKit.Spans[shape].Length;
                matrix.SetColumn(2,along);
                matrix.SetColumn(3,new Vector4(a.x,a.y,a.z,1));
                result = new Liana { From = i, To = j, Shape = shape, A = a, B = b, Sag = sag, River = overWater, Matrix = matrix };
                return true;
            }
            return false;
        }

        private static Vector3 LianaPoint(Vector3 a, Vector3 b, float sag, float t) =>
            Vector3.Lerp(a,b,t)-Vector3.up*(sag*4*t*(1-t));

        // Lowest height a liana may reach here, or +infinity where none may pass.
        private float LianaFloor(Vector3 p, float margin = 0)
        {
            if (p.x < 1+margin || p.z < 1+margin || p.x > data.MapSize.x-1-margin || p.z > data.MapSize.y-1-margin) return float.PositiveInfinity;
            if (LayoutGeometry.Distance(p,data.StartCenter) < s.ClearingRadius+1+margin ||
                !HouseClear(p,Env.VineA,1,.8f+margin)) return float.PositiveInfinity;
            float ground = Ground(p);
            if (margin > 0)
                foreach (var beside in new[] { Vector3.right,Vector3.left,Vector3.forward,Vector3.back })
                    ground = Mathf.Max(ground,Ground(p+beside*.7f));
            float floor = ground+(Sample(trail,p) < 1.5f+margin || Sample(route,p) < .5f+margin ? TrailRoom : HeadRoom);
            if (Sample(water,p) < .5f+margin) floor = Mathf.Max(floor,s.WaterLevel+BoatRoom);
            foreach (var c in data.Crossings)
            {
                var q = Quaternion.Inverse(c.Rotation)*(p-c.Center);
                if (Mathf.Abs(q.x) < c.Width/2+1+margin && Mathf.Abs(q.z) < c.Length/2+1+margin)
                    floor = Mathf.Max(floor,Mathf.Max(c.Center.y,owner.Plan.Surface(p))+TrailRoom);
            }
            return floor;
        }

        private bool LianaClear(int i, int j, Vector3 a, Vector3 b, float sag)
        {
            // The trunks first: that is quicker.
            float left = Mathf.Min(a.x,b.x)-6, right = Mathf.Max(a.x,b.x)+6, front = Mathf.Min(a.z,b.z)-6, back = Mathf.Max(a.z,b.z)+6;
            float halfSpan = Mathf.Max(right-left,back-front)*.5f;
            foreach (var neighbour in treeNeighbours.Near((a+b)*.5f,halfSpan))
            {
                int k = neighbour.Index;
                var at = axes[k].Center; if (at.x < left || at.x > right || at.z < front || at.z > back || k == i || k == j) continue;
                float gap = LayoutGeometry.SegmentDistance(trees[k].Axis,a,b,out _);
                if (gap < trees[k].Girth+.35f) return false;
            }
            // Nor across the way of somebody on a vine over the river.
            foreach (var c in crossings) if (Crosses(a,b,c.A.Knot,c.B.Knot) || VineGap((a+b)*.5f) < 1.2f) return false;
            const int steps = 24;
            for (int k = 0; k <= steps; k++)
            {
                var p = LianaPoint(a,b,sag,(float)k/steps);
                if (p.y-Hanging < LianaFloor(p,Aside)) return false;
            }
            return true;
        }

        private static bool Crosses(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float Turn(Vector3 p, Vector3 q, Vector3 r) => (q.x-p.x)*(r.z-p.z)-(q.z-p.z)*(r.x-p.x);
            return Turn(a,b,c)*Turn(a,b,d) < 0 && Turn(c,d,a)*Turn(c,d,b) < 0;
        }

        // A turn of vine around the trunk hides where the liana enters the wood.
        private void Wrap(int index, Vector3 end, Vector3 towards, System.Action<Mesh,Vector3,Matrix4x4> draw)
        {
            var tree = trees[index];
            var center = TrunkAt(tree,end.y-tree.Point.y,out float radius);
            radius += .05f;
            int shape = 0;
            for (int k = 1; k < coils.Length; k++)
                if (Mathf.Abs(LianaKit.Coils[k]-radius) < Mathf.Abs(LianaKit.Coils[shape]-radius)) shape = k;
            towards.y = 0;
            float scale = radius/LianaKit.Coils[shape];
            for (int k = 0; k < coils[shape].subMeshCount; k++) coilTriangles += coils[shape].GetIndexCount(k)/3;
            draw(coils[shape],center,Matrix4x4.TRS(center,Quaternion.LookRotation(towards),new Vector3(scale,1,scale)));
        }

        private void LooseEnds(LayoutRandom rng, Liana liana, System.Action<Mesh,Vector3,Matrix4x4> draw)
        {
            for (int k = rng.Unit() < .5f ? rng.Range(1,3) : 0; k > 0; k--)
            {
                var p = LianaPoint(liana.A,liana.B,liana.Sag,rng.Range(.14f,.86f));
                int shape = rng.Range(0,drops.Length);
                float stretch = rng.Range(.8f,1.3f), width = rng.Range(.55f,.8f), yaw = rng.Unit()*360;
                if (p.y-LianaKit.Drops[shape]*stretch-.15f < LianaFloor(p,Aside)) continue;
                var matrix = Matrix4x4.TRS(p,Quaternion.Euler(0,yaw,0),new Vector3(width,stretch,width));
                lianaDrops.Add((shape,matrix)); dropFrom.Add(lianas.Count-1);
                draw(drops[shape],p,matrix);
                Mix(shape);
                Mix(Mathf.RoundToInt(p.x*1000));
                Mix(Mathf.RoundToInt(p.y*1000));
                Mix(Mathf.RoundToInt(p.z*1000));
                Mix(Mathf.RoundToInt(yaw*100));
                Mix(Mathf.RoundToInt(stretch*1000));
            }
        }

        // Measures the bent meshes themselves, not the curves they were planned with.
        private void ValidateLianas(RainforestValidationResult result)
        {
            int loose = 0, low = 0, over = 0, joined = 0;
            long triangles = coilTriangles;
            string where = "";
            float worst = float.MaxValue, boat = float.MaxValue;
            var linked = new HashSet<int>();
            var vertices = new Dictionary<Mesh,Vector3[]>();
            void Measure(Mesh mesh, Matrix4x4 matrix)
            {
                if (!vertices.TryGetValue(mesh,out var points)) vertices.Add(mesh,points = mesh.vertices);
                for (int i = 0; i < mesh.subMeshCount; i++) triangles += mesh.GetIndexCount(i)/3;
                float spare = float.MaxValue;
                Vector3 tight = default;
                for (int i = 0; i < points.Length; i += 11)
                {
                    var p = matrix.MultiplyPoint3x4(points[i]);
                    float room = p.y-LianaFloor(p);
                    if (room < spare) { spare = room; tight = p; }
                    if (Sample(water,p) < 0) boat = Mathf.Min(boat,p.y-s.WaterLevel);
                }
                worst = Mathf.Min(worst,spare);
                // Leaf tips may dip a hand's width into the allowance.
                if (spare >= -.15f) return;
                low++;
                where += $" [{mesh.name} at {tight:F1}, ground {Ground(tight):F1}, trail {Sample(trail,tight):F1}, route {Sample(route,tight):F1}, water {Sample(water,tight):F1}, floor {LianaFloor(tight):F1}]";
            }
            foreach (var liana in lianas)
            {
                float length = LianaKit.Spans[liana.Shape].Length;
                foreach (var (index,point) in new[] { (liana.From,liana.Matrix.MultiplyPoint3x4(Vector3.zero)),
                    (liana.To,liana.Matrix.MultiplyPoint3x4(Vector3.forward*length)) })
                {
                    var tree = trees[index];
                    float height = point.y-tree.Point.y;
                    if (LayoutGeometry.Distance(point,TrunkAt(tree,height,out float wood)) > wood*.6f ||
                        height > kit[tree.Id].Trunk.max.y*tree.Scale+.5f) loose++;
                    linked.Add(index);
                }
                if (liana.River) over++;
                Measure(ropes[liana.Shape],liana.Matrix);
            }
            foreach (var (shape,matrix) in lianaDrops) Measure(drops[shape],matrix);
            joined = linked.Count;
            result.Check("lianas between trees",lianas.Count >= 250 && lianas.Count <= 1600 && over > 0,
                $"{lianas.Count} lianas join {joined}/{trees.Count} trees, {over} across the river, {lianaDrops.Count} loose ends, " +
                $"{triangles/1000000f:F1}M triangles before culling, {(s.LianaPiece ? s.LianaPiece.name : "stand-in piece")}");
            result.Check("lianas held at both ends",loose == 0,$"loose ends={loose}");
            result.Check("lianas above heads, trails and boats",low == 0,
                $"too low={low}, least spare height={worst:F2} m, lowest over water={boat:F2} m{where}");
        }

#if UNITY_EDITOR
        // Eye-level views of a busy spot in the forest and of the river from the middle of the water.
        public void PreviewLianas(List<(string,Vector3,Vector3)> shots)
        {
            void Best(string name, bool river)
            {
                float most = -1;
                Vector3 eye = default, look = default;
                foreach (var center in lianas)
                {
                    if (center.River != river) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        var forward = Heading(k*45);
                        var p = (center.A+center.B)*.5f-forward*11;
                        bool wet = (data.MaskAt(p)&LayoutMask.Water) != 0;
                        if (wet != river || LianaFloor(p) > 1000) continue;
                        if (trees.Exists(t => LayoutGeometry.Distance(t.Axis,p) < t.Girth+2)) continue;
                        float score = 0;
                        foreach (var other in lianas)
                        {
                            var d = (other.A+other.B)*.5f-p;
                            d.y = 0;
                            if (d.magnitude > 4 && d.magnitude < 26 && Vector3.Dot(d.normalized,forward) > .8f) score += 1-d.magnitude/40;
                        }
                        if (score <= most) continue;
                        most = score; eye = p; look = forward+Vector3.up*.2f;
                    }
                }
                if (most >= 0) shots.Add((name,eye,look));
            }
            Best("eye-lianas",false);
            Best("eye-lianas-river",true);
        }
#endif
    }
}
