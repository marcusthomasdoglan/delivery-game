using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // The moving parts of the head, and the silk it spits from its fangs. Worked out on every machine, like the legs.
    public sealed partial class BambooStalker
    {
        // Where the jaws and the feelers turn, on the model as it hangs: right jaw, left jaw, right feeler, left feeler.
        private static readonly Vector3[] Joints = { new Vector3(.3f, -.75f, 1.25f), new Vector3(-.3f, -.75f, 1.25f), new Vector3(.6f, -.45f, 1.5f), new Vector3(-.6f, -.45f, 1.5f) };
        private static readonly Vector3 FangTip = new Vector3(.2f, -1.4f, -.2f);
        private static Mesh rigged;
        private readonly Transform[] parts = new Transform[4];
        private float gape, life; private Vector3 eyeAt; private bool nearEye;

        // The model is one piece. Its jaws and feelers become movable by weights that fade out where they join the head.
        private void RigFace(GameObject body)
        {
            for (int i = 0; i < 4; i++) { parts[i] = new GameObject(i < 2 ? "Jaw" : "Feeler").transform; parts[i].SetParent(trunk, false); parts[i].localPosition = Joints[i]; }
            var filter = body.GetComponentInChildren<MeshFilter>(); if (filter == null || !filter.sharedMesh.isReadable) return;
            var bones = new[] { trunk, parts[0], parts[1], parts[2], parts[3] }; var place = filter.transform.localToWorldMatrix;
            if (rigged == null)
            {
                rigged = Instantiate(filter.sharedMesh); rigged.name = "StalkerHeadRigged";
                var points = rigged.vertices; var weights = new BoneWeight[points.Length]; var toTrunk = trunk.worldToLocalMatrix * place;
                for (int i = 0; i < points.Length; i++)
                {
                    var p = toTrunk.MultiplyPoint3x4(points[i]); float down = -p.y, wide = Mathf.Abs(p.x), front = p.z; int side = p.x > 0 ? 0 : 1;
                    float jaw = Fade(down, .6f, .9f) * Fade(wide, .75f, .6f) * Fade(front, 1.4f, 1.15f);
                    float feeler = Fade(down, front < .45f ? .85f : .5f, front < .45f ? 1 : .75f) * Fade(wide, .6f, .75f) * Fade(wide, 1.38f, 1.28f) * Fade(front, 1.6f, 1.35f) * Fade(front, .12f, .22f);
                    if (jaw + feeler > 1) feeler = 1 - jaw;
                    weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1 - jaw - feeler, boneIndex1 = 1 + side, weight1 = jaw, boneIndex2 = 3 + side, weight2 = feeler };
                    if (weights[i].weight0 < weights[i].weight1) (weights[i].boneIndex0, weights[i].weight0, weights[i].boneIndex1, weights[i].weight1) = (weights[i].boneIndex1, weights[i].weight1, weights[i].boneIndex0, weights[i].weight0);
                }
                rigged.boneWeights = weights; rigged.bindposes = Array.ConvertAll(bones, b => b.worldToLocalMatrix * place);
            }
            var old = filter.GetComponent<MeshRenderer>(); old.enabled = false;
            var head = new GameObject("Head"); head.transform.SetParent(trunk, false);
            var skin = head.AddComponent<SkinnedMeshRenderer>(); skin.sharedMesh = rigged; skin.bones = bones; skin.rootBone = trunk; skin.sharedMaterials = old.sharedMaterials;
            skin.lightProbeUsage = old.lightProbeUsage; skin.localBounds = new Bounds(new Vector3(0, -.4f, 0), new Vector3(6, 5, 7));
        }
        private static float Fade(float value, float none, float full) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(none, full, value));

        private void Face(float dt)
        {
            bool still = shown == Mood.Statue; float t = Time.time, biting = shownFor - (liftSeconds - .22f);
            float wanted = shown == Mood.Roam ? .1f + .05f * Mathf.Sin(t * 1.3f)
                : shown == Mood.Wake ? .8f * Mathf.SmoothStep(0, 1, shownFor / wakeSeconds)
                : shown == Mood.Hunt ? .5f + .25f * Mathf.Sin(t * 5.3f) * Mathf.Sin(t * 1.7f)
                : shown == Mood.Lash ? 1
                : shown == Mood.Lift ? biting < 0 ? .75f + .15f * Mathf.Sin(t * 9) : biting < .2f ? 0 : .3f + .3f * Mathf.Sin(biting * 15 - 2) : 0;
            gape = Mathf.MoveTowards(gape, wanted, dt * (shown == Mood.Lift && biting > 0 ? 9 : shown == Mood.Lash ? 6 : 2.2f));
            life = Mathf.MoveTowards(life, still ? 0 : shown == Mood.Roam ? .5f : 1, dt * 1.5f);
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? 1 : -1, own = t + i * 1.9f;
                if (i < 2)
                {
                    float open = gape + life * .06f * Mathf.Sin(own * 6.1f);
                    parts[i].localRotation = Quaternion.Euler(-34 * open, -13 * side * open, 0);
                }
                else
                {
                    // Feelers tap the air, one after the other.
                    float tap = (Mathf.PerlinNoise(own * 1.6f, i * 7) - .5f) * 2, quick = Mathf.Pow(Mathf.Max(0, Mathf.Sin(own * 2.7f)), 6);
                    parts[i].localRotation = Quaternion.Euler(-(tap * 11 + quick * 16 + gape * 9) * life, -side * (6 + tap * 8) * life, side * gape * 7 * life);
                }
            }
        }
        private Vector3 Fang(int side) => parts[side].TransformPoint(Vector3.Scale(FangTip, new Vector3(side == 0 ? 1 : -1, 1, 1)) - Joints[side]);

        // ---------- silk ----------
        private void Silk(float dt)
        {
            var mouth = Mouth; float shot = 0;
            if (shown == Mood.Lash)
            {
                // Two threads gather at the fangs, then shoot down.
                float t = shownFor / lashSeconds; shot = 1;
                var hang = mouth - Vector3.up * (.9f + .7f * Mathf.Clamp01(t / .45f)); float down = Mathf.Clamp01((t - .5f) / .45f);
                tip = Vector3.Lerp(hang, act.Value.At + Vector3.up * .4f, down * down);
            }
            else if (shown == Mood.Lift)
            {
                // A short tug, up through the leaves, a moment face to face, then in.
                float t = Mathf.Clamp01((shownFor - .3f) / Mathf.Max(.1f, liftSeconds - 1.4f)), bite = Mathf.Clamp01((shownFor - liftSeconds + .35f) / .35f); shot = 1;
                tip = Vector3.Lerp(tipFrom, mouth - Vector3.up * Mathf.Lerp(2.7f, 1.1f, bite * bite), t * t * (3 - 2 * t));
                if (shownFor > liftSeconds) shot = 0;
            }
            // Afterwards the threads are hauled in.
            reach = shot > 0 ? shot : Mathf.MoveTowards(reach, 0, dt * 2.2f);
            if (shot <= 0) tip = Vector3.Lerp(mouth, tip, 1 - (1 - reach) * Mathf.Min(1, dt * 12));
            bool visible = reach > .02f && (tip - mouth).sqrMagnitude > .5f;
            if (silkRenderer.enabled != visible) silkRenderer.enabled = visible;
            if (!visible) return;

            // Threads get thinner right in front of the eyes of whoever is caught, instead of being cut off there.
            var victim = Find(act.Value.Prey); bool mine = victim != null && victim.IsOwner && victim.PlayerCamera != null; if (mine) eyeAt = victim.PlayerCamera.transform.position;
            nearEye = mine && shown == Mood.Lift;
            ropeV.Clear(); ropeN.Clear(); ropeU.Clear(); ropeT.Clear();
            bool caught = shown == Mood.Lift && shownFor <= liftSeconds; Vector3 a = Fang(0), b = Fang(1), right = transform.right;
            // On a victim they hold on to the sides, so the way up to the face stays clear.
            Vector3 endA = tip + (caught ? right * .36f - Vector3.up * .5f : right * .06f), endB = tip - (caught ? right * .36f + Vector3.up * .5f : right * .06f);
            float slack = caught ? .02f : Mathf.Min(.45f, Vector3.Distance(a, tip) * .06f);
            Vector3 One(Vector3 from, Vector3 to, float k, float phase) => Vector3.Lerp(from, to, k)
                + (right * Mathf.Sin(k * 8 + Time.time * 13 + phase) + transform.forward * Mathf.Cos(k * 6 + Time.time * 11 + phase)) * (slack * Mathf.Sin(Mathf.PI * k));
            Thread(k => One(a, endA, k, 0), 26, .026f, .012f); Thread(k => One(b, endB, k, 2.4f), 26, .026f, .012f);
            Thread(k => One(a, endA, k, 1.1f), 60, .011f, .006f, .04f); Thread(k => One(b, endB, k, 3.6f), 60, .011f, .006f, .04f);
            // Sticky threads between the two.
            for (int i = 0; i < 5; i++)
            {
                float k = .08f + i * .09f, m = k + .05f; Vector3 p = One(a, endA, k, 0), q = One(b, endB, m, 2.4f);
                Thread(j => Vector3.Lerp(p, q, j) - Vector3.up * (.07f * Mathf.Sin(Mathf.PI * j)), 5, .011f, .011f);
            }
            if (caught)
            {
                // Winds round them on the way up.
                float turns = Mathf.Lerp(1.2f, 5.5f, Mathf.Clamp01(shownFor / (liftSeconds - 1))); int rings = Mathf.CeilToInt(turns * 12);
                for (int w = 0; w < 2; w++)
                {
                    float start = w * Mathf.PI, way = w == 0 ? 1 : -1;
                    Thread(k => { float angle = start + way * k * turns * 2 * Mathf.PI; return tip + new Vector3(Mathf.Cos(angle) * .4f, -.02f - k * .7f + .05f * Mathf.Sin(angle * 2.3f), Mathf.Sin(angle) * .4f); }, rings, .024f, .024f);
                }
            }
            else
                for (int i = 0; i < 6; i++)
                {
                    // A sticky star at the end.
                    var o = Quaternion.Euler(0, i * 60 + 20, 0) * Vector3.forward * (.32f * reach) - Vector3.up * .06f; Thread(k => tip + o * k, 3, .03f, .006f);
                }
            silk.Clear(); silk.SetVertices(ropeV); silk.SetNormals(ropeN); silk.SetUVs(0, ropeU); silk.SetTriangles(ropeT, 0); silk.RecalculateBounds();
        }
        private static readonly List<Vector3> ropeV = new List<Vector3>(), ropeN = new List<Vector3>();
        private static readonly List<Vector2> ropeU = new List<Vector2>();
        private static readonly List<int> ropeT = new List<int>();
        private void Thread(Func<float, Vector3> path, int rings, float thick, float thin, float twist = 0)
        {
            const int sides = 5; var before = path(0); var u = Vector3.zero;
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings; var p = path(t); var axis = (i == 0 ? path(1f / rings) - p : p - before).normalized; before = p;
                if (axis == Vector3.zero) axis = Vector3.down;
                u = u == Vector3.zero ? Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized : Vector3.ProjectOnPlane(u, axis).normalized;
                var w = Vector3.Cross(axis, u); float r = Mathf.Lerp(thick, thin, t) * (nearEye ? Mathf.Clamp01(Vector3.Distance(p, eyeAt) / .7f - .95f) : 1); int start = ropeV.Count;
                if (twist > 0) p += (u * Mathf.Cos(t * 24) + w * Mathf.Sin(t * 24)) * (twist * Mathf.Sin(Mathf.PI * t));
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * 2 * Mathf.PI / sides; var o = u * Mathf.Cos(angle) + w * Mathf.Sin(angle);
                    ropeV.Add(visual.InverseTransformPoint(p + o * r)); ropeN.Add(visual.InverseTransformDirection(o)); ropeU.Add(new Vector2(j / (float)sides, t));
                    if (i == 0) continue;
                    int k = start + j, next = start + (j + 1) % sides;
                    ropeT.Add(k - sides); ropeT.Add(next); ropeT.Add(k); ropeT.Add(k - sides); ropeT.Add(next - sides); ropeT.Add(next);
                }
            }
        }
    }
}
