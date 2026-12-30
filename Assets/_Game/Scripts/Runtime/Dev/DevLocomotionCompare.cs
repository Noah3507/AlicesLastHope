using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용: Step 16 새 값과 Step 15까지의 값을 게임 안에서 바꿔 가며 비교한다. Player 프리팹에 있어 모든 씬에서 쓴다.
    /// <list type="bullet">
    /// <item>Ctrl+Shift+\: 이동(마력숲의 V 무적 토글과 겹치지 않는 키). 속도·가감속·회전과 Animator Controller를 항상 함께 바꾼다.</item>
    /// <item>Ctrl+Shift+9: 전투. 새 값(공격 중 회피 불가) → 새 값 + 휘두르기 전까지 회피 허용 → 이전 값.</item>
    /// <item>Ctrl+Shift+[: 회피 뒤 일어나기 원본 배속(기본) → 0.95초 → 0.80초.</item>
    /// <item>Ctrl+Shift+]: 타격감. 새 흔들림 + 효과 → 이전 흔들림 + 효과 → 이전 흔들림, 효과 없음.</item>
    /// <item>Ctrl+Shift+E: 아기 인형 난이도. 공격·경직 중인 인형은 끝난 뒤 바뀐다.</item>
    /// <item>Ctrl+Shift+H: 달리기 표시 후보(배속·보폭). 이동 속도 6m/s는 그대로다.</item>
    /// <item>Ctrl+Shift+Y: 걷기 후보. 실제 걷기 속도와 표시를 항상 함께 바꾼다.</item>
    /// <item>Ctrl+Shift+U: 카메라 거리 3.2 → 3.5 → 4.0 m. 실제 거리도 화면에 표시한다.</item>
    /// </list>
    /// 키는 Unity Editor 기본 단축키(예: Ctrl+Shift+C 콘솔)·다른 개발 키와 겹치지 않아야 한다(DevShortcutTests가 확인).
    /// 이동·전투는 땅에서 아무 행동도 하지 않을 때만 바뀐다. 실행 중 복사본만 쓰고 에셋은 바꾸지 않는다. 씬을 다시 열면 새 값으로 돌아온다.
    /// Unity Editor와 Development Build에서만 동작한다(출시 빌드에서는 Awake에서 스스로 꺼진다).
    /// </summary>
    public sealed class DevLocomotionCompare : MonoBehaviour
    {
        static readonly float[] CameraDistances = { 0f, 3.5f, 4f };

        public const Key MovementKey = Key.Backslash, CombatKey = Key.Digit9, EnemyKey = Key.E, RunKey = Key.H, WalkKey = Key.Y, CameraKey = Key.U, GetUpKey = Key.LeftBracket, ImpactKey = Key.RightBracket;
        public const string RunCandidateParameter = "RunCandidate";
        /// <summary>달리기 후보 이름. 0번은 게임 기본이다.</summary>
        public static readonly string[] RunCandidateNames =
            { "원본 ×1.0 (기본)", "원본 ×1.25", "보폭 넓힘 ×1.25", "보폭 넓힘 ×1.4" };
        public const string WalkCandidateParameter = "WalkCandidate";
        /// <summary>걷기 클립: 보폭을 조금 넓히고 흔들림을 줄인 기본, 원본 Walk_F, 보폭을 1.25배 넓힌 이전 클립.</summary>
        public enum WalkClip { Graceful, Source, Wide }
        /// <summary>걷기 후보(클립, 이동 속도 m/s, 배속, 이름). 0번은 게임 기본이며 게임 조정 데이터를 그대로 쓴다.</summary>
        public static readonly (WalkClip clip, float speed, float rate, string name)[] WalkCandidates =
        {
            (WalkClip.Graceful, 1.6f, 1f, "A 1.6 m/s ×1.0 (기본)"), (WalkClip.Graceful, 1.8f, 1.1f, "B 1.8 m/s ×1.1"), (WalkClip.Graceful, 2f, 1.2f, "C 2.0 m/s ×1.2"),
            (WalkClip.Source, 1.8f, 1.1f, "원본 클립 1.8 m/s ×1.1"), (WalkClip.Wide, 1.8f, 1.1f, "보폭 더 넓힘 1.8 m/s ×1.1"), (WalkClip.Wide, 2.4f, 1.6f, "2.4 m/s ×1.6"),
        };

        /// <summary>회피 일어나기 후보(시간 s, 원본 배속, 이름). 배속이 0보다 크면 시간 대신 쓴다. 0번은 게임 기본이며 조정 데이터를 그대로 쓴다.</summary>
        public static readonly (float getUp, float rate, string name)[] GetUpCandidates =
            { (0.95f, 1f, "원본 배속 ×1.0 (기본, 앞 1.35 / 뒤 1.40초)"), (0.95f, 0f, "0.95초"), (0.80f, 0f, "0.80초") };
        public static readonly string[] ImpactNames = { "새 흔들림 + 타격 효과 (기본)", "이전 흔들림 + 타격 효과", "이전 흔들림, 효과 없음 (직전 검수 상태)" };
        /// <summary>이전 설정 0.02/0.025/0.045m가 실제 화면에 보이던 크기. 이전에는 첫 프레임을 건너뛰어 약 절반만 보였다.</summary>
        static readonly (float amplitude, float duration)[] PreviousShake = { (0.01f, 0.10f), (0.0125f, 0.10f), (0.0225f, 0.16f) };

        [SerializeField] PlayerAnimatorBridge bridge;
        [Tooltip("이전 이동 표시 컨트롤러(3.5m/s에 Run_F). 비우면 이동 비교가 꺼진다.")]
        [SerializeField] RuntimeAnimatorController variantB;
        [Tooltip("달리기 후보를 담은 컨트롤러. 비우면 달리기 비교가 꺼진다.")]
        [SerializeField] RuntimeAnimatorController runCompare;

        RuntimeAnimatorController currentController, gameController;
        PlayerController player;
        PlayerCombat combat;
        PlayerCameraController cameraRig;
        PlayerMovementTuning movement, previousMovement, gameMovement, walkMovement;
        PlayerCombatTuning combatTuning, comparedCombat;
        HitImpactFeedback impact;
        BabyDollTuning previousBaby, currentBaby;
        int cameraIndex;
        bool cameraShown;
        float nextEnemyScan, labelUntil;
        string label;

        /// <summary>이전(Step 15까지) 이동 값·표시를 쓰는 중인지.</summary>
        public bool UsingVariantB { get; private set; }
        /// <summary>전투 비교 단계: 0 새 값, 1 새 값 + 휘두르기 전까지 회피 허용, 2 이전 값(Step 15).</summary>
        public int CombatVariant { get; private set; }
        /// <summary>일어나기 후보 번호(<see cref="GetUpCandidates"/>). 전투 이전 값에서는 적용하지 않는다.</summary>
        public int GetUpCandidate { get; private set; }
        /// <summary>타격감 비교 번호(<see cref="ImpactNames"/>).</summary>
        public int ImpactVariant { get; private set; }
        public bool UsingPreviousEnemies { get; private set; }
        /// <summary>달리기 후보 번호(<see cref="RunCandidateNames"/>). 0은 게임 기본.</summary>
        public int RunCandidate { get; private set; }
        /// <summary>걷기 후보 번호(<see cref="WalkCandidates"/>). 0은 게임 기본.</summary>
        public int WalkCandidate { get; private set; }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false;
            if (bridge == null) bridge = GetComponent<PlayerAnimatorBridge>();
            player = GetComponentInParent<PlayerController>();
            combat = GetComponentInParent<PlayerCombat>();
            impact = GetComponentInParent<HitImpactFeedback>();
        }

        void Update()
        {
            if ((UsingPreviousEnemies || currentBaby != null) && Time.unscaledTime >= nextEnemyScan)
            {
                nextEnemyScan = Time.unscaledTime + 0.25f; // 나중에 생기거나 행동 중이던 인형도 맞춘다
                ApplyEnemies();
            }
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            if (k[MovementKey].wasPressedThisFrame) Toggle();
            else if (k[CombatKey].wasPressedThisFrame) CycleCombat();
            else if (k[EnemyKey].wasPressedThisFrame) ToggleEnemies();
            else if (UsedByStageJump(k)) { } // 거인의 방에서는 같은 키가 단계 이동이다. 이동·카메라 비교까지 함께 바뀌지 않게 한다
            else if (k[RunKey].wasPressedThisFrame) CycleRun();
            else if (k[WalkKey].wasPressedThisFrame) CycleWalk();
            else if (k[CameraKey].wasPressedThisFrame) CycleCameraDistance();
            else if (k[GetUpKey].wasPressedThisFrame) CycleGetUp();
            else if (k[ImpactKey].wasPressedThisFrame) CycleImpact();
        }

        static bool UsedByStageJump(Keyboard k)
        {
            foreach (var (key, _) in DevGiantRoomTools.StageKeys)
                if (k[key].wasPressedThisFrame && (key == RunKey || key == WalkKey || key == CameraKey)) return FindFirstObjectByType<DevGiantRoomTools>() != null;
            return false;
        }

        bool Idle => player != null && player.IsGrounded && (combat == null || combat.State == CombatAction.None);

        /// <summary>이동 값과 Animator Controller를 함께 바꾼다. 공중이거나 행동 중이면 바꾸지 않는다.</summary>
        public bool Toggle()
        {
            var animator = bridge != null ? bridge.Animator : null;
            if (animator == null || variantB == null || !Idle) return Refuse();
            if (!UsingVariantB)
            {
                // 다른 도구로 프리셋을 바꿨을 수 있으므로 돌아갈 값을 매번 새로 기억한다.
                currentController = animator.runtimeAnimatorController;
                movement = player.Tuning;
                Destroy(previousMovement);
                previousMovement = Instantiate(movement);
                previousMovement.name = movement.name + " (Step 15)";
                previousMovement.walkSpeed = 3.5f;
                previousMovement.walkAccelTime = 0.10f;
                previousMovement.walkDecelTime = 0.12f;
                previousMovement.runStopDeceleration = 0f;
                previousMovement.turn180Time = 0.18f;
            }
            UsingVariantB = !UsingVariantB;
            player.SetTuning(UsingVariantB ? previousMovement : movement);
            animator.runtimeAnimatorController = UsingVariantB ? variantB : currentController;
            if (!UsingVariantB) SetCandidates(animator); // 컨트롤러가 바뀌면 값이 지워진다
            return Show(UsingVariantB ? "이동: 이전 값 (걷기 3.5 m/s, 달리기 모션)" : $"이동: 새 값 (걷기 {movement.walkSpeed:F1} m/s, 걷기 모션)");
        }

        /// <summary>달리기 표시만 바꾼다(이동 값은 그대로). 이전 이동 값을 비교하는 중이거나 행동 중이면 바꾸지 않는다.</summary>
        public bool CycleRun()
        {
            var animator = bridge != null ? bridge.Animator : null;
            if (!CanCycleCandidates(animator)) return false;
            RunCandidate = (RunCandidate + 1) % RunCandidateNames.Length;
            ApplyCandidates(animator);
            return Show("달리기: " + RunCandidateNames[RunCandidate]);
        }

        /// <summary>걷기 이동 속도와 표시를 함께 바꾼다(가감속 시간·회전·달리기·점프 값은 그대로).</summary>
        public bool CycleWalk()
        {
            var animator = bridge != null ? bridge.Animator : null;
            if (!CanCycleCandidates(animator)) return false;
            if (WalkCandidate == 0) gameMovement = player.Tuning;
            WalkCandidate = (WalkCandidate + 1) % WalkCandidates.Length;
            Destroy(walkMovement);
            walkMovement = null;
            if (WalkCandidate != 0)
            {
                walkMovement = Instantiate(gameMovement);
                walkMovement.name = gameMovement.name + " (walk candidate)";
                walkMovement.walkSpeed = WalkCandidates[WalkCandidate].speed;
            }
            player.SetTuning(WalkCandidate == 0 ? gameMovement : walkMovement);
            ApplyCandidates(animator);
            return Show("걷기: " + WalkCandidates[WalkCandidate].name);
        }

        bool CanCycleCandidates(Animator animator)
        {
            if (UsingVariantB)
            {
                Show("걷기·달리기 후보는 이동 새 값에서만 비교 가능 (Ctrl+Shift+\\로 되돌린 뒤)");
                return false;
            }
            if (animator == null || runCompare == null || !Idle) return Refuse();
            if (RunCandidate == 0 && WalkCandidate == 0) gameController = animator.runtimeAnimatorController;
            return true;
        }

        void ApplyCandidates(Animator animator)
        {
            var want = RunCandidate == 0 && WalkCandidate == 0 ? gameController : runCompare;
            if (animator.runtimeAnimatorController != want) animator.runtimeAnimatorController = want;
            SetCandidates(animator);
        }

        void SetCandidates(Animator animator)
        {
            if (animator.runtimeAnimatorController != runCompare) return;
            animator.SetFloat(RunCandidateParameter, RunCandidate);
            animator.SetFloat(WalkCandidateParameter, WalkCandidate);
        }

        public bool CycleCombat()
        {
            if (!CanChangeCombat()) return false;
            CombatVariant = (CombatVariant + 1) % 3;
            ApplyCombat();
            return Show(CombatVariant == 0 ? "전투: 새 값 (공격 중 회피 불가)" : CombatVariant == 1 ? "전투: 새 값 + 휘두르기 전까지 회피 허용" : "전투: 이전 값");
        }

        /// <summary>회피 뒤 일어나기 시간만 바꾼다(이동 거리·시간, 착지, 무적, 재사용 대기는 그대로).</summary>
        public bool CycleGetUp()
        {
            if (CombatVariant == 2)
            {
                Show("기상 시간 후보는 전투 새 값에서만 비교 가능 (Ctrl+Shift+9로 되돌린 뒤)");
                return false;
            }
            if (!CanChangeCombat()) return false;
            GetUpCandidate = (GetUpCandidate + 1) % GetUpCandidates.Length;
            ApplyCombat();
            return Show("회피 기상: " + GetUpCandidates[GetUpCandidate].name);
        }

        /// <summary>카메라 흔들림 크기와 타격 효과를 함께 비교한다. 피해·넉백·경직은 그대로다.</summary>
        public bool CycleImpact()
        {
            if (!CanChangeCombat()) return false;
            ImpactVariant = (ImpactVariant + 1) % ImpactNames.Length;
            ApplyCombat();
            if (impact != null) impact.EffectsEnabled = ImpactVariant != 2;
            return Show("타격감: " + ImpactNames[ImpactVariant]);
        }

        bool CanChangeCombat()
        {
            if (combat == null || combat.Tuning == null || !Idle) return Refuse();
            if (CombatVariant == 0 && GetUpCandidate == 0 && ImpactVariant == 0) combatTuning = combat.Tuning;
            return true;
        }

        /// <summary>고른 후보를 한 복사본에 모아 적용한다. 모두 기본이면 원래 조정 데이터로 돌아간다.</summary>
        void ApplyCombat()
        {
            var old = comparedCombat;
            comparedCombat = null;
            if (CombatVariant != 0 || GetUpCandidate != 0 || ImpactVariant != 0)
            {
                comparedCombat = CombatVariant == 2 ? PlayerCombatTuning.CreatePreviousCopy(combatTuning) : Instantiate(combatTuning);
                if (CombatVariant == 1) comparedCombat.dodgeCancel = DodgeCancelPolicy.BeforeHit;
                if (CombatVariant != 2)
                {
                    if (GetUpCandidate != 0) (comparedCombat.dodgeRecovery, comparedCombat.dodgeGetUpRate, _) = GetUpCandidates[GetUpCandidate];
                    for (int i = 0; ImpactVariant != 0 && i < PreviousShake.Length; i++)
                        (comparedCombat.attacks[i].shakeAmplitude, comparedCombat.attacks[i].shakeDuration) = PreviousShake[i];
                }
            }
            combat.SetTuning(comparedCombat != null ? comparedCombat : combatTuning);
            Destroy(old);
        }

        public bool ToggleEnemies()
        {
            UsingPreviousEnemies = !UsingPreviousEnemies;
            nextEnemyScan = 0f;
            return Show(UsingPreviousEnemies ? "아기 인형: 이전 값" : "아기 인형: 새 값");
        }

        void ApplyEnemies()
        {
            foreach (var baby in FindObjectsByType<BabyDollController>(FindObjectsSortMode.None))
            {
                if (baby.Tuning == null || baby.Tuning.kind != BabyDollKind.Normal) continue; // 이전 값은 일반 인형에만 있다
                if (baby.Brain.IsAttacking || baby.Brain.State == BabyDollState.Hit) continue;
                if (previousBaby == null)
                {
                    currentBaby = baby.Tuning;
                    previousBaby = BabyDollTuning.CreatePreviousCopy(currentBaby);
                }
                var want = UsingPreviousEnemies ? previousBaby : currentBaby;
                if (baby.Tuning != want) baby.SetTuning(want);
            }
        }

        public bool CycleCameraDistance()
        {
            if (cameraRig == null) cameraRig = FindFirstObjectByType<PlayerCameraController>();
            if (cameraRig == null) return Refuse();
            cameraIndex = (cameraIndex + 1) % CameraDistances.Length;
            cameraRig.DistanceOverride = CameraDistances[cameraIndex];
            cameraShown = true;
            Debug.Log($"[DevLocomotionCompare] 카메라 목표 거리: {cameraRig.DesiredRadius:F1} m");
            return true;
        }

        /// <summary>카메라 목표 거리와 지금 화면 카메라에서 잰 실제 거리. 벽에 가까우면 실제 거리가 더 짧다.</summary>
        public string CameraDistanceText
        {
            get
            {
                if (cameraRig == null) return "";
                var cam = Camera.main;
                float actual = cam != null && cameraRig.Pivot != null ? Vector3.Distance(cam.transform.position, cameraRig.Pivot.position) : 0f;
                return $"카메라 거리: 목표 {cameraRig.DesiredRadius:F1} m{(cameraIndex == 0 ? " (새 값)" : "")} / 실제 {actual:F2} m";
            }
        }

        bool Refuse()
        {
            Show("지금은 바꿀 수 없음 (땅에서 가만히 있을 때만)");
            return false;
        }

        bool Show(string text)
        {
            label = text;
            labelUntil = Time.unscaledTime + 2.5f;
            Debug.Log("[DevLocomotionCompare] " + text);
            return true;
        }

        void OnDestroy()
        {
            Destroy(previousMovement);
            Destroy(walkMovement);
            Destroy(comparedCombat);
            Destroy(previousBaby);
        }

        void OnGUI()
        {
            string active = Time.unscaledTime <= labelUntil ? label
                : (UsingVariantB ? "이동 이전 값 (\\)  " : "") + (CombatVariant == 1 ? "휘두르기 전 회피 허용 (9)  " : CombatVariant == 2 ? "전투 이전 값 (9)  " : "")
                + (GetUpCandidate != 0 && CombatVariant != 2 ? "기상 " + GetUpCandidates[GetUpCandidate].name + " ([)  " : "") + (ImpactVariant != 0 ? ImpactNames[ImpactVariant] + " (])  " : "")
                + (UsingPreviousEnemies ? "인형 이전 값 (E)  " : "") + (RunCandidate != 0 && !UsingVariantB ? $"달리기 {RunCandidateNames[RunCandidate]} (H)  " : "")
                + (WalkCandidate != 0 && !UsingVariantB ? $"걷기 {WalkCandidates[WalkCandidate].name} (Y)" : "");
            if (!string.IsNullOrEmpty(active)) GUI.Label(new Rect(12, Screen.height - 36, 700, 24), active);
            if (cameraShown) GUI.Label(new Rect(12, Screen.height - 58, 700, 24), CameraDistanceText);
        }
    }
}
