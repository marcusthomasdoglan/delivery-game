using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    // Prepares the feet of the trees, stumps and root clusters for bumpy ground. Where the art shows air under a root, the
    // underside is drawn down into the soil, so that the root itself tapers into the ground. One kind of tree gets taller
    // roots instead, with room for a player under the trunk. ForestDressing.Roots.cs then bends the feet to the terrain.
    public static class RootSetup
    {
        private const int Sectors = 24;
        private const float Cut = .1f;
        // Buried: how deep the foot goes into the ground. Under: a face that looks down this much is an underside.
        private const float Buried = .6f, Under = -.25f, BodyTop = 3.2f, BodyGrid = .13f;
        // Up to StretchTop the walk-under tree is stretched by OpenLift. The smallest tree still has room for a standing player.
        internal const float OpenLift = .9f, StretchTop = 1.9f;
        internal const string AssetPath = RainforestSetup.Root+"/Settings/TreeRoots.asset";

        [MenuItem("Delivery Game/World/Measure tree roots")]
        public static void Measure()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(RainforestSetup.SettingsPath);
            Fill(settings); AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        internal static void Fill(RainforestMapSettings settings)
        {
            var shapes = new List<RootShape>(); var fields = new SerializedObject(settings);
            for (int i = 0; i < ForestKit.Slots.Length; i++)
            {
                string name = ForestKit.Slots[i];
                if (!name.Contains("Tree_") && !name.Contains("Palm_") && !name.Contains("Stump_") && !name.Contains("RootCluster_")) continue;
                var prefab = fields.FindProperty(ForestKit.Slots[i]).objectReferenceValue as GameObject;
                if (prefab) shapes.Add(Shape(i,prefab));
            }
            foreach (var old in AssetDatabase.LoadAllAssetsAtPath(AssetPath)) if (old is Mesh) Object.DestroyImmediate(old,true);
            foreach (var shape in shapes) foreach (var mesh in new[] { shape.Model, shape.Body })
            {
                if (AssetDatabase.LoadMainAssetAtPath(AssetPath) == null) AssetDatabase.CreateAsset(mesh,AssetPath);
                else AssetDatabase.AddObjectToAsset(mesh,AssetPath);
            }
            settings.RootShapes = shapes.ToArray(); EditorUtility.SetDirty(settings);
        }

        internal static RootShape Shape(int slot, GameObject prefab)
        {
            Read(prefab,out var points,out var normals,out var uv,out var triangles);
            var shape = new RootShape { Slot = slot, Open = prefab.name == "PF_Env_CanopyTree_A" };
            // The widest solid foot stands a little deeper, for hollows between two roots.
            shape.Lift = shape.Open ? OpenLift : prefab.name == "PF_Env_CanopyTree_B" ? -.2f : 0;
            // Corners are split where the texture has a seam. Corners at the same place must move together.
            var place = new Dictionary<Vector3Int,int>(); var weld = new int[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                var key = Vector3Int.RoundToInt(points[i]*2000);
                if (!place.TryGetValue(key,out weld[i])) place[key] = weld[i] = i;
            }
            var cut = new HashSet<int>();
            if (shape.Open) cut = Thin(points,triangles,weld,out shape.Tips); else shape.Tips = Tips(points,triangles);
            var wood = Wood(points,triangles,weld);
            // Corners on the underside of a root.
            var under = new HashSet<int>(); var around = new Dictionary<int,Vector3>();
            float top = shape.Open ? .3f : UnderTop(prefab.name);
            for (int t = 0; t < wood.Count; t += 3)
            {
                var n = Vector3.Cross(points[wood[t+1]]-points[wood[t]],points[wood[t+2]]-points[wood[t]]);
                for (int c = 0; c < 3; c++)
                {
                    int w = weld[wood[t+c]]; around.TryGetValue(w,out var sum); around[w] = sum+new Vector3(n.x,0,n.z);
                    if (n.normalized.y < Under && points[w].y < top) under.Add(w);
                }
            }
            var moved = new bool[points.Count]; var before = points.ToArray();
            for (int i = 0; i < points.Count; i++)
            {
                var p = before[i]; int w = weld[i];
                if (under.Contains(w))
                {
                    // Down into the soil, and a little outwards, so the root gets wider towards the ground.
                    p += Vector3.ClampMagnitude(around[w].normalized*(.16f*p.y),.22f); p.y = -Buried;
                }
                else if (p.y < .7f) p.y -= Buried*(1-Mathf.SmoothStep(0,1,p.y/.7f));
                if (shape.Open && before[i].y < StretchTop) p.y -= OpenLift*(1-Mathf.Max(0,before[i].y)/StretchTop);
                moved[i] = p != before[i] || cut.Contains(w); points[i] = p;
            }
            // New light for the parts that changed.
            var faces = new Vector3[points.Count];
            for (int t = 0; t < triangles.Count; t += 3)
            {
                var n = Vector3.Cross(points[triangles[t+1]]-points[triangles[t]],points[triangles[t+2]]-points[triangles[t]]);
                for (int c = 0; c < 3; c++) faces[weld[triangles[t+c]]] += n;
            }
            for (int i = 0; i < points.Count; i++) if (moved[i] && faces[weld[i]].sqrMagnitude > 0) normals[i] = faces[weld[i]].normalized;
            shape.Model = Make(prefab.name+"_Roots",points,normals,uv,triangles);
            shape.Body = Body(prefab.name,points,wood);
            Debug.Log($"ROOTS {prefab.name}: {shape.Tips.Length} tips, {under.Count} corners drawn down, wood {wood.Count/3} of {triangles.Count/3} triangles, body {shape.Body.triangles.Length/3}");
            return shape;
        }

        // Between some of the many legs in the art a player gets stuck. Of two legs closer than LegsApart, up to the height of
        // a head, the thinner one goes: it is pulled up to where it leaves the trunk or a leg that stays, and ends in a short stump.
        private const float LegsApart = .9f, HeadHeight = .9f, FootCut = .28f, HighestCut = 1.5f;
        private static HashSet<int> Thin(List<Vector3> points, List<int> triangles, int[] weld, out Vector3[] tips)
        {
            var links = new HashSet<(int,int)>();
            for (int k = 0; k < triangles.Count; k++) { int a = weld[triangles[k]], b = weld[triangles[Next(k)]]; if (a != b) links.Add(a < b ? (a,b) : (b,a)); }
            // The pieces of the tree below a height.
            int[] Pieces(float height)
            {
                var parent = Enumerable.Range(0,points.Count).ToArray();
                int Top(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                foreach (var (a,b) in links) if (points[a].y < height && points[b].y < height) parent[Top(a)] = Top(b);
                return Enumerable.Range(0,points.Count).Select(i => points[weld[i]].y < height ? Top(weld[i]) : -1).ToArray();
            }
            var levels = new List<int[]>(); var heights = new List<float>();
            for (float h = HighestCut; h >= FootCut; h -= .06f) { heights.Add(h); levels.Add(Pieces(h)); }
            // Everything that hangs down: from low to high, each piece without an end that is known already. Many do not reach the ground.
            var feet = new List<(int Id, Bounds Box)>();
            for (int l = levels.Count-1; l >= 0; l--)
            {
                var piece = levels[l]; var known = new HashSet<int>(feet.Select(f => piece[f.Id]));
                foreach (var g in Enumerable.Range(0,points.Count).Where(i => weld[i] == i && piece[i] >= 0 && !known.Contains(piece[i])).GroupBy(i => piece[i]).ToList())
                {
                    var box = new Bounds(points[g.First()],Vector3.zero); foreach (int i in g) box.Encapsulate(points[i]);
                    feet.Add((g.OrderBy(i => points[i].y).First(),box));
                }
            }
            // The outline of each leg at several heights, and which piece it is part of there.
            var slices = new List<(int[] Piece, Dictionary<int,List<Vector2>> Outline)>();
            for (float h = .06f; h <= HeadHeight; h += .07f)
            {
                var piece = Pieces(h); var outline = new Dictionary<int,List<Vector2>>();
                foreach (var link in links)
                {
                    var (a,b) = points[link.Item1].y < points[link.Item2].y ? link : (link.Item2,link.Item1);
                    if (points[a].y >= h || points[b].y < h) continue;
                    var p = Vector3.Lerp(points[a],points[b],(h-points[a].y)/(points[b].y-points[a].y));
                    if (!outline.TryGetValue(piece[a],out var list)) outline[piece[a]] = list = new List<Vector2>();
                    list.Add(new Vector2(p.x,p.z));
                }
                slices.Add((piece,outline));
            }
            List<Vector2> Leg(int id) => slices.Where(s => s.Piece[id] >= 0 && s.Outline.ContainsKey(s.Piece[id])).SelectMany(s => s.Outline[s.Piece[id]]).ToList();
            var stay = new List<(int Id, Bounds Box, List<Vector2> Leg)>();
            foreach (var foot in feet.Where(f => f.Box.min.y < .3f).OrderByDescending(f => Mathf.Min(f.Box.size.x,.6f)*Mathf.Min(f.Box.size.z,.6f)*(1+Flat(f.Box.center))))
            {
                var leg = Leg(foot.Id);
                if (leg.Count > 0 && stay.All(o => !slices.Any(s => s.Piece[o.Id] >= 0 && s.Piece[o.Id] == s.Piece[foot.Id]) &&
                    leg.All(p => o.Leg.All(q => (p-q).sqrMagnitude > LegsApart*LegsApart)))) stay.Add((foot.Id,foot.Box,leg));
            }
            var cut = new HashSet<int>(); var target = new Dictionary<int,Vector3>();
            foreach (var foot in feet)
            {
                if (stay.Any(o => o.Id == foot.Id)) continue;
                for (int l = 0; l < levels.Count; l++)
                {
                    var piece = levels[l]; int mine = piece[foot.Id]; if (stay.Any(o => piece[o.Id] == mine)) continue;
                    var all = Enumerable.Range(0,points.Count).Where(i => weld[i] == i && piece[i] == mine).ToList();
                    var inside = new HashSet<int>(all); var rim = new HashSet<int>();
                    foreach (var (a,b) in links) { if (inside.Contains(a) && !inside.Contains(b)) rim.Add(b); if (inside.Contains(b) && !inside.Contains(a)) rim.Add(a); }
                    var end = Vector3.zero;
                    if (rim.Count > 0) { foreach (int i in rim) end += points[i]/rim.Count; end.y = Mathf.Max(end.y-.25f,Mathf.Min(end.y,1.25f)); }
                    else end = points[all.OrderByDescending(i => points[i].y).First()];
                    foreach (int i in all) { target[i] = end; cut.Add(i); } cut.UnionWith(rim);
                    break;
                }
            }
            tips = stay.Select(f => f.Box.center).ToArray();
            for (int i = 0; i < points.Count; i++) if (target.TryGetValue(weld[i],out var p)) points[i] = p;
            Debug.Log($"ROOTS legs: {feet.Count} feet, {stay.Count} stay: "+string.Join("; ",stay.Select(f => $"{f.Box.center} {f.Box.size}")));
            // Nothing is left of the triangles in between.
            var kept = new List<int>();
            for (int t = 0; t < triangles.Count; t += 3)
            {
                Vector3 a = points[triangles[t]], b = points[triangles[t+1]], c = points[triangles[t+2]];
                if (a != b && b != c && c != a) { kept.Add(triangles[t]); kept.Add(triangles[t+1]); kept.Add(triangles[t+2]); }
            }
            triangles.Clear(); triangles.AddRange(kept); return cut;
        }

        // How high above the ground the underside of a root may be and still be drawn down.
        // Branches, leaves and ledges further up are meant to hang free.
        private static float UnderTop(string name) => name.Contains("Canopy") ? 2.1f : name.Contains("Fig") ? 1.1f : name.Contains("RootCluster") ? .12f : .45f;

        private static void Read(GameObject prefab, out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uv, out List<int> triangles)
        {
            points = new List<Vector3>(); normals = new List<Vector3>(); uv = new List<Vector2>(); triangles = new List<int>();
            var group = prefab.GetComponent<LODGroup>();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (group && System.Array.IndexOf(group.GetLODs()[0].renderers,filter.GetComponent<Renderer>()) < 0) continue;
                var matrix = prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                int first = points.Count; var mesh = filter.sharedMesh;
                foreach (var v in mesh.vertices) points.Add(matrix.MultiplyPoint3x4(v));
                foreach (var n in mesh.normals) normals.Add(matrix.MultiplyVector(n).normalized);
                uv.AddRange(mesh.uv);
                foreach (int t in mesh.triangles) triangles.Add(first+t);
            }
        }

        // Leaves and moss are separate pieces that do not reach from the ground up into the trunk.
        private static List<int> Wood(List<Vector3> points, List<int> triangles, int[] weld)
        {
            var parent = Enumerable.Range(0,points.Count).ToArray();
            int Top(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int t = 0; t < triangles.Count; t += 3)
            {
                parent[Top(weld[triangles[t]])] = Top(weld[triangles[t+1]]); parent[Top(weld[triangles[t+1]])] = Top(weld[triangles[t+2]]);
            }
            var box = new Dictionary<int,Bounds>();
            for (int i = 0; i < points.Count; i++)
            {
                int k = Top(weld[i]);
                if (box.TryGetValue(k,out var b)) { b.Encapsulate(points[i]); box[k] = b; } else box[k] = new Bounds(points[i],Vector3.zero);
            }
            // Large enough to be a root, and starts at the ground.
            float ground = points.Min(p => p.y);
            bool Counts(Bounds b) => b.min.y < ground+.15f && b.size.magnitude > .9f;
            var result = new List<int>();
            for (int t = 0; t < triangles.Count; t += 3)
                if (Counts(box[Top(weld[triangles[t]])])) { result.Add(triangles[t]); result.Add(triangles[t+1]); result.Add(triangles[t+2]); }
            return result;
        }

        // Thinned out: a player cannot feel a hand's width, and every tree gets its own copy, bent to the ground.
        private static Mesh Body(string name, List<Vector3> points, List<int> wood)
        {
            var v = new List<Vector3>(); var tris = new List<int>(); var count = new List<int>(); var index = new Dictionary<Vector3Int,int>();
            int Corner(Vector3 p)
            {
                var key = Vector3Int.RoundToInt(p/BodyGrid);
                if (!index.TryGetValue(key,out int i)) { index[key] = i = v.Count; v.Add(Vector3.zero); count.Add(0); }
                v[i] += p; count[i]++; return i;
            }
            var seen = new HashSet<(int,int,int)>();
            for (int t = 0; t < wood.Count; t += 3)
            {
                Vector3 a = points[wood[t]], b = points[wood[t+1]], c = points[wood[t+2]];
                if (Mathf.Min(a.y,Mathf.Min(b.y,c.y)) > BodyTop) continue;
                int i = Corner(a), j = Corner(b), k = Corner(c); if (i == j || j == k || k == i) continue;
                while (i > j || i > k) (i,j,k) = (j,k,i);
                if (seen.Add((i,j,k))) { tris.Add(i); tris.Add(j); tris.Add(k); }
            }
            for (int i = 0; i < v.Count; i++) v[i] /= count[i];
            return Make(name+"_Body",v,null,null,tris);
        }

        private static Mesh Make(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); if (uv != null) mesh.SetUVs(0,uv); mesh.SetTriangles(tris,0);
            if (n != null) { mesh.SetNormals(n); mesh.RecalculateTangents(); }
            mesh.RecalculateBounds(); return mesh;
        }

        private static Vector3[] Tips(List<Vector3> v, List<int> t)
        {
            // The outline of the wood a hand above the ground. With that in the earth, the ends of the roots are in it too.
            var points = new List<Vector3>();
            for (int k = 0; k < t.Count; k++)
            {
                var p = v[t[k]]; var q = v[t[Next(k)]];
                if (p.y < Cut != q.y < Cut) points.Add(Vector3.Lerp(p,q,(Cut-p.y)/(q.y-p.y)));
            }
            var middle = Vector3.zero; foreach (var p in points) middle += p/points.Count;
            // The far end in every direction.
            var tips = new List<Vector3>();
            for (int k = 0; k < Sectors; k++)
            {
                float far = 0; Vector3 tip = default;
                foreach (var p in points) if (Sector(p-middle) == k && Flat(p-middle) > far) { far = Flat(p-middle); tip = p; }
                if (far > 0) tips.Add(tip);
            }
            return tips.ToArray();
        }
        private static int Next(int k) => k%3 == 2 ? k-2 : k+1;
        private static float Flat(Vector3 p) => new Vector2(p.x,p.z).magnitude;
        private static int Sector(Vector3 p) => Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(p.z,p.x)/(2*Mathf.PI),1)*Sectors)%Sectors;
    }
}
