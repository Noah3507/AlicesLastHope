using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Inventory
{
    /// <summary>숫자 1~4 입력을 읽는 공통 규칙(Step 15): 누른 채 상태가 바뀐 키는 떼기 전까지 무시하고, Ctrl·Alt 조합(개발 단축키 등)은 쓰지 않는다. Shift는 달리기 키라 막지 않는다.</summary>
    public sealed class QuickSlotKeys
    {
        readonly InputAction[] actions = new InputAction[InventoryModel.QuickSlotCount];
        readonly JumpReleaseGuard[] guards = new JumpReleaseGuard[InventoryModel.QuickSlotCount];

        public static string ActionPath(int slot) => "Player/QuickSlot" + (slot + 1);

        public QuickSlotKeys()
        {
            var asset = InputSystem.actions;
            if (asset == null) return;
            for (int i = 0; i < actions.Length; i++)
            {
                actions[i] = asset.FindAction(ActionPath(i));
                if (actions[i] != null && !actions[i].enabled) actions[i].Enable();
            }
        }

        public void Arm()
        {
            for (int i = 0; i < guards.Length; i++) guards[i].Arm();
        }

        public static bool ModifierHeld
        {
            get
            {
                var k = Keyboard.current;
                return k != null && (k.ctrlKey.isPressed || k.altKey.isPressed);
            }
        }

        public bool IsHeld(int slot) => slot >= 0 && slot < actions.Length && actions[slot] != null && !guards[slot].Armed && !ModifierHeld && actions[slot].IsPressed();

        /// <summary>이번 프레임에 새로 누른 칸(0~3). 없으면 -1. 누름 상태를 추적하므로 매 프레임 부른다.</summary>
        public int Read()
        {
            int pressed = -1;
            bool modifier = ModifierHeld;
            for (int i = 0; i < actions.Length; i++)
            {
                if (actions[i] == null) continue;
                bool down = guards[i].Filter(actions[i].IsPressed(), actions[i].WasPressedThisFrame());
                if (down && modifier) { guards[i].Arm(); down = false; }
                if (down && pressed < 0) pressed = i;
            }
            return pressed;
        }
    }

    /// <summary>
    /// 플레이어의 아이템 사용(Step 15, DD-141·DD-142). 인벤토리와 퀵슬롯이 함께 쓰는 <see cref="ItemUseService"/>를 가지고, 일반 플레이 중 1~4 키를 사용으로 처리한다.
    /// 실행 순서 10: 인벤토리(0)·전투(−80) 뒤라서 같은 프레임에 인벤토리가 열리거나 공격이 시작되면 숫자키를 쓰지 않는다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class PlayerItemUse : MonoBehaviour
    {
        [Tooltip("비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] PlayerInventory inventory;
        [SerializeField] PlayerHealth health;
        [SerializeField] PlayerCombat combat;
        [SerializeField] GameplayInputGate gate;

        ItemUseService service;
        QuickSlotKeys keys;
        GameplayInputGate subscribedGate;

        public PlayerInventory Inventory => inventory;
        public PlayerCombat Combat => combat;
        public PlayerHealth Health => health;
        public ItemUseService Service => service ??= new ItemUseService(
            () => inventory != null ? inventory.Model : null,
            id => inventory != null ? inventory.Definition(id) : null,
            () => health != null && health.isActiveAndEnabled ? health : null,
            apply => combat != null && combat.TryStartItemHeal(apply));
        /// <summary>퀵슬롯 입력을 쓰지 않은 이유(진단).</summary>
        public string LastRefusal { get; private set; } = "-";

        void Awake() => Resolve();

        void Resolve()
        {
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (combat == null) combat = GetComponent<PlayerCombat>();
            if (gate == null) gate = GetComponent<GameplayInputGate>();
        }

        void OnEnable()
        {
            Resolve();
            keys = new QuickSlotKeys();
            keys.Arm();
            subscribedGate = gate;
            if (subscribedGate == null) return;
            subscribedGate.BlockStarted += ArmKeys;
            subscribedGate.Released += ArmKeys;
        }

        void OnDisable()
        {
            if (subscribedGate != null)
            {
                subscribedGate.BlockStarted -= ArmKeys;
                subscribedGate.Released -= ArmKeys;
            }
            subscribedGate = null;
        }

        void OnApplicationFocus(bool _) => ArmKeys();

        void ArmKeys() => keys?.Arm();

        /// <summary>전투 행동(공격·회피·경직·사망) 중이 아닌지. 인벤토리와 퀵슬롯이 같은 조건을 쓴다.</summary>
        public bool ActionAllows => combat == null || !combat.isActiveAndEnabled || !combat.IsActionActive;

        /// <summary>지금 쓸 수 있는지만 본다. 인벤토리는 자신이 건 입력 제한을 closingOwner로 넘겨, 닫으면 시작할 수 있는지 확인한다.</summary>
        public ItemUseResult Check(string itemId, object closingOwner = null) => Service.Check(itemId, CanStart(closingOwner));

        /// <summary>아이템 사용을 시작한다(인벤토리 F·Enter, 단축 칸 공용). 회복과 차감은 회복 행동의 회복 시점에 일어난다(DD-145).</summary>
        public ItemUseResult TryUse(string itemId) => Service.TryUse(itemId, CanStart(null));

        bool CanStart(object closingOwner) => combat != null && combat.CanStartHeal(out _, closingOwner);

        /// <summary>플레이 중 slot 키가 눌려 있고 지금 쓸 수 있거나 마시는 중인지(HUD 눌림 표시).</summary>
        public bool IsSlotHeld(int slot) => keys != null && (QuickUseRefusal() == null || combat != null && combat.State == CombatAction.Heal) && keys.IsHeld(slot);

        /// <summary>일반 플레이 중 퀵슬롯을 쓸 수 없는 이유(쓸 수 있으면 null).</summary>
        public string QuickUseRefusal()
        {
            if (inventory == null || health == null || !health.isActiveAndEnabled) return "no inventory or health";
            if (!health.IsAlive) return "dead";
            if (GamePause.IsPaused) return "paused";
            if (!CombatScenePolicy.CombatAllowedNow) return "combat not allowed";
            if (gate != null && gate.IsBlocked) return "input blocked";
            if (gate != null && gate.LastReleaseFrame == Time.frameCount) return "input released this frame";
            if (!ActionAllows) return "combat action";
            return null;
        }

        void Update()
        {
            int slot = keys != null ? keys.Read() : -1;
            if (slot < 0) return;
            string refuse = QuickUseRefusal();
            string id = refuse == null ? inventory.QuickSlot(slot) : null;
            if (refuse == null && id == null) refuse = "empty slot";
            if (refuse != null) { LastRefusal = refuse; return; }
            var result = TryUse(id);
            LastRefusal = result.Success ? "-" : result.failure.ToString();
        }
    }
}
