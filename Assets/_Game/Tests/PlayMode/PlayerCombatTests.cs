using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 9 공격·콤보·타격 판정(요청서 17.2 항목 1·2·10·11)을 실제 입력·CharacterController·Animator로 확인한다.
    /// </summary>
    public sealed class PlayerCombatAttackTests : CombatFixture
    {
        readonly List<(int damage, float t, int index)> hits = new();

        void OnHit(DamageInfo info, DamageResult result) => hits.Add((info.amount, combat.ActionElapsed, combat.AttackIndex));

        IEnumerator ClickInComboWindow(CombatAction during)
        {
            yield return Until(() => combat.State != during || combat.InComboWindow, 1f, "combo window of " + during);
            Assert.That(combat.State, Is.EqualTo(during), "still in " + during + " when the combo window opens");
            yield return Click();
        }

        [UnityTest]
        public IEnumerator ThreeHitCombo_RealClicks_Deals10_10_20_AndKillsDummy()
        {
            var dummy = Dummy("Target", new Vector3(0f, 0f, 1.7f));
            dummy.Damaged += OnHit;
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "left click starts attack 1: " + combat.LastRejectReason);
            Assert.That(combat.WeaponVisible && weapon.ShouldShow, Is.True, "teaspoon shown during attack 1");
            yield return ClickInComboWindow(CombatAction.Attack1);
            Assert.That(combat.ComboQueued, Is.True, "click inside the window queues attack 2");
            yield return Until(() => combat.State == CombatAction.Attack2, 1f, "attack 2");
            yield return ClickInComboWindow(CombatAction.Attack2);
            yield return Until(() => combat.State == CombatAction.Attack3, 1f, "attack 3");
            yield return Until(() => combat.State == CombatAction.ComboRecovery, 1f, "combo recovery");
            Assert.That(combat.WeaponVisible && weapon.ShouldShow, Is.True, "teaspoon stays in hand while the pose returns to idle (Step 9 playtest)");
            float recoveryStart = Time.time;
            yield return UntilIdle();
            float recovery = Time.time - recoveryStart;
            Assert.That(combat.WeaponVisible || weapon.ShouldShow, Is.False, "teaspoon hidden once the recovery ends");
            dummy.Damaged -= OnHit;
            foreach (var h in hits) TestContext.WriteLine($"hit {h.index + 1}: {h.damage} at {h.t:F3}s");
            Assert.That(hits.Count, Is.EqualTo(3), "one hit per swing");
            Assert.That(hits[0].damage + hits[1].damage + hits[2].damage, Is.EqualTo(40));
            Assert.That(new[] { hits[0].damage, hits[1].damage, hits[2].damage }, Is.EqualTo(new[] { 10, 10, 20 }));
            var t = combat.Tuning;
            for (int i = 0; i < 3; i++)
                Assert.That(hits[i].t, Is.InRange(t.Attack(i).hitStart, t.Attack(i).hitEnd + Dt), $"hit {i + 1} lands inside its window");
            Assert.That(dummy.IsAlive, Is.False, "40 HP dummy defeated by one full combo");
            Assert.That(recovery, Is.EqualTo(t.comboRecovery).Within(2 * Dt), "0.4 s combo recovery");
        }

        [UnityTest]
        public IEnumerator EarlyClick_IsNotBuffered_AndAttackReturnsToIdleWithoutQueue()
        {
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            yield return Until(() => combat.ActionElapsed > 0.06f, 1f, "early part of attack 1");
            Assert.That(combat.InComboWindow, Is.False);
            yield return Click(); // 창 이전 클릭: 저장하지 않는다
            Assert.That(combat.ComboQueued, Is.False, "click before the combo window is not stored");
            yield return UntilIdle();
            Assert.That(combat.LastEndedAction, Is.EqualTo(CombatAction.Attack1));
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.Completed), "attack 1 without queue returns to idle");
            Assert.That(weapon.ShouldShow, Is.True, "teaspoon lingers during the return blend after an uncancelled attack 1");
            yield return new WaitForSeconds(combat.Tuning.exitBlend + 0.05f);
            Assert.That(combat.WeaponVisible || weapon.ShouldShow, Is.False, "hidden after the return blend");
            yield return null;
            Assert.That(weapon.Visible, Is.False, "teaspoon renderers hidden after the attack (applied in LateUpdate)");
        }

        [UnityTest]
        public IEnumerator HeldButton_DoesNotRepeatOrContinueCombo()
        {
            MouseDown();
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            yield return UntilIdle(); // 버튼을 누른 채로 1타가 끝난다
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.Completed), "holding is not a new click inside the window");
            for (int i = 0; i < 20; i++) yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "holding does not start another attack");
            MouseUp();
            yield return null;
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "a fresh press starts again");
        }

        [UnityTest]
        public IEnumerator SecondClickInWindow_OnlyFirstCounts()
        {
            yield return Click();
            yield return ClickInComboWindow(CombatAction.Attack1);
            Assert.That(combat.ComboQueued, Is.True);
            if (combat.State == CombatAction.Attack1) yield return Click(); // 같은 창 안 두 번째 클릭: 3타 예약으로 넘어가지 않는다
            yield return Until(() => combat.State == CombatAction.Attack2, 1f, "attack 2");
            Assert.That(combat.ComboQueued, Is.False, "attack 2 starts with no queued follow-up");
            yield return UntilIdle();
            Assert.That(combat.LastEndedAction, Is.EqualTo(CombatAction.Attack2), "combo ends after attack 2 without a new click in its window");
        }

        [UnityTest]
        public IEnumerator NoWeapon_OrCombatNotAllowed_ClickDoesNothing_DodgeStillNeedsPolicy()
        {
            inventory.Remove(teaspoon);
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Assert.That(combat.LastRejectReason, Does.Contain("weapon"));
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), "dodge does not need the teaspoon");
            yield return UntilIdle();
            inventory.Add(teaspoon);
            policy.LocalUnlock = false;
            yield return new WaitForSeconds(0.6f);
            yield return Click();
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "neither attack nor dodge without scene/session permission");
            GameSessionState.UnlockCombat();
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1), "session unlock enables combat in an allowing scene");
        }

        [UnityTest]
        public IEnumerator Airborne_Click_IsIgnored_AndNotStoredForLanding()
        {
            Press(Key.Space);
            yield return null;
            Release(Key.Space);
            yield return Until(() => !pc.IsGrounded, 1f, "airborne");
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "no attack in the air");
            yield return Until(() => pc.IsGrounded, 3f, "landing");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "air click not replayed on landing");
        }

        [UnityTest]
        public IEnumerator CursorLockRequirement_UnlockedCursorBlocksAttack()
        {
            combat.RequireCursorLockForAttack = true;
            Cursor.lockState = CursorLockMode.None;
            yield return null;
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "the click that (re)locks the cursor never attacks");
            combat.RequireCursorLockForAttack = false;
        }

        [UnityTest]
        public IEnumerator GateBlockedPress_HeldThroughRelease_DoesNotLeak()
        {
            var owner = new object();
            gate.Block(owner);
            yield return null;
            MouseDown();
            Press(Key.R);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            gate.Unblock(owner);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "keys held across the gate release are not new presses");
            MouseUp();
            Release(Key.R);
            yield return null;
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
        }

        [UnityTest]
        public IEnumerator GateBlockDuringAttack_CancelsWithoutLateHit()
        {
            var dummy = Dummy("Target", new Vector3(0f, 0f, 1.7f));
            yield return Click();
            Assert.That(combat.State, Is.EqualTo(CombatAction.Attack1));
            var owner = new object();
            gate.Block(owner);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Assert.That(combat.LastEndReason, Is.EqualTo(CombatEndReason.GateBlocked));
            Assert.That(weapon.ShouldShow, Is.False);
            for (int i = 0; i < 30; i++) yield return null;
            Assert.That(dummy.Current, Is.EqualTo(40), "a cancelled swing never lands afterwards");
            gate.Unblock(owner);
        }

        [UnityTest]
        public IEnumerator MultiColliderTarget_HitOnce_TwoTargets_EachOnce()
        {
            var a = Dummy("Multi", new Vector3(-0.35f, 0f, 1.5f), 0.3f, 1.6f, 40, true);
            var b = Dummy("Other", new Vector3(0.45f, 0f, 1.5f), 0.3f);
            yield return Click();
            yield return UntilIdle();
            Assert.That(a.AppliedCount, Is.EqualTo(1), "three colliders of one owner take one hit");
            Assert.That(b.AppliedCount, Is.EqualTo(1), "a second target in the arc takes its own hit");
            Assert.That(a.Current, Is.EqualTo(30));
            Assert.That(b.Current, Is.EqualTo(30));
            Assert.That(a.LastInfo.attackId, Is.EqualTo(b.LastInfo.attackId), "same swing, same attack id");
            yield return Click();
            yield return UntilIdle();
            Assert.That(a.AppliedCount, Is.EqualTo(2), "the next swing (new attack id) hits again");
        }

        [UnityTest]
        public IEnumerator OutOfRange_OutOfAngle_BehindWall_AboveHeight_AreNotHit()
        {
            var far = Dummy("Far", new Vector3(0f, 0f, 2.2f), 0.2f); // 가장 가까운 점 2.0m > 1.5 + 전진 0.24 경계 밖
            var side = Dummy("Side", Quaternion.Euler(0f, 60f, 0f) * Vector3.forward * 1.0f, 0.1f);
            var behind = Dummy("Behind", new Vector3(0f, 0f, -1.0f), 0.2f);
            Wall(new Vector3(-2.5f, 1.25f, 1.0f), new Vector3(2.0f, 2.5f, 0.1f));
            var walled = Dummy("Walled", new Vector3(-2.5f, 0f, 1.4f), 0.2f);
            var high = Dummy("High", new Vector3(0.9f, 2.4f, 0.9f), 0.2f, 1.0f);
            yield return Click();
            yield return UntilIdle();
            Assert.That(far.AppliedCount + side.AppliedCount + behind.AppliedCount + high.AppliedCount + walled.AppliedCount, Is.Zero,
                $"far {far.AppliedCount}, side {side.AppliedCount}, behind {behind.AppliedCount}, high {high.AppliedCount}, walled {walled.AppliedCount}");
        }

        [UnityTest]
        public IEnumerator BehindThinWall_InRange_IsOccluded()
        {
            Wall(new Vector3(0f, 1.25f, 0.75f), new Vector3(2.4f, 2.5f, 0.1f));
            var d = Dummy("Walled", new Vector3(0f, 0f, 1.2f), 0.2f);
            yield return Click();
            yield return UntilIdle();
            Assert.That(d.AppliedCount, Is.Zero, "line of sight blocked by the wall");
        }

        [UnityTest]
        public IEnumerator LowFrameRate_LargeStep_StillHitsOnce_HighFrameRate_NoDuplicate([Values(0.25f, 1f / 144f, 1f / 30f)] float dt)
        {
            var d = Dummy("Target", new Vector3(0f, 0f, 1.6f));
            Time.captureDeltaTime = dt;
            yield return Click();
            yield return Until(() => combat.State == CombatAction.None, 3f, "attack end at dt " + dt);
            Time.captureDeltaTime = Dt;
            Assert.That(d.AppliedCount, Is.EqualTo(1), $"hit window crossing detected once at dt {dt:F4}");
            TestContext.WriteLine($"dt {dt:F4}: hits {d.AppliedCount}, last end {combat.LastEndReason}");
        }
    }
}
