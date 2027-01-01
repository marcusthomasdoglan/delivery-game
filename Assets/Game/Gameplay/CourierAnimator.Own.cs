using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryGame.Gameplay
{
    // What players see of themselves: the whole body below the neck, and hands that really hold whatever is in view.
    // The courier is short with a round belly that would hide the legs from above. So the own body is slimmer, a little larger, and its legs stand ahead.
    public sealed partial class CourierAnimator
    {
        [Header("Own view")]
        [Tooltip("Metres behind the eyes, and how much larger than others see it: on foot, sitting, and hanging on a vine.")]
        [SerializeField] private Vector2 ownStanding = new Vector2(.14f, 1.25f);
        [SerializeField] private Vector2 ownSeated = new Vector2(.14f, 1.1f), ownHanging = new Vector2(.14f, 1.1f);
        [Tooltip("The own body only: depth and width of the belly, and metres its feet stand ahead of it.")]
        [SerializeField] private Vector3 ownShape = new Vector3(.5f, .8f, .2f);
        [Tooltip("How far around their feet players press the low plants flat.")]
        [SerializeField, Min(0)] private float tread = .85f;
        [Tooltip("How far an arm may stretch to what it holds: in the own view, where the shoulder is never seen, and for the others.")]
        [SerializeField, Min(1)] private float ownReach = 2.6f, otherReach = 1.35f;
        private readonly Vector3[] armRest = new Vector3[4], held = new Vector3[2];
        private readonly float[] grips = new float[2];
        private bool rested, stretched;
        private SkinnedMeshRenderer ownBody;
        private HandLight handLight;
        private Vector2 ownPlace = new Vector2(0, 1);
        private Vector3 size;

        private bool Own => player != null && player.IsSpawned && player.IsOwner;

        private void StepBack()
        {
            if (Own) PlaceOwn(Vector2.MoveTowards(ownPlace, player.IsSeated ? ownSeated : player.IsClimbing ? ownHanging : ownStanding, 1.5f * Time.deltaTime));
            else if (ownPlace.y != 1) PlaceOwn(new Vector2(0, 1));
            ShowOwnBody(Own);
            if (Own) { Tread(tread); if (!player.IsSeated && !player.IsClimbing) Upright(transform.rotation); }
        }
        // Who runs leans forward, and would only see their own collar. In the own view the back stays straight. Also used by editor pictures.
        internal void Upright(Quaternion facing)
        {
            if (spine == null) return;
            var up = Quaternion.Inverse(facing) * (head.position - spine.position); float leaning = Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg + 6;
            if (leaning > 0) spine.rotation = Quaternion.AngleAxis(-leaning, facing * Vector3.right) * spine.rotation;
        }
        // Low plants lie down where somebody stands and rise again behind them. ForestWind.hlsl does the bending.
        private static readonly Vector4[] feet = new Vector4[8];
        private static readonly int FeetId = Shader.PropertyToID("_ForestFeet");
        private static void Tread(float around)
        {
            int n = 0;
            foreach (var who in FirstPersonPlayer.Active)
            {
                if (who == null || !who.IsSpawned || n + 2 > feet.Length) continue;
                bool stands = who.IsAlive && !who.IsSeated && !who.IsClimbing; var at = who.transform.position; Vector3 behind = feet[n + 1];
                if (feet[n + 1].w <= 0 || (behind - at).sqrMagnitude > 9) behind = at;
                behind = Vector3.Lerp(behind, at, 1 - Mathf.Exp(-2.2f * Time.deltaTime));
                feet[n++] = new Vector4(at.x, at.y, at.z, stands ? around : 0); feet[n++] = new Vector4(behind.x, behind.y, behind.z, stands ? around * .8f : 0);
            }
            while (n < feet.Length) feet[n++] = Vector4.zero;
            Shader.SetGlobalVectorArray(FeetId, feet);
        }
        internal void PlaceOwn(Vector2 place)
        {
            if (size == Vector3.zero) size = transform.localScale;
            ownPlace = place; transform.localScale = size * place.y; transform.localPosition = new Vector3(0, 0, -place.x);
        }

        // Hands on the package and on the light, for the own view and for everybody who watches.
        private void HoldThings()
        {
            if (spine == null) return;
            if (handLight == null) handLight = player.GetComponent<HandLight>();
            bool free = player.IsSpawned && player.IsAlive && !IsRowing && !player.IsClimbing; bool own = player.IsOwner;
            bool left = false, right = false; var item = free && own ? hands.HeldPackage : null;
            if (item != null) { item.Grips(player.PlayerCamera.transform, out held[0], out held[1]); left = right = true; }
            if (free && handLight != null && handLight.Grip(out var at, out bool rightHand) && (own || !rightHand || !hands.IsHoldingPackage))
            {
                held[rightHand ? 1 : 0] = at; if (rightHand) right = true; else left = true;
            }
            for (int side = 0; side < 2; side++)
            {
                grips[side] = Mathf.MoveTowards(grips[side], (side == 0 ? left : right) ? 1 : 0, 9 * Time.deltaTime);
                if (side == 0 ? left : right) Hold(side, held[side], grips[side], own);
            }
        }
        // Puts a hand on something. Also used by editor pictures.
        internal void Hold(int side, Vector3 target, float amount, bool own)
        {
            if (spine == null) FindBones();
            var facing = transform.rotation; float out_ = side == 0 ? -1 : 1;
            Stretch(side, target, facing * (own ? new Vector3(out_, -.5f, -.1f) : new Vector3(out_ * .8f, -1, -.2f)), amount, own ? ownReach : otherReach);
        }
        // Bends the arm towards the target, and makes it longer if it does not get there.
        private void Stretch(int side, Vector3 target, Vector3 elbow, float amount, float longest, float slack = 1.04f)
        {
            if (!rested) { for (int i = 0; i < 2; i++) { armRest[i * 2] = arms[i * 3 + 1].localPosition; armRest[i * 2 + 1] = arms[i * 3 + 2].localPosition; } rested = true; }
            Transform upper = arms[side * 3], lower = arms[side * 3 + 1], hand = arms[side * 3 + 2];
            float length = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position) + Reach, far = Vector3.Distance(upper.position, target);
            float longer = Mathf.Lerp(1, Mathf.Clamp(far / length * slack, 1, longest), amount);
            if (longer > 1) { lower.localPosition = armRest[side * 2] * longer; hand.localPosition = armRest[side * 2 + 1] * longer; stretched = true; }
            Bend(upper, lower, hand, target, elbow, amount);
        }
        private void Unstretch()
        {
            if (!stretched) return;
            for (int i = 0; i < 2; i++) { arms[i * 3 + 1].localPosition = armRest[i * 2]; arms[i * 3 + 2].localPosition = armRest[i * 2 + 1]; }
            stretched = false;
        }

        private const float domeWider = 1.15f;
        // The body mesh of the others also casts the own shadow. This is a copy without the head, drawn for the own eyes only.
        public void ShowOwnBody(bool show)
        {
            if (ownBody != null) { if (ownBody.enabled != show) ownBody.enabled = show; return; }
            if (!show) return;
            if (spine == null) FindBones();
            var body = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (body == null || head == null || !body.sharedMesh.isReadable) return;
            ownBody = new GameObject("OwnBody").AddComponent<SkinnedMeshRenderer>();
            ownBody.transform.SetParent(body.transform.parent, false); ownBody.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
            ownBody.sharedMesh = Headless(body, head, transform, ownShape); ownBody.bones = body.bones; ownBody.rootBone = body.rootBone; ownBody.sharedMaterials = body.sharedMaterials;
            ownBody.localBounds = body.localBounds; ownBody.updateWhenOffscreen = true; ownBody.shadowCastingMode = ShadowCastingMode.Off;
            var colors = new MaterialPropertyBlock(); body.GetPropertyBlock(colors); ownBody.SetPropertyBlock(colors);
        }
        private void OnDestroy() { if (ownBody != null) Destroy(ownBody.sharedMesh); }

        // Takes the head off and closes the collar with a dome in the colour of the jacket.
        private Mesh Headless(SkinnedMeshRenderer body, Transform head, Transform root, Vector3 shape)
        {
            var above = new HashSet<int>();
            for (int i = 0; i < body.bones.Length; i++) if (body.bones[i] != null && body.bones[i].IsChildOf(head)) above.Add(i);
            var mesh = Instantiate(body.sharedMesh); mesh.name = body.sharedMesh.name + " without head";
            var weights = mesh.boneWeights; var points = new List<Vector3>(); mesh.GetVertices(points); var uv = new List<Vector2>(); mesh.GetUVs(0, uv); var normals = new List<Vector3>(); mesh.GetNormals(normals); var tangents = new List<Vector4>(); mesh.GetTangents(tangents);
            float Share(HashSet<int> bones, int v) { var w = weights[v]; return (bones.Contains(w.boneIndex0) ? w.weight0 : 0) + (bones.Contains(w.boneIndex1) ? w.weight1 : 0) + (bones.Contains(w.boneIndex2) ? w.weight2 : 0) + (bones.Contains(w.boneIndex3) ? w.weight3 : 0); }
            Vector3 Rest(Vector3 p) => root.InverseTransformPoint(body.transform.TransformPoint(p));
            // Slimmer, with the feet ahead. In the pose the model was made in, the spine stands straight and the arms are spread.
            var limbs = new HashSet<int>(); for (int i = 0; i < body.bones.Length; i++) if (body.bones[i] != null && (body.bones[i].IsChildOf(arms[0]) || body.bones[i].IsChildOf(arms[3]))) limbs.Add(i);
            float back = Rest(mesh.bindposes[System.Array.IndexOf(body.bones, spine)].inverse.GetColumn(3)).z;
            for (int i = 0; i < points.Count; i++)
            {
                float torso = 1 - Share(limbs, i) - Share(above, i); if (torso <= 0) continue;
                var p = Rest(points[i]); float low = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.06f, .36f, p.y)), belly = torso * Mathf.InverseLerp(.18f, .34f, p.y), waist = belly * (1 - Mathf.InverseLerp(.5f, .66f, p.y));
                float deep = Mathf.Lerp(1, shape.x, belly), wide = Mathf.Lerp(1, shape.y, waist);
                p = new Vector3(p.x * wide, p.y, back + (p.z - back) * deep + shape.z * low * torso);
                points[i] = body.transform.InverseTransformPoint(root.TransformPoint(p));
                var n = root.InverseTransformDirection(body.transform.TransformDirection(normals[i])); n = new Vector3(n.x / wide, n.y, n.z / deep).normalized;
                normals[i] = body.transform.InverseTransformDirection(root.TransformDirection(n));
            }
            // Corners in the same place count as one, whatever their texture.
            var ids = new Dictionary<Vector3Int, int>(); var same = new int[points.Count];
            for (int i = 0; i < points.Count; i++) { var key = Vector3Int.RoundToInt(points[i] * 20000 / Mathf.Max(.001f, body.sharedMesh.bounds.size.magnitude)); if (!ids.TryGetValue(key, out same[i])) ids[key] = same[i] = i; }
            var kept = new List<List<int>>(); var cut = new HashSet<(int, int)>();
            for (int part = 0; part < mesh.subMeshCount; part++)
            {
                var all = mesh.GetTriangles(part); var keep = new List<int>(); kept.Add(keep);
                for (int i = 0; i < all.Length; i += 3)
                {
                    int a = all[i], b = all[i + 1], c = all[i + 2];
                    if (Share(above, a) + Share(above, b) + Share(above, c) < 1.5f) { keep.Add(a); keep.Add(b); keep.Add(c); }
                    else { cut.Add((same[a], same[b])); cut.Add((same[b], same[c])); cut.Add((same[c], same[a])); }
                }
            }
            // The rim: edges of what is left that the head was joined to.
            int jacket = 0; float best = float.MaxValue; var middle = Vector3.zero; var rim = new List<(int a, int b)>();
            foreach (var keep in kept) for (int i = 0; i < keep.Count; i += 3) for (int e = 0; e < 3; e++)
            {
                int a = keep[i + e], b = keep[i + (e + 1) % 3]; if (cut.Contains((same[b], same[a]))) { rim.Add((a, b)); middle += points[a]; }
            }
            if (rim.Count > 2)
            {
                middle /= rim.Count;
                // A plain spot of the jacket: on the back, beside the strap, a little below the collar.
                var collar = Rest(middle);
                for (int i = 0; i < weights.Length; i++)
                {
                    if (Share(above, i) > .2f) continue; var p = Rest(points[i]); float off = Mathf.Abs(p.x - .1f) * 2 + Mathf.Abs(p.y - collar.y + .09f) * 2 + p.z;
                    if (off < best) { best = off; jacket = i; }
                }
                var all = new List<BoneWeight>(weights); var lid = kept[0]; float bottom = float.MaxValue, top = float.MinValue; var radius = new Vector2();
                foreach (var (a, _) in rim)
                {
                    var p = Rest(points[a]); bottom = Mathf.Min(bottom, p.y); top = Mathf.Max(top, p.y);
                    radius = Vector2.Max(radius, new Vector2(Mathf.Abs(p.x - collar.x), Mathf.Abs(p.z - collar.z)));
                }
                radius *= domeWider; bottom -= .02f; float high = top - bottom + .015f;
                const int around = 24, rings = 6; int first = points.Count;
                for (int ring = 0; ring <= rings; ring++) for (int i = 0; i < around; i++)
                {
                    float tilt = ring * Mathf.PI / 2 / rings, turn = i * Mathf.PI * 2 / around; var unit = new Vector3(Mathf.Sin(tilt) * Mathf.Cos(turn), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(turn));
                    points.Add(body.transform.InverseTransformPoint(root.TransformPoint(new Vector3(collar.x + unit.x * radius.x, bottom + unit.y * high, collar.z + unit.z * radius.y))));
                    var n = new Vector3(unit.x / radius.x, unit.y / high, unit.z / radius.y).normalized;
                    normals.Add(body.transform.InverseTransformDirection(root.TransformDirection(n))); uv.Add(uv[jacket]); if (tangents.Count > 0) tangents.Add(tangents[jacket]); all.Add(weights[jacket]);
                    if (ring == 0) continue;
                    int a = first + (ring - 1) * around + i, b = first + (ring - 1) * around + (i + 1) % around, c = a + around, d = b + around;
                    lid.Add(a); lid.Add(d); lid.Add(c); lid.Add(a); lid.Add(b); lid.Add(d);
                }
                mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.SetNormals(normals); if (tangents.Count > 0) mesh.SetTangents(tangents); mesh.boneWeights = all.ToArray();
            }
            else { mesh.SetVertices(points); mesh.SetNormals(normals); }
            for (int part = 0; part < kept.Count; part++) mesh.SetTriangles(kept[part], part);
            return mesh;
        }
    }
}
