using AlicesLastHope.Arena;
using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 경기장 검수 도구(Step 19-2, Editor·Development Build 전용). 모두 Ctrl+Shift+ 조합이며 마력숲 도구(<see cref="DevForestTools"/>)와 같은 키를 쓴다:
    /// <list type="bullet">
    /// <item>3: 외부 도착 지점, 4: 관문 안쪽, 5: 경기장 중앙, 6: 북쪽 출구 앞</item>
    /// <item>G: 티스푼 지급 + 전투 해금(경기장 직접 실행용. 정상 진행에서는 마력숲 첫 조우가 해금한다)</item>
    /// <item>; : 하트 물약 1개, ' : 버섯 1개, - : 피해 30, V: 무적 켜기/끄기</item>
    /// </list>
    /// </summary>
    public sealed class DevArenaTools : MonoBehaviour
    {
        [SerializeField] ArenaFlow flow;

        bool invulnerable;
        string lastAction;
        float lastActionTime = -100f;

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false;
        }

        void OnDisable()
        {
            if (invulnerable && flow != null && flow.Health != null) flow.Health.ReleaseDamageSuppression(this);
            invulnerable = false;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || flow == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            if (k.digit3Key.wasPressedThisFrame) Go(flow.ArrivalSpawn);
            else if (k.digit4Key.wasPressedThisFrame) Go(flow.InsideSpawn);
            else if (k.digit5Key.wasPressedThisFrame) Go(flow.ArenaCenter);
            else if (k.digit6Key.wasPressedThisFrame) Go(flow.FinishTarget.transform);
            else if (k.gKey.wasPressedThisFrame) Report(GrantWeapon() ? "teaspoon + combat unlocked" : "no weapon in catalog");
            else if (k.semicolonKey.wasPressedThisFrame) Report("potion: " + Grant(ItemIds.HealPotion));
            else if (k.quoteKey.wasPressedThisFrame) Report("mushroom: " + Grant(ItemIds.Mushroom));
            else if (k.minusKey.wasPressedThisFrame) Report(Damage(30));
            else if (k.vKey.wasPressedThisFrame)
            {
                invulnerable = !invulnerable;
                if (invulnerable) flow.Health.SuppressDamage(this);
                else flow.Health.ReleaseDamageSuppression(this);
                Report("invulnerable " + invulnerable);
            }
        }

        void Go(Transform spot)
        {
            bool ok = flow.InFreePlay && spot != null;
            if (ok) flow.PlaceAt(spot);
            Report((ok ? "teleport: " : "teleport refused: ") + (spot != null ? spot.name : "-"));
        }

        /// <summary>누를 때마다 새 공격 회차로 피해를 준다. 피격 무적(1초)·회피 무적 등 실제 판정은 그대로 따른다.</summary>
        string Damage(int amount)
        {
            var result = flow.Health.TryApplyDamage(new DamageInfo(amount, gameObject, flow.Health.transform.position, AttackIds.Next(), 0f));
            string text = $"damage {amount}: {result}, HP {flow.Health.Current}/{flow.Health.Max}";
            if (result == DamageResult.IgnoredInvulnerable) text += $" (hit invulnerable {flow.Health.HitInvulnerableRemaining:0.0}s left)";
            if (result == DamageResult.IgnoredDisabled && invulnerable) text += " (V invulnerable is on)";
            return text;
        }

        public bool GrantWeapon()
        {
            foreach (var item in flow.ItemCatalog)
            {
                if (item == null || item.kind != ItemKind.Weapon) continue;
                flow.PlayerInventory.Unlock();
                if (!flow.PlayerInventory.Has(item)) flow.PlayerInventory.Add(item);
                GameSessionState.MarkInventoryCarried();
                GameSessionState.UnlockCombat();
                return true;
            }
            return false;
        }

        public bool Grant(string id)
        {
            foreach (var item in flow.ItemCatalog)
                if (item != null && item.id == id) { flow.PlayerInventory.Unlock(); return flow.PlayerInventory.Add(item); }
            return false;
        }

        void Report(string action)
        {
            lastAction = action;
            lastActionTime = Time.unscaledTime;
            Debug.Log("[DevArenaTools] " + action, this);
        }

        void OnGUI()
        {
            if (Time.unscaledTime - lastActionTime < 2.5f) GUI.Box(new Rect(10f, Screen.height * 0.45f, 460f, 28f), lastAction);
        }
    }
}
