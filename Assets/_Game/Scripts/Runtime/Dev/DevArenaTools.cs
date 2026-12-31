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
    /// <item>` (숫자 1 왼쪽): 유니콘 전투 시작·처음부터(티스푼이 없으면 지급, 앨리스 체력 가득). 7 뿔찌르기, 8 앞발, J 뒷발, 쉼표(,) 특수 돌진, = 그로기, K 보스 HP 1, 마침표(.) 전투 카메라 4.5/5/6m</item>
    /// </list>
    /// ` 로 시작한 전투와 K로 HP를 바꾼 전투는 시험 전투가 되어 처치와 보상을 기록하지 않는다. 나머지 보스 키는 정식 전투를 그대로 둔다.
    /// </summary>
    public sealed class DevArenaTools : MonoBehaviour
    {
        /// <summary>보스 전투 시작·처음부터. B는 Unity의 Build Profiles가 먼저 받고, Backspace는 URP의 Rendering Debugger(Ctrl+Backspace)를 함께 연다.</summary>
        public const Key StartBossKey = Key.Backquote;
        /// <summary>N은 Unity의 Create Empty, 0은 Load Selection 0과 조합이 같아 옮겼다.</summary>
        public const Key SpecialDashKey = Key.Comma, BossCameraKey = Key.Period;
        static readonly float[] BossCameraDistances = { 4.5f, 5f, 6f };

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
            else UpdateBoss(k);
        }

        void UpdateBoss(Keyboard k)
        {
            var fight = flow.BossFight;
            if (fight == null) return;
            if (k[StartBossKey].wasPressedThisFrame) Report(StartBoss(fight));
            else if (k.digit7Key.wasPressedThisFrame) ForceBoss(fight, 0, "horn");
            else if (k.digit8Key.wasPressedThisFrame) ForceBoss(fight, 1, "front leg");
            else if (k.jKey.wasPressedThisFrame) ForceBoss(fight, 2, "hind leg");
            else if (k[SpecialDashKey].wasPressedThisFrame) ForceBoss(fight, 3, "special dash");
            else if (k.equalsKey.wasPressedThisFrame) ForceBoss(fight, 4, "groggy");
            else if (k.kKey.wasPressedThisFrame)
            {
                if (fight.IsActive)
                {
                    fight.MarkTest();
                    var boss = fight.Boss.Boss;
                    boss.hp = 1;
                    boss.onHpChanged.Invoke(1f / boss.maxHp);
                }
                Report(fight.IsActive ? "boss HP 1 (test fight: no record or reward)" : "no boss fight");
            }
            else if (k[BossCameraKey].wasPressedThisFrame)
            {
                int i = System.Array.IndexOf(BossCameraDistances, fight.CameraDistance);
                fight.CameraDistance = BossCameraDistances[(i + 1) % BossCameraDistances.Length];
                Report($"boss camera {fight.CameraDistance:0.0} m");
            }
        }

        string StartBoss(ArenaBossFight fight)
        {
            if (!flow.InFreePlay) return "boss fight refused (no free control)";
            GrantWeapon();
            if (!fight.StartFight()) return "boss fight refused";
            flow.Health.ResetFull();
            fight.Ended -= ReportEnd;
            fight.Ended += ReportEnd;
            return "boss fight started";
        }

        void ReportEnd(ArenaBossFight.EndReason reason) =>
            Report($"boss fight {reason}: {flow.BossFight.Seconds:0.0} s, boss HP {flow.BossFight.Boss.Boss.hp}, Alice HP {flow.Health.Current}");

        void ForceBoss(ArenaBossFight fight, int pattern, string label)
        {
            if (fight.IsActive) fight.Boss.Boss.Force(pattern);
            Report(fight.IsActive ? "boss: " + label : "no boss fight (press ` first)");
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
