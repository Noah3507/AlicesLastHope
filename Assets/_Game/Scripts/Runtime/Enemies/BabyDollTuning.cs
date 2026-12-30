using System;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 클립 구간 하나: 원본 클립 [clipStart, clipEnd]초를 논리 시간 duration초에 재생한다(배속 = 구간 길이 / duration).
    /// 상태마다 시작 시각을 0으로 두고, 0이 아닌 시작은 Step 9에서 검증한 fixedTimeOffset = clipTime / 배속으로 넘긴다(DD-100).
    /// </summary>
    [Serializable]
    public struct BabyClipSegment
    {
        [Min(0f)] public float clipStart;
        [Min(0f)] public float clipEnd;
        [Tooltip("이 상태로 들어갈 때 블렌딩 시간 s.")]
        [Min(0f)] public float blendIn;

        public BabyClipSegment(float start, float end, float blend)
        {
            clipStart = start;
            clipEnd = end;
            blendIn = blend;
        }

        public float Length => Mathf.Max(0f, clipEnd - clipStart);

        /// <summary>논리 시간 duration에 맞춘 배속. 구간·시간이 0 이하이면 1(속도 0·음수 방지).</summary>
        public float SpeedFor(float duration) => duration > 1e-4f && Length > 1e-4f ? Length / duration : 1f;
    }

    /// <summary>같은 컨트롤러를 쓰는 아기 인형의 종류(Step 20). 재화·개발 도구처럼 종류별로 다르게 다뤄야 하는 곳이 읽는다.</summary>
    public enum BabyDollKind { Normal, Giant }

    /// <summary>
    /// 아기 인형 조정 데이터(Step 10, 1208ver 잡몹 명세 초기값). 런타임 코드에 수치를 흩어 두지 않는다.
    /// 표시 크기·회전 속도·높이·지지면 탐색·사망 표시·애니메이션 구간은 임시값이며 사용자 직접 플레이 검수 뒤 조정한다(DD-019).
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Enemies/Baby Doll Tuning", fileName = "BabyDollTuning")]
    public sealed class BabyDollTuning : ScriptableObject
    {
        [Tooltip("일반 / 거대. 전투 수치는 아래 값이 정하고, 이 항목은 종류 구분에만 쓴다.")]
        public BabyDollKind kind = BabyDollKind.Normal;

        [Header("HP")]
        [Min(1)] public int maxHealth = 40;

        [Header("감지 (수평 중심 거리)")]
        [Min(0f)] public float detectRange = 6f;
        [Min(0f)] public float loseRange = 10f;
        [Tooltip("감지 높이 차 m(앨리스 발 − 아기 발 절댓값). 임시.")]
        [Min(0f)] public float detectHeight = 2f;
        [Tooltip("이 높이 차를 넘으면 추적을 그만둔다. 임시.")]
        [Min(0f)] public float loseHeight = 3f;

        [Header("이동")]
        [Min(0f)] public float moveSpeed = 2.2f;
        [Tooltip("회전 속도 °/s. 임시.")]
        [Min(1f)] public float turnSpeed = 360f;
        [Min(0f)] public float gravity = 20f;
        [Min(0f)] public float maxFallSpeed = 20f;
        [Tooltip("이 표면 거리 안이면 더 다가가지 않는다(앨리스를 밀지 않음).")]
        [Min(0f)] public float minSurfaceGap = 0.05f;
        [Tooltip("이동 방향 앞쪽 지지면 탐색 거리 m(몸 반지름 바깥부터). 임시.")]
        [Min(0f)] public float groundProbeAhead = 0.5f;
        [Tooltip("이 높이보다 더 내려가는 곳으로는 걸어가지 않는다(D10). 계단 0.2m는 허용. 임시.")]
        [Min(0f)] public float maxStepDown = 0.45f;
        [Tooltip("마지막으로 서 있던 높이보다 이만큼 떨어지면 안전 위치로 되돌리고 경고를 남긴다.")]
        [Min(1f)] public float fallRecoverDepth = 5f;

        [Header("공격 (D1: 시작은 중심 거리, 도달은 표면 거리)")]
        [Tooltip("예고를 시작하는 수평 중심 거리 m.")]
        [Min(0f)] public float attackStartDistance = 1.5f;
        [Min(0f)] public float windup = 0.65f;
        [Range(1, 3)] public int swingCount = 3;
        [Min(0.05f)] public float swingDuration = 0.35f;
        [Tooltip("휘두르기마다 손이 앞으로 뻗은 접촉 구간(원본 Swing 클립 시각 s, 실측). 논리 타격 창 = (접촉 클립 시각 − 구간 시작) / 배속 − 회차 × swingDuration.")]
        public Vector2[] swingClipContacts = { new Vector2(0.233f, 0.333f), new Vector2(0.567f, 0.700f), new Vector2(0.933f, 1.033f) };
        [Tooltip("몸 표면부터 앨리스 캡슐 표면까지 m.")]
        [Min(0f)] public float attackRange = 1.2f;
        [Range(0f, 180f)] public float attackHalfAngle = 60f;
        [Tooltip("앨리스 발 − 아기 발 높이 하한 m. 임시.")]
        public float attackHeightMin = -0.5f;
        [Tooltip("앨리스 발 − 아기 발 높이 상한 m. 임시.")]
        public float attackHeightMax = 1f;
        [Tooltip("휘두르기 끝 이탈 판정 여유 m(표면 거리에 더함). 0 = 타격과 같은 기준.")]
        [Min(0f)] public float exitMargin;
        [Min(1)] public int damage = 15;
        [Min(0f)] public float recover = 1f;
        [Tooltip("D2: 켜면 휘두르기 중 피격으로 공격이 끊기지 않는다(피해는 받음). 기본 꺼짐.")]
        public bool swingSuperArmor;
        [Tooltip("가림 검사 시작 높이(아기 발 기준) m.")]
        [Min(0f)] public float occlusionOriginHeight = 0.6f;
        [Tooltip("가림 검사 끝 높이(앨리스 발 기준) m.")]
        [Min(0f)] public float targetAimHeight = 0.9f;

        [Header("피격·사망")]
        [Min(0f)] public float hitStun = 0.35f;
        [Tooltip("넉백 거리 배율(플레이어 공격 데이터의 거리에 곱함). 0이면 밀리지 않는다.")]
        [Min(0f)] public float knockbackScale = 1f;
        [Tooltip("Death 클립 구간 재생 시간 s. 임시(D9).")]
        [Min(0.1f)] public float deathDuration = 1.2f;
        [Tooltip("쓰러진 뒤 투명화 시간 s. 임시(D9).")]
        [Min(0f)] public float fadeDuration = 0.8f;

        [Header("애니메이션 구간 (원본 클립 시각 s)")]
        public BabyClipSegment idle = new BabyClipSegment(0f, 9.933f, 0.25f);
        [Tooltip("Chase 한 주기 논리 시간 s(기획 1.0). 원본 4.03초 제자리 걸음을 이 주기로 재생한다.")]
        [Min(0.1f)] public float chaseCycle = 1f;
        public BabyClipSegment chase = new BabyClipSegment(0f, 4.033f, 0.2f);
        public BabyClipSegment windupClip = new BabyClipSegment(0f, 0.4f, 0.12f);
        [Tooltip("예고 최소 재생 배속. 1이면 원래 빠르기로 팔을 들고 남은 예고 시간 동안 든 자세를 유지한다. 0이면 예고 시간에 맞춰 느리게 재생한다.")]
        [Min(0f)] public float windupMinPlayback = 1f;
        public BabyClipSegment swingClip = new BabyClipSegment(0f, 1.067f, 0.05f);
        [Tooltip("Recover 클립(팔 내리기)을 1배속으로 재생한 뒤 Animator 전환으로 Idle에 이어진다.")]
        public BabyClipSegment recoverClip = new BabyClipSegment(0f, 0.4f, 0.12f);
        public BabyClipSegment hitClip = new BabyClipSegment(0f, 0.5f, 0.05f);
        public BabyClipSegment deathClip = new BabyClipSegment(0.55f, 2.65f, 0.1f);
        [Tooltip("Chase 상태에서 실제 이동 속도가 이보다 작으면 Idle 자세를 보인다(제자리 걸음 방지).")]
        [Min(0f)] public float chaseVisualMinSpeed = 0.3f;

        public float AttackDuration => swingCount * swingDuration;
        public float SwingSpeed => swingClip.SpeedFor(AttackDuration);
        public float WindupSpeed => Mathf.Max(windupMinPlayback, windupClip.SpeedFor(windup));
        public float ChaseSpeed => chase.SpeedFor(chaseCycle);

        /// <summary>회차 index(0부터)의 논리 타격 창 [start, end) — 그 휘두르기 시작부터의 s. 클립 실측 접촉 구간에서 환산한다.</summary>
        public Vector2 HitWindow(int index)
        {
            if (swingClipContacts == null || swingClipContacts.Length == 0) return new Vector2(0f, swingDuration);
            var c = swingClipContacts[Mathf.Clamp(index, 0, swingClipContacts.Length - 1)];
            float speed = SwingSpeed;
            float offset = index * swingDuration;
            float start = Mathf.Clamp((c.x - swingClip.clipStart) / speed - offset, 0f, swingDuration);
            float end = Mathf.Clamp((c.y - swingClip.clipStart) / speed - offset, start, swingDuration);
            return new Vector2(start, end);
        }

        /// <summary>Step 15까지의 난이도 값을 넣은 실행 중 복사본(개발 비교용, 에셋은 바꾸지 않는다).</summary>
        public static BabyDollTuning CreatePreviousCopy(BabyDollTuning source)
        {
            var t = Instantiate(source);
            t.name = source.name + " (Step 15)";
            t.moveSpeed = 3f;
            t.turnSpeed = 540f;
            t.windup = 0.4f;
            t.hitStun = 0.2f;
            t.recover = 0.8f;
            return t;
        }

        void OnValidate()
        {
            loseRange = Mathf.Max(loseRange, detectRange);
            loseHeight = Mathf.Max(loseHeight, detectHeight);
            attackHeightMax = Mathf.Max(attackHeightMax, attackHeightMin);
        }
    }
}
