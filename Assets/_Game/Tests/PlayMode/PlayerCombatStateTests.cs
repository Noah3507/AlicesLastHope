using System.Collections;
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
        public IEnumerator Dodge_NoInput_GoesBack3m_In035s_KeepsFacing()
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
            Assert.That(combat.DodgeCooldownRemaining, Is.EqualTo(t.dodgeCooldown).Within(2 * Dt), "0.5 s cooldown starts when the get-up ends");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "R during cooldown is ignored: " + combat.LastRejectReason);
            yield return Until(() => combat.DodgeCooldownRemaining <= 0f, 1f, "cooldown");
            TestContext.WriteLine($"[Measure] cooldown {Time.time - idleAt:F3} s, cycle {t.DodgeCycle:F2} s");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "dodge again after the cooldown");
        }

        [UnityTest]
        public IEnumerator Dodge_CancelsAttack1_ButNotAttack3OrRecovery()
        {
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "valid R cancels attack 1");
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.DodgeCancel));
            Assert.That(weapon.ShouldShow, Is.False, "teaspoon hidden on dodge cancel");
            yield return UntilIdle();
            yield return new WaitForSeconds(0.6f);
            // 3타까지 진행
            yield return Click();
            yield return Until(() => combat.InComboWindow, 1f, "window 1");
            yield return Click();
            yield return Until(() => combat.State == CombatAction.Attack2 && combat.InComboWindow, 1f, "window 2");
            yield return Click();
            yield return Until(() => combat.State == CombatAction.Attack3, 1f, "attack 3");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack3), "R ignored during attack 3");
            yield return Until(() => combat.State == CombatAction.ComboRecovery, 1f, "recovery");
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.ComboRecovery), "R ignored during combo recovery");
            yield return UntilIdle();
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "control returns after the 0.4 s recovery");
        }

        [UnityTest]
        public IEnumerator Dodge_DuringCooldown_DoesNotCancelAttack()
        {
            yield return Tap(Key.R);
            yield return UntilIdle();
            Assert.That(combat.DodgeCooldownRemaining, Is.GreaterThan(0.2f));
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "an invalid R keeps the attack");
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
                    bridge.Animator.runtimeAnimatorController = walkB; // Ctrl+Shift+V와 같은 교체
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
            yield return null;
            Assert.That(weapon.Visible, Is.False, "attack ended: hidden");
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
}
}
