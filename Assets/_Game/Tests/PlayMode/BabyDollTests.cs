using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 10 아기 인형 실제 플로우(요청서 12.A PlayMode): 실제 Player 프리팹(앨리스·PlayerCombat·PlayerHealth)과 실제 BabyDoll 프리팹(Animator·CharacterController)으로
    /// 양방향 전투·회피 무적·처치·실제 애니메이션 재생 시각·가림·턱·활동 조건을 확인한다. 60fps 고정 프레임.
    /// </summary>
    public sealed class BabyDollTests : CombatFixture
    {
        const string PrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll.prefab";

        sealed class RestartStub : IDeathRestartHandler
        {
            public int Calls;
            public bool TryRestartAfterDeath(PlayerCombat c) { Calls++; return true; }
        }

        BabyDollController Baby(Vector3 feet, float yaw)
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var go = Object.Instantiate(prefab, feet, Quaternion.Euler(0f, yaw, 0f));
            extras.Add(go);
            var c = go.GetComponent<BabyDollController>();
            c.SetTarget(health);
            Physics.SyncTransforms();
            return c;
#else
            return null;
#endif
        }

        void PlaceAlice(Vector3 feet, float yaw)
        {
            pc.Teleport(feet, yaw);
            Physics.SyncTransforms();
        }

        static string BabyAnimatorState(BabyDollController b, out float clipTime)
        {
            var a = b.GetComponentInChildren<Animator>();
            var info = a.IsInTransition(0) ? a.GetNextAnimatorStateInfo(0) : a.GetCurrentAnimatorStateInfo(0);
            var clips = a.IsInTransition(0) ? a.GetNextAnimatorClipInfo(0) : a.GetCurrentAnimatorClipInfo(0);
            float len = clips.Length > 0 ? clips[0].clip.length : 0f;
            clipTime = len > 0f ? info.normalizedTime * len : float.NaN; // 전이 끝 프레임에 클립 정보가 비는 경우가 있다(측정 제외)
            foreach (var s in new[] { "Idle", "Chase", "Windup", "Swing", "Recover", "Hit", "Death" }) if (info.IsName(s)) return s;
            return "?";
        }

        IEnumerator UntilBaby(BabyDollController b, BabyDollState state, float max, string what)
        {
            float t = 0f;
            while (b != null && b.Brain.State != state)
            {
                t += Dt;
                if (t > max) Assert.Fail($"timed out waiting for {what} (baby {b.Brain.State} {b.Brain.LastReason}, center {b.LastSense.centerDistance:F2}, pos {b.transform.position:F2}, ledge blocked {b.LedgeBlocked})");
                yield return null;
            }
        }

        // ---------------------------------------------------------------- 양방향 전투

        [UnityTest]
        public IEnumerator FrontalAttack_OneSwingHits15_KnockbackThenTargetLeftRecover_AnimatorPlaysIntendedClipTimes()
        {
            PlaceAlice(Vector3.zero, 0f);
            var baby = Baby(new Vector3(0f, 0f, 1.4f), 180f);
            var t = baby.Tuning;
            yield return UntilBaby(baby, BabyDollState.Windup, 1f, "windup");
            Vector3 aliceBefore = player.transform.position;
            float worstLag = 0f;
            int hitSwing = -1;
            float hitLocal = -1f;
            int frames = 0;
            var trace = new System.Text.StringBuilder();
            while (baby.Brain.State == BabyDollState.Windup || baby.Brain.State == BabyDollState.Swing)
            {
                yield return null;
                frames++;
                Assert.That(frames, Is.LessThan(120), "attack ends");
                var br = baby.Brain;
                if (health.AppliedCount > 0 && hitSwing < 0) { hitSwing = br.SwingIndex; hitLocal = br.StateTime; }
                if (health.AppliedCount > 0) trace.Append($" {player.transform.position.z:F2}");
                string st = BabyAnimatorState(baby, out float clipTime);
                // 실제 Animator 재생 시각 = (회차 × 0.35 + 상태 시간) × 배속 (블렌딩 직후 1프레임은 제외)
                if (float.IsNaN(clipTime)) continue;
                if (br.State == BabyDollState.Swing && st == "Swing" && (br.SwingIndex > 0 || br.StateTime > 2 * Dt))
                {
                    float expect = (br.SwingIndex * t.swingDuration + br.StateTime) * t.SwingSpeed;
                    worstLag = Mathf.Max(worstLag, Mathf.Abs(clipTime - expect));
                }
                if (br.State == BabyDollState.Windup && st == "Windup" && br.StateTime > 2 * Dt)
                    worstLag = Mathf.Max(worstLag, Mathf.Abs(Mathf.Min(clipTime, t.windupClip.clipEnd) - Mathf.Min(br.StateTime * t.WindupSpeed, t.windupClip.clipEnd)));
            }
            Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Recover), "attack ended in recover");
            yield return Until(() => !pc.IsForcedMotionActive, 0.5f, "knockback motion end");
            Measure($"baby frontal: hit on swing {hitSwing + 1} at local {hitLocal:F3}s, Alice HP {health.Current}, knockback {PlanarDistance(player.transform.position, aliceBefore):F2}m, end {baby.Brain.State}/{baby.Brain.LastReason}, worst animator clip-time error {worstLag:F3}s, Alice z after hit:{trace}");
            Assert.That(health.Current, Is.EqualTo(85), "exactly one 15 damage (1s hit i-frames + 1m knockback)");
            Assert.That(health.AppliedCount, Is.EqualTo(1));
            Assert.That(hitSwing, Is.EqualTo(0), "the first swing lands");
            var w = t.HitWindow(0);
            Assert.That(hitLocal, Is.InRange(w.x - Dt, w.y + Dt), "damage inside the contact window");
            Assert.That(PlanarDistance(player.transform.position, aliceBefore), Is.InRange(0.8f, 1.2f), "1m knockback away from the baby");
            Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Recover));
            Assert.That(baby.Brain.LastReason, Is.EqualTo("target left"), "remaining swings cancelled after the knockback");
            Assert.That(worstLag, Is.LessThanOrEqualTo(1.5f * Dt), "animator plays the intended clip time (no Step 9 offset bug)");
            Assert.That(BabyAnimatorState(baby, out _), Is.EqualTo("Recover"));
        }

        [UnityTest]
        public IEnumerator Dodge_IFramesOrDistanceAvoidSwing_ThenRecover()
        {
            PlaceAlice(Vector3.zero, 0f);
            var baby = Baby(new Vector3(0f, 0f, 1.4f), 180f);
            var w = baby.Tuning.HitWindow(0);
            yield return UntilBaby(baby, BabyDollState.Swing, 1.5f, "swing");
            while (baby.Brain.StateTime < w.x - 0.12f) yield return null;
            yield return Tap(Key.R); // 무입력 후방 회피: 무적 0.05~0.30s가 타격 창을 덮는다
            yield return UntilBaby(baby, BabyDollState.Recover, 2f, "recover after dodge");
            Measure($"baby dodge: Alice HP {health.Current}, last swing result {baby.Brain.LastHitResult}, recover reason {baby.Brain.LastReason}, dodged {combat.LastEndedAction}");
            Assert.That(health.Current, Is.EqualTo(100), "dodge avoided the swing");
            Assert.That(baby.Brain.LastReason, Is.EqualTo("target left"), "escape cancels the remaining swings");
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AliceCombo_10_10_20_KillsBaby_StaggerCancelsItsAttack_DeathDisablesCollisionThenFadesAndRemoves()
        {
            PlaceAlice(Vector3.zero, 0f);
            var baby = Baby(new Vector3(0f, 0f, 1.25f), 180f);
            var original = baby.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
            int staggers = 0;
            baby.Health.Damaged += (i, r) => { if (r == DamageResult.Applied) staggers++; };
            // 연타(6프레임마다 클릭): 1타 → 2타 → 3타
            for (int f = 0; f < 210 && !baby.Brain.IsDead; f++)
            {
                if (f % 6 == 0) MouseDown(); else if (f % 6 == 3) MouseUp();
                yield return null;
            }
            MouseUp();
            Assert.That(baby.Brain.IsDead, "baby dead within 3.5 s of mashing");
            Measure($"baby combo: hp {baby.Health.Current}, staggers {staggers}, baby swings {baby.Brain.SwingsStarted}, Alice HP {health.Current}");
            Assert.That(baby.Health.Current, Is.EqualTo(0));
            Assert.That(staggers, Is.EqualTo(2), "10 and 10 staggered, 20 killed (HP 40)");
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(0), "staggers kept cancelling the windup");
            Assert.That(health.Current, Is.EqualTo(100));
            Assert.That(baby.GetComponent<CharacterController>().enabled, Is.False, "collision off immediately");
            Assert.That(baby.GetComponentsInChildren<Collider>().Any(c => c.enabled), Is.False);
            Assert.That(baby.Health.TryApplyDamage(new DamageInfo(10, player, Vector3.zero, AttackIds.Next())), Is.EqualTo(DamageResult.IgnoredDead));
            var go = baby.gameObject;
            yield return null;
            Assert.That(BabyAnimatorState(baby, out _), Is.EqualTo("Death"));
            yield return WaitSeconds(baby.Tuning.deathDuration + baby.Tuning.fadeDuration * 0.5f);
            var fade = go.GetComponent<EnemyDeathFade>();
            Assert.That(fade.Opacity, Is.InRange(0.2f, 0.8f), "fading");
            Assert.That(go.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial, Is.Not.EqualTo(original), "per-enemy fade copy");
            Assert.That(original.GetFloat("_Surface"), Is.EqualTo(0f), "shared material untouched");
            yield return WaitSeconds(baby.Tuning.fadeDuration * 0.5f + 0.2f);
            Assert.That(go == null, "removed after the fade");
            Assert.That(health.Current, Is.EqualTo(100));
        }

        // ---------------------------------------------------------------- 가림·지형·충돌

        [UnityTest]
        public IEnumerator WallBetween_NoAttackStart_NoDamage()
        {
            PlaceAlice(Vector3.zero, 0f);
            Wall(new Vector3(0f, 1.25f, 0.5f), new Vector3(3f, 2.5f, 0.1f));
            var baby = Baby(new Vector3(0f, 0f, 1.0f), 180f);
            yield return WaitSeconds(2f);
            Measure($"baby wall: state {baby.Brain.State}, center {baby.LastSense.centerDistance:F2}, los {baby.LastSense.lineOfSight}, baby z {baby.transform.position.z:F2}");
            Assert.That(baby.LastSense.centerDistance, Is.LessThan(1.5f), "inside attack start distance");
            Assert.That(baby.LastSense.lineOfSight, Is.False);
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(0));
            Assert.That(baby.Brain.State, Is.Not.EqualTo(BabyDollState.Windup));
            Assert.That(health.Current, Is.EqualTo(100));
            Assert.That(baby.transform.position.z, Is.GreaterThan(0.55f + 0.15f), "does not pass through the wall");
        }

        [UnityTest]
        public IEnumerator LedgeEdge_BabyStopsAtEdge_DoesNotFall_NoAttackFromAbove()
        {
            PlaceAlice(new Vector3(0f, 0f, 2.5f), 0f);
            Wall(new Vector3(0f, 0.6f, 6f), new Vector3(4f, 1.2f, 4f));
            var baby = Baby(new Vector3(0f, 1.2f, 7f), 180f);
            yield return WaitSeconds(3f);
            Measure($"baby ledge: state {baby.Brain.State}, pos {baby.transform.position:F2}, ledge blocked {baby.LedgeBlocked}, recoveries {baby.FallRecoveries}");
            Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Chase), "detected and chasing");
            Assert.That(baby.transform.position.y, Is.GreaterThan(1.1f), "still on top of the 1.2m ledge");
            Assert.That(baby.transform.position.z, Is.InRange(4f, 4.9f), "walked to the edge and stopped");
            Assert.That(baby.LedgeBlocked);
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(0), "Alice 1.2m below is outside the attack height band");
            Assert.That(health.Current, Is.EqualTo(100));
        }

        [UnityTest]
        public IEnumerator Stairs_BabyClimbsToReachAlice()
        {
            // 계단(단 높이 0.18m·폭 0.28m) 6단 위 1.08m 단. 각 단은 0.5m 두께 덩어리라 높은 단은 바닥까지 내려가지 않는다(바닥에 맞아 통과하는 우연 배제).
            for (int i = 0; i < 6; i++) Wall(new Vector3(0f, 0.18f * (i + 1) - 0.25f, 4.14f + i * 0.28f), new Vector3(2f, 0.5f, 0.28f));
            Wall(new Vector3(0f, 0.54f, 7.28f), new Vector3(2f, 1.08f, 3.2f)); // 마지막 단 끝 z 5.68에 붙음
            PlaceAlice(new Vector3(0f, 1.08f, 7.9f), 180f);
            var baby = Baby(new Vector3(0f, 0f, 2.2f), 0f);
            yield return UntilBaby(baby, BabyDollState.Windup, 4f, "windup after climbing the stairs");
            Measure($"baby stairs: reached y {baby.transform.position.y:F2} z {baby.transform.position.z:F2}");
            Assert.That(baby.transform.position.y, Is.GreaterThan(0.7f), "climbed 0.18m floating steps");
            Assert.That(baby.FallRecoveries, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Slope30_BabyWalksUpToReachAlice()
        {
            // 30° 경사로: 윗면이 (z 3, y 0)에서 (z 6.46, y 2.0)까지, 그 뒤 같은 높이 단
            var ramp = Wall(new Vector3(0f, 1f - 0.0866f, 4.732f + 0.05f), new Vector3(2f, 0.2f, 4f));
            ramp.transform.rotation = Quaternion.Euler(-30f, 0f, 0f);
            Wall(new Vector3(0f, 1f, 7.73f), new Vector3(2f, 2f, 2.54f));
            Physics.SyncTransforms();
            PlaceAlice(new Vector3(0f, 2.0f, 7.9f), 180f);
            var baby = Baby(new Vector3(0f, 0f, 3.0f), 0f);
            yield return UntilBaby(baby, BabyDollState.Windup, 4f, "windup after walking up the slope");
            Measure($"baby slope: reached y {baby.transform.position.y:F2} z {baby.transform.position.z:F2}, ledge blocked {baby.LedgeBlocked}");
            Assert.That(baby.transform.position.y, Is.GreaterThan(1.5f), "walked up the 30° slope");
            Assert.That(baby.FallRecoveries, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator AliceLandingOnBabyHead_BabyStepsOutAndAliceDrops([Values(0f, 0.2f)] float offset)
        {
            var baby = Baby(new Vector3(0f, 0f, 3f), 180f);
            var owner = new GameObject("BabyDollTests_SuspendOwner"); // 테스트가 중단돼도 파괴된 소유자는 정리된다
            extras.Add(owner);
            EnemyActivity.Suspend(owner);
            try
            {
                yield return Frames(3);
                PlaceAlice(new Vector3(offset, 1.6f, 3f), 0f);
                yield return WaitSeconds(1.5f);
                Measure($"Alice on baby head (offset {offset}): Alice y {player.transform.position.y:F2}, offset {PlanarDistance(player.transform.position, baby.transform.position):F2}m, grounded {pc.IsGrounded}");
                Assert.That(player.transform.position.y, Is.LessThan(0.05f), "Alice does not stay standing on the baby's head");
                Assert.That(pc.IsGrounded);
                Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Idle), "suspended baby only stepped aside, no AI");
            }
            finally { EnemyActivity.Resume(owner); }
        }

        // ---------------------------------------------------------------- 활동 조건 (D6)

        [UnityTest]
        public IEnumerator Activity_InputBlockKeepsAttacking_PolicyOffAndPlayerDeathStop()
        {
            var stub = new RestartStub();
            combat.DeathRestartHandler = stub;
            PlaceAlice(Vector3.zero, 0f);
            var inventoryOwner = new object();
            gate.Block(inventoryOwner); // 인벤토리처럼 입력만 막는다
            var baby = Baby(new Vector3(0f, 0f, 1.4f), 180f);
            yield return UntilBaby(baby, BabyDollState.Recover, 2.5f, "attack under input block");
            Assert.That(health.Current, Is.EqualTo(85), "input block is not enemy suspension (no free rest)");
            gate.Unblock(inventoryOwner);

            health.ResetFull();
            policy.AllowCombat = false;
            yield return WaitSeconds(1.2f);
            Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Idle), "combat not allowed → stops");
            Assert.That(baby.LastSense.active, Is.False);
            int swings = baby.Brain.SwingsStarted;
            yield return WaitSeconds(1f);
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(swings));

            policy.AllowCombat = true;
            yield return UntilBaby(baby, BabyDollState.Windup, 2f, "resume");
            health.Kill();
            yield return Frames(2);
            Assert.That(baby.Brain.State, Is.EqualTo(BabyDollState.Idle), "dead player → baby stops, attack cancelled");
            swings = baby.Brain.SwingsStarted;
            yield return WaitSeconds(1f);
            Assert.That(baby.Brain.SwingsStarted, Is.EqualTo(swings));
            Assert.That(health.Current, Is.EqualTo(0));
        }
    }
}
