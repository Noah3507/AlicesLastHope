using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 20 거대 아기 인형: 실제 앨리스·거대 인형 프리팹으로 처치 가능 여부, 연속 공격 중 공격 기회, 예고 중 경직과 휘두르기 유지, 넉백, 사망, 지형을 확인한다.
    /// 수치는 플레이 검수 후보다. 60fps 고정 프레임.
    /// </summary>
    public sealed class GiantBabyDollTests : CombatFixture
    {
        BabyDollController Doll(string prefabName, Vector3 feet, float yaw)
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Game/Prefabs/Enemies/{prefabName}.prefab");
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

        BabyDollController Giant(Vector3 feet, float yaw = 180f) => Doll("GiantBabyDoll", feet, yaw);

        void PlaceAlice(Vector3 feet, float yaw)
        {
            pc.Teleport(feet, yaw);
            Physics.SyncTransforms();
        }

        IEnumerator UntilState(BabyDollController b, BabyDollState state, float max)
        {
            float t = 0f;
            while (b.Brain.State != state)
            {
                t += Dt;
                if (t > max) Assert.Fail($"timed out waiting for {state} (now {b.Brain.State}, {b.Brain.LastReason}, center {b.LastSense.centerDistance:F2}, pos {b.transform.position:F2})");
                yield return null;
            }
        }

        DamageResult Hit(BabyDollController b, int amount) =>
            b.Health.TryApplyDamage(new DamageInfo(amount, player, player.transform.position, AttackIds.Next(), combat.Tuning.Attack(2).knockbackDistance, combat.Tuning.enemyKnockbackDuration));

        // ---------------------------------------------------------------- 처치와 공격 기회

        [UnityTest]
        public IEnumerator ThreeFullCombos_120Hp_KillTheGiant()
        {
            PlaceAlice(Vector3.zero, 0f);
            var giant = Giant(new Vector3(0f, 0f, 1.3f));
            var owner = new GameObject("GiantBabyDollTests_SuspendOwner");
            extras.Add(owner);
            EnemyActivity.Suspend(owner); // 반격 없이 앨리스 연계만 잰다
            try
            {
                var hits = new List<int>();
                float first = -1f, time = 0f;
                giant.Health.Damaged += (i, r) => hits.Add(i.amount);
                for (int f = 0; f < 720 && !giant.Brain.IsDead; f++)
                {
                    if (f % 6 == 0) MouseDown(); else if (f % 6 == 3) MouseUp();
                    yield return null;
                    time += Dt;
                    if (first < 0f && hits.Count > 0) first = time;
                }
                MouseUp();
                Measure($"giant kill without counterattack: {string.Join(",", hits)}; {time:F2}s from the first click, {time - first:F2}s from the first hit");
                Assert.That(giant.Brain.IsDead, "killed by the normal combo");
                Assert.That(hits, Is.EqualTo(new[] { 10, 10, 20, 10, 10, 20, 10, 10, 20 }), "three full combos, every swing lands");
            }
            finally { EnemyActivity.Resume(owner); }
        }

        /// <summary>요청서 4장: 공격 가능한 거리에서 쉬지 않고 연계해도 처치되기 전에 적어도 한 번은 휘두르기를 시작해야 한다.</summary>
        [UnityTest]
        public IEnumerator NonStopMashing_GiantStillStartsASwingBeforeItDies([Values(1.0f, 1.3f, 1.6f)] float distance)
        {
            PlaceAlice(Vector3.zero, 0f);
            var giant = Giant(new Vector3(0f, 0f, distance));
            int attacks = 0, landed = 0, aliceHits = 0;
            float firstSwing = -1f, time = 0f;
            int hpAtFirstSwing = -1;
            var before = BabyDollState.Idle;
            health.Damaged += _ => aliceHits++;
            giant.Health.Damaged += (i, r) => landed++;
            var log = new System.Text.StringBuilder();
            for (int f = 0; f < 1500 && !giant.Brain.IsDead && health.IsAlive; f++)
            {
                if (f % 6 == 0) MouseDown(); else if (f % 6 == 3) MouseUp();
                yield return null;
                time += Dt;
                var s = giant.Brain.State;
                if (s != before) log.Append($" {time:F2}:{s}({giant.Health.Current})");
                if (s == BabyDollState.Swing && before != BabyDollState.Swing)
                {
                    attacks++;
                    if (firstSwing < 0f) { firstSwing = time; hpAtFirstSwing = giant.Health.Current; }
                }
                before = s;
            }
            MouseUp();
            Measure($"giant vs mashing from {distance}m: attacks {attacks}, first at {firstSwing:F2}s with HP {hpAtFirstSwing}, Alice hit {aliceHits}x (HP {health.Current}), giant dead {giant.Brain.IsDead} after {time:F2}s and {landed} hits;{log}");
            Assert.That(attacks, Is.GreaterThanOrEqualTo(1), "at least one swing starts before the giant dies");
            Assert.That(hpAtFirstSwing, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator DodgeAfterTheTell_ThenPunishTheRecovery()
        {
            PlaceAlice(Vector3.zero, 0f);
            var giant = Giant(new Vector3(0f, 0f, 1.6f));
            yield return UntilState(giant, BabyDollState.Swing, 2f);
            yield return Tap(Key.R); // 휘두르기 시작을 보고 뒤로 회피
            yield return UntilState(giant, BabyDollState.Recover, 2f);
            Assert.That(health.Current, Is.EqualTo(100), "the dodge after the tell avoids the attack");
            yield return UntilIdle();
            int hp = giant.Health.Current;
            float gap = PlanarDistance(player.transform.position, giant.transform.position), waited = 0f;
            Press(Key.W);
            while (PlanarDistance(player.transform.position, giant.transform.position) > 1.6f && waited < 3f) { waited += Dt; yield return null; }
            Release(Key.W);
            var state = giant.Brain.State;
            yield return Click();
            yield return Until(() => giant.Health.Current < hp, 1f, "counter hit");
            Measure($"giant dodge then counter: gap after dodge {gap:F2}m, walked {waited:F2}s, giant was {state}, HP {giant.Health.Current}, Alice {health.Current}");
            Assert.That(health.Current, Is.EqualTo(100));
        }

        // ---------------------------------------------------------------- 경직·넉백·사망

        [UnityTest]
        public IEnumerator Windup_HitStaggersAndPushesALittle_Swing_HitHurtsButDoesNotStopTheAttack()
        {
            PlaceAlice(Vector3.zero, 0f);
            var giant = Giant(new Vector3(0f, 0f, 1.5f));
            yield return UntilState(giant, BabyDollState.Windup, 1f);
            Vector3 at = giant.transform.position;
            Assert.That(Hit(giant, 10), Is.EqualTo(DamageResult.Applied));
            Assert.That(giant.Brain.State, Is.EqualTo(BabyDollState.Hit), "the windup is interrupted");
            Assert.That(giant.IsKnockedBack);
            yield return WaitSeconds(0.3f);
            float pushed = PlanarDistance(at, giant.transform.position);
            float expected = combat.Tuning.Attack(2).knockbackDistance * giant.Tuning.knockbackScale;
            Assert.That(pushed, Is.EqualTo(expected).Within(0.03f), "0.3 x the combo finisher push");
            Assert.That(giant.Brain.SwingsStarted, Is.EqualTo(0));

            yield return UntilState(giant, BabyDollState.Swing, 2f);
            int staggers = giant.Brain.StaggerCount;
            at = giant.transform.position;
            Assert.That(Hit(giant, 10), Is.EqualTo(DamageResult.Applied));
            Assert.That(giant.Health.Current, Is.EqualTo(100), "damage still counts during the swing");
            Assert.That(giant.Brain.State, Is.EqualTo(BabyDollState.Swing));
            Assert.That(giant.IsKnockedBack, Is.False);
            yield return Until(() => health.Current < 100, 0.6f, "the swing still lands");
            Assert.That(health.Current, Is.EqualTo(80), "20 damage");
            Assert.That(giant.Brain.StaggerCount, Is.EqualTo(staggers));
            Assert.That(PlanarDistance(at, giant.transform.position), Is.LessThan(0.02f), "stands its ground while swinging");
            yield return UntilState(giant, BabyDollState.Recover, 1.2f);
            Hit(giant, 10);
            Assert.That(giant.Brain.State, Is.EqualTo(BabyDollState.Hit), "staggers again after the attack");
            Measure($"giant windup push {pushed:F2}m (expected {expected:F2}), swing kept through a hit, Alice {health.Current}");
        }

        [UnityTest]
        public IEnumerator KilledDuringTheSwing_StopsTheAttack_CollisionOff_FadesAway()
        {
            PlaceAlice(Vector3.zero, 0f);
            var giant = Giant(new Vector3(0f, 0f, 1.5f));
            int defeated = 0;
            giant.Defeated += _ => defeated++;
            yield return UntilState(giant, BabyDollState.Swing, 2f);
            Assert.That(Hit(giant, 120), Is.EqualTo(DamageResult.Killed));
            Assert.That(giant.Brain.IsDead);
            Assert.That(giant.GetComponentsInChildren<Collider>().Any(c => c.enabled), Is.False);
            Assert.That(Hit(giant, 10), Is.EqualTo(DamageResult.IgnoredDead));
            var go = giant.gameObject;
            yield return WaitSeconds(giant.Tuning.deathDuration + giant.Tuning.fadeDuration + 0.2f);
            Assert.That(health.Current, Is.EqualTo(100), "the cancelled swing never lands");
            Assert.That(defeated, Is.EqualTo(1));
            Assert.That(go == null, "removed after the fade");
        }

        // ---------------------------------------------------------------- 크기·지형

        [UnityTest]
        public IEnumerator StandingHeightAndFeet_MatchTheTargets([Values("BabyDoll", "GiantBabyDoll")] string prefabName)
        {
            PlaceAlice(new Vector3(0f, 0f, -20f), 0f);
            var doll = Doll(prefabName, new Vector3(0f, 0.02f, 0f), 180f);
            float target = doll.Tuning.kind == BabyDollKind.Giant ? 1.60f : 0.825f;
            yield return WaitSeconds(0.5f);
            float lowest = 1f, highest = -1f, tall = 0f, small = 9f;
            for (int i = 0; i < 20; i++)
            {
                var (feet, top) = Extents(doll.gameObject);
                lowest = Mathf.Min(lowest, feet); highest = Mathf.Max(highest, feet);
                tall = Mathf.Max(tall, top - feet); small = Mathf.Min(small, top - feet);
                yield return WaitSeconds(0.5f);
            }
            Measure($"{prefabName}: height {small:F3}~{tall:F3}m over an idle cycle, feet {lowest * 100f:F1}~{highest * 100f:F1}cm from the floor, root y {doll.transform.position.y * 100f:F1}cm");
            Assert.That(small, Is.GreaterThan(target - 0.03f));
            Assert.That(tall, Is.LessThan(target + 0.03f));
            Assert.That(lowest, Is.GreaterThan(-0.015f), "feet do not sink");
            Assert.That(highest, Is.LessThan(0.015f), "feet do not float");
        }

        static (float feet, float top) Extents(GameObject go)
        {
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            var mesh = new Mesh();
            foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                s.BakeMesh(mesh, true);
                var m = s.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    float y = m.MultiplyPoint3x4(v).y;
                    min = Mathf.Min(min, y);
                    max = Mathf.Max(max, y);
                }
            }
            Object.Destroy(mesh);
            return (min, max);
        }

        [UnityTest]
        public IEnumerator GiantClimbsStairs_AndShedsAliceFromItsHead()
        {
            for (int i = 0; i < 6; i++) Wall(new Vector3(0f, 0.18f * (i + 1) - 0.25f, 4.14f + i * 0.28f), new Vector3(3f, 0.5f, 0.28f));
            Wall(new Vector3(0f, 0.54f, 7.28f), new Vector3(3f, 1.08f, 3.2f));
            PlaceAlice(new Vector3(0f, 1.08f, 7.9f), 180f);
            var giant = Giant(new Vector3(0f, 0f, 2.4f), 0f);
            yield return UntilState(giant, BabyDollState.Windup, 6f);
            Assert.That(giant.transform.position.y, Is.GreaterThan(0.7f), "climbed the steps");
            Assert.That(giant.FallRecoveries, Is.EqualTo(0));

            var other = Giant(new Vector3(-6f, 0f, 0f));
            var owner = new GameObject("GiantBabyDollTests_SuspendOwner");
            extras.Add(owner);
            EnemyActivity.Suspend(owner);
            try
            {
                yield return Frames(3);
                PlaceAlice(new Vector3(-5.9f, 2.1f, 0f), 0f);
                yield return WaitSeconds(1.8f);
                Measure($"Alice after landing on the giant's head: y {player.transform.position.y:F2}, {PlanarDistance(player.transform.position, other.transform.position):F2}m away");
                Assert.That(player.transform.position.y, Is.LessThan(0.05f), "does not stay on the head");
            }
            finally { EnemyActivity.Resume(owner); }
        }

        // ---------------------------------------------------------------- 개발 비교 도구

        [UnityTest]
        public IEnumerator DevCompare_LeavesTheGiantTuningAlone()
        {
            PlaceAlice(new Vector3(0f, 0f, -20f), 0f);
            var giant = Giant(new Vector3(0f, 0f, 3f));
            var baby = Doll("BabyDoll", new Vector3(3f, 0f, 3f), 180f);
            BabyDollTuning giantTuning = giant.Tuning, babyTuning = baby.Tuning;
            var tool = player.GetComponentInChildren<DevLocomotionCompare>();
            tool.ToggleEnemies();
            yield return WaitSeconds(0.4f);
            Assert.That(baby.Tuning.windup, Is.EqualTo(0.4f), "the normal doll switches to the Step 15 values");
            Assert.That(giant.Tuning, Is.SameAs(giantTuning));
            tool.ToggleEnemies();
            yield return WaitSeconds(0.4f);
            Assert.That(baby.Tuning, Is.SameAs(babyTuning));
            Assert.That(giant.Tuning, Is.SameAs(giantTuning));
        }
    }
}
