using UnityEngine;

namespace AlicesLastHope.Characters
{
    /// <summary>
    /// 흰토끼 모델을 한 자세로 세워 둔다(Step 13-1 마력숲 NPC, DD-125). 대기 애니메이션이 없어
    /// 홉 클립의 첫 프레임에서 멈춘다(<see cref="RabbitChasePath"/>의 대기 처리와 같음). 제자리 점프를 반복하지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RabbitStillPose : MonoBehaviour
    {
        [SerializeField] string state = "RBT_Hop_F";
        [SerializeField, Range(0f, 1f)] float normalizedTime;

        public Animator Animator { get; private set; }

        void OnEnable()
        {
            Animator = GetComponentInChildren<Animator>();
            if (Animator == null || Animator.runtimeAnimatorController == null) return;
            Animator.applyRootMotion = false;
            Animator.speed = 0f;
            Animator.Play(state, 0, normalizedTime);
            Animator.Update(0f);
        }
    }
}
