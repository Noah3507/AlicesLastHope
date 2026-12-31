using System;
using System.Collections.Generic;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Combat
{
    /// <summary>플레이어 전투 행동(요청서 5장). 한 번에 하나만 진행한다.</summary>
    public enum CombatAction { None, Attack1, Attack2, Attack3, ComboRecovery, Dodge, DodgeRecovery, HitStun, Dead, Heal }

    /// <summary>행동이 끝난 이유.</summary>
    public enum CombatEndReason { Completed, ComboContinued, DodgeCancel, Hit, Died, GateBlocked, Teleported, LostGround, External, Disabled, Reset }

    /// <summary>전투 행동의 시각 표시 요청. 브리지가 Animator 상태로 옮긴다. 논리 판정과 무관하다.</summary>
    public readonly struct CombatVisual
    {
        public readonly string state;
        public readonly float clipStart;
        public readonly float speed;
        public readonly float blendIn;

        public CombatVisual(string state, float clipStart, float speed, float blendIn)
        {
            this.state = state;
            this.clipStart = clipStart;
            this.speed = speed;
            this.blendIn = blendIn;
        }

        public bool IsActive => !string.IsNullOrEmpty(state);
        public static CombatVisual None => default;
    }

    /// <summary>사망 뒤 재시작을 맡는 씬 구성 요소(예: CombatTest의 같은 씬 재시작). 없으면 현재 씬을 다시 읽는다(D-5 임시).</summary>
    public interface IDeathRestartHandler
    {
        /// <summary>재시작을 시작했으면 true. false면 실패로 보고 사망 상태를 유지한다.</summary>
        bool TryRestartAfterDeath(PlayerCombat combat);
    }

    /// <summary>
    /// 플레이어 전투 행동의 유일한 상태 기계(요청서 5장): None, Attack1~3, ComboRecovery, Dodge, DodgeRecovery, HitStun, Dead, Heal(물약 사용·개발 시연).
    /// 시간·입력·타격 창·회피 무적 창·강제 이동 요청·시각 표시·무기 표시 요청을 소유한다. HP는 <see cref="PlayerHealth"/>, 물리 이동은 <see cref="PlayerController"/>가 맡는다.
    /// <para>
    /// 실행 순서 −80: 입력 판독(PlayerInputReader −100)과 상호작용(PlayerInteractor −90) 뒤, 이동 시뮬레이션(PlayerController −50) 앞.
    /// F가 같은 프레임에 성공하면 그 프레임의 공격·회피는 무시한다(등록 순서가 아니라 실행 순서와 명시 규칙으로 정한다).
    /// 행동 중에는 컨트롤러의 대기 명령(이동·달리기·점프)을 비워 일반 이동을 막는다.
    /// </para>
    /// <para>
    /// 프레임 처리 순서: ① 사망 처리 ② 외부 제한·순간 이동·연출 이동·지면 상실 취소 ③ 입력(직전 프레임 끝 시각 기준으로 예약 창·취소 판정)
    /// ④ 이번 프레임 dt만큼 시간 진행(판정 창 통과 검사, 다음 타·회복·복귀 전이) ⑤ 이동 명령 정리.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-80)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerCombat : MonoBehaviour
    {
        [SerializeField] PlayerCombatTuning tuning;
        [Tooltip("비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] PlayerHealth health;
        [Tooltip("비우면 같은 오브젝트의 GameplayInputGate. 없으면 외부 제한 없이 동작한다(개발 테스트).")]
        [SerializeField] GameplayInputGate gate;
        [Tooltip("공격·회피 방향 기준 카메라. 비우면 Camera.main.")]
        [SerializeField] Transform cameraTransform;
        [Tooltip("공격은 직전 프레임에도 커서가 잠겨 있고 창 포커스가 있을 때만 시작한다(DevCursorLock 재잠금 클릭 누수 방지).")]
        [SerializeField] bool requireCursorLockForAttack = true;
        [Tooltip("타격 대상 후보 레이어.")]
        [SerializeField] LayerMask targetMask = ~0;
        [Tooltip("타격 가림 레이어(명시 마스크). 기본은 Default만: Ignore Raycast의 투명벽·트리거는 공격을 막지 않는다.")]
        [SerializeField] LayerMask occlusionMask = 1;

        PlayerController controller;
        CharacterController body;
        PlayerInventory inventory;
        PlayerInteractor interactor;
        PlayerInputReader inputReader;
        InputAction attackAction, dodgeAction, moveAction;
        JumpReleaseGuard attackGuard, dodgeGuard;
        GameplayInputGate subscribedGate;
        bool cursorReadyPrev;
        CursorLockMode lastLockState;

        float clock;
        float elapsed;
        int attackIndex = -1;
        bool comboQueued;
        int forcedSerial = -1;
        float dodgeReadyAt = float.NegativeInfinity;
        bool dodgeForward;
        bool healApplied;
        Func<int> itemHeal; // 물약 사용의 회복·차감 처리(개발 시연이면 null). 적용·취소·사망 때 지운다
        float deathElapsed;
        readonly HashSet<int> hitOwners = new();
        readonly HashSet<int> frameOwners = new();
        static readonly Collider[] Overlaps = new Collider[64];
        static readonly RaycastHit[] Occluders = new RaycastHit[16];
        readonly AnimationCurve[] advanceCurves = new AnimationCurve[3];

        // ------------------------------------------------------------------ 공개 상태

        public PlayerCombatTuning Tuning => tuning;
        public PlayerHealth Health => health;
        public CombatAction State { get; private set; }
        /// <summary>현재 행동 시작 뒤 지난 논리 시간 s.</summary>
        public float ActionElapsed => elapsed;
        /// <summary>현재 공격 타(0~2), 공격 중이 아니면 -1.</summary>
        public int AttackIndex => attackIndex;
        public bool ComboQueued => comboQueued;
        /// <summary>현재 휘두르기의 공격 회차 식별자(0이면 없음).</summary>
        public int CurrentAttackId { get; private set; }
        public bool IsAttacking => State == CombatAction.Attack1 || State == CombatAction.Attack2 || State == CombatAction.Attack3;
        /// <summary>None이 아닌 행동이 진행 중(사망 포함). 일반 이동·F 상호작용을 막는다.</summary>
        public bool IsActionActive => State != CombatAction.None;
        public bool IsDead => State == CombatAction.Dead;
        /// <summary>회피 무적 창 안인지(회피 시작 기준 [0.05, 0.30)). 회피가 끝나거나 취소되면 즉시 false.</summary>
        public bool IsDodgeInvulnerable => State == CombatAction.Dodge && tuning != null && Time.frameCount != dodgeStartFrame
            && !(forcedSerial == controller.ForcedMotionSerial && controller.LastForcedMotionEnd == ForcedMotionEnd.LostGround)
            && CombatMath.InWindow(elapsed, tuning.dodgeInvulnerableStart, tuning.dodgeInvulnerableEnd);
        int dodgeStartFrame = -1;
        public bool DodgeWasForward => dodgeForward;
        public float DodgeCooldownRemaining => Mathf.Max(0f, dodgeReadyAt - clock);
        public bool InHitWindow => IsAttacking && CombatMath.InWindow(elapsed, CurrentStep.hitStart, CurrentStep.hitEnd);
        public bool InComboWindow => (State == CombatAction.Attack1 || State == CombatAction.Attack2) && tuning != null && CombatMath.InComboWindow(elapsed, CurrentStep.duration, tuning.comboWindow);
        /// <summary>티스푼을 손에 보여야 하는지(공격 1~3타 진행 중만, Q-104 최신 합의).</summary>
        /// <summary>
        /// 티스푼 표시(D-6): 공격 1~3타 중, 3타 뒤 마무리 경직(기본 자세로 돌아가는 블렌딩) 중, 예약 없이 끝난 1·2타의 복귀 블렌딩 동안.
        /// 복귀 블렌딩 동안 무기 뼈 크기가 공격 클립 1 → 기본 자세 0으로 줄어 손에서 사라진다. 취소(회피·피격·제한 등)는 즉시 숨긴다.
        /// </summary>
        public bool WeaponVisible => IsAttacking || State == CombatAction.ComboRecovery || (State == CombatAction.None && Time.time < weaponLingerUntil);
        float weaponLingerUntil = -1f;
        public bool CombatAllowed => CombatScenePolicy.CombatAllowedNow;
        public bool HasWeapon
        {
            get
            {
                if (inventory == null) inventory = GetComponent<PlayerInventory>();
                return inventory != null && inventory.FirstOfKind(ItemKind.Weapon) != null;
            }
        }
        public bool RequireCursorLockForAttack { get => requireCursorLockForAttack; set => requireCursorLockForAttack = value; }
        public CombatVisual Visual { get; private set; }
        /// <summary>시각 표시 요청이 바뀔 때마다 오른다(같은 상태를 다시 시작해도 바뀐다).</summary>
        public int VisualSerial { get; private set; }
        /// <summary>현재 시각 표시 구간이 시작된 뒤 지난 시간 s(A/B 컨트롤러 교체 때 같은 위치에서 다시 재생하는 데 쓴다).</summary>
        public float VisualElapsed { get; private set; }
        public CombatEndReason LastEndReason { get; private set; }
        public CombatAction LastEndedAction { get; private set; }
        public int TotalHitsApplied { get; private set; }
        public int SwingHitCount { get; private set; }
        public string LastHitResult { get; private set; } = "-";
        /// <summary>마지막 유효 타격이 닿은 대상 표면 위치(월드). <see cref="HitApplied"/> 안에서 읽는다.</summary>
        public Vector3 LastHitPoint { get; private set; }
        /// <summary>마지막 유효 타격이 닿은 콜라이더의 범위(맞은 순간).</summary>
        public Bounds LastHitBounds { get; private set; }
        public int LastHealAmount { get; private set; }
        /// <summary>물약을 마시는 중이고 아직 회복·차감하지 않았는지.</summary>
        public bool ItemHealPending => itemHeal != null;
        public bool RestartRequested { get; private set; }
        public bool RestartFailed { get; private set; }
        public string LastRejectReason { get; private set; } = "-";
        public float DeathElapsed => deathElapsed;
        /// <summary>사망 뒤 재시작 처리기(지정하면 씬 검색보다 우선). 없으면 씬의 활성 IDeathRestartHandler, 그것도 없으면 현재 스테이지를 다시 연다.</summary>
        public IDeathRestartHandler DeathRestartHandler { get; set; }

        public event Action<CombatAction> ActionStarted;
        public event Action<CombatAction, CombatEndReason> ActionEnded;
        /// <summary>공격이 대상에 유효 피해를 줬다(대상, 결과, 타 0~2).</summary>
        public event Action<IDamageable, DamageResult, int> HitApplied;
        /// <summary>사망 연출이 끝나 재시작을 요청했다(한 번).</summary>
        public event Action DeathRestartRequested;

        AttackStep CurrentStep => tuning != null && attackIndex >= 0 ? tuning.Attack(attackIndex) : default;

        // ------------------------------------------------------------------ 수명

        void Awake()
        {
            controller = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
            inputReader = GetComponent<PlayerInputReader>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (gate == null) gate = GetComponent<GameplayInputGate>();
            interactor = GetComponent<PlayerInteractor>();
            var actions = InputSystem.actions;
            if (actions != null)
            {
                attackAction = actions.FindAction("Player/Attack");
                dodgeAction = actions.FindAction("Player/Dodge");
                moveAction = actions.FindAction("Player/Move");
            }
            if (attackAction == null || dodgeAction == null || moveAction == null)
                Debug.LogError("[PlayerCombat] Player/Attack, Player/Dodge or Player/Move input action is missing.", this);
        }

        void OnEnable()
        {
            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Died += OnDied;
            }
            if (controller != null) controller.Teleported += OnTeleported;
            SubscribeGate(gate);
            ArmGuards();
        }

        void OnDisable()
        {
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.Died -= OnDied;
            }
            if (controller != null) controller.Teleported -= OnTeleported;
            SubscribeGate(null);
            // 사망은 정해진 재시작 경로에서만 푼다(요청서 5장). 그 밖의 행동은 정리한다.
            if (State != CombatAction.None && State != CombatAction.Dead) Cancel(CombatEndReason.Disabled);
        }

        void OnApplicationFocus(bool focus) => ArmGuards();

        public void SetTuning(PlayerCombatTuning value)
        {
            tuning = value;
            for (int i = 0; i < advanceCurves.Length; i++) advanceCurves[i] = null;
        }

        public GameplayInputGate Gate
        {
            get => gate;
            set
            {
                gate = value;
                if (isActiveAndEnabled) SubscribeGate(gate);
            }
        }

        public Transform CameraTransform { get => cameraTransform; set => cameraTransform = value; }

        void SubscribeGate(GameplayInputGate g)
        {
            if (subscribedGate == g) return;
            if (subscribedGate != null)
            {
                subscribedGate.BlockStarted -= ArmGuards;
                subscribedGate.Released -= ArmGuards;
            }
            subscribedGate = g;
            if (g != null)
            {
                g.BlockStarted += ArmGuards;
                g.Released += ArmGuards;
            }
        }

        void ArmGuards()
        {
            attackGuard.Arm();
            dodgeGuard.Arm();
        }

        // ------------------------------------------------------------------ 매 프레임

        void Update()
        {
            if (tuning == null || controller == null) return;
            if (subscribedGate != gate && isActiveAndEnabled) SubscribeGate(gate);
            float dt = Time.deltaTime;
            clock += dt;

            bool attackPressed = attackAction != null && attackGuard.Filter(attackAction.IsPressed(), attackAction.WasPressedThisFrame());
            bool dodgePressed = dodgeAction != null && dodgeGuard.Filter(dodgeAction.IsPressed(), dodgeAction.WasPressedThisFrame());
            bool cursorReady = Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
            if (Cursor.lockState != lastLockState) { lastLockState = Cursor.lockState; attackGuard.Arm(); attackPressed = false; }
            if (requireCursorLockForAttack && !cursorReadyPrev) attackPressed = false;
            cursorReadyPrev = cursorReady;

            if (State == CombatAction.Dead)
            {
                UpdateDeath(dt);
                controller.ClearPendingCommand();
                return;
            }

            if (GamePause.IsPaused) // 메뉴에서 누른 키·클릭을 쓰지 않고, 재개 뒤에는 떼고 다시 눌러야 한다. 진행 중인 행동은 시간이 멈춰 그대로 남는다.
            {
                ArmGuards();
                attackPressed = dodgePressed = false;
            }

            bool blocked = gate != null && gate.IsBlocked;
            if (blocked || (gate != null && gate.LastReleaseFrame == Time.frameCount)) { attackPressed = false; dodgePressed = false; }
            if (interactor != null && interactor.LastSuccessFrame == Time.frameCount) { attackPressed = false; dodgePressed = false; }

            if (State != CombatAction.None)
            {
                if (blocked && State != CombatAction.HitStun) Cancel(CombatEndReason.GateBlocked); // 피격 경직·넉백은 비자발 행동이라 제한 중에도 끝까지 진행
                else if (controller.ManualSimulation || body == null || !body.enabled) Cancel(CombatEndReason.External);
                else if (NeedsGround(State) && !controller.IsGrounded) Cancel(CombatEndReason.LostGround);
            }

            HandleInput(attackPressed, dodgePressed);
            if (dt > 0f) Advance(dt);
            if (State != CombatAction.None) controller.ClearPendingCommand();
        }

        static bool NeedsGround(CombatAction a) => a == CombatAction.Attack1 || a == CombatAction.Attack2 || a == CombatAction.Attack3
            || a == CombatAction.ComboRecovery || a == CombatAction.Dodge || a == CombatAction.DodgeRecovery || a == CombatAction.Heal;

        void HandleInput(bool attackPressed, bool dodgePressed)
        {
            switch (State)
            {
                case CombatAction.None:
                    if (dodgePressed && TryStartDodge()) return;
                    if (attackPressed) TryStartAttack();
                    return;
                case CombatAction.Attack1:
                case CombatAction.Attack2:
                    string dodgeReason = null;
                    if (dodgePressed && !CanDodge(out dodgeReason)) LastRejectReason = "dodge: " + dodgeReason;
                    else if (dodgePressed)
                    {
                        // 회피 실행 조건이 모두 맞을 때만 공격을 끊는다. 이미 준 피해는 유지되고 예약·남은 판정은 사라진다.
                        Cancel(CombatEndReason.DodgeCancel);
                        TryStartDodge();
                        return;
                    }
                    if (attackPressed && !comboQueued && CombatMath.InComboWindow(elapsed, CurrentStep.duration, tuning.comboWindow) && CanContinueCombo())
                        comboQueued = true; // 창 안의 첫 새 클릭만. 창 이전 클릭은 저장하지 않는다.
                    return;
                default:
                    return; // 3타·마무리 경직·회피·일어나기·경직·회복 중 입력은 무시(버퍼 없음).
            }
        }

        bool CanAct(out string reason)
        {
            reason = null;
            if (health != null && !health.IsAlive) reason = "dead";
            else if (!CombatAllowed) reason = "combat not allowed in this scene/session";
            else if (gate != null && gate.IsBlocked) reason = "gameplay input blocked";
            else if (body == null || !body.enabled || controller.ManualSimulation) reason = "controller not simulating";
            else if (!controller.IsGrounded) reason = "not on walkable ground";
            return reason == null;
        }

        public bool CanStartAttack(out string reason)
        {
            if (!CanAct(out reason)) return false;
            if (State != CombatAction.None) { reason = "busy: " + State; return false; }
            if (!HasWeapon) { reason = "no weapon"; return false; }
            return true;
        }

        bool CanContinueCombo() => CombatAllowed && HasWeapon && (health == null || health.IsAlive);

        public bool CanDodge(out string reason)
        {
            if (!CanAct(out reason)) return false;
            if (State != CombatAction.None && State != CombatAction.Attack1 && State != CombatAction.Attack2) { reason = "busy: " + State; return false; }
            if (State != CombatAction.None && !CanDodgeCancelNow) { reason = "attack committed"; return false; }
            if (clock < dodgeReadyAt) { reason = $"cooldown {dodgeReadyAt - clock:F2}s"; return false; }
            return true;
        }

        /// <summary>지금 1·2타를 회피로 끊을 수 있는 때인지(조정 데이터의 정책). 게임 기본(Never)에서는 항상 false.</summary>
        bool CanDodgeCancelNow => tuning.dodgeCancel == DodgeCancelPolicy.Anytime
            || tuning.dodgeCancel == DodgeCancelPolicy.BeforeHit && elapsed < CurrentStep.hitStart;

        bool TryStartAttack()
        {
            if (!CanStartAttack(out string reason)) { LastRejectReason = "attack: " + reason; return false; }
            BeginAttack(0);
            return true;
        }

        bool TryStartDodge()
        {
            if (!CanDodge(out string reason)) { LastRejectReason = "dodge: " + reason; return false; }
            var (yaw, direction, forward) = CombatMath.DodgeDirection(CameraRelativeMove(), controller.FacingYaw);
            controller.SetFacingImmediate(yaw);
            if (!controller.BeginForcedMotion(direction, tuning.dodgeDistance, tuning.dodgeDuration)) { LastRejectReason = "dodge: forced motion refused"; return false; }
            forcedSerial = controller.ForcedMotionSerial;
            dodgeForward = forward;
            dodgeStartFrame = Time.frameCount; // 시작 프레임에는 무적이 아니다(저fps에서 첫 프레임 경과가 0.05초를 넘어도)
            // 재사용 기준(D-4): 정상 회피 + 착지 + 일어나기 뒤 재사용 대기. 취소돼도 이 시각보다 빨리 다시 쓰지 못한다(무한 무적 방지).
            dodgeReadyAt = clock - Time.deltaTime + tuning.DodgeCycle(forward);
            EnterState(CombatAction.Dodge, forward
                ? new CombatVisual(CombatStates.DodgeF, tuning.dodgeForwardClipStart, Speed(tuning.dodgeForwardClipStart, tuning.dodgeForwardClipEnd, tuning.dodgeDuration), tuning.dodgeBlendIn)
                : new CombatVisual(CombatStates.DodgeB, tuning.dodgeBackClipStart, Speed(tuning.dodgeBackClipStart, tuning.dodgeBackClipEnd, tuning.dodgeDuration), tuning.dodgeBlendIn));
            return true;
        }

        static float Speed(float start, float end, float duration) => duration > 0f ? Mathf.Max(0.01f, (end - start) / duration) : 1f;

        void BeginAttack(int index)
        {
            var step = tuning.Attack(index);
            float yaw = CombatMath.AttackYaw(CameraRelativeMove(), controller.FacingYaw);
            controller.SetFacingImmediate(yaw);
            attackIndex = index;
            comboQueued = false;
            CurrentAttackId = AttackIds.Next();
            hitOwners.Clear();
            SwingHitCount = 0;
            float total = step.advanceStart + step.advanceDuration;
            if (step.advanceDistance > 0f && total > 0f && controller.BeginForcedMotion(controller.transform.forward, step.advanceDistance, total, AdvanceCurve(index, step)))
                forcedSerial = controller.ForcedMotionSerial;
            else
                controller.StopHorizontal();
            EnterState(CombatAction.Attack1 + index, new CombatVisual(CombatStates.Attack(index), step.clipStart, Mathf.Max(0.01f, step.PlaybackSpeed), step.blendIn));
        }

        /// <summary>전진 곡선: 시작 지연(advanceStart) 동안 0, 이후 부드럽게 1까지.</summary>
        AnimationCurve AdvanceCurve(int index, AttackStep step)
        {
            if (advanceCurves[index] != null) return advanceCurves[index];
            float total = step.advanceStart + step.advanceDuration;
            float s = total > 0f ? Mathf.Clamp01(step.advanceStart / total) : 0f;
            var c = s > 0f
                ? new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(s, 0f, 0f, 0f), new Keyframe(1f, 1f, 0f, 0f))
                : AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            advanceCurves[index] = c;
            return c;
        }

        /// <summary>지금 회복 행동(Item_Heal)을 시작할 수 있는지.</summary>
        /// <param name="closingOwner">곧 입력 제한을 풀 소유자(인벤토리). 이 소유자만 막고 있으면 막히지 않은 것으로 본다.</param>
        public bool CanStartHeal(out string reason, object closingOwner = null)
        {
            reason = null;
            if (health == null || !health.IsAlive) reason = "dead";
            else if (health.Current >= health.Max) reason = "HP full";
            else if (State != CombatAction.None) reason = "busy " + State;
            else if (gate != null && gate.IsBlocked && !(closingOwner != null && gate.OwnerCount == 1 && gate.IsBlockedBy(closingOwner))) reason = "gameplay input blocked";
            else if (tuning == null || !isActiveAndEnabled || body == null || !body.enabled || controller.ManualSimulation || !controller.IsGrounded) reason = "cannot act";
            return reason == null;
        }

        /// <summary>개발 시연: 회복 행동만 보여 주고 <see cref="PlayerCombatTuning.healDemoAmount"/>만큼 회복한다. 물약은 쓰지 않는다.</summary>
        public bool TryStartHealDemo() => StartHeal(null);

        /// <summary>
        /// 물약 사용(DD-145): 같은 회복 행동을 시작하고 회복 시점(0.70초)에 apply를 한 번 부른다. apply가 회복과 수량 차감을 함께 처리하고 회복량을 돌려준다.
        /// 그 전에 피격·취소·사망하면 부르지 않는다.
        /// </summary>
        public bool TryStartItemHeal(Func<int> apply) => apply != null && StartHeal(apply);

        bool StartHeal(Func<int> apply)
        {
            if (!CanStartHeal(out string reason)) { LastRejectReason = "heal: " + reason; return false; }
            itemHeal = apply;
            healApplied = false;
            LastHealAmount = 0;
            controller.StopHorizontal();
            EnterState(CombatAction.Heal, new CombatVisual(CombatStates.Heal, 0f, 1f, 0.1f));
            return true;
        }

        Vector3 CameraRelativeMove()
        {
            Vector2 raw = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;
            // 인벤토리를 닫은 뒤 떼지 않은 이동 키는 걷기와 같이 회피·공격 방향에도 쓰지 않는다(DD-139).
            if (gate != null && gate.IsBlocked || inputReader != null && inputReader.MoveReleaseRequired) raw = Vector2.zero;
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            return LocomotionMath.CameraRelativeMove(raw, cam != null ? cam.eulerAngles.y : 0f);
        }

        void EnterState(CombatAction state, CombatVisual visual)
        {
            State = state;
            elapsed = 0f;
            SetVisual(visual);
            Safe(() => ActionStarted?.Invoke(state));
        }

        void SetVisual(CombatVisual visual)
        {
            Visual = visual;
            VisualSerial++;
            VisualElapsed = 0f;
        }

        // ------------------------------------------------------------------ 시간 진행

        void Advance(float dt)
        {
            float remaining = dt;
            for (int guard = 0; guard < 6 && remaining > 0f && State != CombatAction.None; guard++)
            {
                float prev = elapsed;
                float duration = CurrentDuration();
                float now = prev + remaining;
                float stepEnd = Mathf.Min(now, duration);
                VisualElapsed += stepEnd - prev;
                elapsed = stepEnd;
                if (State == CombatAction.DodgeRecovery && dodgeLanding && stepEnd >= tuning.dodgeLanding) ShowDodgeGetUp(stepEnd - tuning.dodgeLanding);

                if (IsAttacking)
                {
                    var step = CurrentStep;
                    if (CombatMath.WindowCrossed(prev, stepEnd, step.hitStart, step.hitEnd)) PerformHitCheck(step);
                    if (!IsAttacking) return; // 처리기에서 취소·피격·사망(같은 프레임 재진입): 공격 시간으로 다음 상태를 정하지 않는다
                }
                else if (State == CombatAction.Dodge && forcedSerial == controller.ForcedMotionSerial && controller.LastForcedMotionEnd == ForcedMotionEnd.LostGround)
                {
                    End(CombatEndReason.LostGround);
                    return;
                }
                else if (State == CombatAction.Heal && !healApplied && prev < tuning.healApplyTime && stepEnd >= tuning.healApplyTime)
                {
                    healApplied = true;
                    var apply = itemHeal;
                    itemHeal = null;
                    if (apply != null) Safe(() => LastHealAmount = apply());
                    else LastHealAmount = health != null ? health.TryHeal(tuning.healDemoAmount) : 0;
                    if (State != CombatAction.Heal) return; // 회복 이벤트 처리기에서 취소·사망
                }
                else if (State == CombatAction.Dead) return;

                if (now < duration) return;
                remaining = now - duration;
                Transition();
            }
        }

        float CurrentDuration()
        {
            switch (State)
            {
                case CombatAction.Attack1:
                case CombatAction.Attack2:
                case CombatAction.Attack3: return CurrentStep.duration;
                case CombatAction.ComboRecovery: return tuning.comboRecovery;
                case CombatAction.Dodge: return tuning.dodgeDuration;
                case CombatAction.DodgeRecovery: return tuning.DodgeRecoveryTotal(dodgeForward);
                case CombatAction.HitStun: return tuning.hitStun;
                case CombatAction.Heal: return tuning.healDuration;
                default: return float.PositiveInfinity;
            }
        }

        void Transition()
        {
            switch (State)
            {
                case CombatAction.Attack1:
                case CombatAction.Attack2:
                    if (comboQueued && CanContinueCombo() && controller.IsGrounded)
                    {
                        var from = State;
                        LastEndedAction = from;
                        LastEndReason = CombatEndReason.ComboContinued;
                        Safe(() => ActionEnded?.Invoke(from, CombatEndReason.ComboContinued));
                        BeginAttack(attackIndex + 1); // 다음 타 시작 순간의 입력으로 방향을 다시 정한다.
                    }
                    else End(CombatEndReason.Completed);
                    return;
                case CombatAction.Attack3:
                {
                    LastEndedAction = CombatAction.Attack3;
                    LastEndReason = CombatEndReason.Completed;
                    Safe(() => ActionEnded?.Invoke(CombatAction.Attack3, CombatEndReason.Completed));
                    ReleaseAttack();
                    if (forcedSerial == controller.ForcedMotionSerial && controller.IsForcedMotionActive) controller.EndForcedMotion();
                    forcedSerial = -1;
                    // 3타 끝 자세에서 기본 자세로 바로 블렌딩한다(옆으로 든 꼬리 자세를 재생하지 않음). 논리 경직 0.4초는 그대로.
                    EnterState(CombatAction.ComboRecovery, new CombatVisual(CombatStates.ReturnToIdle, 0f, 1f, tuning.comboRecoveryBlend));
                    return;
                }
                case CombatAction.Dodge:
                {
                    LastEndedAction = CombatAction.Dodge;
                    LastEndReason = CombatEndReason.Completed;
                    Safe(() => ActionEnded?.Invoke(CombatAction.Dodge, CombatEndReason.Completed));
                    dodgeLanding = tuning.dodgeLanding > 0f;
                    if (dodgeLanding)
                    {
                        // 착지: 같은 회피 클립을 던지기가 끝난 자리에서 그대로 이어 엎드리는 데까지 보인다(자세가 튀지 않음).
                        float from = dodgeForward ? tuning.dodgeForwardClipEnd : tuning.dodgeBackClipEnd;
                        float to = dodgeForward ? tuning.dodgeForwardLandingEnd : tuning.dodgeBackLandingEnd;
                        EnterState(CombatAction.DodgeRecovery, new CombatVisual(dodgeForward ? CombatStates.DodgeF : CombatStates.DodgeB, from, Speed(from, to, tuning.dodgeLanding), DodgeLandingBlend));
                    }
                    else EnterState(CombatAction.DodgeRecovery, GetUpVisual());
                    return;
                }
                default:
                    End(CombatEndReason.Completed);
                    return;
            }
        }

        /// <summary>시각: 던지기 → 착지 블렌딩 s. 같은 클립의 같은 자리라 짧게 둔다.</summary>
        const float DodgeLandingBlend = 0.03f;
        /// <summary>착지 표시 중(아직 일어나기 표시로 넘어가지 않음).</summary>
        bool dodgeLanding;

        CombatVisual GetUpVisual()
        {
            float start = dodgeForward ? tuning.dodgeForwardGetUpStart : tuning.dodgeBackGetUpStart;
            float end = dodgeForward ? tuning.dodgeForwardGetUpEnd : tuning.dodgeBackGetUpEnd;
            return new CombatVisual(dodgeForward ? CombatStates.DodgeGetUpF : CombatStates.DodgeGetUpB, start, Speed(start, end, tuning.DodgeGetUpTime(dodgeForward)), 0.08f);
        }

        /// <summary>착지가 끝나 일어나기 표시로 바꾼다. 논리 상태(DodgeRecovery)와 시간은 그대로다.</summary>
        void ShowDodgeGetUp(float overshoot)
        {
            dodgeLanding = false;
            SetVisual(GetUpVisual());
            VisualElapsed = overshoot;
        }

        // ------------------------------------------------------------------ 타격

        void PerformHitCheck(AttackStep step)
        {
            Vector3 feet = transform.position;
            Vector3 forward = transform.forward;
            float range = tuning.attackRange;
            Vector3 a = feet + Vector3.up * tuning.attackHeightMin;
            Vector3 b = feet + Vector3.up * tuning.attackHeightMax;
            int count = Physics.OverlapCapsuleNonAlloc(a, b, range, Overlaps, targetMask, QueryTriggerInteraction.Ignore);
            frameOwners.Clear();
            Vector3 eye = feet + Vector3.up * tuning.occlusionOriginHeight;
            for (int i = 0; i < count; i++)
            {
                var c = Overlaps[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                var target = DamageTargets.Find(c);
                if (target == null || ReferenceEquals(target, health)) continue;
                int key = ((Component)target).GetInstanceID();
                if (hitOwners.Contains(key) || frameOwners.Contains(key)) continue;
                if (!target.IsAlive) continue;
                float probeY = Mathf.Clamp(c.bounds.center.y, feet.y + tuning.attackHeightMin, feet.y + tuning.attackHeightMax);
                Vector3 probe = new Vector3(feet.x, probeY, feet.z);
                // 볼록이 아닌 MeshCollider는 ClosestPoint가 입력점을 그대로 돌려주므로(겹침으로 오판) 경계 상자의 가장 가까운 점을 쓴다.
                Vector3 point = c is MeshCollider mc && !mc.convex ? c.bounds.ClosestPoint(probe) : c.ClosestPoint(probe);
                if (!CombatMath.InArc(feet, forward, point, range, tuning.attackHalfAngle, tuning.attackHeightMin, tuning.attackHeightMax)) continue;
                if (Occluded(eye, point, target)) continue;
                frameOwners.Add(key);
                var bounds = c.bounds; // 처치되면 콜라이더가 꺼지므로 먼저 읽는다
                var result = target.TryApplyDamage(new DamageInfo(step.damage, gameObject, feet, CurrentAttackId, step.knockbackDistance, tuning.enemyKnockbackDuration));
                LastHitResult = $"{((Component)target).name}: {result}";
                // 무적·꺼짐은 같은 휘두르기의 남은 창에서 다시 시도할 수 있다(호출당 부작용 없음). 나머지 결과는 이 휘두르기에서 끝.
                if (result != DamageResult.IgnoredInvulnerable && result != DamageResult.IgnoredDisabled) hitOwners.Add(key);
                if (result == DamageResult.Applied || result == DamageResult.Killed)
                {
                    TotalHitsApplied++;
                    SwingHitCount++;
                    LastHitPoint = point;
                    LastHitBounds = bounds;
                    Safe(() => HitApplied?.Invoke(target, result, attackIndex));
                    if (!IsAttacking) return;
                }
            }
        }

        bool Occluded(Vector3 from, Vector3 to, IDamageable target)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 1e-3f) return false;
            int n = Physics.RaycastNonAlloc(from, d / dist, Occluders, dist, occlusionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Occluders[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                var owner = DamageTargets.Find(c);
                if (owner != null) continue; // 다른 적·대상 자신은 가림이 아니다(여러 대상 동시 타격)
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ 종료·취소

        /// <summary>
        /// 공통 행동 종료: 남은 판정·적중 목록·예약 입력·강제 이동·행동 무적(회피 무적은 상태로 결정되므로 즉시 사라짐)·무기 표시·시각 표시를 정리한다.
        /// 피격 무적 타이머와 회피 재사용 대기는 건드리지 않는다. 사망 상태에서는 아무것도 하지 않는다.
        /// </summary>
        public void Cancel(CombatEndReason reason)
        {
            if (State == CombatAction.None || State == CombatAction.Dead) return;
            End(reason);
        }

        void End(CombatEndReason reason)
        {
            var ended = State;
            // 예약 없이 끝난 1·2타: 복귀 블렌딩 동안 티스푼을 손에 남긴다(무기 크기 곡선으로 줄어듦). 그 밖의 종료·취소는 즉시 숨김.
            weaponLingerUntil = reason == CombatEndReason.Completed && (ended == CombatAction.Attack1 || ended == CombatAction.Attack2)
                ? Time.time + (tuning != null ? tuning.exitBlend : 0f) : -1f;
            ReleaseAttack();
            if (forcedSerial == controller.ForcedMotionSerial && controller.IsForcedMotionActive) controller.EndForcedMotion();
            forcedSerial = -1;
            healApplied = true;
            itemHeal = null;
            State = CombatAction.None;
            elapsed = 0f;
            SetVisual(CombatVisual.None);
            LastEndedAction = ended;
            LastEndReason = reason;
            Safe(() => ActionEnded?.Invoke(ended, reason));
        }

        /// <summary>외부 처리기 예외가 상태 기계를 중간에 멈추지 않게 한다(처리기마다 따로 잡는다).</summary>
        void Safe(Action raise)
        {
            try { raise(); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        void ReleaseAttack()
        {
            comboQueued = false;
            attackIndex = -1;
            CurrentAttackId = 0;
            hitOwners.Clear();
        }

        // ------------------------------------------------------------------ 피격·사망

        void OnDamaged(DamageInfo info)
        {
            if (State == CombatAction.Dead || tuning == null || info.guarded) return;
            if (State != CombatAction.None) End(CombatEndReason.Hit);
            Vector3 dir = CombatMath.KnockbackDirection(info.origin, transform.position, controller.FacingYaw, info.source != null);
            float distance = info.knockbackDistance >= 0f ? info.knockbackDistance : tuning.knockbackDistance;
            if (distance > 0f && controller.BeginForcedMotion(dir, distance, tuning.knockbackDuration))
                forcedSerial = controller.ForcedMotionSerial;
            EnterState(CombatAction.HitStun, new CombatVisual(CombatStates.Hit, tuning.hitClipStart, Mathf.Max(0.01f, tuning.hitClipSpeed), tuning.hitBlendIn));
        }

        void OnDied(DamageInfo info)
        {
            if (State == CombatAction.Dead) return;
            var interrupted = State;
            // 사망을 먼저 확정한다(이후 처리기 예외가 있어도 사망 상태·제한은 남는다).
            if (gate != null) gate.Block(this);
            itemHeal = null;
            if (interrupted != CombatAction.None)
            {
                ReleaseAttack();
                forcedSerial = -1;
                healApplied = true;
                LastEndedAction = interrupted;
                LastEndReason = CombatEndReason.Died;
            }
            controller.EndForcedMotion();
            controller.StopHorizontal();
            controller.ClearPendingCommand();
            deathElapsed = 0f;
            RestartRequested = false;
            RestartFailed = false;
            // 사망 전용 소유권: 다른 시스템의 해제로 풀리지 않는다(위에서 이미 걸었다).
            EnterState(CombatAction.Dead, new CombatVisual(CombatStates.Death, 0f, 1f, 0.1f));
            if (interrupted != CombatAction.None) Safe(() => ActionEnded?.Invoke(interrupted, CombatEndReason.Died));
        }

        void UpdateDeath(float dt)
        {
            deathElapsed += dt;
            elapsed = deathElapsed;
            VisualElapsed += dt;
            if (gate != null && !gate.IsBlockedBy(this)) gate.Block(this); // 다른 코드가 게이트를 비워도 다시 건다
            if (RestartRequested || deathElapsed < tuning.deathFallTime + tuning.deathHoldTime) return;
            RestartRequested = true; // 요청은 한 번만
            Safe(() => DeathRestartRequested?.Invoke());
            bool started = false;
            try
            {
                var handler = DeathRestartHandler ?? FindRestartHandler();
                started = handler != null ? handler.TryRestartAfterDeath(this) : ReloadActiveScene();
            }
            catch (Exception e) { Debug.LogException(e, this); }
            if (!started)
            {
                RestartFailed = true;
                Debug.LogError("[PlayerCombat] Stage restart after death failed. The player stays dead; use the dev reset to recover.", this);
            }
        }

        static IDeathRestartHandler FindRestartHandler()
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb is IDeathRestartHandler h && mb.isActiveAndEnabled) return h;
            return null;
        }

        bool ReloadActiveScene()
        {
            var scene = gameObject.scene;
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path)) return false;
            return StageSceneLoader.LoadSingle(scene.path) != null;
        }

        /// <summary>
        /// 같은 씬 재시작·개발 리셋: HP 최대, 행동·콤보·회피 대기·사망 제한·시각 표시를 처음으로 돌린다. 세션 상태(해금 등)는 건드리지 않는다.
        /// </summary>
        public void ResetForRestart()
        {
            if (State != CombatAction.None && State != CombatAction.Dead) End(CombatEndReason.Reset);
            ReleaseAttack();
            if (controller != null) controller.EndForcedMotion();
            forcedSerial = -1;
            State = CombatAction.None;
            elapsed = 0f;
            deathElapsed = 0f;
            dodgeReadyAt = float.NegativeInfinity;
            RestartRequested = false;
            RestartFailed = false;
            LastRejectReason = "-";
            if (gate != null) gate.Unblock(this);
            if (health != null) health.ResetFull();
            SetVisual(CombatVisual.None);
            ArmGuards();
        }

        void OnTeleported()
        {
            // 낙하 복구·개발 이동 등. 사망은 유지한다(요청서 12장: 순간 이동이 Dead를 되돌리지 않음).
            if (State != CombatAction.None && State != CombatAction.Dead) End(CombatEndReason.Teleported);
        }
    }

    /// <summary>Animator 전투 상태 이름(빌더와 브리지가 같이 쓴다).</summary>
    public static class CombatStates
    {
        public const string Attack1 = "Attack1";
        public const string Attack2 = "Attack2";
        public const string Attack3 = "Attack3";
        public const string ComboRecovery = "ComboRecovery";
        public const string DodgeF = "DodgeF";
        public const string DodgeB = "DodgeB";
        public const string DodgeGetUpF = "DodgeGetUpF";
        public const string DodgeGetUpB = "DodgeGetUpB";
        public const string Hit = "Hit";
        public const string Death = "Death";
        public const string Heal = "Heal";
        /// <summary>
        /// 전투 상태가 아니라 기본 이동 상태(Locomotion)로 블렌딩하라는 표시(3타 마무리 경직). 전투 우선권(Combat)은 켜 둔 채라
        /// 경직 동안 AnyState 점프 전이가 끼어들지 않는다. <see cref="All"/>에는 넣지 않는다(빌더가 만드는 상태가 아님).
        /// </summary>
        public const string ReturnToIdle = "Locomotion";
        /// <summary>전투 상태 우선권 bool 파라미터: 켜져 있으면 AnyState 점프 전이가 전투 상태를 덮지 않는다.</summary>
        public const string CombatParameter = "Combat";

        public static string Attack(int index) => index == 0 ? Attack1 : index == 1 ? Attack2 : Attack3;
        public static readonly string[] All = { Attack1, Attack2, Attack3, ComboRecovery, DodgeF, DodgeB, DodgeGetUpF, DodgeGetUpB, Hit, Death, Heal };
    }
}
