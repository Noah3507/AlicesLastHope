using System;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Inventory
{
    public enum InventoryCloseReason
    {
        None = 0,
        /// <summary>I 또는 ESC.</summary>
        Requested = 1,
        /// <summary>낙하 복구·디렉터 재시작/로드·컷신 시작·비활성화로 강제로 닫혔다.</summary>
        Forced = 2,
    }

    /// <summary>
    /// 인벤토리 열기/닫기(7-2 임시). I(Player/Inventory)로 열고 I·ESC(UI/Cancel)로 닫는다. 커서 잠금은 유지한다(U-6, 키보드 전용).
    /// 열기 조건: 기능 해제됨, 게임플레이 시작, 재시작·로드 아님, 입력 제한 없음, 접지, 컷신 대사·암전·낙하 복구 아님.
    /// 또는 튜토리얼 모드(<see cref="BeginTutorial"/>: 획득 연출이 입력을 막은 채 I만 허용). 열려 있는 동안 자기 토큰으로 입력을 막고 ESC를 점유한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryController : MonoBehaviour
    {
        public const string InventoryActionPath = "Player/Inventory";
        public const string CancelActionPath = "UI/Cancel";

        [SerializeField] PlayerInventory inventory;
        [SerializeField] InventoryView view;
        [SerializeField] Chapter0Director director;
        [SerializeField] PlayerController player;
        [SerializeField] FallRecovery recovery;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;

        InputAction inventoryAction, cancelAction;
        JumpReleaseGuard openGuard, closeGuard, cancelGuard;
        bool holdsGate;
        int lastToggleFrame = -1;
        object tutorialOwner;

        public event Action Opened;
        public event Action<InventoryCloseReason> Closed;

        public bool IsOpen { get; private set; }
        public bool IsTutorialMode => tutorialOwner != null;
        public PlayerInventory Inventory => inventory;
        public InventoryView View => view;
        public int OpenCount { get; private set; }
        public InventoryCloseReason LastCloseReason { get; private set; }
        public string LastRefusal { get; private set; }
        /// <summary>진단: 입력 액션 상태.</summary>
        public string InputDiag => inventoryAction == null ? "no Player/Inventory action" :
            $"inv enabled={inventoryAction.enabled} pressed={inventoryAction.IsPressed()} controls={inventoryAction.controls.Count} cancel={(cancelAction != null ? cancelAction.enabled.ToString() : "none")} refuse='{RefuseReason()}' last='{LastRefusal}'";
        /// <summary>테스트: 실제 키 대신 이 값을 입력으로 쓴다(null이면 실제 입력).</summary>
        internal Func<bool> InventoryPressedForTests { get; set; }
        internal Func<bool> CancelPressedForTests { get; set; }

        GameplayInputGate Gate => director != null ? director.InputGate : null;

        internal void Configure(PlayerInventory playerInventory, InventoryView inventoryView, Chapter0Director stageDirector, PlayerController playerController,
            FallRecovery fallRecovery, DialogueRunner runner, ScreenFader screenFader)
        {
            inventory = playerInventory;
            view = inventoryView;
            director = stageDirector;
            player = playerController;
            recovery = fallRecovery;
            dialogueRunner = runner;
            fader = screenFader;
        }

        void OnEnable()
        {
            var actions = InputSystem.actions;
            inventoryAction = actions != null ? actions.FindAction(InventoryActionPath) : null;
            cancelAction = actions != null ? actions.FindAction(CancelActionPath) : null;
            if (inventoryAction != null && !inventoryAction.enabled) inventoryAction.Enable();
            if (cancelAction != null && !cancelAction.enabled) cancelAction.Enable();
            openGuard.Arm(); // 켜지기 전부터 눌려 있던 키는 쓰지 않는다
            closeGuard.Arm();
            cancelGuard.Arm();
            if (director != null) director.RestartStarted += OnRestartStarted;
            if (recovery != null) recovery.RecoveryStarted += OnRecoveryStarted;
        }

        void OnDisable()
        {
            if (director != null) director.RestartStarted -= OnRestartStarted;
            if (recovery != null) recovery.RecoveryStarted -= OnRecoveryStarted;
            if (IsOpen) Close(InventoryCloseReason.Forced);
            tutorialOwner = null;
        }

        void OnRestartStarted() { if (IsOpen) Close(InventoryCloseReason.Forced); }
        void OnRecoveryStarted(FallRecoveryReason _) { if (IsOpen) Close(InventoryCloseReason.Forced); }

        /// <summary>획득 연출이 입력을 막은 상태에서 I로만 열 수 있게 한다(owner: 연출). 연출이 끝나면 <see cref="EndTutorial"/>.</summary>
        public void BeginTutorial(object owner) => tutorialOwner = owner;

        public void EndTutorial(object owner)
        {
            if (ReferenceEquals(tutorialOwner, owner)) tutorialOwner = null;
        }

        bool InventoryPressed()
        {
            if (InventoryPressedForTests != null) return InventoryPressedForTests();
            if (inventoryAction == null) return false;
            bool held = inventoryAction.IsPressed(), down = inventoryAction.WasPressedThisFrame();
            // JumpReleaseGuard는 구조체다: 필드에 직접 불러야 해제 상태가 남는다(삼항 식은 복사본을 바꾼다).
            return IsOpen ? closeGuard.Filter(held, down) : openGuard.Filter(held, down);
        }

        bool CancelPressed()
        {
            if (CancelPressedForTests != null) return CancelPressedForTests();
            return cancelAction != null && cancelGuard.Filter(cancelAction.IsPressed(), cancelAction.WasPressedThisFrame());
        }

        void Update()
        {
            if (IsOpen)
            {
                string forced = ForcedCloseReason();
                if (forced != null)
                {
                    LastRefusal = "forced close: " + forced;
                    Close(InventoryCloseReason.Forced);
                    return;
                }
                bool cancel = CancelPressed();
                bool toggle = InventoryPressed();
                if ((cancel || toggle) && lastToggleFrame != Time.frameCount) Close(InventoryCloseReason.Requested);
                return;
            }
            // 닫혀 있을 때의 ESC는 쓰지 않는다(개발용 커서 해제 등 다른 처리기 몫). 누름 상태만 추적한다.
            if (CancelPressedForTests == null && cancelAction != null) cancelGuard.Filter(cancelAction.IsPressed(), cancelAction.WasPressedThisFrame());
            if (InventoryPressed() && lastToggleFrame != Time.frameCount) TryOpen();
        }

        /// <summary>지금 열 수 없는 이유(열 수 있으면 null).</summary>
        public string RefuseReason()
        {
            if (!isActiveAndEnabled) return "inactive";
            if (inventory == null) return "no inventory";
            if (!inventory.IsUnlocked) return "inventory not unlocked yet";
            if (director == null || !director.isActiveAndEnabled) return "no director";
            if (!director.HasGameplayStarted) return "gameplay not started";
            if (director.IsRestarting || director.IsLoadRequested) return "director restarting or loading";
            if (recovery != null && recovery.IsRecovering) return "fall recovery";
            if (IsTutorialMode) return null; // 획득 연출이 막은 상태에서 I만 허용
            var gate = Gate;
            if (gate != null && gate.IsBlocked) return "input blocked";
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return "cutscene";
            if (fader != null && fader.Alpha > 0.001f) return "blackout";
            if (player != null && !player.IsGrounded) return "airborne";
            return null;
        }

        string ForcedCloseReason()
        {
            if (director == null || !director.isActiveAndEnabled) return "no director";
            if (director.IsRestarting || director.IsLoadRequested) return "director restarting or loading";
            if (recovery != null && recovery.IsRecovering) return "fall recovery";
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return "cutscene started";
            return null;
        }

        public bool TryOpen()
        {
            if (IsOpen) return false;
            string refuse = RefuseReason();
            if (refuse != null)
            {
                LastRefusal = refuse;
                return false;
            }
            IsOpen = true;
            OpenCount++;
            lastToggleFrame = Time.frameCount;
            closeGuard.Arm(); // 연 I 누름이 바로 닫기로 읽히지 않게
            cancelGuard.Arm();
            EscapeKeyClaim.Claim(this);
            var gate = Gate;
            if (gate != null)
            {
                holdsGate = true;
                gate.Block(this);
                holdsGate = gate.IsBlockedBy(this);
            }
            if (!IsOpen) return false; // Block 처리기가 닫았다
            if (view != null && inventory != null) view.Show(inventory.Items, inventory.IsNew);
            if (inventory != null) inventory.MarkAllSeen(); // 첫 열기에만 NEW
            try { Opened?.Invoke(); }
            catch (Exception e) { Debug.LogException(e, this); }
            return true;
        }

        public bool Close(InventoryCloseReason reason = InventoryCloseReason.Requested)
        {
            if (!IsOpen) return false;
            IsOpen = false;
            LastCloseReason = reason;
            lastToggleFrame = Time.frameCount;
            openGuard.Arm(); // 닫은 I 누름이 바로 다시 열기로 읽히지 않게
            if (view != null) view.Hide();
            EscapeKeyClaim.Release(this);
            bool release = holdsGate;
            holdsGate = false;
            try { Closed?.Invoke(reason); }
            catch (Exception e) { Debug.LogException(e, this); }
            if (release && Gate != null) Gate.Unblock(this); // 마지막(Released 동기 재진입)
            return true;
        }
    }
}
