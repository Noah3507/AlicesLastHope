using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 마력숲 검수 도구(Step 11, Editor·Development Build 전용). 출시 빌드에서는 꺼진다. 모두 Ctrl+Shift+ 조합:
    /// <list type="bullet">
    /// <item>3~7: 조우 1~5 입구로 이동(NPC 대화는 확정 처리, 이미 정리한 조우는 그대로)</item>
    /// <item>K: 진행 중인 조우의 적 모두 처치(실제 피해 경로)</item>
    /// <item>L: 경기장 입구 직전으로 이동</item>
    /// <item>G: 시험용 무기(티스푼) 지급(마력숲 직접 실행용, 세션에 저장)</item>
    /// <item>V: 무적 켜기/끄기(<see cref="PlayerHealth.SuppressDamage"/>, 이 도구 소유)</item>
    /// <item>; : 장미 물약 1개, ' : 버섯 1개(Step 15)</item>
    /// <item>- : 앨리스에게 피해 30(실제 피해 경로)</item>
    /// <item>= : 검수용 크로노 드롭(세션 드롭 기록을 바꾸지 않음)</item>
    /// <item>Q: 진단 표시</item>
    /// </list>
    /// 기존 개발 키(Ctrl+F1~F12, Ctrl+Shift+F5·F9·F10, 아기 인형 Ctrl+Shift+0~2)와 게임 키와 겹치지 않는다.
    /// </summary>
    public sealed class DevForestTools : MonoBehaviour
    {
        [SerializeField] ForestFlow flow;

        bool showDiagnostics;
        GUIStyle style;
        string lastAction = "-";
        float lastActionTime = -100f;

        public ForestFlow Flow => flow;
        public bool Invulnerable { get; private set; }
        public bool ShowDiagnostics { get => showDiagnostics; set => showDiagnostics = value; }
        public string LastAction => lastAction;

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false; // 출시 빌드에서는 키와 표시 모두 끈다.
        }

        void OnDisable() => SetInvulnerable(false);
        void OnDestroy() => SetInvulnerable(false);

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || flow == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            Key[] encounterKeys = { Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7 };
            for (int i = 0; i < encounterKeys.Length; i++)
                if (k[encounterKeys[i]].wasPressedThisFrame) { Report(flow.DevTeleportToEncounter(i) ? $"teleport: encounter {i + 1}" : $"teleport {i + 1} refused"); return; }
            if (k.kKey.wasPressedThisFrame) Report("killed " + flow.DevKillActiveEncounter());
            else if (k.lKey.wasPressedThisFrame) Report(flow.DevGoToFinale() ? "teleport: arena entrance" : "finale teleport refused");
            else if (k.gKey.wasPressedThisFrame) Report(flow.DevGrantWeapon() ? "weapon granted (teaspoon)" : "no weapon in catalog");
            else if (k.vKey.wasPressedThisFrame) { SetInvulnerable(!Invulnerable); Report("invulnerable " + Invulnerable); }
            else if (k.semicolonKey.wasPressedThisFrame) Report(flow.DevGrantItem(ItemIds.HealPotion) ? "potion +1 = " + GameSessionState.HeartPotionCount : "potion refused");
            else if (k.quoteKey.wasPressedThisFrame) Report(flow.DevGrantItem(ItemIds.Mushroom) ? "mushroom +1 = " + GameSessionState.Inventory.CountOf(ItemIds.Mushroom) : "mushroom refused");
            else if (k.minusKey.wasPressedThisFrame) Report("damage 30: " + flow.DevDamagePlayer(30));
            else if (k.equalsKey.wasPressedThisFrame) Report(flow.DevSpawnChrono() ? "test chrono drop" : "chrono drop refused");
            else if (k.qKey.wasPressedThisFrame) showDiagnostics = !showDiagnostics;
        }

        public void SetInvulnerable(bool on)
        {
            var h = flow != null ? flow.Health : null;
            if (h == null) { Invulnerable = false; return; }
            if (on) h.SuppressDamage(this);
            else h.ReleaseDamageSuppression(this);
            Invulnerable = on;
        }

        void Report(string action)
        {
            lastAction = action;
            lastActionTime = Time.unscaledTime;
            Debug.Log("[DevForestTools] " + action, this);
        }

        public string Diagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Forest: " + (flow != null ? flow.ToString() : "-"));
            if (flow != null)
            {
                foreach (var e in flow.Encounters) if (e != null) sb.AppendLine("  " + e);
                var h = flow.Health;
                if (h != null) sb.AppendLine($"HP {h.Current}/{h.Max} alive={h.IsAlive} suppressed={h.IsDamageSuppressed} invul(dev)={Invulnerable}");
                sb.AppendLine($"combatAllowed={CombatScenePolicy.CombatAllowedNow} cutscene={(flow.Cutscenes != null ? flow.Cutscenes.CurrentId ?? "-" : "-")} arrivalDone={flow.ArrivalFinished}");
            }
            sb.AppendLine($"session #{GameSessionState.SessionSerial} items=[{string.Join(",", GameSessionState.CarriedItemIds)}] unlocked={GameSessionState.InventoryUnlocked}");
            var inv = GameSessionState.Inventory;
            sb.AppendLine($"potions={inv.CountOf(ItemIds.HealPotion)} mushrooms={inv.CountOf(ItemIds.Mushroom)} slot={inv.SlotOf(ItemIds.HealPotion) + 1} chrono={inv.Chrono} drops pending={inv.Drops.Pending.Count} collected={inv.Drops.CollectedCount}");
            sb.AppendLine("Ctrl+Shift+ 3~7 조우 · K 처치 · L 입구 · G 무기 · V 무적 · ; 물약 · ' 버섯 · - 피해30 · = 크로노 · Q 이 표시");
            return sb.ToString();
        }

        void OnGUI()
        {
            bool recent = Time.unscaledTime - lastActionTime < 2.5f;
            if (!showDiagnostics && !recent) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, wordWrap = true };
            string text = showDiagnostics ? Diagnostics() + "\nlast: " + lastAction : lastAction;
            GUI.Box(new Rect(10f, Screen.height * 0.45f, 620f, showDiagnostics ? 250f : 28f), text, style);
        }
    }
}
