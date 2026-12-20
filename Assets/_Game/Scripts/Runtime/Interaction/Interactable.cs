using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Interaction
{
    /// <summary>
    /// 상호작용 대상(5단계, DD-060). 활성화되면 정적 목록에 등록되므로 후보 탐색에서 씬 전체를 찾지 않는다(<see cref="AlicesLastHope.LockOn.LockOnTarget"/>와 같은 방식).
    /// 접근은 수평 원기둥(TD-06: approachCenter, approachRadius, heightBelow, heightAbove)으로, 시선·가시선은 별도 기준점 lookPoint로 판정한다.
    /// requireCameraAim·requireLineOfSight를 끄면 방향·가림과 무관한 특수 대상(토끼굴 정책 DD-034)이 된다.
    /// <para>실행: <see cref="TryInteract"/>. 요청 처리기(<see cref="RequestHandler"/>)가 수락할 때만 성공이다(없으면 수락).
    /// 수락되면 일회성 사용 상태를 먼저 바꾸고 성공 이벤트를 보낸다. 거절·처리기 예외는 상태를 바꾸지 않는다.
    /// 성공 이벤트 구독자의 예외는 다른 구독자와 이미 수락된 결과에 영향을 주지 않는다. 실행 중 재진입은 거부한다.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Interactable : MonoBehaviour
    {
        public const float DefaultApproachRadius = 2.5f;
        public const float DefaultHeightBelow = 1f;
        public const float DefaultHeightAbove = 1.5f;

        [Tooltip("F키 안내에 표시할 대상별 문구.")]
        [SerializeField] string promptText = "물체 조사하기";
        [Tooltip("접근 원기둥 중심. 비우면 이 오브젝트 위치.")]
        [SerializeField] Transform approachCenter;
        [Tooltip("접근 원기둥 반지름 m(임시 2.5, DD-061).")]
        [SerializeField, Min(0f)] float approachRadius = DefaultApproachRadius;
        [Tooltip("접근 중심 아래로 허용하는 플레이어 발 높이 m(임시 1.0).")]
        [SerializeField, Min(0f)] float heightBelow = DefaultHeightBelow;
        [Tooltip("접근 중심 위로 허용하는 플레이어 발 높이 m(임시 1.5).")]
        [SerializeField, Min(0f)] float heightAbove = DefaultHeightAbove;
        [Tooltip("카메라 시선·가시선 기준점. 비우면 접근 중심. 지형에 묻히지 않는 높이에 둔다.")]
        [SerializeField] Transform lookPoint;
        [Tooltip("추가 시선·가시선 기준점(선택). 큰 대상(예: 거인의 방 큰 문)은 면 위 여러 점 중 하나만 조건을 만족해도 된다. 비우면 lookPoint 하나만 쓴다.")]
        [SerializeField] Transform[] extraLookPoints;
        [Tooltip("카메라로 바라봐야 하는지(허용각·화면 안·플레이어 뒤쪽 제외). 끄면 방향 무관.")]
        [SerializeField] bool requireCameraAim = true;
        [Tooltip("플레이어 눈에서 lookPoint까지 장애물이 없어야 하는지.")]
        [SerializeField] bool requireLineOfSight = true;
        [Tooltip("한 번 성공하면 다시 상호작용할 수 없다.")]
        [SerializeField] bool singleUse;
        [Tooltip("지금 상호작용할 수 있는지(콘텐츠가 켜고 끈다).")]
        [SerializeField] bool interactable = true;

        bool used;
        bool executing;

        static readonly List<Interactable> active = new();

        /// <summary>현재 활성화된 대상 목록. 순서는 등록 순이며 의미가 없다.</summary>
        public static IReadOnlyList<Interactable> Active => active;

        // 도메인 리로드를 끈 Play Mode 진입과 씬 전환에서 이전 세션 등록이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => active.Clear();

        /// <summary>
        /// 상호작용 요청을 받아들일지 정한다(실제 콘텐츠 실행기). false면 거절: 일회성 상태와 최초 튜토리얼을 소비하지 않는다.
        /// 처리기가 예외를 던지면 거절로 본다. 비우면 수락(검수 대상).
        /// </summary>
        public Func<Interactable, bool> RequestHandler { get; set; }

        /// <summary>요청이 수락된 직후(일회성 상태 변경 뒤) 발생한다. 구독자 예외는 격리된다.</summary>
        public event Action<Interactable> Interacted;

        public string PromptText { get => promptText; set => promptText = value ?? string.Empty; }
        public float ApproachRadius { get => approachRadius; set => approachRadius = Mathf.Max(0f, value); }
        public float HeightBelow { get => heightBelow; set => heightBelow = Mathf.Max(0f, value); }
        public float HeightAbove { get => heightAbove; set => heightAbove = Mathf.Max(0f, value); }
        public bool RequireCameraAim { get => requireCameraAim; set => requireCameraAim = value; }
        public bool RequireLineOfSight { get => requireLineOfSight; set => requireLineOfSight = value; }
        public bool SingleUse { get => singleUse; set => singleUse = value; }
        public bool IsUsed => used;
        public bool IsExecuting => executing;
        /// <summary>수락된 횟수(진단·검수용).</summary>
        public int SuccessCount { get; private set; }
        /// <summary>거절된 횟수(진단·검수용).</summary>
        public int RejectCount { get; private set; }

        public Vector3 ApproachCenter => approachCenter != null ? approachCenter.position : transform.position;
        public Vector3 LookPoint => lookPoint != null ? lookPoint.position : ApproachCenter;

        /// <summary>시선 기준점 수(기본 1 + 추가 기준점). 0번은 <see cref="LookPoint"/>.</summary>
        public int LookPointCount
        {
            get
            {
                int n = 1;
                if (extraLookPoints != null)
                    foreach (var t in extraLookPoints) if (t != null) n++;
                return n;
            }
        }

        /// <summary>i번째 시선 기준점(0 = <see cref="LookPoint"/>, 이후 비어 있지 않은 추가 기준점 순서).</summary>
        public Vector3 GetLookPoint(int index)
        {
            if (index <= 0 || extraLookPoints == null) return LookPoint;
            int k = 0;
            foreach (var t in extraLookPoints)
            {
                if (t == null) continue;
                if (++k == index) return t.position;
            }
            return LookPoint;
        }

        /// <summary>코드에서 만든 대상의 추가 시선 기준점 설정(개발 검수·테스트용).</summary>
        public void SetExtraLookPoints(Transform[] points) => extraLookPoints = points;

        /// <summary>살아 있고, 켜져 있고, 상호작용 가능이며, 다 쓴 일회성 대상이 아니다(거리·시선은 보지 않음).</summary>
        public bool IsAvailable => this != null && isActiveAndEnabled && interactable && !(singleUse && used);

        /// <summary>코드에서 만든 대상의 기준점 설정(개발 검수·테스트용).</summary>
        public void Configure(Transform center, Transform look)
        {
            approachCenter = center;
            lookPoint = look;
        }

        public void SetInteractable(bool value) => interactable = value;

        /// <summary>일회성 사용 상태를 되돌린다(개발·테스트용).</summary>
        public void ResetUsed() => used = false;

        void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
        }

        void OnDisable() => active.Remove(this);

        /// <summary>
        /// 상호작용을 요청한다. 수락되면 true. 실행 중 재진입, 사용 불가, 거절, 처리기 예외는 false(상태 불변).
        /// 수락 뒤 성공 이벤트에서 이 대상이 꺼지거나 파괴돼도 결과는 true로 끝난다.
        /// </summary>
        public bool TryInteract()
        {
            if (executing || !IsAvailable) return false;
            executing = true;
            try
            {
                bool accepted;
                try { accepted = RequestHandler == null || RequestHandler(this); }
                catch (Exception e) { Debug.LogException(e, this); accepted = false; }
                if (!accepted)
                {
                    RejectCount++;
                    return false;
                }
                if (singleUse) used = true; // 성공 이벤트보다 먼저: 구독자가 다시 요청해도 실행되지 않는다
                SuccessCount++;
                var handlers = Interacted;
                if (handlers != null)
                {
                    foreach (var d in handlers.GetInvocationList())
                    {
                        try { ((Action<Interactable>)d)(this); }
                        catch (Exception e) { Debug.LogException(e); }
                    }
                }
                return true;
            }
            finally
            {
                executing = false;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.8f);
            Vector3 c = ApproachCenter;
            const int n = 32;
            for (int k = 0; k < 2; k++)
            {
                float y = k == 0 ? -heightBelow : heightAbove;
                for (int i = 0; i < n; i++)
                {
                    float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                    Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0) * approachRadius, y, Mathf.Sin(a0) * approachRadius),
                                    c + new Vector3(Mathf.Cos(a1) * approachRadius, y, Mathf.Sin(a1) * approachRadius));
                }
            }
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(LookPoint, 0.1f);
        }
    }
}
