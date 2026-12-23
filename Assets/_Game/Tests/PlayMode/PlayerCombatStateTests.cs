using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 9 회피·피격·사망·회복·무기 표시·애니메이션·외부 정리(요청서 17.2 항목 3~9·12~15)를 실제 입력·CharacterController·Animator로 확인한다.
    /// </summary>
    public sealed class PlayerCombatStateTests : CombatFixture
    {
        sealed class RestartProbe : IDeathRestartHandler
        {
            public int Calls;
            public bool Result = true;
            public System.Action<PlayerCombat> OnRestart;
            public bool TryRestartAfterDeath(PlayerCombat c) { Calls++; OnRestart?.Invoke(c); return Result; }
        }

        DamageResult Hit(int amount, Vector3? origin = null)
        {
            var o = origin ?? player.transform.position + player.transform.forward;
            return health.TryApplyDamage(new DamageInfo(amount, null, o, AttackIds.Next()));
        }

        // ---------------------------------------------------------------- dodge

        [UnityTest]
        public IEnumerator Dodge_NoInput_GoesBack3m_InTunedTime_KeepsFacing()
        {
            float yaw = pc.FacingYaw;
            Vector3 start = player.transform.position;
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), combat.LastRejectReason);
            Assert.That(combat.DodgeWasForward, Is.False, "no input → back dodge");
            float t0 = Time.time;
            yield return Until(() => combat.State != CombatAction.Dodge, 1f, "dodge end");
            float duration = Time.time - t0;
            float moved = PlanarDistance(player.transform.position, start);
            Vector3 dir = Vector3.ProjectOnPlane(player.transform.position - start, Vector3.up).normalized;
            TestContext.WriteLine($"[Measure] back dodge {moved:F3} m in {duration:F3} s (dt {Dt:F4}), requested {pc.ForcedMotionRequested:F2}, applied {pc.ForcedMotionActual:F3}");
            Assert.That(moved, Is.EqualTo(3f).Within(0.15f), "3 m ±5% on flat ground");
            Assert.That(duration, Is.EqualTo(combat.Tuning.dodgeDuration).Within(2 * Dt), "0.42 s dodge motion");
            Assert.That(Vector3.Dot(dir, Quaternion.Euler(0f, yaw, 0f) * Vector3.back), Is.GreaterThan(0.99f), "moved straight back");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(pc.FacingYaw, yaw)), Is.LessThan(0.5f), "back dodge keeps facing");
            Assert.That(combat.State, Is.EqualTo(CombatAction.DodgeRecovery));
            yield return UntilIdle();
            Assert.That(pc.IsGrounded, Is.True);
        }

        [UnityTest]
        public IEnumerator Dodge_EightDirections_FaceInputAndMove3m([Values(0, 1, 2, 3, 4, 5, 6, 7)] int dir)
        {
            Key[][] keys = { new[] { Key.W }, new[] { Key.W, Key.D }, new[] { Key.D }, new[] { Key.S, Key.D }, new[] { Key.S }, new[] { Key.S, Key.A }, new[] { Key.A }, new[] { Key.W, Key.A } };
            float expectedYaw = dir * 45f + unityCamera.transform.eulerAngles.y;
            Vector3 start = player.transform.position;
            Press(keys[dir]);
            yield return null;
            Press(Key.R);
            yield return null;
            Release(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), combat.LastRejectReason);
            Vector3 dodgeStart = player.transform.position;
            Assert.That(combat.DodgeWasForward, Is.True, "with input → forward dodge animation");
            yield return Until(() => combat.State != CombatAction.Dodge, 1f, "dodge end");
            Release(keys[dir]);
            float moved = PlanarDistance(player.transform.position, dodgeStart);
            TestContext.WriteLine($"[Measure] dir {dir}: facing {pc.FacingYaw:F1} (expected {expectedYaw:F1}), moved {moved:F3} m");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(pc.FacingYaw, expectedYaw)), Is.LessThan(1f), "faces the camera-relative input direction");
            Assert.That(moved, Is.EqualTo(3f).Within(0.2f), "about 3 m (one input frame of walking may precede)");
            yield return UntilIdle();
        }

        [UnityTest]
        public IEnumerator Dodge_RecoveryThenCooldown_PreventsSpam_ThenAllowsAgain()
        {
            var t = combat.Tuning;
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            for (int i = 0; i < 10; i++) { yield return Tap(Key.R); }
            yield return Until(() => combat.State == CombatAction.None, 2f, "get-up end");
            float idleAt = Time.time;
            Assert.That(combat.DodgeCooldownRemaining, Is.EqualTo(t.dodgeCooldown).Within(2 * Dt), "cooldown starts when the get-up ends");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "R during cooldown is ignored: " + combat.LastRejectReason);
            yield return Until(() => combat.DodgeCooldownRemaining <= 0f, 1f, "cooldown");
            TestContext.WriteLine($"[Measure] cooldown {Time.time - idleAt:F3} s, cycle {t.DodgeCycle(false):F2} s");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "dodge again after the cooldown");
        }

        /// <summary>클릭으로 index 타까지 이어 간다(각 타의 예약 창 사용).</summary>
        IEnumerator ReachAttack(int index)
        {
            yield return Click();
            for (int i = 1; i <= index; i++)
            {
                yield return Until(() => combat.InComboWindow, 1f, "window " + i);
                yield return Click();
                var next = CombatAction.Attack1 + i;
                yield return Until(() => combat.State == next, 1f, "attack " + (i + 1));
            }
        }

        [UnityTest]
        public IEnumerator Dodge_RefusedInEveryPartOfEveryAttack_NotStored_AvailableRightAfter([Values(0, 1, 2)] int index, [Values("raise", "hit window", "after the hit")] string part)
        {
            var step = combat.Tuning.Attack(index);
            float at = part == "raise" ? 0f : part == "hit window" ? step.hitStart : step.hitEnd + 2f * Dt;
            yield return ReachAttack(index);
            var state = CombatAction.Attack1 + index;
            yield return Until(() => combat.ActionElapsed >= at, 1f, part);
            Assert.That(combat.State, Is.EqualTo(state));
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(state), "the attack goes on");
            Assert.That(combat.LastRejectReason, index < 2 ? Is.EqualTo("dodge: attack committed") : Is.Not.Null);
            if (index == 2)
            {
                yield return Until(() => combat.State == CombatAction.ComboRecovery, 1f, "recovery");
                yield return Tap(Key.R);
                Assert.That(combat.State, Is.EqualTo(CombatAction.ComboRecovery), "refused in the final recovery as well");
            }
            yield return UntilIdle();
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.Completed));
            if (part == "after the hit")
            {
                yield return Tap(Key.R);
                Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "a new press works as soon as the attack is over: " + combat.LastRejectReason);
                yield break;
            }
            for (int i = 0; i < 20; i++)
            {
                yield return null;
                Assert.That(combat.State, Is.EqualTo(CombatAction.None), "the refused R never runs later");
            }
        }

        [UnityTest]
        public IEnumerator NoDodgePolicy_HitAndDeathStillInterruptTheAttack([Values(0, 1, 2)] int index)
        {
            yield return ReachAttack(index);
            Assert.That(Hit(15), Is.EqualTo(DamageResult.Applied));
            Assert.That((combat.State, combat.LastEndReason), Is.EqualTo((CombatAction.HitStun, CombatEndReason.Hit)));
            yield return UntilIdle();
            yield return ReachAttack(index);
            health.Kill(null);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dead));
        }

        [UnityTest]
        public IEnumerator DodgeCancelPolicy_Boundary_BeforeHit_Anytime_Never([Values(0, 1)] int attackIndex, [Values] DodgeCancelPolicy policyValue)
        {
            var original = combat.Tuning;
            var copy = Object.Instantiate(original);
            copy.dodgeCancel = policyValue;
            combat.SetTuning(copy);
            var action = attackIndex == 0 ? CombatAction.Attack1 : CombatAction.Attack2;
            IEnumerator Begin()
            {
                yield return Click();
                if (attackIndex == 0) yield break;
                yield return Until(() => combat.InComboWindow, 1f, "window 1");
                yield return Click();
                yield return Until(() => combat.State == CombatAction.Attack2, 1f, "attack 2");
            }
            try
            {
                float hitStart = copy.Attack(attackIndex).hitStart;
                // 타격 창이 열린 직후: 기본 정책은 끊지 못한다.
                yield return Begin();
                yield return Until(() => combat.ActionElapsed >= hitStart, 1f, "hit window");
                combat.CanDodge(out string why);
                if (policyValue != DodgeCancelPolicy.Anytime) Assert.That(why, Does.Contain("committed"));
                yield return Tap(Key.R);
                Assert.That(combat.State, Is.EqualTo(policyValue == DodgeCancelPolicy.Anytime ? CombatAction.Dodge : action), "R inside the hit window");
                yield return UntilIdle(3f);
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(combat.State, Is.EqualTo(CombatAction.None), "a refused R is not stored as a dodge reservation");
                yield return new WaitForSeconds(copy.dodgeCooldown + 0.1f);
                // 타격 창 바로 앞: 두 프레임 여유
                yield return Begin();
                yield return Until(() => combat.ActionElapsed >= hitStart - 3.5f * Dt, 1f, "just before the hit window");
                Press(Key.R);
                yield return null;
                Release(Key.R);
                Assert.That(combat.State, Is.EqualTo(policyValue == DodgeCancelPolicy.Never ? action : CombatAction.Dodge), "R just before the hit window");
                if (policyValue != DodgeCancelPolicy.Never)
                {
                    Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.DodgeCancel));
                    yield return null;
                    Assert.That(weapon.ShouldShow, Is.False, "teaspoon hidden on dodge cancel");
                }
                yield return UntilIdle(3f);
            }
            finally { combat.SetTuning(original); Object.Destroy(copy); }
        }

        [UnityTest]
        public IEnumerator Dodge_DuringCooldown_DoesNotCancelAttack()
        {
            var original = combat.Tuning;
            var copy = Object.Instantiate(original);
            extras.Add(copy);
            copy.dodgeCancel = DodgeCancelPolicy.Anytime; // 정책이 허용해도 재사용 대기 중에는 끊지 못한다(비교용 정책의 규칙)
            combat.SetTuning(copy);
            yield return Tap(Key.R);
            yield return UntilIdle();
            Assert.That(combat.DodgeCooldownRemaining, Is.GreaterThan(0.2f));
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "an invalid R keeps the attack");
            Assert.That(combat.LastRejectReason, Does.Contain("cooldown"));
            combat.SetTuning(original);
        }

        [UnityTest]
        public IEnumerator Dodge_IntoWall_StopsWithoutPenetration_AndOffLedge_EndsWithNormalFall()
        {
            Wall(new Vector3(0f, 1f, -1.2f), new Vector3(4f, 2f, 0.2f));
            yield return Tap(Key.R);
            yield return UntilIdle();
            Assert.That(player.transform.position.z, Is.GreaterThan(-1.2f + 0.1f), "wall stops the back dodge");
            Assert.That(pc.IsGrounded, Is.True);
            // 턱 끝: 1.2m 단 위에서 앞(입력)으로 회피 → 이탈하면 강제 이동 종료, 정상 중력
            var ledge = Wall(new Vector3(0f, 0.6f, 4f), new Vector3(4f, 1.2f, 2f));
            pc.Teleport(new Vector3(0f, 1.25f, 4.6f), 0f);
            yield return new WaitForSeconds(0.6f);
            Assert.That(pc.IsGrounded, Is.True, "standing on the ledge");
            Press(Key.W);
            yield return null;
            Press(Key.W, Key.R);
            yield return null;
            Release(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            yield return Until(() => !pc.IsGrounded || combat.State != CombatAction.Dodge, 1f, "leave the ledge");
            Release(Key.W);
            yield return null;
            Assert.That(combat.State, Is.Not.EqualTo(CombatAction.Dodge), "leaving the ground ends the dodge");
            Assert.That(pc.LastForcedMotionEnd, Is.EqualTo(ForcedMotionEnd.LostGround));
            Vector3 v = Vector3.zero;
            yield return Until(() => pc.IsGrounded, 3f, "landing");
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Press(Key.Space);
            yield return null;
            Release(Key.Space);
            yield return null;
            Assert.That(pc.IsGrounded, Is.False, "regular jump works after landing");
            _ = v; _ = ledge;
        }

        // ---------------------------------------------------------------- i-frames, hit, knockback

        [UnityTest]
        public IEnumerator DodgeInvulnerability_Boundaries_004Hit_006Ignored_030Hit()
        {
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            Assert.That(combat.ActionElapsed, Is.LessThan(0.05f));
            Assert.That(combat.IsDodgeInvulnerable, Is.False, "before 0.05 s the dodge is not invulnerable");
            yield return Until(() => combat.ActionElapsed >= 0.05f, 1f, "0.05 s");
            Assert.That(combat.IsDodgeInvulnerable, Is.True);
            Assert.That(Hit(15), Is.EqualTo(DamageResult.IgnoredInvulnerable), "no damage at ~0.06 s");
            Assert.That(health.Current, Is.EqualTo(100));
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "no stun or knockback while invulnerable");
            yield return Until(() => combat.ActionElapsed >= 0.30f || combat.State != CombatAction.Dodge, 1f, "0.30 s");
            Assert.That(combat.IsDodgeInvulnerable, Is.False, "invulnerability ends at 0.30 s");
            Assert.That(Hit(15), Is.EqualTo(DamageResult.Applied), "hit allowed after 0.30 s");
        }

        [UnityTest]
        public IEnumerator DodgeEarly_004s_DamageApplies_AndCancelsDodge()
        {
            Time.captureDeltaTime = 0.02f;
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            Assert.That(combat.ActionElapsed, Is.LessThan(0.05f));
            Assert.That(Hit(15), Is.EqualTo(DamageResult.Applied), "hit before 0.05 s applies");
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            Assert.That(pc.IsForcedMotionActive, Is.True, "knockback replaced the dodge motion");
        }

        [UnityTest]
        public IEnumerator Hit_StunKnockbackIFrames_SameFrameOnce()
        {
            Vector3 start = player.transform.position;
            float yaw = pc.FacingYaw;
            Assert.That(Hit(15), Is.EqualTo(DamageResult.Applied));
            Assert.That(Hit(15), Is.EqualTo(DamageResult.IgnoredInvulnerable), "second hit in the same frame ignored");
            Assert.That(health.Current, Is.EqualTo(85));
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            float t0 = Time.time;
            yield return UntilIdle();
            float stun = Time.time - t0;
            float back = PlanarDistance(player.transform.position, start);
            TestContext.WriteLine($"[Measure] stun {stun:F3} s, knockback {back:F3} m");
            Assert.That(stun, Is.EqualTo(combat.Tuning.hitStun).Within(3 * Dt));
            Assert.That(back, Is.EqualTo(1f).Within(0.08f), "knockback 1 m on flat ground");
            Assert.That(Vector3.Dot((player.transform.position - start).normalized, Quaternion.Euler(0f, yaw, 0f) * Vector3.back), Is.GreaterThan(0.95f), "pushed away from the source");
            Assert.That(Hit(15), Is.EqualTo(DamageResult.IgnoredInvulnerable), "1 s hit invulnerability still running");
            yield return new WaitForSeconds(0.75f);
            Assert.That(Hit(15), Is.EqualTo(DamageResult.Applied), "hits again after 1 s");
        }

        [UnityTest]
        public IEnumerator Hit_DuringAttack_CancelsAttack_AndHidesTeaspoon()
        {
            var d = Dummy("Target", new Vector3(0f, 0f, 1.7f));
            yield return Click();
            Assert.That(combat.IsAttacking, Is.True);
            Hit(10);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            Assert.That(weapon.ShouldShow, Is.False);
            yield return UntilIdle();
            Assert.That(d.AppliedCount, Is.Zero, "cancelled swing never applies its hit later");
        }

        // ---------------------------------------------------------------- death & restart

        [UnityTest]
        public IEnumerator Death_BlocksEverything_RestartsOnce_AndResets()
        {
            var probe = new RestartProbe { OnRestart = c => c.ResetForRestart() };
            combat.DeathRestartHandler = probe;
            var other = new object();
            gate.Block(other);
            Assert.That(Hit(200), Is.EqualTo(DamageResult.Killed));
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dead));
            Assert.That(gate.IsBlockedBy(combat), Is.True, "death holds the gate with its own owner");
            gate.Unblock(other);
            yield return null;
            Assert.That(gate.IsBlocked, Is.True, "releasing another owner does not revive control");
            Assert.That(Hit(10), Is.EqualTo(DamageResult.IgnoredDead));
            Assert.That(combat.TryStartHealDemo(), Is.False, "no heal after death");
            yield return Click();
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dead));
            yield return null;
            Assert.That(AnimatorState(), Is.EqualTo(CombatStates.Death));
            float wait = combat.Tuning.deathFallTime + combat.Tuning.deathHoldTime;
            float diedAt = Time.time;
            yield return Until(() => probe.Calls > 0, wait + 1f, "restart request");
            TestContext.WriteLine($"[Measure] restart requested {Time.time - diedAt:F2} s after the death animation started (fall {combat.Tuning.deathFallTime} + hold {combat.Tuning.deathHoldTime})");
            Assert.That(probe.Calls, Is.EqualTo(1));
            for (int i = 0; i < 30; i++) yield return null;
            Assert.That(probe.Calls, Is.EqualTo(1), "restart requested once");
            Assert.That(health.Current, Is.EqualTo(100));
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Assert.That(gate.IsBlocked, Is.False, "restart releases the death block");
            Assert.That(AnimatorState(), Is.EqualTo("Locomotion"));
        }

        [UnityTest]
        public IEnumerator Death_RestartFailure_IsReported_AndStaysDead()
        {
            combat.DeathRestartHandler = new RestartProbe { Result = false };
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(@"\[PlayerCombat\] Stage restart after death failed"));
            health.Kill(null);
            yield return Until(() => combat.RestartRequested, combat.Tuning.deathFallTime + combat.Tuning.deathHoldTime + 1f, "restart attempt");
            yield return null;
            Assert.That(combat.RestartFailed, Is.True, "a failed reload is reported, not ignored");
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dead), "stays safely dead");
            Assert.That(gate.IsBlocked, Is.True);
        }

        // ---------------------------------------------------------------- heal

        [UnityTest]
        public IEnumerator Heal_AppliesAt070_FullHpRefused_HitBeforeCancels()
        {
            Assert.That(combat.TryStartHealDemo(), Is.False, "full HP refuses");
            Hit(50);
            yield return UntilIdle();
            yield return new WaitForSeconds(1.05f);
            Assert.That(combat.TryStartHealDemo(), Is.True);
            yield return Until(() => combat.ActionElapsed >= 0.6f, 1f, "before apply");
            Assert.That(health.Current, Is.EqualTo(50), "nothing applied before 0.70 s");
            Assert.That(Hit(10), Is.EqualTo(DamageResult.Applied), "hit before 0.70 cancels the heal");
            yield return UntilIdle();
            Assert.That(health.Current, Is.EqualTo(40), "cancelled heal gives nothing");
            yield return new WaitForSeconds(1.05f);
            Assert.That(combat.TryStartHealDemo(), Is.True);
            yield return Until(() => combat.ActionElapsed >= 0.72f, 1f, "after apply");
            Assert.That(health.Current, Is.EqualTo(80), "+40 at 0.70 s");
            Hit(10);
            yield return UntilIdle();
            Assert.That(health.Current, Is.EqualTo(70), "already applied heal stays after a hit");
            Assert.That(combat.LastHealAmount, Is.EqualTo(40));
        }

        // ---------------------------------------------------------------- visuals

        [UnityTest]
        public IEnumerator Animator_CombatStates_InPlace_ABSwitchSafe_ReturnsToLocomotion()
        {
            var hips = bridge.Animator.transform.Find("Alice/hips");
            var model = bridge.Animator.transform;
            yield return Click();
            yield return null;
            Assert.That(AnimatorState(), Is.EqualTo(CombatStates.Attack1));
            float maxDrift = 0f;
            Vector3 startLocal = model.InverseTransformPoint(hips.position);
            bool switched = false;
            var original = bridge.Animator.runtimeAnimatorController;
#if UNITY_EDITOR
            var walkB = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Game/Animation/Player/Dev/PlayerLocomotion_WalkB.controller");
#else
            RuntimeAnimatorController walkB = null;
#endif
            while (combat.State != CombatAction.None)
            {
                Vector3 local = model.InverseTransformPoint(hips.position);
                maxDrift = Mathf.Max(maxDrift, new Vector2(local.x - startLocal.x, local.z - startLocal.z).magnitude);
                if (!switched && combat.ActionElapsed > 0.2f && walkB != null)
                {
                    bridge.Animator.runtimeAnimatorController = walkB; // 이동 비교 도구와 같은 교체
                    switched = true;
                    yield return null; // 브리지가 다음 Update에서 같은 위치로 다시 재생, Animator는 그 프레임 평가 뒤 반영
                    yield return null;
                    Assert.That(AnimatorState(), Is.EqualTo(CombatStates.Attack1), "combat state survives the A/B switch");
                }
                yield return null;
            }
            TestContext.WriteLine($"[Measure] hips XZ drift relative to the model during attack 1: {maxDrift:F3} m");
            Assert.That(maxDrift, Is.LessThan(0.15f), "in-place clip: no second, visual-only travel");
            for (int i = 0; i < 20; i++) yield return null;
            Assert.That(AnimatorState(), Is.EqualTo("Locomotion"));
            bridge.Animator.runtimeAnimatorController = original;
        }

        [UnityTest]
        public IEnumerator Teaspoon_VisibleOnlyDuringAttacks()
        {
            yield return null;
            Assert.That(weapon.Visible, Is.False, "idle: hidden");
            yield return Click();
            yield return null;
            Assert.That(weapon.Visible, Is.True, "attack 1: shown");
            yield return UntilIdle();
            yield return new WaitForSeconds(combat.Tuning.exitBlend + 0.05f);
            Assert.That(weapon.Visible, Is.False, "attack ended (after the return blend): hidden");
            yield return Tap(Key.R);
            Assert.That(weapon.Visible, Is.False, "dodge: hidden");
            yield return UntilIdle();
            yield return new WaitForSeconds(0.6f);
            inventory.Remove(teaspoon);
            yield return Click();
            yield return null;
            Assert.That(weapon.Visible, Is.False, "no teaspoon: never shown");
            inventory.Add(teaspoon);
            Hit(10);
            yield return null;
            Assert.That(weapon.Visible, Is.False, "hit stun: hidden");
            yield return UntilIdle();
            health.Kill(null);
            yield return null;
            Assert.That(weapon.Visible, Is.False, "death: hidden");
        }

        // ---------------------------------------------------------------- external cleanup

        [UnityTest]
        public IEnumerator Teleport_ManualSimulation_Disable_CancelActions()
        {
            yield return Click();
            pc.Teleport(new Vector3(3f, 0.05f, 0f), 0f);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "teleport cancels");
            yield return new WaitForSeconds(0.1f);
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            pc.ManualSimulation = true;
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "cutscene control (ManualSimulation) cancels");
            Assert.That(pc.IsForcedMotionActive, Is.False);
            pc.ManualSimulation = false;
            yield return new WaitForSeconds(0.6f);
            yield return Click();
            combat.enabled = false;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "disable cancels");
            Assert.That(pc.IsForcedMotionActive, Is.False);
            combat.enabled = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator CombatScene_BlocksLockOn_EvenWithCandidate()
        {
            MakeTarget("Enemy", new Vector3(0f, 0f, 4f));
            yield return null;
            Assert.That(lockOn.IsBlocked, Is.True, "combat scene policy keeps lock-on blocked");
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Middle));
            yield return null;
            MouseUp();
            yield return null;
            Assert.That(lockOn.IsLocked, Is.False, "middle button does not lock on");
        }
    
        // ---------------------------------------------------------------- review fixes (independent review, 2026-12-21)

        [UnityTest]
        public IEnumerator HandlerException_DuringAttackDeath_StillEntersDead()
        {
            combat.ActionEnded += Throwing;
            try
            {
                yield return Click();
                Assert.That(combat.IsAttacking, Is.True);
                LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("handler boom"));
                health.Kill(null);
                yield return null;
                Assert.That(combat.State, Is.EqualTo(CombatAction.Dead), "a throwing ActionEnded subscriber cannot leave the player alive at 0 HP");
                Assert.That(gate.IsBlockedBy(combat), Is.True, "death block is taken before events are raised");
            }
            finally { combat.ActionEnded -= Throwing; }
        }

        static void Throwing(CombatAction a, CombatEndReason r) => throw new System.InvalidOperationException("handler boom");

        [UnityTest]
        public IEnumerator HandlerException_InComboTransition_DoesNotFreezeAttack()
        {
            combat.ActionEnded += Throwing;
            try
            {
                LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("handler boom"));
                yield return Click();
                yield return UntilIdle(2f);
                Assert.That(combat.State, Is.EqualTo(CombatAction.None), "attack 1 still ends normally");
            }
            finally { combat.ActionEnded -= Throwing; }
        }

        [UnityTest]
        public IEnumerator GateBlock_DuringHitStun_KeepsStunAndKnockback()
        {
            var start = player.transform.position;
            Assert.That(Hit(10), Is.EqualTo(DamageResult.Applied));
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            var owner = new object();
            gate.Block(owner);
            try
            {
                yield return null;
                Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun), "an involuntary hit stun is not cancelled by a gate block (inventory, dialogue)");
                yield return Until(() => combat.State == CombatAction.None, 1f, "stun end");
                Assert.That(PlanarDistance(player.transform.position, start), Is.EqualTo(combat.Tuning.knockbackDistance).Within(0.05f), "full knockback distance");
            }
            finally { gate.Unblock(owner); }
        }

        [UnityTest]
        public IEnumerator Dodge_StartFrame_IsNeverInvulnerable_AtLowFps()
        {
            Time.captureDeltaTime = 0.1f; // 10 fps: the start frame already advances past 0.05 s
            try
            {
                Press(Key.R);
                yield return null;
                Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
                Assert.That(combat.ActionElapsed, Is.GreaterThanOrEqualTo(0.05f), "precondition: start frame elapsed beyond the i-frame start");
                Assert.That(combat.IsDodgeInvulnerable, Is.False, "no invulnerability on the start frame (spec 9)");
                Release(Key.R);
                yield return null;
                Assert.That(combat.IsDodgeInvulnerable, Is.True, "invulnerable from the next frame inside [0.05, 0.30)");
            }
            finally { Time.captureDeltaTime = 1f / 60f; }
        }

        [UnityTest]
        public IEnumerator ConcaveMeshTarget_BehindPlayer_IsNotHit()
        {
            var behind = new GameObject("Concave Behind");
            behind.transform.position = player.transform.position - player.transform.forward * 1.0f;
            var hp = behind.AddComponent<EnemyHealth>();
            hp.Configure(40, 0f);
            var mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var child = new GameObject("Mesh");
            child.transform.SetParent(behind.transform, false);
            child.transform.localPosition = Vector3.up * 0.8f;
            child.transform.localScale = new Vector3(0.8f, 1.6f, 0.8f);
            var mc = child.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = false;
            yield return null;
            yield return Click();
            yield return UntilIdle(2f);
            Assert.That(hp.Current, Is.EqualTo(40), "a non-convex mesh collider behind the player is outside the ±45° arc");
            Object.Destroy(behind);
        }

        // ---------------------------------------------------------------- Step 9 playtest fixes (get-up, attack 3 ending)

        Transform Hips => bridge.Animator.transform.Find("Alice/hips");
        Transform WeaponBone => System.Array.Find(bridge.Animator.GetComponentsInChildren<Transform>(true), t => t.name == "weapon");
        float HipsY() => bridge.Animator.transform.InverseTransformPoint(Hips.position).y;
        float HipsYaw()
        {
            var f = bridge.Animator.transform.InverseTransformDirection(Hips.forward); f.y = 0f;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        IEnumerator MeasureGetUp(bool forward, System.Action<float, float, float, float> result)
        {
            yield return new WaitForSeconds(0.3f);
            float standY = HipsY();
            if (forward) Press(Key.W);
            yield return Tap(Key.R);
            if (forward) Release(Key.W);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            float start = Time.time;
            yield return Until(() => combat.State == CombatAction.DodgeRecovery, 1f, "get-up");
            float peakRise = 0f, last = HipsY(), endGap = 0f, idleAt = 0f;
            float stop = float.MaxValue;
            while (Time.time < stop)
            {
                yield return null;
                float y = HipsY();
                peakRise = Mathf.Max(peakRise, (y - last) / Dt);
                last = y;
                if (idleAt == 0f && combat.State == CombatAction.None) { idleAt = Time.time - start; endGap = standY - y; stop = Time.time + 0.35f; }
            }
            result(peakRise, endGap, idleAt, standY - HipsY());
        }

        [UnityTest]
        public IEnumerator DodgeGetUp_NewValues_RiseSlower_EndNearStanding_ControlAfterLandingAndGetUp([Values(false, true)] bool forward)
        {
            var current = combat.Tuning;
            var old = Object.Instantiate(current);
            old.dodgeLanding = 0f;
            old.dodgeRecovery = 0.25f;
            old.dodgeForwardGetUpStart = 1.55f; old.dodgeForwardGetUpEnd = 2.35f;
            old.dodgeBackGetUpStart = 1.65f; old.dodgeBackGetUpEnd = 2.45f;
            old.dodgeExitBlend = 0.15f;
            float oldPeak = 0, oldGap = 0, newPeak = 0, newGap = 0, newIdle = 0, newFinal = 0;
            try
            {
                combat.SetTuning(old);
                yield return MeasureGetUp(forward, (p, g, idle, fin) => { oldPeak = p; oldGap = g; });
                yield return new WaitForSeconds(1.0f);
                combat.SetTuning(current);
                yield return MeasureGetUp(forward, (p, g, idle, fin) => { newPeak = p; newGap = g; newIdle = idle; newFinal = fin; });
            }
            finally { combat.SetTuning(current); Object.Destroy(old); }
            TestContext.WriteLine($"[Measure] {(forward ? "Dodge_F" : "Dodge_B")} get-up: peak hips rise speed old {oldPeak:F2} m/s -> new {newPeak:F2} m/s; hips below standing when control returns old {oldGap:F3} m -> new {newGap:F3} m; control returns at {newIdle:F3} s; 0.35 s later {newFinal:F3} m below standing");
            Assert.That(newIdle, Is.EqualTo(current.dodgeDuration + current.DodgeRecoveryTotal(forward)).Within(2 * Dt), "control returns after the dodge, landing and get-up");
            Assert.That(newPeak, Is.LessThan(oldPeak), "get-up rises less abruptly than before");
            Assert.That(newGap, Is.LessThan(oldGap), "pose is closer to standing when control returns");
            Assert.That(Mathf.Abs(newFinal), Is.LessThan(0.03f), "settled at standing height");
        }

        /// <summary>착지·일어나기 후보를 같은 조건에서 잰다: 배속, 일어나는 최고 속도, 프레임 사이 자세 변화, 조작 복귀 시각.</summary>
        [UnityTest]
        public IEnumerator DodgeGetUp_Candidates_ContinuousPose_NewDefaultCalmerThanBefore([Values(false, true)] bool forward)
        {
            var original = combat.Tuning;
            var peaks = new List<float>();
            var candidates = new List<(float landing, float getUp, float rate, string name)>();
            foreach (var c in AlicesLastHope.Dev.DevLocomotionCompare.GetUpCandidates) candidates.Add((original.dodgeLanding, c.getUp, c.rate, c.name));
            candidates.Add((0.15f, 0.55f, 0f, "착지 0.15 + 기상 0.55초 (1차 후보)"));
            foreach (var (landing, seconds, rate, name) in candidates)
            {
                var t = Object.Instantiate(original);
                extras.Add(t);
                (t.dodgeLanding, t.dodgeRecovery, t.dodgeGetUpRate) = (landing, seconds, rate);
                float getUp = t.DodgeGetUpTime(forward);
                combat.SetTuning(t);
                yield return new WaitForSeconds(0.6f);
                if (forward) Press(Key.W);
                yield return Tap(Key.R);
                if (forward) Release(Key.W);
                Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), combat.LastRejectReason);
                int visualEnd = 0;
                float shownEnd = 0f;
                float start = Time.time - 2 * Dt, landed = 0f, idle = 0f, rise = 0f, jump = 0f, jumpAt = 0f, last = HipsY(), lowest = 9f;
                while (idle == 0f || Time.time - start < idle + 0.3f)
                {
                    yield return null;
                    float y = HipsY(), now = Time.time - start;
                    if (landed == 0f && combat.State == CombatAction.DodgeRecovery) landed = now;
                    if (combat.State == CombatAction.DodgeRecovery && combat.Visual.state is CombatStates.DodgeGetUpF or CombatStates.DodgeGetUpB) { visualEnd++; shownEnd = combat.Visual.clipStart + combat.VisualElapsed * combat.Visual.speed; }
                    if (idle == 0f && combat.State == CombatAction.None) idle = now;
                    if (landed > 0f)
                    {
                        rise = Mathf.Max(rise, (y - last) / Dt);
                        if (Mathf.Abs(y - last) > jump) { jump = Mathf.Abs(y - last); jumpAt = now; }
                    }
                    lowest = Mathf.Min(lowest, y);
                    last = y;
                }
                peaks.Add(rise);
                float dive = forward ? t.dodgeForwardClipEnd - t.dodgeForwardClipStart : t.dodgeBackClipEnd - t.dodgeBackClipStart;
                float land = forward ? t.dodgeForwardLandingEnd - t.dodgeForwardClipEnd : t.dodgeBackLandingEnd - t.dodgeBackClipEnd;
                float up = forward ? t.dodgeForwardGetUpEnd - t.dodgeForwardGetUpStart : t.dodgeBackGetUpEnd - t.dodgeBackGetUpStart;
                TestContext.WriteLine($"[Measure] {(forward ? "Dodge_F" : "Dodge_B")} {name}: rates dive x{dive / t.dodgeDuration:F2} landing x{land / landing:F2} get-up x{up / getUp:F2}; control back at {idle:F3} s; peak rise {rise:F2} m/s; largest hips step after landing {jump * 100f:F1} cm/frame at {jumpAt:F2} s; lowest hips {lowest:F3} m; cycle {t.DodgeCycle(forward):F2} s; get-up shown until clip {shownEnd:F2} s");
                Assert.That(idle, Is.EqualTo(t.dodgeDuration + landing + getUp).Within(2 * Dt));
                Assert.That(visualEnd, Is.GreaterThan(0));
                Assert.That(shownEnd, Is.EqualTo(forward ? t.dodgeForwardGetUpEnd : t.dodgeBackGetUpEnd).Within(2 * Dt * up / getUp + 1e-3f), "the get-up section ends when control returns");
                if (rate > 0f) Assert.That(up / getUp, Is.EqualTo(rate).Within(1e-4f), "played at the source rate");
                Assert.That(jump, Is.LessThan(0.08f), "no sudden drop or rise between frames");
                Assert.That(lowest, Is.InRange(-0.02f, 0.2f), "the body reaches the ground without sinking");
            }
            combat.SetTuning(original);
            Assert.That(peaks[1], Is.LessThan(peaks[3]), "0.80 s rises more gently than 0.55 s");
            Assert.That(peaks[0], Is.LessThan(peaks[1]), "0.95 s more gently than 0.80 s");
            Assert.That(peaks[2], Is.LessThan(peaks[0]), "the source rate most gently");
        }

        [UnityTest]
        public IEnumerator DodgeGetUp_SourceRate_ControlAndCooldownFollowEachDirection([Values(false, true)] bool forward)
        {
            var original = combat.Tuning;
            var t = Object.Instantiate(original);
            extras.Add(t);
            t.dodgeGetUpRate = 1f;
            combat.SetTuning(t);
            yield return new WaitForSeconds(0.3f);
            if (forward) Press(Key.W);
            yield return Tap(Key.R);
            if (forward) Release(Key.W);
            float start = Time.time - 2 * Dt;
            Assert.That((combat.State, combat.DodgeWasForward), Is.EqualTo((CombatAction.Dodge, forward)));
            yield return UntilIdle();
            Assert.That(Time.time - start, Is.EqualTo(0.62f + (forward ? 1.35f : 1.40f)).Within(2 * Dt), "control returns with the end of the source section");
            Assert.That(combat.DodgeCooldownRemaining, Is.EqualTo(0.30f).Within(2 * Dt), "the full 0.30 s wait follows");
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.Completed));
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "attacking works at once");
            combat.SetTuning(original);
        }

        [UnityTest]
        public IEnumerator Dodge_OnSlopeAndSteps_FinishesOnTheGround([Values("up slope", "down slope", "up steps", "down steps")] string ground)
        {
            bool slope = ground.EndsWith("slope"), up = ground.StartsWith("up");
            if (slope)
            {
                var ramp = Wall(new Vector3(0f, 0f, 20f), new Vector3(4f, 0.5f, 14f));
                ramp.transform.rotation = Quaternion.Euler(-20f, 0f, 0f);
                pc.Teleport(new Vector3(0f, 0.35f, 20f), 0f);
            }
            else
            {
                for (int i = 0; i < 12; i++) Wall(new Vector3(0f, 0.075f * (i + 1), 16f + 0.35f * i), new Vector3(4f, 0.15f * (i + 1), 0.35f));
                pc.Teleport(up ? new Vector3(0f, 0.1f, 15f) : new Vector3(0f, 1.55f, 19.2f), 0f);
            }
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.6f);
            Assert.That(pc.IsGrounded, Is.True, "standing before the dodge");
            Vector3 from = player.transform.position;
            var key = up ? Key.W : Key.S;
            Press(key);
            yield return Tap(Key.R);
            Release(key);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), combat.LastRejectReason);
            bool recovered = false;
            float end = Time.time + 3f;
            while (combat.State != CombatAction.None && Time.time < end) { recovered |= combat.State == CombatAction.DodgeRecovery; yield return null; }
            Vector3 moved = player.transform.position - from;
            TestContext.WriteLine($"[Measure] dodge {ground}: moved {new Vector2(moved.x, moved.z).magnitude:F2} m, height {moved.y:F2} m, get-up shown {recovered}, end {combat.LastEndReason}, grounded {pc.IsGrounded}");
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Assert.That(up ? moved.y : -moved.y, Is.GreaterThan(0.2f), "followed the ground");
            Assert.That(recovered && pc.IsGrounded, Is.True, "landing and get-up play on the ground");
        }

        [UnityTest]
        public IEnumerator Attack3End_BlendsToIdle_TeaspoonShrinksInHand_RulesUnchanged()
        {
            yield return new WaitForSeconds(0.2f);
            float idleYaw = HipsYaw();
            var weaponBone = WeaponBone;
            Assert.That(weaponBone, Is.Not.Null);
            yield return Click();
            yield return Until(() => combat.InComboWindow, 1f, "window 1"); yield return Click();
            yield return Until(() => combat.State == CombatAction.Attack2, 1f, "attack 2");
            yield return Until(() => combat.InComboWindow, 1f, "window 2"); yield return Click();
            yield return Until(() => combat.State == CombatAction.Attack3, 1f, "attack 3");
            yield return Until(() => combat.State == CombatAction.ComboRecovery, 1f, "recovery");
            float recoveryStart = Time.time;
            float startYawOff = Mathf.Abs(Mathf.DeltaAngle(idleYaw, HipsYaw()));
            float startScale = weaponBone.localScale.x;
            float settledAt = -1f;
            bool shownThroughout = true;
            while (combat.State == CombatAction.ComboRecovery)
            {
                shownThroughout &= weapon.ShouldShow;
                if (settledAt < 0f && Mathf.Abs(Mathf.DeltaAngle(idleYaw, HipsYaw())) < 20f) settledAt = Time.time - recoveryStart;
                yield return null;
            }
            float recovery = Time.time - recoveryStart;
            float endScale = weaponBone.localScale.x;
            float endYawOff = Mathf.Abs(Mathf.DeltaAngle(idleYaw, HipsYaw()));
            TestContext.WriteLine($"[Measure] attack 3 ending: body yaw off idle {startYawOff:F0} deg at recovery start -> {endYawOff:F0} deg at end (within 20 deg after {settledAt:F3} s); weapon bone scale {startScale:F2} -> {endScale:F2}; recovery {recovery:F3} s; animator {AnimatorState()}");
            Assert.That(recovery, Is.EqualTo(combat.Tuning.comboRecovery).Within(2 * Dt), "recovery length");
            Assert.That(shownThroughout, Is.True, "teaspoon stays visible while the swing pose returns");
            Assert.That(endScale, Is.LessThan(0.15f), "teaspoon has shrunk with the returning pose before it is hidden");
            Assert.That(settledAt, Is.InRange(0f, combat.Tuning.comboRecovery), "body faces forward again within the recovery");
            Assert.That(AnimatorState(), Is.EqualTo("Locomotion"));
            Assert.That(weapon.ShouldShow, Is.False, "hidden after the recovery");
        }

        /// <summary>실제 Animator 클립 시각이 논리 표시 시각(clipStart + 경과 × 배속)과 맞는지(검수에서 찾은 시작 시각 오류의 회귀 방지).</summary>
        float ShownClipTime()
        {
            var info = bridge.Animator.GetCurrentAnimatorStateInfo(0);
            var clips = bridge.Animator.GetCurrentAnimatorClipInfo(0);
            return clips.Length > 0 ? info.normalizedTime * clips[0].clip.length : -1f;
        }

        [UnityTest]
        public IEnumerator AnimatorClipTime_MatchesLogicalClipTime_ForAttacksDodgeAndGetUp()
        {
            var t = combat.Tuning;
            var report = new System.Text.StringBuilder("[Measure] shown clip time vs expected:");
            IEnumerator Check(string label, CombatAction state, string animState, float clipStart, float speed)
            {
                yield return Until(() => combat.State == state && !bridge.Animator.IsInTransition(0) && AnimatorState() == animState, 1f, label);
                float expected = clipStart + combat.VisualElapsed * speed;
                float shown = ShownClipTime();
                report.Append($" {label} {shown:F3}/{expected:F3}");
                Assert.That(shown, Is.EqualTo(expected).Within(0.06f), label + " plays the intended clip segment");
            }
            yield return Click();
            var a1 = t.Attack(0);
            yield return Check("attack1", CombatAction.Attack1, CombatStates.Attack1, a1.clipStart, a1.PlaybackSpeed);
            yield return UntilIdle();
            yield return new WaitForSeconds(0.3f);
            yield return Tap(Key.R);
            float rollSpeed = (t.dodgeBackClipEnd - t.dodgeBackClipStart) / t.dodgeDuration;
            yield return Check("dodgeB", CombatAction.Dodge, CombatStates.DodgeB, t.dodgeBackClipStart, rollSpeed);
            float landSpeed = (t.dodgeBackLandingEnd - t.dodgeBackClipEnd) / t.dodgeLanding;
            yield return Check("landingB", CombatAction.DodgeRecovery, CombatStates.DodgeB, t.dodgeBackClipEnd, landSpeed);
            Assert.That(combat.ActionElapsed, Is.LessThan(t.dodgeLanding), "landing pose belongs to the landing part");
            float upSpeed = (t.dodgeBackGetUpEnd - t.dodgeBackGetUpStart) / t.DodgeGetUpTime(false);
            yield return Check("getupB", CombatAction.DodgeRecovery, CombatStates.DodgeGetUpB, t.dodgeBackGetUpStart, upSpeed);
            TestContext.WriteLine(report.ToString());
        }
}
}
