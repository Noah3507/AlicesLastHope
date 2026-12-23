using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 16 적 넉백·타격 흔들림·비교 도구를 실제 Player·카메라 리그·적 프리팹으로 확인한다. 60fps 고정 프레임.
    /// 넉백만 볼 때는 앨리스를 멀리 두어 추적 이동이 섞이지 않게 한다.
    /// </summary>
    public sealed class HitFeelTests : CombatFixture
    {
        T Enemy<T>(string prefab, Vector3 feet, float yaw, bool target = true) where T : EncounterEnemy
        {
#if UNITY_EDITOR
            var go = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Prefabs/Enemies/{prefab}.prefab"), feet, Quaternion.Euler(0f, yaw, 0f));
            extras.Add(go);
            var e = go.GetComponent<T>();
            if (target) e.SetTarget(health);
            Physics.SyncTransforms();
            return e;
#else
            return null;
#endif
        }

        BabyDollController Baby(Vector3 feet, float yaw = 180f) => Enemy<BabyDollController>("BabyDoll", feet, yaw);
        TumblerController Tumbler(Vector3 feet, float yaw = 180f) => Enemy<TumblerController>("Tumbler", feet, yaw);

        void PlaceAlice(Vector3 feet, float yaw = 0f)
        {
            pc.Teleport(feet, yaw);
            Physics.SyncTransforms();
        }

        /// <summary>앨리스 공격과 같은 넉백 정보로 때린다(from = 공격자 발 위치).</summary>
        DamageResult Strike(EncounterEnemy e, int step, Vector3 from, int damage = 1)
        {
            var a = combat.Tuning.Attack(step);
            return e.Health.TryApplyDamage(new DamageInfo(damage, player, from, AttackIds.Next(), a.knockbackDistance, combat.Tuning.enemyKnockbackDuration));
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        // ---------------------------------------------------------------- 넉백

        [UnityTest]
        public IEnumerator Knockback_PushesAwayFromTheAttacker_ByTheTunedDistance_WithinTheStun([Values] bool tumbler, [Values(0, 1, 2)] int step, [Values(0f, 90f)] float side)
        {
            PlaceAlice(new Vector3(0f, 0f, -30f));
            EncounterEnemy e = tumbler ? Tumbler(Vector3.zero) : Baby(Vector3.zero);
            yield return Frames(3);
            float scale = tumbler ? ((TumblerController)e).Tuning.knockbackScale : ((BabyDollController)e).Tuning.knockbackScale;
            float expected = combat.Tuning.Attack(step).knockbackDistance * scale;
            Vector3 dir = Quaternion.Euler(0f, side, 0f) * Vector3.forward, start = e.transform.position;
            Assert.That(Strike(e, step, start - dir * 1.2f), Is.EqualTo(DamageResult.Applied));
            float time = 0f;
            bool Pushed() => tumbler ? ((TumblerController)e).IsKnockedBack : ((BabyDollController)e).IsKnockedBack;
            Assert.That(Pushed(), Is.True);
            while (Pushed()) { yield return null; time += Dt; Assert.That(time, Is.LessThan(1f)); }
            Vector3 moved = Flat(e.transform.position - start);
            Measure($"{e.name} hit {step + 1}: pushed {moved.magnitude:F3} m (expected {expected:F3}) in {time:F3} s");
            Assert.That(moved.magnitude, Is.EqualTo(expected).Within(0.02f));
            Assert.That(Vector3.Angle(moved, dir), Is.LessThan(2f), "straight away from the attacker, not along the enemy's facing");
            Assert.That(time, Is.LessThanOrEqualTo(combat.Tuning.enemyKnockbackDuration + 1.5f * Dt));
            bool stunned = tumbler ? ((TumblerController)e).Brain.State == TumblerState.Hit : ((BabyDollController)e).Brain.State == BabyDollState.Hit;
            Assert.That(stunned, Is.True, "still staggered when the push ends");
            Vector3 rest = e.transform.position;
            yield return Frames(3);
            Assert.That(PlanarDistance(e.transform.position, rest), Is.LessThan(0.01f), "no leftover movement during the stagger");
        }

        [UnityTest]
        public IEnumerator Knockback_ReHitReplaces_WallStops_LedgeStops([Values] bool tumbler)
        {
            PlaceAlice(new Vector3(0f, 0f, -30f));
            bool Pushed(EncounterEnemy x) => x is TumblerController t ? t.IsKnockedBack : ((BabyDollController)x).IsKnockedBack;
            EncounterEnemy Make(Vector3 p) => tumbler ? Tumbler(p) : (EncounterEnemy)Baby(p);
            float scale = tumbler ? 0.7f : 1f, radius;

            // 다시 맞으면 남은 거리를 버리고 새 방향으로 새 거리만
            var e = Make(Vector3.zero);
            yield return Frames(3);
            Vector3 start = e.transform.position;
            Strike(e, 2, start + Vector3.back);
            yield return Frames(3);
            Vector3 mid = e.transform.position;
            Strike(e, 0, mid + Vector3.left);
            while (Pushed(e)) yield return null;
            Vector3 second = Flat(e.transform.position - mid);
            Assert.That(second.magnitude, Is.EqualTo(0.25f * scale).Within(0.02f), "the new hit alone, nothing carried over");
            Assert.That(Vector3.Angle(second, Vector3.right), Is.LessThan(3f));

            // 벽
            var w = Make(new Vector3(10f, 0f, 0f));
            yield return Frames(2);
            radius = w.GetComponent<CharacterController>().radius;
            Wall(new Vector3(10f, 1f, radius + 0.2f + 0.1f), new Vector3(4f, 2f, 0.2f)); // 앞면까지 0.2m
            Strike(w, 2, w.transform.position + Vector3.back);
            while (Pushed(w)) yield return null;
            Assert.That(w.transform.position.z, Is.LessThanOrEqualTo(0.2f + 0.01f), "the wall stops the push");

            // 턱
            Wall(new Vector3(20f, 0.75f, 0f), new Vector3(3f, 1.5f, 3f));
            var l = Make(new Vector3(20f, 1.5f, 1.2f));
            yield return Frames(3);
            Strike(l, 2, l.transform.position + Vector3.back);
            yield return WaitSeconds(0.5f);
            Measure($"{l.name} ledge: z {l.transform.position.z:F2} (edge 1.5), y {l.transform.position.y:F2}");
            Assert.That(l.transform.position.y, Is.GreaterThan(1.4f), "not pushed off the ledge");
        }

        [UnityTest]
        public IEnumerator Knockback_CancelsTheAttack_ClearedByDeathAndDisable_DeathCountsOnce([Values] bool tumbler)
        {
            PlaceAlice(Vector3.zero);
            EncounterEnemy e = tumbler ? Tumbler(new Vector3(0f, 0f, 3f)) : Baby(new Vector3(0f, 0f, 1.4f));
            bool Windup() => tumbler ? ((TumblerController)e).Brain.State == TumblerState.Windup : ((BabyDollController)e).Brain.State == BabyDollState.Windup;
            bool Pushed() => tumbler ? ((TumblerController)e).IsKnockedBack : ((BabyDollController)e).IsKnockedBack;
            yield return Until(Windup, 2f, "windup");
            int deaths = 0;
            e.Health.Damaged += (_, r) => { if (r == DamageResult.Killed) deaths++; };
            Strike(e, 2, player.transform.position);
            Assert.That(Windup(), Is.False, "the windup is cancelled");
            Assert.That(Pushed(), Is.True);
            yield return Frames(4);
            Assert.That(health.Current, Is.EqualTo(100), "a cancelled attack never lands during the push");

            e.gameObject.SetActive(false);
            e.gameObject.SetActive(true);
            Vector3 at = e.transform.position;
            yield return null;
            Assert.That(Pushed(), Is.False, "disabling clears the push");
            Assert.That(PlanarDistance(at, e.transform.position), Is.LessThan(0.08f));

            Strike(e, 2, player.transform.position);
            Assert.That(Strike(e, 2, player.transform.position, 100), Is.EqualTo(DamageResult.Killed));
            Assert.That(Pushed(), Is.False, "a killing hit does not push");
            Assert.That(Strike(e, 2, player.transform.position, 100), Is.EqualTo(DamageResult.IgnoredDead));
            at = e.transform.position;
            yield return Frames(12);
            Assert.That(PlanarDistance(at, e.transform.position), Is.LessThan(1e-3f), "the body stays where it fell");
            Assert.That(deaths, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FullCombo_KeepsTheEnemyInRangeUntilTheThirdHit([Values(0.7f, 1.25f, 1.6f)] float distance, [Values] bool tumbler)
        {
            PlaceAlice(Vector3.zero);
            EncounterEnemy e = tumbler ? Tumbler(new Vector3(0f, 0f, distance)) : Baby(new Vector3(0f, 0f, distance));
            var hits = new List<string>();
            e.Health.Damaged += (i, r) => hits.Add($"{i.amount}@{combat.AttackIndex + 1}:{PlanarDistance(player.transform.position, e.transform.position):F2}m");
            yield return Frames(3); // 순간 이동 뒤 접지
            yield return Click();
            yield return Until(() => combat.InComboWindow, 1f, "window 1"); yield return Click();
            yield return Until(() => combat.State == CombatAction.Attack2 && combat.InComboWindow, 1f, "window 2"); yield return Click();
            yield return UntilIdle();
            Measure($"combo from {distance} m on {e.name}: {string.Join(", ", hits)}, hp {e.Health.Current}, Alice {health.Current}");
            Assert.That(hits.Count, Is.EqualTo(3), "all three swings land");
            Assert.That(e.Health.IsAlive, Is.False, "10 + 10 + 20");
            Assert.That(health.Current, Is.EqualTo(100), "the staggers leave no room for a counter-attack");
        }

        // ---------------------------------------------------------------- 카메라 흔들림

        CameraHitShake Shake => cam.GetComponent<CameraHitShake>();

        [UnityTest]
        public IEnumerator Shake_OncePerSwing_PositionOnly_ReturnsExactly_NoneOnMiss()
        {
            Assert.That(Shake, Is.Not.Null, "the camera rig prefab has the hit shake");
            yield return Click();
            yield return UntilIdle();
            Assert.That(Shake.ShakeCount, Is.Zero, "a miss never shakes");
            yield return WaitSeconds(0.3f);

            Dummy("A", new Vector3(-0.45f, 0f, 1.8f), 0.3f);
            Dummy("B", new Vector3(0.45f, 0f, 1.8f), 0.3f, 1.6f, 40, true);
            yield return Click();
            float peak = 0f, turned = 0f;
            Quaternion before = unityCamera.transform.rotation;
            yield return Until(() => Shake.ShakeCount > 0, 1f, "shake");
            float at = Time.time, last = at;
            while (combat.State != CombatAction.None)
            {
                Vector3 pivot = cam.Target.transform.position + Vector3.up * cam.Tuning.pivotHeight;
                Vector3 baseline = pivot - unityCamera.transform.forward * cam.DesiredRadius;
                peak = Mathf.Max(peak, Vector3.Distance(baseline, unityCamera.transform.position));
                turned = Mathf.Max(turned, Quaternion.Angle(before, unityCamera.transform.rotation));
                if (Shake.Offset != Vector2.zero) last = Time.time;
                yield return null;
            }
            var step = combat.Tuning.Attack(0);
            Measure($"attack 1 shake: peak {peak:F4} m (tuned {step.shakeAmplitude}), lasted {last - at:F3} s, camera turned {turned:F4} deg");
            Assert.That(Shake.ShakeCount, Is.EqualTo(1), "two enemies (one with three colliders), one shake");
            Assert.That(peak, Is.InRange(step.shakeAmplitude * 0.9f, step.shakeAmplitude * 1.2f), "the tuned size is really shown (plus a few mm of Alice's advance in this measurement)");
            Assert.That(last - at, Is.LessThanOrEqualTo(step.shakeDuration + Dt));
            Assert.That(turned, Is.LessThan(0.01f), "position only");
            Assert.That(Shake.Offset, Is.EqualTo(Vector2.zero), "exactly zero afterwards");
        }

        [UnityTest]
        public IEnumerator Shake_ClearedByTeleportGateAndDeath_ZeroAmplitudeTurnsItOff_NeverEntersWalls()
        {
            var dummy = Dummy("Target", new Vector3(0f, 0f, 1.7f), 0.4f, 1.6f, 1000);
            IEnumerator HitOnce()
            {
                int n = Shake.ShakeCount;
                PlaceAlice(Vector3.zero);
                yield return Frames(3);
                yield return Click();
                yield return Until(() => Shake.ShakeCount > n, 1f, "shake");
            }
            yield return HitOnce();
            Assert.That(Shake.Offset, Is.Not.EqualTo(Vector2.zero));
            pc.Teleport(new Vector3(0f, 0f, -0.1f), 0f);
            Assert.That(Shake.Offset, Is.EqualTo(Vector2.zero), "teleport");
            yield return UntilIdle();

            yield return HitOnce();
            var owner = new object();
            gate.Block(owner);
            yield return null;
            Assert.That(Shake.Offset, Is.EqualTo(Vector2.zero), "cutscene, dialogue, inventory");
            gate.Unblock(owner);
            yield return UntilIdle();

            // 0이면 꺼짐
            var original = combat.Tuning;
            var off = Object.Instantiate(original);
            extras.Add(off);
            for (int i = 0; i < 3; i++) off.attacks[i].shakeAmplitude = 0f;
            combat.SetTuning(off);
            int count = Shake.ShakeCount, hp = dummy.Current;
            PlaceAlice(Vector3.zero);
            yield return Frames(3);
            yield return Click();
            yield return UntilIdle();
            Assert.That(dummy.Current, Is.LessThan(hp));
            Assert.That(Shake.ShakeCount, Is.EqualTo(count), "amplitude 0 disables the shake");
            combat.SetTuning(original);

            // 카메라 바로 뒤·옆·아래가 벽이어도 카메라가 벽 안으로 들어가지 않는다
            Wall(new Vector3(0f, 1.5f, -2f), new Vector3(8f, 6f, 0.4f));
            yield return WaitSeconds(0.5f);
            yield return HitOnce();
            while (Shake.Offset != Vector2.zero)
            {
                Assert.That(unityCamera.transform.position.z, Is.GreaterThan(-1.8f), "camera stays in front of the wall");
                yield return null;
            }
            yield return UntilIdle();

            yield return HitOnce();
            health.Kill();
            yield return null;
            Assert.That(Shake.Offset, Is.EqualTo(Vector2.zero), "death");
        }

        // ---------------------------------------------------------------- 타격 효과

        HitImpactFeedback Impact => player.GetComponent<HitImpactFeedback>();

        [UnityTest]
        public IEnumerator Impact_RealEnemy_EffectShakeStaggerAndPush_StartWithTheDamage([Values] bool tumbler)
        {
            PlaceAlice(Vector3.zero);
            EncounterEnemy e = tumbler ? Tumbler(new Vector3(0f, 0f, 1.25f)) : Baby(new Vector3(0f, 0f, 1.25f));
            e.Health.Configure(400); // 3타의 밀림까지 보도록 죽지 않게 한다
            bool Stunned() => tumbler ? ((TumblerController)e).Brain.State == TumblerState.Hit : ((BabyDollController)e).Brain.State == BabyDollState.Hit;
            bool Pushed() => tumbler ? ((TumblerController)e).IsKnockedBack : ((BabyDollController)e).IsKnockedBack;
            var body = e.GetComponent<CharacterController>();
            yield return Frames(3);
            var report = new List<string>();
            int hits = 0, hitFrame = -1, damageFrame = -1;
            Vector3 before = default;
            e.Health.Damaged += (_, _) => { damageFrame = Time.frameCount; before = e.transform.position; };
            combat.HitApplied += (_, _, index) =>
            {
                hits++;
                hitFrame = Time.frameCount;
                Assert.That(damageFrame, Is.EqualTo(hitFrame), "effect and damage share the frame");
                Assert.That((Impact.PlayedCount, Shake.ShakeCount), Is.EqualTo((hits, hits)), "one effect and one shake per hit");
                Assert.That(Impact.LastEffect.name, Does.StartWith(index == 2 ? "FX_HitHeavy" : "FX_HitLight"));
                Assert.That(Impact.LastEffect.isPlaying, Is.True);
                Assert.That(Stunned() && Pushed(), Is.True, "stagger and push begin in the same call");
                float surface = PlanarDistance(Impact.LastPosition, e.transform.position) - body.radius;
                float side = player.transform.InverseTransformPoint(Impact.LastPosition).x;
                Assert.That(Mathf.Sign(side), Is.EqualTo(index == 1 ? -1f : 1f), "on the side the teaspoon passes, not hidden behind Alice");
                report.Add($"hit {index + 1}: effect {surface:F2} m in front of the surface, height {Impact.LastPosition.y - e.transform.position.y:F2} m");
                Assert.That(surface, Is.InRange(-0.15f, 0.2f), "on the side that was hit");
                Assert.That(Impact.LastPosition.y - e.transform.position.y, Is.InRange(0.1f, body.height), "on the body");
            };
            yield return Click();
            for (int i = 0; i < 3; i++)
            {
                int want = i + 1;
                yield return Until(() => hits == want, 2f, "hit " + want);
                // 코루틴은 맞은 프레임의 Update 뒤에 이어지므로 밀림과 피격 표시가 이미 시작됐어야 한다
                Assert.That(Time.frameCount, Is.EqualTo(hitFrame));
                report.Add($"moved {PlanarDistance(before, e.transform.position) * 100f:F1} cm in the hit frame");
                Assert.That(PlanarDistance(before, e.transform.position), Is.GreaterThan(0.01f), "the push shows in the hit frame");
                if (!tumbler) Assert.That(e.GetComponent<BabyDollAnimatorDriver>().ShownState, Is.EqualTo("Hit"), "the hit animation starts in the hit frame");
                if (i == 2) break;
                yield return Until(() => combat.InComboWindow, 1f, "window"); yield return Click();
            }
            yield return UntilIdle();
            Measure($"{e.name}: {string.Join(", ", report)}");
            Assert.That(hits, Is.EqualTo(3));
            yield return WaitSeconds(0.6f);
            Assert.That(Impact.LastEffect.IsAlive(true), Is.False, "the effect ends by itself");
            Assert.That(Shake.Offset, Is.EqualTo(Vector2.zero));
        }

        [UnityTest]
        public IEnumerator Impact_NothingOnMissOrIneffectiveHit_OnePerEnemy_CappedForGroups()
        {
            yield return Click();
            yield return UntilIdle();
            Assert.That((Impact.PlayedCount, Shake.ShakeCount), Is.EqualTo((0, 0)), "miss");

            var shielded = Dummy("Shielded", new Vector3(0f, 0f, 1.6f), 0.3f);
            shielded.Configure(40, 100f);
            shielded.TryApplyDamage(new DamageInfo(1, player, Vector3.zero, AttackIds.Next()));
            yield return Click();
            yield return UntilIdle();
            Assert.That(shielded.LastResult, Is.EqualTo(DamageResult.IgnoredInvulnerable), "the swing reached it");
            Assert.That((Impact.PlayedCount, Shake.ShakeCount), Is.EqualTo((0, 0)), "ineffective hit");
            Object.Destroy(shielded.gameObject);
            yield return WaitSeconds(0.3f);

            PlaceAlice(Vector3.zero);
            yield return Frames(3);
            var many = Dummy("Many colliders", new Vector3(0f, 0f, 1.6f), 0.3f, 1.6f, 40, true);
            yield return Click();
            yield return UntilIdle();
            Assert.That((many.AppliedCount, Impact.PlayedCount), Is.EqualTo((1, 1)), "three colliders, one effect");

            PlaceAlice(Vector3.zero);
            yield return Frames(3);
            var group = new List<EnemyHealth> { many };
            foreach (float x in new[] { -0.8f, -0.4f, 0.4f, 0.8f }) group.Add(Dummy("Group " + x, new Vector3(x, 0f, 1.35f), 0.15f));
            yield return Click();
            yield return UntilIdle();
            int hit = group.Count(g => g.AppliedCount > (g == many ? 1 : 0));
            Measure($"group swing: {hit} enemies hit, {Impact.PlayedCount - 1} effects, {Shake.ShakeCount - 1} shake");
            Assert.That(hit, Is.GreaterThan(HitImpactFeedback.MaxPerSwing));
            Assert.That(Impact.PlayedCount - 1, Is.EqualTo(HitImpactFeedback.MaxPerSwing));
            Assert.That(Shake.ShakeCount - 1, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- 섞인 전투의 압박

        /// <summary>
        /// 아무 방어도 하지 않고 서 있을 때 첫 피해까지의 시간과, 예고를 보고 0.35초 뒤 뒤로 피하는 단순한 대응이 통하는지 본다.
        /// 사람의 실제 체감은 사용자 검수에서 판단하고, 여기서는 대응할 시간이 있는지만 확인한다.
        /// </summary>
        [UnityTest]
        public IEnumerator MixedFight_WindupsGiveTimeToReact([Values("baby", "two babies", "baby and tumbler")] string group, [Values("0.95 s", "source rate")] string getUp)
        {
            bool sourceRate = getUp == "source rate";
            if (sourceRate)
            {
                var t = Object.Instantiate(combat.Tuning);
                extras.Add(t);
                t.dodgeGetUpRate = 1f;
                combat.SetTuning(t);
            }
            PlaceAlice(Vector3.zero);
            var babies = new List<BabyDollController> { Baby(new Vector3(-0.8f, 0f, 3.2f)) };
            if (group == "two babies") babies.Add(Baby(new Vector3(0.9f, 0f, 3.6f)));
            TumblerController tumbler = group == "baby and tumbler" ? Tumbler(new Vector3(0.5f, 0f, 6f)) : null;
            float noticedAt = -1f, threatAt = -1f;
            int dodges = 0;
            float end = Time.time + 12f;
            health.ResetFull();
            while (Time.time < end && health.IsAlive)
            {
                bool threat = babies.Any(b => b.Brain.State == BabyDollState.Windup) || tumbler != null && tumbler.Brain.State == TumblerState.Windup;
                if (threat && threatAt < 0f) threatAt = Time.time;
                if (!threat) threatAt = -1f;
                if (noticedAt < 0f && threat) noticedAt = Time.time;
                if (threatAt > 0f && Time.time - threatAt >= 0.35f && combat.State == CombatAction.None && combat.DodgeCooldownRemaining <= 0f)
                {
                    dodges++;
                    threatAt = -1f;
                    yield return Tap(Key.R);
                    continue;
                }
                yield return null;
            }
            Measure($"mixed fight '{group}', get-up {getUp}: 12 s of only back-dodging 0.35 s after a windup shows: Alice HP {health.Current}, hits {health.AppliedCount}, dodges {dodges}, swings {babies.Sum(b => b.Brain.SwingsStarted)}, breaths {(tumbler != null ? tumbler.Brain.BreathsStarted : 0)}");
            Assert.That(dodges, Is.GreaterThan(1));
            Assert.That(health.Current, Is.GreaterThanOrEqualTo(70), "a late, simple reaction avoids most attacks");
        }

        // ---------------------------------------------------------------- 비교 도구

        [UnityTest]
        public IEnumerator DevCompare_SwitchesMovementAndAnimatorTogether_OnlyWhenIdle_AssetsUntouched()
        {
            var tool = player.GetComponentInChildren<DevLocomotionCompare>();
            Assert.That(tool, Is.Not.Null);
            var tuning = pc.Tuning;
            var fight = combat.Tuning;
            var controller = bridge.Animator.runtimeAnimatorController;
            var baby = Baby(new Vector3(0f, 0f, 15f));
            var babyTuning = baby.Tuning;
            yield return Frames(2);

            yield return Click();
            Assert.That(tool.Toggle() || tool.CycleCombat(), Is.False, "refused while attacking");
            Assert.That(pc.Tuning, Is.SameAs(tuning));
            yield return UntilIdle();

            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Backslash);
            Assert.That(tool.UsingVariantB, Is.True);
            Assert.That(pc.Tuning.walkSpeed, Is.EqualTo(3.5f));
            Assert.That(bridge.Animator.runtimeAnimatorController, Is.Not.SameAs(controller));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Backslash);
            Assert.That(pc.Tuning, Is.SameAs(tuning));
            Assert.That(bridge.Animator.runtimeAnimatorController, Is.SameAs(controller));

            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Digit9);
            Assert.That(fight.dodgeCancel, Is.EqualTo(DodgeCancelPolicy.Never), "game default");
            Assert.That(combat.Tuning.dodgeCancel, Is.EqualTo(DodgeCancelPolicy.BeforeHit));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Digit9);
            Assert.That(combat.Tuning.Attack(0).duration, Is.EqualTo(0.46f).Within(1e-4f));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Digit9);
            Assert.That(combat.Tuning, Is.SameAs(fight));

            // 기상 시간과 타격감 후보는 서로 섞이고, 모두 돌리면 원래 에셋으로 온다
            var impact = player.GetComponent<HitImpactFeedback>();
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.GetUpKey);
            Assert.That((combat.Tuning.dodgeLanding, combat.Tuning.dodgeRecovery, combat.Tuning.dodgeGetUpRate, combat.Tuning.dodgeCancel), Is.EqualTo((0.20f, 0.80f, 0f, DodgeCancelPolicy.Never)));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.ImpactKey);
            Assert.That((combat.Tuning.dodgeRecovery, combat.Tuning.Attack(2).shakeAmplitude, impact.EffectsEnabled), Is.EqualTo((0.80f, 0.0225f, true)));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.ImpactKey);
            Assert.That(impact.EffectsEnabled, Is.False);
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.GetUpKey);
            Assert.That((combat.Tuning.dodgeLanding, combat.Tuning.dodgeGetUpRate), Is.EqualTo((0.20f, 1f)));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.GetUpKey);
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.ImpactKey);
            Assert.That(combat.Tuning, Is.SameAs(fight));
            Assert.That(impact.EffectsEnabled, Is.True);
            Assert.That((fight.dodgeRecovery, fight.Attack(2).shakeAmplitude), Is.EqualTo((0.95f, 0.075f)), "asset untouched");

            baby.Health.TryApplyDamage(new DamageInfo(10, player, Vector3.zero, AttackIds.Next()));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.E);
            yield return WaitSeconds(1.2f);
            Assert.That((baby.Tuning.moveSpeed, baby.Health.Current), Is.EqualTo((3f, 30)), "old values, HP kept");
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.E);
            yield return WaitSeconds(1.2f);
            Assert.That(baby.Tuning, Is.SameAs(babyTuning));

            var radii = new List<float>();
            for (int i = 0; i < 3; i++) { yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.CameraKey); radii.Add(cam.DesiredRadius); }
            Assert.That(radii, Is.EqualTo(new[] { 3.5f, 4f, 3.2f }));
            Assert.That(cam.Tuning.distance, Is.EqualTo(3.2f), "asset untouched");
            Assert.That(tool.CameraDistanceText, Does.Contain("목표 3.2 m"));
        }

        [UnityTest]
        public IEnumerator DevCompare_RunCandidates_ChangeOnlyTheRunDisplay()
        {
            var tool = player.GetComponentInChildren<DevLocomotionCompare>();
            var controller = bridge.Animator.runtimeAnimatorController;
            var tuning = pc.Tuning;
            yield return Frames(3);
            for (int i = 1; i < DevLocomotionCompare.RunCandidateNames.Length; i++)
            {
                yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.RunKey);
                Assert.That(tool.RunCandidate, Is.EqualTo(i));
                Assert.That(bridge.Animator.GetFloat(DevLocomotionCompare.RunCandidateParameter), Is.EqualTo((float)i));
                Assert.That(pc.Tuning, Is.SameAs(tuning), "movement values stay");
            }
            Assert.That(tool.Toggle(), Is.True);
            Assert.That(tool.CycleRun(), Is.False, "not while showing the previous movement");
            Assert.That(tool.Toggle(), Is.True);
            Assert.That(bridge.Animator.GetFloat(DevLocomotionCompare.RunCandidateParameter), Is.EqualTo(3f), "candidate kept after the movement comparison");
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.RunKey);
            Assert.That(tool.RunCandidate, Is.Zero);
            Assert.That(bridge.Animator.runtimeAnimatorController, Is.SameAs(controller));
        }

        [UnityTest]
        public IEnumerator DevCompare_WalkCandidates_ChangeSpeedAndDisplayTogether()
        {
            var tool = player.GetComponentInChildren<DevLocomotionCompare>();
            var controller = bridge.Animator.runtimeAnimatorController;
            var tuning = pc.Tuning;
            float walk = tuning.walkSpeed;
            yield return Frames(3);
            for (int i = 1; i < DevLocomotionCompare.WalkCandidates.Length; i++)
            {
                yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.WalkKey);
                Assert.That(tool.WalkCandidate, Is.EqualTo(i));
                Assert.That(pc.Tuning.walkSpeed, Is.EqualTo(DevLocomotionCompare.WalkCandidates[i].speed));
                Assert.That(bridge.Animator.GetFloat(DevLocomotionCompare.WalkCandidateParameter), Is.EqualTo((float)i));
                Assert.That((pc.Tuning.runSpeed, pc.Tuning.runStopDeceleration, pc.Tuning.airStandingMaxSpeed), Is.EqualTo((tuning.runSpeed, tuning.runStopDeceleration, tuning.airStandingMaxSpeed)));
            }
            Assert.That(tool.CycleRun(), Is.True, "run candidates combine with walk candidates");
            Assert.That(tool.Toggle() && tool.Toggle(), Is.True);
            Assert.That(pc.Tuning.walkSpeed, Is.EqualTo(2.4f), "walk candidate kept after the movement comparison");
            Assert.That(bridge.Animator.GetFloat(DevLocomotionCompare.WalkCandidateParameter), Is.EqualTo(5f));
            Assert.That(bridge.Animator.GetFloat(DevLocomotionCompare.RunCandidateParameter), Is.EqualTo(1f));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevLocomotionCompare.WalkKey);
            Assert.That(pc.Tuning, Is.SameAs(tuning));
            while (tool.RunCandidate != 0) Assert.That(tool.CycleRun(), Is.True);
            Assert.That(bridge.Animator.runtimeAnimatorController, Is.SameAs(controller));
            Assert.That(tuning.walkSpeed, Is.EqualTo(walk), "asset untouched");
        }
    }
}
