using System.Collections.Generic;
using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 패링당해 무방비인 인형의 휘청임(시험 기능). 맞는 동작이 끝난 LateUpdate에서 몸통, 머리, 팔에 각도를 더한다.
    /// 무방비 시간, 이동, 충돌, Animator Controller는 바꾸지 않는다. 대상 앨리스에게 <see cref="ParryReactionFeedback"/>이 없으면 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(30)]
    [RequireComponent(typeof(BabyDollController))]
    public sealed class BabyDollGuardBreakMotion : MonoBehaviour
    {
        const float BlendIn = 0.07f, BlendOut = 0.35f, Cancel = 0.12f;

        /// <summary>뼈 하나. Animator가 이번 프레임에 다시 쓰지 않았으면(화면 밖 등) 지난 프레임 원래 자세에서 다시 더한다.</summary>
        sealed class Bone
        {
            public Transform transform;
            Quaternion source, written;
            bool changed;

            public void Begin()
            {
                source = changed && transform.localRotation == written ? source : transform.localRotation;
                transform.localRotation = source;
            }

            public void Rotate(Quaternion world) => transform.rotation = world * transform.rotation;

            public void End()
            {
                written = transform.localRotation;
                changed = true;
            }

            public void Release()
            {
                if (changed && transform != null && transform.localRotation == written) transform.localRotation = source;
                changed = false;
            }
        }

        BabyDollController controller;
        PlayerHealth target;
        ParryReactionFeedback feedback;
        readonly List<Bone> spine = new(), head = new(), all = new();
        Bone model, rightUpper, rightLower, leftUpper, leftLower;
        Transform rightHand, leftHand;
        GuardBreakPreset preset;
        float time, weight;
        bool active;

        void Awake()
        {
            controller = GetComponent<BabyDollController>();
            var animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman || animator.transform == transform) return;
            model = AddBone(animator.transform);
            foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest }) AddTo(spine, animator, b);
            foreach (var b in new[] { HumanBodyBones.Neck, HumanBodyBones.Head }) AddTo(head, animator, b);
            rightUpper = AddBone(animator.GetBoneTransform(HumanBodyBones.RightUpperArm));
            rightLower = AddBone(animator.GetBoneTransform(HumanBodyBones.RightLowerArm));
            leftUpper = AddBone(animator.GetBoneTransform(HumanBodyBones.LeftUpperArm));
            leftLower = AddBone(animator.GetBoneTransform(HumanBodyBones.LeftLowerArm));
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        Bone AddBone(Transform t)
        {
            if (t == null) return null;
            var bone = new Bone { transform = t };
            all.Add(bone);
            return bone;
        }

        void AddTo(List<Bone> list, Animator animator, HumanBodyBones id)
        {
            var bone = AddBone(animator.GetBoneTransform(id));
            if (bone != null) list.Add(bone);
        }

        void OnDisable() => Finish();

        void LateUpdate()
        {
            if (model == null) return;
            var brain = controller.Brain;
            bool broken = brain.IsGuardBroken;
            if (broken && !active)
            {
                if (controller.Target != target)
                {
                    target = controller.Target;
                    feedback = target != null ? target.GetComponent<ParryReactionFeedback>() : null;
                }
                preset = feedback != null && feedback.isActiveAndEnabled ? feedback.GuardBreak : default;
                active = preset.style != GuardBreakStyle.None;
                time = 0f;
                weight = 0f;
            }
            if (!active) return;

            time += Time.deltaTime;
            // 무방비 중 다시 맞아도 처음부터 다시 하지 않고 이어서 휘청인다. 끝나기 전에 원래 자세로 돌아온다.
            float want = broken ? Mathf.Min(1f, Mathf.Clamp01((brain.HitDuration - brain.StateTime) / BlendOut)) : 0f;
            weight = Mathf.MoveTowards(weight, want, Time.deltaTime / (want > weight ? BlendIn : Cancel));
            if (!broken && weight <= 0f)
            {
                Finish();
                return;
            }
            Apply(GuardBreakPose.Evaluate(preset.style, time), Mathf.SmoothStep(0f, 1f, weight), preset.strength);
        }

        void Apply(in GuardBreakPose p, float w, float strength)
        {
            foreach (var b in all) b.Begin();
            // 뼈마다 축 방향이 달라도 되도록 인형이 바라보는 방향 기준으로 돌린다.
            float s = w * strength;
            model.Rotate(Tilt(p.bodyPitch * s, p.bodyRoll * s));
            foreach (var b in spine) b.Rotate(Tilt(p.spinePitch * s / spine.Count, p.spineRoll * s / spine.Count));
            foreach (var b in head) b.Rotate(Tilt(p.headPitch * s / head.Count, p.headRoll * s / head.Count));
            Aim(rightUpper, rightLower, rightHand, p.rightArm, 1f, p.armWeight * w);
            Aim(leftUpper, leftLower, leftHand, p.leftArm, -1f, p.armWeight * w);
            foreach (var b in all) b.End();
        }

        Quaternion Tilt(float back, float right) =>
            Quaternion.AngleAxis(-back, transform.right) * Quaternion.AngleAxis(-right, transform.forward);

        void Aim(Bone upper, Bone lower, Transform hand, Vector3 direction, float side, float w)
        {
            if (upper == null || lower == null || hand == null || !(w > 0f)) return;
            Vector3 to = transform.TransformDirection(new Vector3(direction.x * side, direction.y, direction.z));
            Turn(upper, lower.transform.position - upper.transform.position, to, w);
            Turn(lower, hand.position - lower.transform.position, to, w * 0.75f);
        }

        static void Turn(Bone bone, Vector3 from, Vector3 to, float w) =>
            bone.Rotate(Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), w));

        void Finish()
        {
            active = false;
            weight = 0f;
            foreach (var b in all) b.Release();
        }
    }
}
