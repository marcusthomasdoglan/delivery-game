using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // Sitting down and rowing. There is no clip for either: the legs fold over the bench and the hands follow the oars.
    // A seat marks where the feet of a standing courier would be with the hips at the height of the bench.
    public sealed partial class CourierAnimator
    {
        private const float Reach = 0.05f; // From the wrist to the middle of the mitten.
        private Transform spine, head;
        private Transform[] legs, arms;
        private float sit, row, lean, ahead;
        private SkinnedMeshRenderer ownArms;

        // True while this player's hands are on the oars.
        public bool IsRowing => player != null && player.IsRowing;

        private void FindBones()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (!animator.isHuman) return;
            Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);
            spine = Bone(HumanBodyBones.Spine); head = Bone(HumanBodyBones.Head);
            legs = new[] { Bone(HumanBodyBones.LeftUpperLeg), Bone(HumanBodyBones.LeftLowerLeg), Bone(HumanBodyBones.LeftFoot),
                Bone(HumanBodyBones.RightUpperLeg), Bone(HumanBodyBones.RightLowerLeg), Bone(HumanBodyBones.RightFoot) };
            arms = new[] { Bone(HumanBodyBones.LeftUpperArm), Bone(HumanBodyBones.LeftLowerArm), Bone(HumanBodyBones.LeftHand),
                Bone(HumanBodyBones.RightUpperArm), Bone(HumanBodyBones.RightLowerArm), Bone(HumanBodyBones.RightHand) };
        }

        private void Seated()
        {
            if (spine == null) return;
            sit = Mathf.MoveTowards(sit, player.IsSeated ? 1 : 0, 5 * Time.deltaTime);
            row = Mathf.MoveTowards(row, IsRowing ? 1 : 0, 4 * Time.deltaTime);
            ShowOwnArms(player.IsOwner && IsRowing);
            var boat = player.Boat;
            Face(boat);
            if (sit > 0) Sit(transform.rotation, sit);
            if (row > 0 && boat != null && boat.Oars != null) HoldOars(boat.Oars, boat.transform.rotation, row);
        }

        // Who sits faces the bow and turns only the head to look around. With a package in the arms the whole body turns, since it is held in front of the view.
        private void Face(RiverBoat boat)
        {
            float look = boat != null ? Mathf.DeltaAngle(boat.transform.eulerAngles.y, player.transform.eulerAngles.y) : 0;
            bool forward = boat != null && !hands.IsHoldingPackage;
            ahead = Mathf.MoveTowards(ahead, forward ? 1 : 0, boat != null ? 4 * Time.deltaTime : 1);
            transform.localRotation = Quaternion.Euler(0, -look * ahead, 0);
            if (ahead > 0) head.rotation = Quaternion.AngleAxis(Mathf.Clamp(look, -75, 75) * ahead, Vector3.up) * head.rotation;
        }
        // Players only see the shadow of their own body. At the oars they also see their arms: the part of the body mesh that follows them.
        public void ShowOwnArms(bool show)
        {
            if (ownArms != null) { if (ownArms.enabled != show) ownArms.enabled = show; return; }
            if (!show) return;
            if (spine == null) FindBones();
            var body = GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (body == null || !body.sharedMesh.isReadable) return;
            var mine = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < body.bones.Length; i++) foreach (var arm in arms) if (body.bones[i] != null && body.bones[i].IsChildOf(arm)) mine.Add(i);
            var mesh = Instantiate(body.sharedMesh); var weights = mesh.boneWeights;
            float Of(int bone, float weight) => mine.Contains(bone) ? weight : 0;
            bool Mine(int v) { var w = weights[v]; return Of(w.boneIndex0, w.weight0) + Of(w.boneIndex1, w.weight1) + Of(w.boneIndex2, w.weight2) + Of(w.boneIndex3, w.weight3) > 0.5f; }
            for (int part = 0; part < mesh.subMeshCount; part++)
            {
                var all = mesh.GetTriangles(part); var kept = new System.Collections.Generic.List<int>();
                for (int i = 0; i < all.Length; i += 3) if (Mine(all[i]) && Mine(all[i + 1]) && Mine(all[i + 2])) { kept.Add(all[i]); kept.Add(all[i + 1]); kept.Add(all[i + 2]); }
                mesh.SetTriangles(kept, part);
            }
            ownArms = new GameObject("OwnArms").AddComponent<SkinnedMeshRenderer>();
            ownArms.transform.SetParent(body.transform.parent, false); ownArms.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
            ownArms.sharedMesh = mesh; ownArms.bones = body.bones; ownArms.rootBone = body.rootBone; ownArms.sharedMaterials = body.sharedMaterials;
            ownArms.localBounds = body.localBounds; ownArms.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        private void OnDestroy() { if (ownArms != null) Destroy(ownArms.sharedMesh); }

        // Also used by editor pictures.
        public void Sit(Quaternion facing, float amount)
        {
            if (spine == null) FindBones();
            for (int side = 0; side < 2; side++)
            {
                Transform upper = legs[side * 3], lower = legs[side * 3 + 1], foot = legs[side * 3 + 2];
                var sole = foot.rotation; float outward = side == 0 ? -0.22f : 0.22f;
                Aim(upper, lower, facing * new Vector3(outward, -0.12f, 1), amount);
                Aim(lower, foot, facing * new Vector3(outward * 0.3f, -1, 0.35f), amount);
                foot.rotation = Quaternion.Slerp(foot.rotation, Quaternion.AngleAxis(-15 * amount, facing * Vector3.right) * sole, amount);
            }
        }
        public void HoldOars(RowingOars oars, Quaternion facing, float amount)
        {
            if (spine == null) FindBones();
            // The arms are short, so the back does much of the work.
            var middle = (oars.Grip(true) + oars.Grip(false)) * 0.5f;
            float forward = Vector3.Dot(middle - (arms[0].position + arms[3].position) * 0.5f, facing * Vector3.forward);
            lean = Mathf.Clamp((forward - 0.2f) * 110, -12, 24);
            spine.rotation = Quaternion.AngleAxis(lean * amount, facing * Vector3.right) * spine.rotation;
            head.rotation = Quaternion.AngleAxis(-lean * 0.7f * amount, facing * Vector3.right) * head.rotation;
            for (int side = 0; side < 2; side++)
            {
                Transform upper = arms[side * 3], lower = arms[side * 3 + 1], hand = arms[side * 3 + 2];
                var elbow = facing * new Vector3(side == 0 ? -1 : 1, -0.7f, -0.2f);
                Bend(upper, lower, hand, oars.Grip(side == 1), elbow, amount);
            }
        }

        private static void Aim(Transform bone, Transform child, Vector3 direction, float amount)
        {
            var turn = Quaternion.FromToRotation(child.position - bone.position, direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount) * bone.rotation;
        }
        // Puts the mitten on the target with the elbow towards the given side.
        private static void Bend(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 elbow, float amount)
        {
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, hand.position) + Reach;
            var to = target - upper.position; float far = Mathf.Clamp(to.magnitude, 0.05f, (a + b) * 0.995f); to.Normalize();
            elbow = Vector3.ProjectOnPlane(elbow, to).normalized;
            float along = (a * a - b * b + far * far) / (2 * far), aside = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Aim(upper, lower, to * along + elbow * aside, amount);
            Aim(lower, hand, upper.position + to * far - lower.position, amount);
        }
    }
}
