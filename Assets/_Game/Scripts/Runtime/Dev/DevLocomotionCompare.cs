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
    /// <item>Ctrl+Shift+9: 전투. 새 값 → 새 값 + 공격 중 회피 불가 → 이전 값.</item>
    /// <item>Ctrl+Shift+E: 아기 인형 난이도. 공격·경직 중인 인형은 끝난 뒤 바뀐다.</item>
    /// <item>Ctrl+Shift+C: 카메라 거리 3.5 → 4.0 → 3.2 m.</item>
    /// </list>
    /// 이동·전투는 땅에서 아무 행동도 하지 않을 때만 바뀐다. 실행 중 복사본만 쓰고 에셋은 바꾸지 않는다. 씬을 다시 열면 새 값으로 돌아온다.
    /// Unity Editor와 Development Build에서만 동작한다(출시 빌드에서는 Awake에서 스스로 꺼진다).
    /// </summary>
    public sealed class DevLocomotionCompare : MonoBehaviour
    {
        static readonly float[] CameraDistances = { 0f, 4f, 3.2f };

        [SerializeField] PlayerAnimatorBridge bridge;
        [Tooltip("이전 이동 표시 컨트롤러(3.5m/s에 Run_F). 비우면 이동 비교가 꺼진다.")]
        [SerializeField] RuntimeAnimatorController variantB;

        RuntimeAnimatorController currentController;
        PlayerController player;
        PlayerCombat combat;
        PlayerCameraController cameraRig;
        PlayerMovementTuning movement, previousMovement;
        PlayerCombatTuning combatTuning, committedCombat, previousCombat;
        BabyDollTuning previousBaby, currentBaby;
        int cameraIndex;
        float nextEnemyScan, labelUntil;
        string label;

        /// <summary>이전(Step 15까지) 이동 값·표시를 쓰는 중인지.</summary>
        public bool UsingVariantB { get; private set; }
        /// <summary>전투 비교 단계: 0 새 값, 1 새 값 + 공격 중 회피 불가, 2 이전 값.</summary>
        public int CombatVariant { get; private set; }
        public bool UsingPreviousEnemies { get; private set; }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false;
            if (bridge == null) bridge = GetComponent<PlayerAnimatorBridge>();
            player = GetComponentInParent<PlayerController>();
            combat = GetComponentInParent<PlayerCombat>();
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
            if (k.backslashKey.wasPressedThisFrame) Toggle();
            else if (k.digit9Key.wasPressedThisFrame) CycleCombat();
            else if (k.eKey.wasPressedThisFrame) ToggleEnemies();
            else if (k.cKey.wasPressedThisFrame) CycleCameraDistance();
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
            return Show(UsingVariantB ? "이동: 이전 값 (걷기 3.5 m/s, 달리기 모션)" : $"이동: 새 값 (걷기 {movement.walkSpeed:F1} m/s, 걷기 모션)");
        }

        public bool CycleCombat()
        {
            if (combat == null || combat.Tuning == null || !Idle) return Refuse();
            if (combatTuning == null)
            {
                combatTuning = combat.Tuning;
                committedCombat = Instantiate(combatTuning);
                committedCombat.name = combatTuning.name + " (no dodge cancel)";
                committedCombat.dodgeCancel = DodgeCancelPolicy.Never;
                previousCombat = PlayerCombatTuning.CreatePreviousCopy(combatTuning);
            }
            CombatVariant = (CombatVariant + 1) % 3;
            combat.SetTuning(CombatVariant == 0 ? combatTuning : CombatVariant == 1 ? committedCombat : previousCombat);
            return Show(CombatVariant == 0 ? "전투: 새 값 (휘두르기 전까지 회피로 취소)" : CombatVariant == 1 ? "전투: 새 값 + 공격 중 회피 불가" : "전투: 이전 값");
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
                if (baby.Tuning == null || baby.Brain.IsAttacking || baby.Brain.State == BabyDollState.Hit) continue;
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
            return Show($"카메라 거리: {cameraRig.DesiredRadius:F1} m" + (cameraIndex == 0 ? " (새 값)" : ""));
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
            Destroy(committedCombat);
            Destroy(previousCombat);
            Destroy(previousBaby);
        }

        void OnGUI()
        {
            string active = Time.unscaledTime <= labelUntil ? label
                : (UsingVariantB ? "이동 이전 값 (\\)  " : "") + (CombatVariant == 1 ? "공격 중 회피 불가 (9)  " : CombatVariant == 2 ? "전투 이전 값 (9)  " : "")
                + (UsingPreviousEnemies ? "인형 이전 값 (E)  " : "") + (cameraIndex != 0 ? $"카메라 {CameraDistances[cameraIndex]:F1} m (C)" : "");
            if (!string.IsNullOrEmpty(active)) GUI.Label(new Rect(12, Screen.height - 36, 700, 24), active);
        }
    }
}
