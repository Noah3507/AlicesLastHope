using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// CombatTest 개발 도구(Step 9, Dev 씬 전용). 실제 게임 UI가 아니다.
    /// <list type="bullet">
    /// <item>Ctrl+Shift+3: 로컬 전투 허용 토글(씬 정책의 로컬 해금, 세션 해금 플래그는 바꾸지 않음)</item>
    /// <item>Ctrl+Shift+4: 시험용 티스푼 부여/회수(이 씬의 PlayerInventory만)</item>
    /// <item>Ctrl+Shift+5: 피해 15 시연(앞에서 맞은 것으로 넉백)</item>
    /// <item>Ctrl+Shift+6: 회복 40 시연(Item_Heal, 0.70초에 적용)</item>
    /// <item>Ctrl+Shift+7: 즉사</item>
    /// <item>Ctrl+Shift+8: 리셋(플레이어 HP·상태·위치, 더미)</item>
    /// </list>
    /// Ctrl+Shift+9(새 값/이전 값 비교)는 모든 씬에서 쓰도록 <see cref="DevLocomotionCompare"/>로 옮겼다. 기존 단축키와 겹치지 않는다(기존 개발 키: Ctrl+F1~F12, Ctrl+Shift+U/G/H/B/N/M/P/Y/X/O/J/K/V, LockOnTest의 R 등).
    /// 사망 뒤 재시작(D-5)은 이 씬 안에서 같은 리셋 경로로 처리한다(<see cref="IDeathRestartHandler"/>).
    /// Development Build·에디터에서만 동작한다.
    /// </summary>
    public sealed class DevCombatTestTools : MonoBehaviour, IDeathRestartHandler
    {
        [SerializeField] PlayerCombat combat;
        [SerializeField] CombatScenePolicy policy;
        [SerializeField] PlayerInventory inventory;
        [SerializeField] ItemDefinition teaspoon;
        [SerializeField] Transform spawnPoint;
        [SerializeField] PlayerCameraController cameraController;
        [SerializeField] bool showOverlay = true;

        DevCombatDummy[] dummies;
        readonly StringBuilder sb = new();
        GUIStyle style;
        public int RestartCount { get; private set; }
        /// <summary>리셋(Ctrl+Shift+8·사망 뒤 재시작)이 끝났을 때. Step 10 아기 인형 재생성이 구독한다.</summary>
        public event System.Action ResetPerformed;
        public string LastAction { get; private set; } = "-";

        public PlayerCombat Combat => combat;
        public CombatScenePolicy Policy => policy;
        public PlayerInventory Inventory => inventory;
        public bool ShowOverlay { get => showOverlay; set => showOverlay = value; }

        public void Configure(PlayerCombat c, CombatScenePolicy p, PlayerInventory inv, ItemDefinition spoon, Transform spawn, PlayerCameraController cam)
        {
            combat = c; policy = p; inventory = inv; teaspoon = spoon; spawnPoint = spawn; cameraController = cam;
        }

        void Awake()
        {
            if (!Debug.isDebugBuild) { enabled = false; return; }
            dummies = FindObjectsByType<DevCombatDummy>(FindObjectsSortMode.InstanceID);
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            if (k.digit3Key.wasPressedThisFrame) ToggleUnlock();
            else if (k.digit4Key.wasPressedThisFrame) ToggleTeaspoon();
            else if (k.digit5Key.wasPressedThisFrame) DealDamage(15);
            else if (k.digit6Key.wasPressedThisFrame) StartHeal();
            else if (k.digit7Key.wasPressedThisFrame) Kill();
            else if (k.digit8Key.wasPressedThisFrame) ResetAll();
        }

        public void ToggleUnlock()
        {
            if (policy == null) return;
            policy.LocalUnlock = !policy.LocalUnlock;
            LastAction = "local combat unlock " + (policy.LocalUnlock ? "ON" : "OFF");
        }

        public void ToggleTeaspoon()
        {
            if (inventory == null || teaspoon == null) return;
            if (inventory.Has(teaspoon)) { inventory.Remove(teaspoon); LastAction = "teaspoon removed"; }
            else { inventory.Add(teaspoon); LastAction = "teaspoon given"; }
        }

        public DamageResult DealDamage(int amount)
        {
            if (combat == null || combat.Health == null) return DamageResult.Invalid;
            var t = combat.transform;
            Vector3 origin = t.position + t.forward * 1f; // 앞에서 맞은 것으로 본다 → 뒤로 넉백
            var r = combat.Health.TryApplyDamage(new DamageInfo(amount, gameObject, origin, AttackIds.Next()));
            LastAction = $"damage {amount}: {r}";
            return r;
        }

        public bool StartHeal()
        {
            bool ok = combat != null && combat.TryStartHealDemo();
            LastAction = ok ? "heal demo started" : "heal demo refused: " + (combat != null ? combat.LastRejectReason : "-");
            return ok;
        }

        public void Kill()
        {
            if (combat != null && combat.Health != null) combat.Health.Kill(gameObject);
            LastAction = "kill";
        }

        /// <summary>플레이어(HP·상태·위치)와 더미를 처음 상태로. 로컬 해금·티스푼 소지는 그대로 둔다.</summary>
        public void ResetAll()
        {
            if (combat != null)
            {
                combat.ResetForRestart();
                var pc = combat.GetComponent<PlayerController>();
                if (pc != null && spawnPoint != null)
                {
                    pc.Teleport(spawnPoint.position, spawnPoint.eulerAngles.y);
                    if (cameraController != null) cameraController.SnapBehind(spawnPoint.eulerAngles.y);
                }
            }
            if (dummies != null) foreach (var d in dummies) if (d != null) d.ResetDummy();
            try { ResetPerformed?.Invoke(); }
            catch (System.Exception e) { Debug.LogException(e, this); }
            LastAction = "reset";
        }

        public bool TryRestartAfterDeath(PlayerCombat target)
        {
            if (target != combat) return false;
            RestartCount++;
            ResetAll();
            LastAction = "restart after death (in-scene)";
            return true;
        }

        void OnGUI()
        {
            if (!showOverlay || combat == null) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, richText = false };
            var h = combat.Health;
            var t = combat.Tuning;
            sb.Clear();
            sb.AppendLine("CombatTest (개발 진단, 최종 UI 아님)");
            if (h != null) sb.AppendLine($"HP {h.Current}/{h.Max}  alive {h.IsAlive}  hit i-frame {h.HitInvulnerableRemaining:F2}s  dodge i-frame {combat.IsDodgeInvulnerable}");
            sb.AppendLine($"state {combat.State}  t {combat.ActionElapsed:F2}s  combo queued {combat.ComboQueued}  combo window {combat.InComboWindow}  hit window {combat.InHitWindow}");
            sb.AppendLine($"dodge cooldown {combat.DodgeCooldownRemaining:F2}s  last dodge {(combat.DodgeWasForward ? "forward" : "back")}");
            sb.AppendLine($"combat allowed {combat.CombatAllowed}  local unlock {(policy != null && policy.LocalUnlock)}  teaspoon {combat.HasWeapon}  weapon shown {combat.WeaponVisible && combat.HasWeapon}");
            sb.AppendLine($"hits total {combat.TotalHitsApplied}  this swing {combat.SwingHitCount}  last hit {combat.LastHitResult}");
            sb.AppendLine($"last end {combat.LastEndedAction}/{combat.LastEndReason}  last reject {combat.LastRejectReason}");
            if (combat.IsDead) sb.AppendLine($"DEAD {combat.DeathElapsed:F1}s / restart at {(t != null ? t.deathFallTime + t.deathHoldTime : 0f):F1}s  failed {combat.RestartFailed}");
            if (dummies != null)
            {
                sb.Append("dummies:");
                foreach (var d in dummies) if (d != null) sb.Append($" {d.Label} {d.Health.Current}/{d.Health.Max}");
                sb.AppendLine();
            }
            sb.AppendLine($"dev: {LastAction}  restarts {RestartCount}");
            if (t != null)
            {
                var a1 = t.Attack(0); var a2 = t.Attack(1); var a3 = t.Attack(2);
                sb.AppendLine($"tuning {t.name}  attacks {a1.duration:F2}/{a2.duration:F2}/{a3.duration:F2}s  speed x{a1.PlaybackSpeed:F2}/x{a2.PlaybackSpeed:F2}/x{a3.PlaybackSpeed:F2}  dodge cancel {t.dodgeCancel}");
            }
            sb.AppendLine("Ctrl+Shift+ 3 해금 · 4 티스푼 · 5 피해15 · 6 회복40 · 7 즉사 · 8 리셋 · 9 전투 새 값/이전 값");
            // Step 12: 왼쪽 위 체력 HUD 아래에 둔다. HUD 캔버스(1920×1080, match 0.5) 배율로 HUD 아래 끝(기준 136px)을 화면 px로 바꾼다.
            float hudScale = Mathf.Sqrt(Screen.width / 1920f * (Screen.height / 1080f));
            GUI.Box(new Rect(10, Mathf.Ceil(136f * hudScale) + 12f, 760, 250), sb.ToString(), style);
        }
    }
}
