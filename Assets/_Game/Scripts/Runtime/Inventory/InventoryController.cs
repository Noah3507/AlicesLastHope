using System;
using System.Collections.Generic;
using AlicesLastHope.Combat;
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
        /// <summary>사망·낙하 복구·디렉터 재시작/로드·컷신 시작·비활성화로 강제로 닫혔다.</summary>
        Forced = 2,
    }

    /// <summary>
    /// 인벤토리 열기/닫기와 창 안의 조작(Step 15, Step 18-1 DD-169~DD-171). I(Player/Inventory)로 열고 I·ESC(UI/Cancel)로 닫는다. Ctrl·Alt 조합(개발 단축키)은 쓰지 않는다.
    /// 열기 조건: 기능 해제됨, 살아 있음, 게임플레이 시작, 재시작·로드 아님, 입력 제한 없음, 전투 행동 중 아님, 대사(컷신·게임플레이)·암전·낙하 복구 아님, 접지.
    /// 또는 튜토리얼 모드(<see cref="BeginTutorial"/>: 획득 연출이 입력을 막은 채 I만 허용).
    /// <para>열려 있는 동안 게임이 멈춘다(<see cref="GamePause"/>). 자기 토큰으로 입력을 막고 ESC와 커서를 점유하며, 목표·안내의 남은 시간을 붙잡는다.
    /// 닫을 때 누르고 있던 이동·달리기·점프·공격·회피·상호작용·숫자키는 떼고 다시 눌러야 쓴다.</para>
    /// <para>창 안: WASD·방향키 또는 마우스 = 선택, Q/E 또는 탭 클릭 = 분류, F·Enter = 사용, 1~4 또는 단축 칸 클릭 = 등록·이동·해제.
    /// 키는 여기서만 읽는다(정식 UI의 키 입력과 EventSystem의 키보드 이동은 꺼 둔다). 마우스는 정식 UI의 칸이 EventSystem으로 받아 이벤트로 알린다.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryController : MonoBehaviour
    {
        public const string InventoryActionPath = "Player/Inventory";
        public const string CancelActionPath = "UI/Cancel";
        public const string UseActionPath = "Player/Interact";

        [SerializeField] PlayerInventory inventory;
        [SerializeField] OfficialInventoryView view;
        [SerializeField] Chapter0Director director;
        [SerializeField] PlayerController player;
        [SerializeField] FallRecovery recovery;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;
        [Tooltip("아이템 사용(플레이어). 비우면 인벤토리와 같은 오브젝트에서 찾는다.")]
        [SerializeField] PlayerItemUse itemUse;
        [Tooltip("목표·이동 튜토리얼의 남은 시간을 붙잡는다. 없으면 건너뛴다.")]
        [SerializeField] Chapter0HudPresenter presenter;
        [Tooltip("알림·안내의 남은 시간을 붙잡는다. 없으면 건너뛴다.")]
        [SerializeField] StageNoticeView notices;

        InputAction inventoryAction, cancelAction, useAction;
        JumpReleaseGuard openGuard, closeGuard, cancelGuard, useGuard, enterGuard;
        QuickSlotKeys slotKeys;
        PlayerHealth subscribedHealth;
        PlayerInventory subscribedInventory;
        PlayerInputReader reader;
        bool holdsGate;
        int lastToggleFrame = -1;
        object tutorialOwner;

        public event Action Opened;
        public event Action<InventoryCloseReason> Closed;

        public bool IsOpen { get; private set; }
        public bool IsTutorialMode => tutorialOwner != null;
        public PlayerInventory Inventory => inventory;
        public OfficialInventoryView View => view;
        public PlayerItemUse ItemUse => itemUse;
        /// <summary>지금 고른 아이템(없으면 null).</summary>
        public string SelectedId { get; private set; }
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

        internal void Configure(PlayerInventory playerInventory, OfficialInventoryView inventoryView, Chapter0Director stageDirector, PlayerController playerController,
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
            useAction = Find(actions, UseActionPath);
            slotKeys = new QuickSlotKeys();
            ArmPanelKeys();
            ResolveItemUse();
            openGuard.Arm(); // 켜지기 전부터 눌려 있던 키는 쓰지 않는다
            closeGuard.Arm();
            cancelGuard.Arm();
            if (director != null) director.RestartStarted += OnRestartStarted;
            if (recovery != null) recovery.RecoveryStarted += OnRecoveryStarted;
        }

        static InputAction Find(InputActionAsset actions, string path)
        {
            var action = actions != null ? actions.FindAction(path) : null;
            if (action != null && !action.enabled) action.Enable();
            return action;
        }

        void ResolveItemUse()
        {
            if (itemUse == null && inventory != null) itemUse = inventory.GetComponent<PlayerItemUse>();
            if (reader == null && player != null) reader = player.GetComponent<PlayerInputReader>();
            var health = itemUse != null ? itemUse.Health : null;
            if (health == null && player != null) health = player.GetComponent<PlayerHealth>();
            if (subscribedHealth == health) return;
            if (subscribedHealth != null) subscribedHealth.Died -= OnPlayerDied;
            subscribedHealth = health;
            if (subscribedHealth != null) subscribedHealth.Died += OnPlayerDied;
        }

        /// <summary>창 안에서 쓰는 키(F·Enter·1~4)를 떼고 다시 눌러야 하게 한다.</summary>
        void ArmPanelKeys()
        {
            useGuard.Arm();
            enterGuard.Arm();
            slotKeys?.Arm();
        }

        void OnApplicationFocus(bool _)
        {
            openGuard.Arm(); // 창 전환에서 돌아올 때 남은 누름을 쓰지 않는다
            closeGuard.Arm();
            cancelGuard.Arm();
            ArmPanelKeys();
        }

        void OnDisable()
        {
            if (director != null) director.RestartStarted -= OnRestartStarted;
            if (recovery != null) recovery.RecoveryStarted -= OnRecoveryStarted;
            if (IsOpen) Close(InventoryCloseReason.Forced, false);
            tutorialOwner = null;
            if (subscribedHealth != null) subscribedHealth.Died -= OnPlayerDied;
            subscribedHealth = null;
        }

        void OnPlayerDied(DamageInfo _) { if (IsOpen) Close(InventoryCloseReason.Forced); }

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
            if (held && QuickSlotKeys.ModifierHeld) // Ctrl·Alt 조합은 개발 단축키다. 보조 키를 먼저 떼도 이 누름은 쓰지 않는다
            {
                openGuard.Arm();
                closeGuard.Arm();
                return false;
            }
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
                if (lastToggleFrame == Time.frameCount) return;
                if (cancel || toggle) Close(InventoryCloseReason.Requested);
                else UpdatePanel();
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
            if (subscribedHealth != null && !subscribedHealth.IsAlive) return "dead";
            if (GamePause.IsPaused) return "another menu";
            if (!inventory.IsUnlocked) return "inventory not unlocked yet";
            if (director == null || !director.isActiveAndEnabled) return "no director";
            if (!director.HasGameplayStarted) return "gameplay not started";
            if (director.IsRestarting || director.IsLoadRequested) return "director restarting or loading";
            if (recovery != null && recovery.IsRecovering) return "fall recovery";
            if (IsTutorialMode) return null; // 획득 연출이 막은 상태에서 I만 허용
            var gate = Gate;
            if (gate != null && gate.IsBlocked) return "input blocked";
            if (itemUse != null && !itemUse.ActionAllows) return "combat action"; // 열고 닫아 후딜·기상 시간을 건너뛰지 못하게
            if (dialogueRunner != null && dialogueRunner.IsPlaying) return "dialogue";
            if (fader != null && fader.Alpha > 0.001f) return "blackout";
            if (player != null && !player.IsGrounded) return "airborne";
            return null;
        }

        string ForcedCloseReason()
        {
            if (subscribedHealth != null && !subscribedHealth.IsAlive) return "dead";
            if (director == null || !director.isActiveAndEnabled) return "no director";
            if (director.IsRestarting || director.IsLoadRequested) return "director restarting or loading";
            if (recovery != null && recovery.IsRecovering) return "fall recovery";
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return "cutscene started";
            return null;
        }

        public bool TryOpen()
        {
            if (IsOpen) return false;
            ResolveItemUse();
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
            ArmPanelKeys();
            EscapeKeyClaim.Claim(this);
            CursorClaim.Claim(this);
            GamePause.Acquire(this);
            // 표시 보류는 입력 제한보다 먼저다(제한이 시작되면 목표 표시가 끝난다). 튜토리얼 안내는 획득 연출이 직접 다룬다.
            if (!IsTutorialMode)
            {
                if (presenter != null) presenter.BeginInventoryHold();
                if (notices != null) notices.BeginInventoryHold();
            }
            var gate = Gate;
            if (gate != null)
            {
                holdsGate = true;
                gate.Block(this);
                holdsGate = gate.IsBlockedBy(this);
            }
            if (!IsOpen) return false; // Block 처리기가 닫았다
            subscribedInventory = inventory;
            subscribedInventory.Changed += OnInventoryChanged;
            var rows = CurrentRows();
            SelectedId = InventoryListLogic.Initial(rows, WeaponId, inventory.Model.LastSelectedId, IsTutorialMode ? ItemIds.FoldingRuler : null);
            shownRows = rows;
            if (view != null)
            {
                view.Picked += OnPicked;
                view.SlotClicked += OnSlotClicked;
                view.Open(SelectedId);
            }
            try { Opened?.Invoke(); }
            catch (Exception e) { Debug.LogException(e, this); }
            return true;
        }

        public bool Close(InventoryCloseReason reason = InventoryCloseReason.Requested) => Close(reason, true);

        bool Close(InventoryCloseReason reason, bool relockCursor)
        {
            if (!IsOpen) return false;
            IsOpen = false;
            LastCloseReason = reason;
            lastToggleFrame = Time.frameCount;
            openGuard.Arm(); // 닫은 I 누름이 바로 다시 열기로 읽히지 않게
            if (subscribedInventory != null) subscribedInventory.Changed -= OnInventoryChanged;
            subscribedInventory = null;
            SelectedId = null;
            if (view != null)
            {
                view.Picked -= OnPicked;
                view.SlotClicked -= OnSlotClicked;
                view.Close();
            }
            GamePause.Release(this);
            EscapeKeyClaim.Release(this);
            CursorClaim.Release(this, relockCursor);
            if (reader != null) reader.RequireMoveRelease(); // 이동·달리기 키를 떼야 하는 것은 인벤토리를 닫을 때뿐
            if (presenter != null) presenter.EndInventoryHold(reason == InventoryCloseReason.Requested);
            if (notices != null) notices.EndInventoryHold();
            bool release = holdsGate;
            holdsGate = false;
            try { Closed?.Invoke(reason); }
            catch (Exception e) { Debug.LogException(e, this); }
            if (release && Gate != null) Gate.Unblock(this); // 마지막(Released 동기 재진입)
            return true;
        }

        // ------------------------------------------------------------------ 창 안의 조작

        List<string> shownRows = new();

        string WeaponId => inventory != null && inventory.FirstOfKind(ItemKind.Weapon) is { } w ? w.id : null;

        List<string> CurrentRows()
        {
            var ids = new List<string>();
            foreach (var item in InventoryListLogic.Shown(inventory)) ids.Add(item.id);
            return ids;
        }

        void OnInventoryChanged()
        {
            if (!IsOpen) return;
            var rows = CurrentRows();
            if (SelectedId != null && !rows.Contains(SelectedId)) SelectedId = InventoryListLogic.AfterRemoval(shownRows, rows, SelectedId, WeaponId);
            shownRows = rows;
            if (view != null) view.Refresh(SelectedId);
        }

        void UpdatePanel()
        {
            bool use = useAction != null && useGuard.Filter(useAction.IsPressed(), useAction.WasPressedThisFrame());
            int slot = slotKeys != null ? slotKeys.Read() : -1;
            var k = Keyboard.current;
            if (k != null && enterGuard.Filter(k.enterKey.isPressed || k.numpadEnterKey.isPressed, k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) use = true;
            if (view == null || QuickSlotKeys.ModifierHeld) return;
            if (use) UseSelected();
            else if (slot >= 0) RegisterSelected(slot);
            else if (k == null) return;
            else if (k.qKey.wasPressedThisFrame) view.ChangeTab(-1);
            else if (k.eKey.wasPressedThisFrame) view.ChangeTab(1);
            else if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) view.Move(-1, 0);
            else if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) view.Move(1, 0);
            else if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) view.Move(0, -1);
            else if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) view.Move(0, 1);
        }

        /// <summary>창에서 고른 물건(키·마우스·탭)을 받는다. 마지막 선택으로 기억한다. 빈 탭이면 null이다.</summary>
        void OnPicked(string id)
        {
            if (!IsOpen || id == SelectedId) return;
            view.ClearFailure();
            SelectedId = id;
            if (id != null) Confirm(id);
        }

        void OnSlotClicked(int slot) => RegisterSelected(slot);

        /// <summary>
        /// 고른 아이템을 쓴다(F·Enter). 시작할 수 있을 때만 창을 닫고 회복 행동을 시작한다(DD-145). 쓸 수 없으면 창을 둔 채 이유를 안내 줄에 보인다.
        /// </summary>
        public ItemUseResult UseSelected()
        {
            if (!IsOpen || SelectedId == null || itemUse == null) return new ItemUseResult(ItemUseFailure.Unknown);
            string id = SelectedId;
            Confirm(id);
            var check = itemUse.Check(id, this);
            if (!check.Success)
            {
                if (view != null) view.ShowFailure(check.Message);
                return check;
            }
            Close(InventoryCloseReason.Requested); // 입력 제한·커서를 돌려준 뒤 시작한다
            var result = itemUse.TryUse(id);
            if (!result.Success) LastRefusal = "use after close: " + result.failure + " (" + (itemUse.Combat != null ? itemUse.Combat.LastRejectReason : "-") + ")";
            return result;
        }

        /// <summary>고른 아이템을 slot(0~3)에 등록·이동·해제한다.</summary>
        public QuickSlotChange RegisterSelected(int slot)
        {
            if (!IsOpen || SelectedId == null) return QuickSlotChange.Refused;
            Confirm(SelectedId);
            var change = inventory.ToggleQuickSlot(SelectedId, slot);
            if (view == null) return change;
            if (change == QuickSlotChange.Refused) view.ShowFailure(ItemUseTexts.PotionOnly);
            else view.ClearFailure();
            return change;
        }

        /// <summary>사용·등록을 시도한 아이템도 사용자가 확인한 것으로 본다.</summary>
        void Confirm(string id)
        {
            inventory.Model.RememberSelection(id);
            inventory.MarkSeen(id);
        }
    }
}
