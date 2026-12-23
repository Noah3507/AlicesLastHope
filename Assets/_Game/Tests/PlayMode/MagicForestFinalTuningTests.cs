#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 16 최종 값(이동·카메라·공격·회피·넉백)이 실제 마력숲 진행을 막지 않는지 본다. 적을 개발 기능으로 처치하지 않고 실제 입력으로 싸운다.
    /// 조작은 단순한 규칙(예고를 보면 뒤로 피하고, 피한 다음에는 가까운 적을 연속 공격)이라 난이도나 체감은 판단하지 않는다(사용자 검수).
    /// </summary>
    public sealed class MagicForestFinalTuningTests : MagicForestFixture
    {
        PlayerCombat combat;

        IEnumerator LoadReady()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            yield return LoadForest();
            combat = player.GetComponent<PlayerCombat>();
            combat.RequireCursorLockForAttack = false; // 테스트 창의 포커스·커서 잠금과 무관하게(다른 전투 테스트와 같음)
            Debug.Log($"[Measure] window focused {Application.isFocused}, cursor {Cursor.lockState}");
            Assert.That(combat.Tuning.dodgeGetUpRate, Is.EqualTo(1f), "approved get-up (DD-161)");
        }

        IEnumerator Click()
        {
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        static bool Threatens(EncounterEnemy e) =>
            e is BabyDollController b && b.Brain.State == BabyDollState.Windup || e is TumblerController t && t.Brain.State == TumblerState.Windup;

        /// <summary>경유점 3m 안의 설 수 있는 지면(구조 테스트와 같은 탐침).</summary>
        bool FindSpot(Vector3 p, out Vector3 spot)
        {
            for (float r = 0f; r <= 3f; r += 0.75f)
                for (int a = 0; a < (r == 0f ? 1 : 12); a++)
                {
                    Vector3 q = p + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * r;
                    if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(player.transform) || !recovery.IsPositionUsable(hit.point, out _)) continue;
                    spot = hit.point;
                    return true;
                }
            spot = default;
            return false;
        }

        static bool CameraInside() => Physics.CheckSphere(Camera.main.transform.position, 0.05f, 1, QueryTriggerInteraction.Ignore);

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator AllEncounters_WalkIn_FightWithRealInput_Clear_NoFall_NoStuck()
        {
            yield return LoadReady();
            int totalDodges = 0;
            for (int n = 0; n < flow.Encounters.Count; n++)
            {
                var e = flow.Encounters[n];
                Vector3 entry = e.Checkpoint.position;
                Teleport(entry, YawTo(entry, e.Zone.bounds.center));
                yield return Frames(20);
                float walkStart = Time.time;
                if (!e.IsActive) Press(Key.W);
                while (!e.IsActive && Time.time - walkStart < 15f) { camCtl.SnapBehind(YawTo(player.transform.position, e.Zone.bounds.center)); yield return null; }
                float walked = Time.time - walkStart;
                Release(Key.W);
                Assert.That(e.IsActive, Is.True, $"{e.Id}: walking from the checkpoint reaches the zone: {Diag()}");

                flow.Health.ResetFull();
                int damage = 0, heals = 0, dodges = 0, attacks = 0, camInside = 0, frames = 0, lowest = flow.Health.Max;
                void OnDamaged(DamageInfo d) => damage += d.amount;
                flow.Health.Damaged += OnDamaged;
                float start = Time.time, threatAt = -1f;
                bool counter = false; // 회피 뒤에는 한 번 맞힐 때까지 공격한다
                while (!e.IsCleared && Time.time - start < 60f)
                {
                    frames++;
                    if (CameraInside()) camInside++;
                    lowest = Mathf.Min(lowest, flow.Health.Current);
                    if (flow.Health.Current <= 30) { flow.Health.TryHeal(100); heals++; }
                    var alive = e.Enemies.Where(x => x != null && x.gameObject.activeInHierarchy && x.Health.IsAlive).ToList();
                    if (alive.Count == 0) { Release(Key.W, Key.LeftShift); yield return null; continue; }
                    Vector3 me = player.transform.position;
                    var near = alive.OrderBy(x => Vector3.Distance(x.transform.position, me)).First();
                    float dist = Vector3.Distance(near.transform.position, me);
                    bool threat = alive.Any(x => Threatens(x) && Vector3.Distance(x.transform.position, me) < 4f);
                    threatAt = threat ? threatAt < 0f ? Time.time : threatAt : -1f;
                    camCtl.SnapBehind(YawTo(me, near.transform.position));
                    if (combat.State != CombatAction.None && !combat.IsAttacking) { Release(Key.W, Key.LeftShift); yield return null; continue; }
                    if (threat && !counter && combat.State == CombatAction.None && combat.DodgeCooldownRemaining <= 0f)
                    {
                        Release(Key.W, Key.LeftShift);
                        if (Time.time - threatAt < 0.3f) { yield return null; continue; }
                        yield return Tap(Key.R);
                        if (combat.State == CombatAction.Dodge) { dodges++; counter = true; }
                        continue;
                    }
                    if (dist > 1.5f) { Press(Key.W, Key.LeftShift); yield return null; continue; }
                    Release(Key.W, Key.LeftShift);
                    if (Vector3.Angle(player.transform.forward, near.transform.position - me) > 40f) { Press(Key.W); yield return Frames(6); Release(Key.W); }
                    int swing = combat.TotalHitsApplied;
                    yield return Click();
                    yield return Frames(12);
                    if (combat.TotalHitsApplied > swing) { attacks++; counter = combat.IsAttacking; }
                }
                Release(Key.W, Key.LeftShift);
                flow.Health.Damaged -= OnDamaged;
                string line = $"[Measure] forest {e.Id}: walk-in {walked:F1} s, cleared {e.IsCleared} in {Time.time - start:F1} s, damage {damage}, lowest HP {lowest}, heals {heals}, dodges {dodges}, hits {attacks}, camera inside {camInside}/{frames}";
                TestContext.WriteLine(line);
                Debug.Log(line);
                Assert.That(e.IsCleared, Is.True, line + " " + Diag() + " " + string.Join("; ", e.Enemies.Where(x => x != null).Select(x => $"{x.name} {x.Health.Current} {Vector3.Distance(x.transform.position, player.transform.position):F1} m")));
                totalDodges += dodges;
                Assert.That(recovery.RecoveryCount, Is.Zero, "no fall during " + e.Id);
                yield return WaitUntil(() => !combat.IsActionActive && !gate.IsBlocked, 10f, "free control after " + e.Id);
            }
            Assert.That(totalDodges, Is.GreaterThan(2), "the fights really used the dodge");
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(ForestFlow.RewardPotions), "encounter 3 reward");
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator DodgeAlongRoute_FourDirections_EndsOnUsableGround_ControlReturns()
        {
            yield return LoadReady();
            GameSessionState.UnlockCombat();
            foreach (var e in flow.Encounters) e.MarkAlreadyCleared(); // 지형만 본다
            var wps = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("WP_") && t.parent != null && t.parent.name.StartsWith("ChasePath")).OrderBy(t => t.name, System.StringComparer.Ordinal).Select(t => t.position).ToList();
            Assert.That(wps.Count, Is.GreaterThan(50));
            var falls = new List<string>();
            var bad = new List<string>();
            int count = 0, camInside = 0, spots = 0;
            float shortest = 9f;
            for (int i = 1; i < wps.Count - 1; i += 4)
            {
                if (Vector3.Distance(wps[i], flow.FinaleApproach.position) < 12f) continue; // 경기장 입구는 완료 연출이 시작된다(MagicForestSceneTests가 본다)
                if (!FindSpot(wps[i], out Vector3 spot)) continue;
                spots++;
                float yaw = YawTo(wps[i], wps[i + 1]);
                for (int k = 0; k < 4; k++)
                {
                    yield return WaitUntil(() => combat.DodgeCooldownRemaining <= 0f && !combat.IsActionActive && !recovery.IsRecovering && !gate.IsBlocked, 20f, "ready");
                    Teleport(spot, yaw + k * 90f);
                    yield return Frames(8);
                    int before = recovery.RecoveryCount;
                    Vector3 from = player.transform.position;
                    bool forward = k % 2 == 0;
                    if (forward) Press(Key.W);
                    yield return Tap(Key.R);
                    Release(Key.W);
                    string at = $"WP {i} {from:F1} dir {k}";
                    if (combat.State != CombatAction.Dodge) { bad.Add(at + ": refused " + combat.LastRejectReason); continue; }
                    count++;
                    float start = Time.time;
                    while (combat.IsActionActive && Time.time - start < 4f) { yield return null; if (CameraInside()) camInside++; }
                    float moved = Vector3.Distance(new Vector3(from.x, 0f, from.z), new Vector3(player.transform.position.x, 0f, player.transform.position.z));
                    shortest = Mathf.Min(shortest, moved);
                    for (int f = 0; f < 240 && !player.IsGrounded && recovery.RecoveryCount == before; f++) yield return null;
                    if (recovery.IsRecovering || recovery.RecoveryCount > before) { falls.Add(at); yield return WaitUntil(() => !recovery.IsRecovering && !gate.IsBlocked, 15f, "fall recovery"); }
                    else if (combat.IsActionActive || !player.IsGrounded) bad.Add($"{at}: state {combat.State} grounded {player.IsGrounded}");
                    else if (Mathf.Abs(player.transform.position.y - from.y) > 2.5f) falls.Add($"{at}: dropped to {player.transform.position:F1}");
                }
            }
            string line = $"[Measure] forest route: {spots} spots, {count} dodges, shortest {shortest:F2} m, falls {falls.Count} ({string.Join("; ", falls)}), camera inside frames {camInside}";
            TestContext.WriteLine(line);
            Debug.Log(line);
            Assert.That(count, Is.GreaterThan(30));
            Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(10)));
        }
    }
}
#endif
