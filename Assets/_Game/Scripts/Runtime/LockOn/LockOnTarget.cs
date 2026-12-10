using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.LockOn
{
    /// <summary>대상이 락온할 수 없게 된 이유.</summary>
    public enum LockOnUnavailableReason { Disabled, Defeated, Untargetable }

    /// <summary>
    /// 락온 대상. 적 루트에 붙인다. 활성화된 대상은 정적 목록에 등록되므로 후보 탐색에서 씬 전체를 찾지 않는다.
    /// 향후 HP·AI는 사망 시 <see cref="NotifyDefeated"/>, 무적·연출 중 <see cref="SetTargetable"/>만 호출하면 된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LockOnTarget : MonoBehaviour
    {
        [SerializeField] LockOnTargetProfile profile;
        [Tooltip("락온 기준점(몸 중앙). 비우면 첫 콜라이더의 경계 중심, 콜라이더도 없으면 이 오브젝트 위치를 쓴다.")]
        [SerializeField] Transform targetPoint;
        [SerializeField] bool targetable = true;

        bool defeated;
        Collider cachedCollider;

        static readonly List<LockOnTarget> active = new();

        /// <summary>현재 활성화된 대상 목록. 순서는 등록 순이며 의미가 없다.</summary>
        public static IReadOnlyList<LockOnTarget> Active => active;

        /// <summary>대상이 비활성화·파괴·사망·락온 불가가 된 순간 발생한다. 락온 중인 플레이어가 즉시 해제하는 데 쓴다.</summary>
        public static event Action<LockOnTarget, LockOnUnavailableReason> BecameUnavailable;

        // 도메인 리로드를 끈 Play Mode 진입과 씬 전환에서 이전 세션의 등록과 구독이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active.Clear();
            BecameUnavailable = null;
        }

        public LockOnTargetProfile Profile => profile;
        public bool IsDefeated => defeated;
        /// <summary>활성 상태이고, 락온 가능하며, 사망하지 않았다.</summary>
        public bool IsTargetable => this != null && isActiveAndEnabled && targetable && !defeated;

        /// <summary>락온 기준점 월드 위치.</summary>
        public Vector3 TargetPosition
        {
            get
            {
                if (targetPoint != null) return targetPoint.position;
                if (cachedCollider == null) cachedCollider = GetComponentInChildren<Collider>();
                return cachedCollider != null && cachedCollider.enabled ? cachedCollider.bounds.center : transform.position;
            }
        }

        /// <summary>코드에서 만든 대상의 설정(개발 씬·테스트용).</summary>
        public void Configure(LockOnTargetProfile newProfile, Transform point)
        {
            profile = newProfile;
            targetPoint = point;
        }

        void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
        }

        void OnDisable()
        {
            active.Remove(this);
            BecameUnavailable?.Invoke(this, LockOnUnavailableReason.Disabled);
        }

        /// <summary>락온 가능 여부를 바꾼다. 불가로 바뀌면 락온 중인 플레이어가 즉시 해제한다.</summary>
        public void SetTargetable(bool value)
        {
            if (targetable == value) return;
            targetable = value;
            if (!value && isActiveAndEnabled) BecameUnavailable?.Invoke(this, LockOnUnavailableReason.Untargetable);
        }

        /// <summary>사망을 알린다. 이후 락온 후보에서 빠지고 락온 중이면 즉시 해제된다.</summary>
        public void NotifyDefeated()
        {
            if (defeated) return;
            defeated = true;
            if (isActiveAndEnabled) BecameUnavailable?.Invoke(this, LockOnUnavailableReason.Defeated);
        }

        /// <summary>사망·락온 불가 상태를 되돌린다(개발 씬 복구·테스트용).</summary>
        public void ResetState()
        {
            defeated = false;
            targetable = true;
        }
    }
}
