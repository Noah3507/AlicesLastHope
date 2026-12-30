using System;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Interaction
{
    /// <summary>
    /// 플레이어의 F키 상호작용(5단계, DD-060·DD-061). 플레이어 루트(발 기준)에 붙인다.
    /// <para><b>선택·표시</b>: 실제 출력 카메라가 갱신된 직후(<see cref="CinemachineCore.CameraUpdatedEvent"/>, 다른 Brain은 무시) 또는 Brain이 없으면 LateUpdate에서
    /// 후보(활성 <see cref="Interactable"/> 목록)를 접근 원기둥 → 카메라 시선(허용각·화면 안·플레이어 뒤쪽 제외) → 가시선 순으로 거르고 하나를 골라
    /// 안내(<see cref="InteractPromptView"/>)에 보인다. 이것이 <see cref="DisplayedTarget"/>이다.</para>
    /// <para><b>실행</b>: Update(실행 순서 −90: 입력 리더 −100 뒤, PlayerController −50 앞)에서 F(Player/Interact)를 누른 프레임에만 처리한다.
    /// 실행 후보는 새로 찾지 않고 <b>직전에 화면에 그려진 프레임의 표시 대상</b>(<see cref="ExecutableTarget"/>)만 쓴다. 같은 프레임에 이미 다시 고른 결과
    /// (예: Cinemachine이 Update보다 먼저 카메라를 갱신한 경우)는 아직 화면에 나가지 않았으므로 쓰지 않는다. 실행 직전에 그 대상의 유효성과 입력 제한을 다시 확인하고,
    /// 무효면 아무것도 실행하지 않는다(더 좋은 새 후보로 바꾸지 않는다).</para>
    /// <para><b>입력 제한</b>: <see cref="GameplayInputGate"/> 제한 중·선택적 공급자(<see cref="IInteractionContext"/>)가 허용하지 않을 때·안내 뷰가 꺼졌을 때는 안내를 숨기고 입력을 받지 않는다.
    /// 제한 시작·해제 때 <see cref="JumpReleaseGuard"/>를 걸어 제한을 지나 누르고 있던 F와 해제 프레임의 F를 무시한다(떼고 다시 눌러야 함, T와 같은 규칙).
    /// 성공해도 입력 제한을 스스로 얻지 않는다(필요한 콘텐츠 실행기가 얻는다).</para>
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    public sealed class PlayerInteractor : MonoBehaviour
    {
        public const string InteractActionPath = "Player/Interact";
        public const float DefaultEyeHeight = 1.2f;
        public const float DefaultMaxAimAngle = 20f;
        public const float DefaultSwitchMargin = 4f;
        public const float DefaultBehindTolerance = 0.5f;
        const int MaxHitBuffer = 256;

        [Tooltip("입력 제한 게이트. 비우면 같은 오브젝트의 GameplayInputGate.")]
        [SerializeField] GameplayInputGate inputGate;
        [Tooltip("시선 판정 카메라(실제 렌더링 카메라). 비우면 Camera.main.")]
        [SerializeField] Camera viewCamera;
        [SerializeField] InteractPromptView promptView;
        [Tooltip("IInteractionContext를 구현한 컴포넌트(챕터 진행 상태 연결). 선택.")]
        [SerializeField] MonoBehaviour context;
        [Tooltip("켜면 context가 없거나 파괴·비활성이면 상호작용을 막는다.")]
        [SerializeField] bool requireContext;
        [Header("임시 튜닝값(DD-061, 직접 플레이 후 조정)")]
        [Tooltip("가시선 기준점 높이 m(발 기준).")]
        [SerializeField, Min(0f)] float eyeHeight = DefaultEyeHeight;
        [Tooltip("카메라 정면과 시선 기준점 사이 허용각(도).")]
        [SerializeField, Range(0f, 90f)] float maxAimAngle = DefaultMaxAimAngle;
        [Tooltip("현재 대상을 유지하는 여유각(도). 새 후보가 이만큼 더 가운데여야 바뀐다.")]
        [SerializeField, Range(0f, 30f)] float switchMarginDegrees = DefaultSwitchMargin;
        [Tooltip("플레이어보다 카메라 쪽(뒤쪽) 대상을 빼는 허용 거리 m(카메라 수평 정면 투영).")]
        [SerializeField, Min(0f)] float behindPlayerTolerance = DefaultBehindTolerance;
        [Tooltip("점프·낙하 중에도 조건을 만족하면 상호작용을 허용한다(임시).")]
        [SerializeField] bool allowWhileAirborne = true;

        InputAction interact;
        PlayerController controller;
        JumpReleaseGuard pressGuard;
        GameplayInputGate subscribedGate;
        bool cameraSubscribed;
        int lastConsumeFrame = -1;
        PlayerCombat combat;
        int lastBrainEventFrame = -1000;
        bool executing;

        Interactable displayed;
        int displayedFrame = -1;
        Interactable rendered;

        RaycastHit[] hits = new RaycastHit[16];
        readonly List<InteractionCandidate> candidates = new();
        readonly List<Interactable> candidateTargets = new();

        /// <summary>상호작용이 수락된 뒤(대상의 성공 이벤트·진행 상태 알림 다음) 발생한다. 구독자 예외는 격리된다.</summary>
        public event Action<Interactable> InteractionSucceeded;

        /// <summary>마지막 선택 결과로 지금 안내에 보이는 대상(이번 프레임에 다시 골랐을 수 있음).</summary>
        public Interactable DisplayedTarget => displayed != null ? displayed : null;
        /// <summary>F 입력이 실행할 수 있는 대상: 마지막으로 화면에 그려진 프레임의 최종 표시 대상.</summary>
        public Interactable ExecutableTarget
        {
            get
            {
                var t = displayedFrame < Time.frameCount ? displayed : rendered;
                return t != null ? t : null;
            }
        }
        public InteractPromptView PromptView => promptView;
        public bool PressSuppressed => pressGuard.Armed;
        public bool IsExecuting => executing;
        public int RefreshCount { get; private set; }
        public int LastRefreshFrame { get; private set; } = -1;
        public int BrainRefreshCount { get; private set; }
        /// <summary>대상에 실행을 요청한 횟수(수락·거절 모두).</summary>
        public int RequestCount { get; private set; }
        public int SuccessCount { get; private set; }
        /// <summary>마지막 F 처리 결과(진단·검수용).</summary>
        public string LastResult { get; private set; } = "-";
        public Interactable LastSucceeded { get; private set; }
        public float EyeHeight { get => eyeHeight; set => eyeHeight = Mathf.Max(0f, value); }
        public float MaxAimAngle { get => maxAimAngle; set => maxAimAngle = Mathf.Clamp(value, 0f, 90f); }
        public float SwitchMarginDegrees { get => switchMarginDegrees; set => switchMarginDegrees = Mathf.Max(0f, value); }
        public float BehindPlayerTolerance { get => behindPlayerTolerance; set => behindPlayerTolerance = Mathf.Max(0f, value); }
        public bool AllowWhileAirborne { get => allowWhileAirborne; set => allowWhileAirborne = value; }
        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
        public Camera ViewCamera { get => viewCamera != null ? viewCamera : Camera.main; set => viewCamera = value; }
        GameplayInputGate Gate => inputGate != null ? inputGate : null;

        /// <summary>코드에서 구성한다(테스트·씬 빌더). 켜져 있으면 구독을 옮긴다.</summary>
        public void Configure(GameplayInputGate gate, Camera cam, InteractPromptView view, MonoBehaviour interactionContext, bool contextRequired)
        {
            inputGate = gate;
            viewCamera = cam;
            promptView = view;
            context = interactionContext;
            requireContext = contextRequired;
            if (isActiveAndEnabled) { SyncGate(); pressGuard.Arm(); ClearDisplay(); }
        }

        void Awake()
        {
            if (inputGate == null) inputGate = GetComponent<GameplayInputGate>();
            controller = GetComponent<PlayerController>();
            var actions = InputSystem.actions;
            interact = actions != null ? actions.FindAction(InteractActionPath, false) : null;
            if (interact == null) Debug.LogError("[PlayerInteractor] Input action " + InteractActionPath + " not found; interaction disabled.", this);
        }

        void OnEnable()
        {
            if (!cameraSubscribed)
            {
                CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
                cameraSubscribed = true;
            }
            SyncGate();
            pressGuard.Arm(); // 켜지기 전부터 눌려 있던 F는 쓰지 않는다
            ClearDisplay();
        }

        void OnDisable()
        {
            if (cameraSubscribed)
            {
                CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);
                cameraSubscribed = false;
            }
            SubscribeGate(null);
            ClearDisplay();
        }

        void SyncGate() => SubscribeGate(isActiveAndEnabled ? Gate : null);

        void SubscribeGate(GameplayInputGate gate)
        {
            if (subscribedGate == gate) return;
            if (subscribedGate != null)
            {
                subscribedGate.BlockStarted -= OnBlockStarted;
                subscribedGate.Released -= OnReleased;
            }
            subscribedGate = gate;
            if (gate != null)
            {
                gate.BlockStarted += OnBlockStarted;
                gate.Released += OnReleased;
            }
        }

        void OnBlockStarted()
        {
            pressGuard.Arm();
            ClearDisplay();
        }

        void OnReleased() => pressGuard.Arm();

        /// <summary>표시와 실행 후보를 모두 비운다(안내 즉시 숨김). 같은 프레임의 다음 선택은 다음 프레임부터 실행 후보가 된다.</summary>
        void ClearDisplay()
        {
            displayed = null;
            rendered = null;
            displayedFrame = Time.frameCount;
            if (promptView != null) promptView.Hide();
        }

        /// <summary>마지막으로 상호작용이 성공한 프레임(Time.frameCount). 전투(PlayerCombat, −80)는 이 프레임의 공격·회피 입력을 쓰지 않는다. 없으면 -1.</summary>
        public int LastSuccessFrame { get; private set; } = -1;

        bool CombatBusy
        {
            get
            {
                if (combat == null) combat = GetComponent<PlayerCombat>();
                return combat != null && combat.isActiveAndEnabled && combat.IsActionActive;
            }
        }

        /// <summary>지금 안내를 보이고 F를 받아도 되는지(대상과 무관한 조건).</summary>
        public bool IsAvailable
        {
            get
            {
                if (!isActiveAndEnabled || interact == null) return false;
                if (promptView == null || !promptView.isActiveAndEnabled) return false; // 보이지 않는 대상은 실행하지 않는다
                var cam = ViewCamera;
                if (cam == null || !cam.isActiveAndEnabled) return false;
                var gate = Gate;
                if (gate != null && gate.IsBlocked) return false; // 파괴된 소유자 정리로 Released가 여기서 날 수 있다(가드만 건다)
                if (GamePause.IsPaused) return false; // 일시 정지 메뉴(닫은 뒤에는 F를 떼고 다시 눌러야 한다)
                if (!allowWhileAirborne && controller != null && !controller.IsGrounded) return false;
                if (CombatBusy) return false; // 공격·회피·경직·사망 등 전투 행동 중에는 안내와 F를 쓰지 않는다(Step 9)
                return ContextAllows();
            }
        }

        bool ContextAllows()
        {
            if (context == null) return !requireContext; // 파괴된 공급자도 여기(Unity null)
            if (context is not IInteractionContext c || !context.isActiveAndEnabled) return false;
            return c.CanInteract;
        }

        bool ShowTutorial()
        {
            if (context == null || context is not IInteractionContext c || !context.isActiveAndEnabled) return false;
            return c.ShowFirstUseTutorial;
        }

        void Update()
        {
            if (subscribedGate != Gate) SyncGate();
            if (interact == null) return;
            bool pressed = interact.IsPressed();
            bool pressedThisFrame = interact.WasPressedThisFrame();
            if (!IsAvailable)
            {
                pressGuard.Arm();
                if (displayed != null || rendered != null) ClearDisplay();
                return;
            }
            if (!pressGuard.Filter(pressed, pressedThisFrame)) return;
            var gate = Gate;
            if (gate != null && gate.LastReleaseFrame == Time.frameCount) return; // 해제 프레임의 입력은 쓰지 않는다
            if (lastConsumeFrame == Time.frameCount) return; // 같은 프레임 두 번 소비 없음
            lastConsumeFrame = Time.frameCount;
            TryExecute(ExecutableTarget);
        }

        /// <summary>
        /// 표시됐던 대상 하나만 실행한다. 실행 중 재진입·사용 불가·대상 무효면 false. 대상이 수락하면 대상의 성공 이벤트(일회성 상태는 그 전에 기록) → 진행 상태 알림 → 이 컴포넌트의 성공 이벤트 순.
        /// 성공 콜백에서 제한·파괴·비활성화·재시작이 일어나도 수락 결과를 뒤집지 않고, 끝나면 표시를 비운다.
        /// </summary>
        bool TryExecute(Interactable target)
        {
            if (target == null) { LastResult = "no displayed target"; return false; }
            if (executing) { LastResult = "ignored (already executing)"; return false; }
            executing = true;
            bool success = false;
            try
            {
                if (!IsAvailable) { LastResult = "ignored (unavailable)"; return false; }
                var cam = ViewCamera;
                if (!Evaluate(target, cam, out _)) { LastResult = $"displayed target no longer valid ({SafeName(target)})"; return false; }
                RequestCount++;
                string name = SafeName(target);
                if (!target.TryInteract()) { LastResult = $"rejected by {name}"; return false; }
                success = true;
                SuccessCount++;
                LastSuccessFrame = Time.frameCount;
                LastSucceeded = target;
                LastResult = $"interacted with {name}";
                NotifyContext(target);
                var handlers = InteractionSucceeded;
                if (handlers != null)
                {
                    foreach (var d in handlers.GetInvocationList())
                    {
                        try { ((Action<Interactable>)d)(target); }
                        catch (Exception e) { Debug.LogException(e); }
                    }
                }
                return true;
            }
            finally
            {
                executing = false;
                if (success) ClearDisplay(); // 일회성 대상은 사라지고, 재사용 대상은 다음 선택에서 다시 보인다
            }
        }

        void NotifyContext(Interactable target)
        {
            if (context == null || context is not IInteractionContext c) return;
            try { c.NotifyInteractionSucceeded(target); }
            catch (Exception e) { Debug.LogException(e); }
        }

        static string SafeName(Interactable t) => t != null ? t.name : "(destroyed)";

        void OnCameraUpdated(CinemachineBrain brain)
        {
            if (brain == null) return;
            var cam = ViewCamera;
            if (cam == null || brain.OutputCamera != cam) return; // 다른 Brain의 갱신은 무시
            BrainRefreshCount++;
            lastBrainEventFrame = Time.frameCount;
            Refresh(cam);
        }

        // Cinemachine Brain이 출력 카메라를 갱신하지 않는 경우(Brain 없음·꺼짐, 테스트 장면)의 갱신.
        // Brain(LateUpdate, 실행 순서 0)은 이 LateUpdate(−90)보다 늦게 오므로, 직전 프레임까지 Brain 갱신을 받았다면 이번 프레임도 Brain을 기다린다
        // (카메라가 움직이기 전 자세로 한 번 더 계산하지 않음). Brain이 멈추면 다음 프레임부터 여기서 갱신한다.
        void LateUpdate()
        {
            if (lastBrainEventFrame >= Time.frameCount - 1) return;
            Refresh(ViewCamera);
        }

        /// <summary>후보를 다시 골라 안내를 갱신한다. 한 프레임에 여러 번 불려도 마지막 결과가 그 프레임 화면의 표시 대상이 된다.</summary>
        public void Refresh(Camera cam)
        {
            int frame = Time.frameCount;
            if (displayedFrame != frame)
            {
                rendered = displayed; // 직전 프레임의 최종 표시 = 화면에 그려진 대상
                displayedFrame = frame;
            }
            RefreshCount++;
            LastRefreshFrame = frame;
            if (executing) return;
            displayed = cam != null && IsAvailable ? Select(cam) : null;
            if (promptView == null) return;
            if (displayed != null) promptView.Show(displayed.PromptText, ShowTutorial() ? InteractionTexts.FirstUseTutorial : null);
            else promptView.Hide();
        }

        Interactable Select(Camera cam)
        {
            candidates.Clear();
            candidateTargets.Clear();
            var list = Interactable.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (t == null || !Evaluate(t, cam, out var c)) continue;
                candidates.Add(c);
                candidateTargets.Add(t);
            }
            var current = displayed != null ? displayed : null;
            int index = InteractionMath.Select(candidates, current != null ? current.GetInstanceID() : 0, current != null, switchMarginDegrees);
            var chosen = index >= 0 ? candidateTargets[index] : null;
            candidateTargets.Clear();
            return chosen;
        }

        /// <summary>대상이 지금 모든 조건(사용 가능, 접근 원기둥, 정책에 따른 시선·화면·뒤쪽·가시선)을 만족하는지. 경쟁 후보는 보지 않는다.</summary>
        public bool Evaluate(Interactable target, Camera cam, out InteractionCandidate candidate)
        {
            candidate = default;
            if (target == null || !target.IsAvailable || cam == null) return false;
            Vector3 feet = transform.position;
            Vector3 center = target.ApproachCenter;
            if (!InteractionMath.InCylinder(feet, center, target.ApproachRadius, target.HeightBelow, target.HeightAbove)) return false;
            Transform camT = cam.transform;
            Vector3 eye = EyePosition;
            // 기준점이 여럿이면(큰 대상) 조건을 모두 만족하는 점 중 시선각이 가장 작은 점을 쓴다. 기본 대상은 기준점 하나다.
            float angle = float.PositiveInfinity;
            int points = target.LookPointCount;
            for (int i = 0; i < points; i++)
            {
                Vector3 look = target.GetLookPoint(i);
                float a = InteractionMath.AimAngle(camT.position, camT.forward, look);
                if (a >= angle) continue;
                if (target.RequireCameraAim)
                {
                    if (a > maxAimAngle) continue;
                    if (!InteractionMath.InView(cam.WorldToViewportPoint(look), cam.nearClipPlane)) continue;
                    if (!InteractionMath.NotBehindPlayer(camT.position, camT.forward, eye, look, behindPlayerTolerance)) continue;
                }
                if (target.RequireLineOfSight && !HasLineOfSight(eye, target, look)) continue;
                angle = a;
            }
            if (float.IsPositiveInfinity(angle)) return false;
            candidate = new InteractionCandidate
            {
                id = target.GetInstanceID(),
                aimAngle = angle,
                horizontalDistance = InteractionMath.HorizontalDistance(feet, center),
            };
            return true;
        }

        /// <summary>
        /// eye에서 대상 시선 기준점까지 장애물이 없는지. 기본 레이어(Ignore Raycast 투명벽은 제외), 트리거 제외, 플레이어 자신·대상 자신의 콜라이더 제외.
        /// 결과가 거리순이라고 가정하지 않고 모든 충돌을 본다. 버퍼가 가득 차면 키워 다시 확인하고, 최대 크기에서도 가득 차면 확인할 수 없으므로 가려진 것으로 본다.
        /// 다른 상호작용 대상의 콜라이더도 장애물이다(락온의 임시 예외 정책과 다름).
        /// </summary>
        public bool HasLineOfSight(Vector3 eye, Interactable target) => HasLineOfSight(eye, target, target.LookPoint);

        /// <summary>eye에서 대상의 지정 시선 기준점까지 장애물이 없는지(규칙은 위와 같다).</summary>
        public bool HasLineOfSight(Vector3 eye, Interactable target, Vector3 point)
        {
            Vector3 delta = point - eye;
            float distance = delta.magnitude;
            if (distance < 1e-4f) return true;
            Vector3 dir = delta / distance;
            int count;
            while (true)
            {
                count = Physics.RaycastNonAlloc(eye, dir, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < hits.Length) break;
                if (hits.Length >= MaxHitBuffer) return false;
                hits = new RaycastHit[hits.Length * 2];
            }
            Transform self = transform, targetRoot = target.transform;
            for (int i = 0; i < count; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                Transform t = col.transform;
                if (t.IsChildOf(self) || t.IsChildOf(targetRoot)) continue;
                return false;
            }
            return true;
        }
    }
}
