using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>공격 1·2타를 회피로 끊을 수 있는 때(Step 16). 게임 기본은 <see cref="Never"/>(DD-156), 나머지는 개발 비교용이다. 3타와 마무리 경직은 어느 값에서도 끊을 수 없다.</summary>
    public enum DodgeCancelPolicy
    {
        /// <summary>타격 창이 열리기 전(티스푼을 드는 동안)만. 휘두르기 시작하면 끝까지 간다(비교용).</summary>
        BeforeHit,
        /// <summary>1·2타 전체(Step 9~15 방식, 비교용).</summary>
        Anytime,
        /// <summary>게임 기본: 공격을 시작하면 그 공격이 끝날 때까지 회피할 수 없다. 누른 R은 저장하지 않는다.</summary>
        Never,
    }

    /// <summary>
    /// 공격 한 타의 조정 데이터. 논리 시간(게임 규칙)과 시각 클립 구간(표시)을 분리한다.
    /// 판정·무적·이동·행동 종료는 논리 시간이 정하며 애니메이션 이벤트를 쓰지 않는다.
    /// </summary>
    [Serializable]
    public struct AttackStep
    {
        [Tooltip("피해량(정수). 1127 원문 10/10/20.")]
        public int damage;
        [Tooltip("논리 길이 s. 1127 원문 0.4/0.4/0.6, Step 9 승인 초기안 0.46/0.53/0.60(D-1).")]
        public float duration;
        [Tooltip("타격 판정 시작 s(이 타 시작 기준).")]
        public float hitStart;
        [Tooltip("타격 판정 끝 s(이 시각부터는 판정 없음).")]
        public float hitEnd;
        [Tooltip("전진 거리 m(CharacterController 강제 이동). 승인 초기값 0.24/0.73/0.41.")]
        public float advanceDistance;
        [Tooltip("전진 시작 s.")]
        public float advanceStart;
        [Tooltip("전진 길이 s.")]
        public float advanceDuration;
        [Tooltip("시각: 원본 클립에서 재생을 시작할 시각 s.")]
        public float clipStart;
        [Tooltip("시각: 원본 클립에서 이 타가 끝나는 시각 s. 재생 배속 = (clipEnd - clipStart) / duration.")]
        public float clipEnd;
        [Tooltip("시각: 이 타로 들어갈 때 블렌딩 s(논리 시간에 더해지지 않는다).")]
        public float blendIn;
        [Tooltip("적을 미는 기본 거리 m. 적마다 자기 조정 데이터의 배율을 곱한다. 처치한 타격은 밀지 않는다.")]
        public float knockbackDistance;
        [Tooltip("적중 때 카메라 흔들림 크기 m(위치만). 0이면 끈다.")]
        public float shakeAmplitude;
        [Tooltip("적중 때 카메라 흔들림 시간 s.")]
        public float shakeDuration;

        public float PlaybackSpeed => duration > 0f ? (clipEnd - clipStart) / duration : 1f;
        /// <summary>논리 시각 t(이 타 시작 기준)의 원본 클립 시각.</summary>
        public float ClipTimeAt(float t) => clipStart + t * PlaybackSpeed;
    }

    /// <summary>
    /// Step 9 플레이어 전투 조정 데이터(D-1~D-8, 요청서 8~13장). 조작감 관련 값은 사용자 직접 플레이로 확정한다(DD-019).
    /// 값이 바뀔 수 있으므로 코드에 흩어 두지 않고 이 에셋 하나로 모은다. 기본값은 승인된 초기안이다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Player Combat Tuning", fileName = "PlayerCombatTuning")]
    public sealed class PlayerCombatTuning : ScriptableObject
    {
        [Header("HP·피격 (요청서 11장)")]
        [Min(1)] public int maxHealth = 100;
        [Tooltip("피격 무적 s. 유효 피해 적용 순간부터, 회피 무적과 독립(OR).")]
        [Min(0f)] public float hitInvulnerability = 1.0f;
        [Tooltip("피격 경직 s.")]
        [Min(0f)] public float hitStun = 0.3f;
        [Tooltip("기본 넉백 거리 m(1208 공통). DamageInfo가 0 이상을 주면 그 값을 쓴다.")]
        [Min(0f)] public float knockbackDistance = 1.0f;
        [Min(0.01f)] public float knockbackDuration = 0.15f;
        [Tooltip("시각: 피격 클립 시작 s / 재생 배속 / 블렌딩.")]
        public float hitClipStart = 0f;
        public float hitClipSpeed = 2.0f;
        public float hitBlendIn = 0.05f;

        [Header("공격 3타 (요청서 8장, D-1)")]
        public AttackStep[] attacks = DefaultAttacks();
        [Tooltip("다음 타 예약 창: 현재 타 종료 이 시간 전부터 종료까지의 첫 새 클릭만.")]
        [Min(0f)] public float comboWindow = 0.35f;
        [Tooltip("3타 뒤 마무리 경직 s.")]
        [Min(0f)] public float comboRecovery = 0.5f;
        [Tooltip("1·2타를 회피로 끊을 수 있는 때.")]
        public DodgeCancelPolicy dodgeCancel = DodgeCancelPolicy.Never;
        [Tooltip("적을 미는 시간 s(적의 경직보다 길면 경직 길이로 줄인다).")]
        [Min(0.01f)] public float enemyKnockbackDuration = 0.15f;
        [Tooltip("시각: 3타 꼬리 구간(원본 Attack_03) 시작·끝 s. Step 9 검수 뒤 마무리 경직 표시에는 쓰지 않는다(옆으로 든 자세가 남음): 3타 끝 자세에서 기본 자세로 바로 블렌딩한다.")]
        public float comboRecoveryClipStart = 1.20f;
        public float comboRecoveryClipEnd = 2.00f;
        [Tooltip("시각: 3타가 끝나 마무리 경직(논리 0.4초) 동안 기본 자세로 돌아가는 블렌딩 s. 이 동안 티스푼은 손에 남아 무기 크기 곡선으로 줄어든다.")]
        [Min(0f)] public float comboRecoveryBlend = 0.35f;
        [Tooltip("시각: 행동이 끝나 Locomotion으로 돌아갈 때 블렌딩 s(논리 시간·조작 복귀를 늦추지 않는다).")]
        [Min(0f)] public float exitBlend = 0.15f;

        [Header("타격 판정 (요청서 8.3)")]
        [Tooltip("수평 사거리 m(발 기준).")]
        [Min(0.1f)] public float attackRange = 1.5f;
        [Tooltip("부채꼴 반각 도(중심선 좌우).")]
        [Range(1f, 180f)] public float attackHalfAngle = 45f;
        [Tooltip("판정 높이 범위(발 기준) m.")]
        public float attackHeightMin = -0.3f;
        public float attackHeightMax = 2.0f;
        [Tooltip("가림 검사 시작 높이(발 기준) m.")]
        public float occlusionOriginHeight = 1.0f;

        [Header("회피 (요청서 9장, D-2~D-4)")]
        [Min(0.1f)] public float dodgeDistance = 3f;
        [Min(0.05f)] public float dodgeDuration = 0.42f;
        [Tooltip("회피 무적 시작·끝 s(회피 시작 기준, 시작 포함·끝 제외).")]
        public float dodgeInvulnerableStart = 0.05f;
        public float dodgeInvulnerableEnd = 0.30f;
        [Tooltip("착지해 엎드린 구간 s. 무적이 아니다.")]
        [Min(0f)] public float dodgeLanding = 0.20f;
        [Tooltip("일어나기 s(착지 다음). 아래 배속이 0일 때만 쓰며 앞·뒤 회피가 같은 시간을 쓴다.")]
        [Min(0f)] public float dodgeRecovery = 0.95f;
        [Tooltip("0이면 위 시간을 쓴다. 0보다 크면 일어나기 원본 구간을 이 배속으로 재생하고, 논리 시간도 방향마다 구간 길이 ÷ 배속으로 정한다(1 = 원본 그대로, 앞 1.35초·뒤 1.40초).")]
        [Min(0f)] public float dodgeGetUpRate = 1f;
        [Tooltip("재사용 대기 s. 일어나기 끝부터(D-4).")]
        [Min(0f)] public float dodgeCooldown = 0.3f;
        [Tooltip("시각: Dodge_F 몸 던지기 구간, 착지 끝, 일어나기 구간(원본 s). 착지는 던지기 끝부터, 일어나기는 착지 끝부터 이어서 중간에 건너뛰는 자세가 없다(실측: 1.05초→1.33초로 건너뛰면 뼈가 최대 0.4m 튄다).")]
        public float dodgeForwardClipStart = 0.15f;
        public float dodgeForwardClipEnd = 0.77f;
        public float dodgeForwardLandingEnd = 1.15f;
        public float dodgeForwardGetUpStart = 1.15f;
        public float dodgeForwardGetUpEnd = 2.50f;
        [Tooltip("시각: Dodge_B 구간(위와 같은 순서).")]
        public float dodgeBackClipStart = 0.15f;
        public float dodgeBackClipEnd = 0.75f;
        public float dodgeBackLandingEnd = 1.15f;
        public float dodgeBackGetUpStart = 1.15f;
        public float dodgeBackGetUpEnd = 2.55f;
        public float dodgeBlendIn = 0.06f;
        [Tooltip("시각: 일어나기가 끝나 기본 자세로 돌아가는 블렌딩 s(논리 시간·조작 복귀를 늦추지 않는다).")]
        [Min(0f)] public float dodgeExitBlend = 0.20f;

        [Header("회복 시연·사망 (요청서 11.3, 12장)")]
        [Min(1)] public int healDemoAmount = 40;
        [Tooltip("회복 시연 길이 s와 실제 회복 시점 s(Item_Heal 42f 권장 0.70).")]
        [Min(0.1f)] public float healDuration = 1.1f;
        [Min(0f)] public float healApplyTime = 0.70f;
        [Tooltip("사망: 쓰러짐 완료까지 s(Death 258f = 4.30) + 표시 유지 s 뒤 재시작(D-5).")]
        [Min(0f)] public float deathFallTime = 4.3f;
        [Min(0f)] public float deathHoldTime = 1.0f;

        /// <summary>착지 + 일어나기 s(회피 이동 뒤 조작을 돌려받기까지).</summary>
        public float DodgeRecoveryTotal(bool forward) => dodgeLanding + DodgeGetUpTime(forward);
        /// <summary>일어나기 논리 시간 s. 표시 구간도 같은 시간에 끝난다.</summary>
        public float DodgeGetUpTime(bool forward) => dodgeGetUpRate > 0f
            ? (forward ? dodgeForwardGetUpEnd - dodgeForwardGetUpStart : dodgeBackGetUpEnd - dodgeBackGetUpStart) / dodgeGetUpRate
            : dodgeRecovery;
        /// <summary>회피 시작부터 다시 회피할 수 있을 때까지 s.</summary>
        public float DodgeCycle(bool forward) => dodgeDuration + DodgeRecoveryTotal(forward) + dodgeCooldown;

        public AttackStep Attack(int index) => attacks != null && index >= 0 && index < attacks.Length ? attacks[index] : default;

        /// <summary>
        /// Step 16 후보 P1(플레이 검수 전). 1타는 티스푼을 뒤로 내렸다가 머리 위로 드는 구간(원본 1.05초~)부터 보인다. 시각 구간은 적용 명세 4장의 타격 프레임(1타 1.50~1.65, 2타 0.77~0.95, 3타 0.47~0.62초)과 맞춘 후보이며,
        /// 논리 타격 창은 그 구간이 배속 뒤 떨어지는 시각이다. 전진 거리는 원본 클립 전체 이동(적용 명세 3장)이다.
        /// </summary>
        public static AttackStep[] DefaultAttacks() => new[]
        {
            new AttackStep { damage = 10, duration = 0.68f, hitStart = 0.31f, hitEnd = 0.41f, advanceDistance = 0.24f, advanceStart = 0.12f, advanceDuration = 0.25f, clipStart = 1.05f, clipEnd = 2.03f, blendIn = 0.15f, knockbackDistance = 0.25f, shakeAmplitude = 0.04f, shakeDuration = 0.10f },
            new AttackStep { damage = 10, duration = 0.64f, hitStart = 0.19f, hitEnd = 0.32f, advanceDistance = 0.73f, advanceStart = 0.00f, advanceDuration = 0.30f, clipStart = 0.50f, clipEnd = 1.40f, blendIn = 0.08f, knockbackDistance = 0.25f, shakeAmplitude = 0.055f, shakeDuration = 0.10f },
            new AttackStep { damage = 20, duration = 0.74f, hitStart = 0.20f, hitEnd = 0.31f, advanceDistance = 0.41f, advanceStart = 0.00f, advanceDuration = 0.30f, clipStart = 0.20f, clipEnd = 1.20f, blendIn = 0.08f, knockbackDistance = 0.70f, shakeAmplitude = 0.075f, shakeDuration = 0.20f },
        };

        /// <summary>
        /// Step 15까지의 공격·회피 값을 넣은 실행 중 복사본(개발 비교용, 에셋은 바꾸지 않는다). 새 값을 채택하면 비교 도구와 함께 지운다.
        /// 넉백·흔들림은 없던 기능이라 0으로 둔다.
        /// </summary>
        public static PlayerCombatTuning CreatePreviousCopy(PlayerCombatTuning source)
        {
            var t = Instantiate(source);
            t.name = source.name + " (Step 15)";
            t.attacks = new[]
            {
                new AttackStep { damage = 10, duration = 0.46f, hitStart = 0.13f, hitEnd = 0.22f, advanceDistance = 0.24f, advanceStart = 0.05f, advanceDuration = 0.20f, clipStart = 1.30f, clipEnd = 2.03f, blendIn = 0.10f },
                new AttackStep { damage = 10, duration = 0.53f, hitStart = 0.14f, hitEnd = 0.25f, advanceDistance = 0.73f, advanceStart = 0.00f, advanceDuration = 0.25f, clipStart = 0.55f, clipEnd = 1.40f, blendIn = 0.08f },
                new AttackStep { damage = 20, duration = 0.60f, hitStart = 0.14f, hitEnd = 0.23f, advanceDistance = 0.41f, advanceStart = 0.00f, advanceDuration = 0.25f, clipStart = 0.25f, clipEnd = 1.20f, blendIn = 0.08f },
            };
            t.comboWindow = 0.3f;
            t.comboRecovery = 0.4f;
            t.dodgeCancel = DodgeCancelPolicy.Anytime;
            t.dodgeDuration = 0.35f;
            t.dodgeLanding = 0f;
            t.dodgeRecovery = 0.40f;
            t.dodgeGetUpRate = 0f;
            t.dodgeCooldown = 0.5f;
            t.dodgeForwardGetUpStart = 1.50f;
            t.dodgeBackGetUpStart = 1.70f;
            return t;
        }

        /// <summary>1127 원문 값(비교·문서용). 판정·전진 값은 승인 초기안과 같은 비율로 둔다.</summary>
        public static readonly float[] OriginalSpecDurations = { 0.4f, 0.4f, 0.6f };
        public static readonly int[] OriginalSpecDamage = { 10, 10, 20 };
    }
}
