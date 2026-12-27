using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 아기 인형이 휘두르는 손의 잔상(시험 기능). 1타 오른손, 2타 왼손, 3타 양손. 상태 기계를 읽기만 한다.
    /// 대상 앨리스에게 켜진 <see cref="AttackTrailFeedback"/>이 없으면 아무것도 하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(40)]
    [RequireComponent(typeof(BabyDollController))]
    public sealed class BabyDollAttackTrail : MonoBehaviour
    {
        const float Lead = 0.1f, Tail = 0.05f, Ramp = 0.04f;

        BabyDollController controller;
        PlayerHealth target;
        AttackTrailFeedback source;
        Transform rightHand, leftHand;
        readonly TrailRibbon right = new("Doll Right Trail"), left = new("Doll Left Trail");
        int swing = -1;

        void Awake()
        {
            controller = GetComponent<BabyDollController>();
            var animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return;
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        void OnDisable()
        {
            swing = -1;
            right.Clear();
            left.Clear();
        }

        void OnDestroy()
        {
            right.Destroy();
            left.Destroy();
        }

        void LateUpdate()
        {
            if (controller.Target != target)
            {
                target = controller.Target;
                source = target != null ? target.GetComponent<AttackTrailFeedback>() : null;
            }
            if (source == null || !source.isActiveAndEnabled || source.Tuning == null || source.Tuning.enemyPresets.Length == 0)
            {
                right.Clear();
                left.Clear();
                return;
            }
            var p = source.Tuning.enemyPresets[source.EnemyPresetIndex];
            var brain = controller.Brain;
            float strength = 0f;
            if (brain.State == BabyDollState.Swing && brain.Tuning != null && p.material != null)
            {
                var window = brain.Tuning.HitWindow(brain.SwingIndex);
                strength = TrailRibbon.Strength(brain.StateTime, window.x - Lead, window.y + Tail, Ramp);
            }
            if (strength > 0f)
            {
                if (swing != brain.SwingIndex)
                {
                    swing = brain.SwingIndex;
                    right.BeginSwing();
                    left.BeginSwing();
                }
                if (swing != 1) Add(right, rightHand, strength);
                if (swing != 0) Add(left, leftHand, strength);
            }
            else swing = -1;
            Draw(right, p);
            Draw(left, p);
        }

        static void Add(TrailRibbon ribbon, Transform hand, float strength)
        {
            if (hand != null) ribbon.Add(hand.position, hand.position, strength);
        }

        static void Draw(TrailRibbon ribbon, in EnemyTrailPreset p)
        {
            ribbon.Life = p.life;
            ribbon.Width = p.width;
            ribbon.Color = p.color;
            ribbon.Draw(p.material, Camera.main);
        }
    }
}
