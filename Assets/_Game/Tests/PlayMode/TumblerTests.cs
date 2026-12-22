using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 14 오뚝이 실제 플로우: 실제 Player·Tumbler 프리팹으로 브레스 피해·회피·가림·취소·사망·지형을 확인한다. 60fps 고정 프레임.</summary>
    public sealed class TumblerTests : CombatFixture
    {
        TumblerController Spawn(Vector3 feet, float yaw)
        {
#if UNITY_EDITOR
            var go = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Enemies/Tumbler.prefab"), feet, Quaternion.Euler(0f, yaw, 0f));
            extras.Add(go);
            var t = go.GetComponent<TumblerController>();
            t.SetTarget(health);
            Physics.SyncTransforms();
            return t;
#else
            return null;
#endif
        }

        void PlaceAlice(Vector3 feet, float yaw = 0f)
        {
            pc.Teleport(feet, yaw);
            Physics.SyncTransforms();
        }

        static IEnumerator UntilState(TumblerController c, TumblerState state, float max)
        {
            for (float t = 0f; c.Brain.State != state; t += Dt)
            {
                if (t > max) Assert.Fail($"timed out waiting for {state} (is {c.Brain.State} {c.Brain.LastReason}, dist {c.LastSense.centerDistance:F2}, pos {c.transform.position:F2}, ledge {c.LedgeBlocked})");
                yield return null;
            }
        }

        static DamageResult Hurt(TumblerController c, int amount, GameObject from) =>
            c.Health.TryApplyDamage(new DamageInfo(amount, from, from.transform.position, AttackIds.Next()));

        // ---------------------------------------------------------------- 공격

        [UnityTest]
        public IEnumerator Approach_ThenBreath_Hits10Once_KnocksBack_NoSecondHitThisBreath()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 9f), 180f);
            yield return UntilState(c, TumblerState.Hop, 0.5f);
            float z = c.transform.position.z, start = Time.time;
            yield return UntilState(c, TumblerState.Windup, 6f);
            Measure($"tumbler approach {z - c.transform.position.z:F2} m in {Time.time - start:F2} s, stops at {c.LastSense.centerDistance:F2} m");
            Assert.That(c.LastSense.centerDistance, Is.InRange(3.4f, 4.05f));
            Assert.That((z - c.transform.position.z) / (Time.time - start), Is.InRange(1.3f, 1.8f), "about 1.6 m/s");
            Vector3 parked = c.transform.position;
            yield return UntilState(c, TumblerState.Blow, 0.7f);
            Assert.That(health.Current, Is.EqualTo(100), "no damage in windup");
            Assert.That(c.BreathVfx.Emitting);
            Vector3 alice = player.transform.position;
            yield return UntilState(c, TumblerState.Rest, 1.2f);
            Assert.That((health.Current, health.AppliedCount), Is.EqualTo((90, 1)));
            Assert.That(PlanarDistance(player.transform.position, alice), Is.GreaterThan(0.5f), "existing knockback");
            Assert.That(PlanarDistance(c.transform.position, parked), Is.LessThan(0.02f), "does not move while attacking");
            Assert.That(c.BreathVfx.Emitting, Is.False);
            yield return WaitSeconds(1.3f);
            Assert.That(health.Current, Is.EqualTo(90), "no damage while resting");
        }

        [UnityTest]
        public IEnumerator PointBlank_IsHit_SideStepDuringWindup_IsNot()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 0.62f), 180f);
            yield return UntilState(c, TumblerState.Rest, 3f);
            Assert.That(health.Current, Is.EqualTo(90), "point blank");
            health.ResetFull();
            Object.Destroy(c.gameObject);
            yield return WaitSeconds(1.2f);
            PlaceAlice(Vector3.zero);
            c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            yield return UntilState(c, TumblerState.Windup, 1f);
            Vector3 locked = c.AttackDirection;
            PlaceAlice(new Vector3(1.6f, 0f, 0f));
            yield return UntilState(c, TumblerState.Rest, 2f);
            Assert.That(c.AttackDirection, Is.EqualTo(locked));
            Assert.That(health.Current, Is.EqualTo(100), "stepped 1.6 m aside of the locked direction");
        }

        [UnityTest]
        public IEnumerator Dodge_IFrames_AvoidThen_BreathCanStillHitOnce_IfAliceStays()
        {
            PlaceAlice(Vector3.zero);
            Wall(new Vector3(0f, 1.25f, -0.6f), new Vector3(4f, 2.5f, 0.2f)); // 뒤로 못 가게 막아 무적 구간에 브레스가 닿게 한다(열린 곳에서는 뒤로 피하는 속도가 방울과 비슷하다)
            var c = Spawn(new Vector3(0f, 0f, 1f), 180f);
            yield return UntilState(c, TumblerState.Blow, 2f);
            yield return Tap(Key.R);
            bool ignored = false;
            int hpAtIgnore = 0;
            while (c.Brain.State == TumblerState.Blow)
            {
                if (c.Brain.LastHitResult == DamageResult.IgnoredInvulnerable) { ignored = true; hpAtIgnore = health.Current; }
                yield return null;
            }
            Measure($"tumbler dodge: ignored {ignored}, HP {health.Current}, last {c.Brain.LastHitResult}, distance {c.LastSense.centerDistance:F2}");
            Assert.That(ignored, "the breath reached Alice during the dodge i-frames");
            Assert.That(hpAtIgnore, Is.EqualTo(100));
            Assert.That(health.AppliedCount, Is.LessThanOrEqualTo(1));
            Assert.That(health.Current, Is.EqualTo(90), "still inside the 5 m cone when the i-frames end: exactly one hit");
        }

        [UnityTest]
        public IEnumerator SideDodge_LeavesCone_NoDamage()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            yield return UntilState(c, TumblerState.Blow, 2f);
            yield return Tap(Key.A, Key.R);
            yield return UntilState(c, TumblerState.Rest, 1.2f);
            Measure($"tumbler side dodge: HP {health.Current}, Alice {player.transform.position:F2}");
            Assert.That(health.Current, Is.EqualTo(100));
        }

        [UnityTest]
        public IEnumerator HitInvulnerability_BlocksWholeBreathWindow_ThenNoDamage()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            yield return UntilState(c, TumblerState.Blow, 2f);
            yield return Frames(6); // 브레스 끝까지 무적이 남도록 0.1초 뒤에 맞힌다(브레스 1초 = 무적 1초)
            health.TryApplyDamage(new DamageInfo(5, null, Vector3.back, AttackIds.Next(), 0f)); // 다른 피해 → 1초 피격 무적
            yield return UntilState(c, TumblerState.Rest, 1.2f);
            Assert.That(health.Current, Is.EqualTo(95));
            Assert.That(c.Brain.LastHitResult, Is.EqualTo(DamageResult.IgnoredInvulnerable));
        }

        [UnityTest]
        public IEnumerator Wall_BlocksStartAndMidBreath_EvenWithMouthInsideThinWall()
        {
            PlaceAlice(Vector3.zero);
            var wall = Wall(new Vector3(0f, 1.25f, 1.5f), new Vector3(4f, 2.5f, 0.1f));
            var c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            yield return WaitSeconds(2.5f);
            Assert.That(c.Brain.BreathsStarted, Is.EqualTo(0), "no attack through the wall");
            Assert.That(c.transform.position.z, Is.GreaterThan(1.8f), "stopped by the wall");
            wall.SetActive(false);
            yield return UntilState(c, TumblerState.Windup, 2f);
            wall.SetActive(true);
            wall.transform.position = new Vector3(0f, 1.25f, c.transform.position.z - 0.39f); // 입 끝이 벽 속
            Physics.SyncTransforms();
            yield return UntilState(c, TumblerState.Rest, 2f);
            Assert.That(health.Current, Is.EqualTo(100), "a wall raised after the windup still blocks");
        }

        [UnityTest]
        public IEnumerator Hit_CancelsWindupAndBreath_StopsBubbles_ComboKills_FadesAndRemoves()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            int defeats = 0;
            c.Defeated += _ => defeats++;
            yield return UntilState(c, TumblerState.Windup, 1f);
            Hurt(c, 10, player);
            Assert.That(c.Brain.State, Is.EqualTo(TumblerState.Hit));
            yield return UntilState(c, TumblerState.Blow, 3f);
            yield return Frames(3); // 0.05초: 0.5m까지만 뻗어 아직 닿지 않음
            Assert.That(c.BreathVfx.Bubbles.particleCount, Is.GreaterThan(0));
            Hurt(c, 10, player);
            Assert.That(c.BreathVfx.Emitting || c.BreathVfx.Bubbles.isEmitting, Is.False, "emission stops in the same frame");
            yield return WaitSeconds(0.3f);
            Assert.That(health.Current, Is.EqualTo(100), "cancelled breath never damages");
            var body = c.GetComponentInChildren<MeshRenderer>();
            var original = body.sharedMaterial;
            Hurt(c, 20, player);
            Assert.That(c.Brain.IsDead);
            Assert.That(c.GetComponentsInChildren<Collider>().Any(x => x.enabled), Is.False);
            Assert.That(Hurt(c, 10, player), Is.EqualTo(DamageResult.IgnoredDead));
            Assert.That(defeats, Is.EqualTo(1));
            yield return WaitSeconds(1.02f);
            Assert.That(Vector3.Angle(body.transform.parent.parent.up, Vector3.up), Is.EqualTo(90f).Within(2f), "lies on its side");
            Assert.That(body.bounds.min.y, Is.InRange(-0.06f, 0.1f), "rests on the ground");
            yield return WaitSeconds(0.4f);
            Assert.That(c.GetComponent<EnemyDeathFade>().Opacity, Is.InRange(0.2f, 0.8f));
            Assert.That(original.GetFloat("_Surface"), Is.EqualTo(0f), "shared material untouched");
            yield return WaitSeconds(0.6f);
            Assert.That(c == null, "removed");
            Assert.That(defeats, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AliceRealCombo_InterruptsAndKills()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 1.25f), 180f);
            for (int f = 0; f < 150 && !c.Brain.IsDead; f++)
            {
                if (f % 6 == 0) MouseDown(); else if (f % 6 == 3) MouseUp();
                yield return null;
            }
            MouseUp();
            Assert.That(c.Brain.IsDead, "10 + 10 + 20 kills HP 40");
            Assert.That((c.Brain.StaggerCount, c.Brain.BreathsStarted, health.Current), Is.EqualTo((2, 0, 100)));
        }

        [UnityTest]
        public IEnumerator Visual_NeverMovesColliderOrRoot_EndsAtSourceScale()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 7f), 180f);
            var visual = c.transform.Find("Visual");
            var body = c.GetComponent<CharacterController>();
            float highest = 0f, biggest = 0f, rootHigh = 0f;
            while (c.Brain.State != TumblerState.Rest)
            {
                yield return null;
                highest = Mathf.Max(highest, visual.localPosition.y);
                biggest = Mathf.Max(biggest, visual.localScale.y);
                rootHigh = Mathf.Max(rootHigh, c.transform.position.y);
                Assert.That((body.height, body.radius), Is.EqualTo((1f, 0.33f)));
                Assert.That(c.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(c.BreathOrigin.y - c.transform.position.y, Is.EqualTo(0.85f).Within(1e-3f));
            }
            Assert.That(highest, Is.InRange(0.25f, 0.4f));
            Assert.That(biggest, Is.InRange(1.05f, 1.101f));
            Assert.That(rootHigh, Is.LessThan(0.05f), "the collider stays on the ground");
            policy.AllowCombat = false;
            yield return WaitSeconds(0.4f);
            Assert.That(visual.localScale.y, Is.EqualTo(1f).Within(1e-3f), "no accumulated scale");
        }

        // ---------------------------------------------------------------- 활동 조건

        [UnityTest]
        public IEnumerator Suspend_Disable_PlayerDeath_CancelBreath_NoResume()
        {
            PlaceAlice(Vector3.zero);
            var c = Spawn(new Vector3(0f, 0f, 3.9f), 180f);
            var owner = new GameObject("TumblerTests_SuspendOwner");
            extras.Add(owner);
            yield return UntilState(c, TumblerState.Blow, 2f);
            EnemyActivity.Suspend(owner);
            try
            {
                yield return Frames(2);
                Assert.That((c.Brain.State, c.BreathVfx.Emitting), Is.EqualTo((TumblerState.Idle, false)));
                yield return WaitSeconds(1f);
                Assert.That(health.Current, Is.EqualTo(100));
            }
            finally { EnemyActivity.Resume(owner); }
            yield return UntilState(c, TumblerState.Blow, 2f);
            c.gameObject.SetActive(false);
            Assert.That(c.BreathVfx.Bubbles.particleCount, Is.EqualTo(0));
            c.gameObject.SetActive(true);
            Assert.That(c.Brain.State, Is.EqualTo(TumblerState.Idle), "re-enabled without the old attack");
            Assert.That(c.IsDefeated, Is.False);
            yield return UntilState(c, TumblerState.Windup, 2f);
            health.Kill();
            yield return Frames(2);
            int breaths = c.Brain.BreathsStarted;
            yield return WaitSeconds(1f);
            Assert.That((c.Brain.State, c.Brain.BreathsStarted), Is.EqualTo((TumblerState.Idle, breaths)));
        }

        // ---------------------------------------------------------------- 지형

        [UnityTest]
        public IEnumerator Stairs_AndSlope_ClimbsToAlice([Values(false, true)] bool slope)
        {
            if (slope)
            {
                var ramp = Wall(new Vector3(0f, 1f - 0.0866f, 4.732f + 0.05f), new Vector3(3f, 0.2f, 4f));
                ramp.transform.rotation = Quaternion.Euler(-30f, 0f, 0f);
            }
            else for (int i = 0; i < 10; i++) Wall(new Vector3(0f, 0.2f * (i + 1) - 0.25f, 3.6f + i * 0.3f), new Vector3(3f, 0.5f, 0.3f));
            Wall(new Vector3(0f, 1f, 10.45f), new Vector3(3f, 2f, 8f));
            Physics.SyncTransforms();
            PlaceAlice(new Vector3(0f, 2f, 10.5f), 180f);
            var c = Spawn(new Vector3(0f, 0f, 2f), 0f);
            yield return UntilState(c, TumblerState.Windup, 12f);
            Measure($"tumbler {(slope ? "slope" : "stairs")}: y {c.transform.position.y:F2} z {c.transform.position.z:F2}");
            Assert.That(c.transform.position.y, Is.GreaterThan(1f));
            Assert.That(c.Motor.FallRecoveries, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Ledge_StopsAtEdge_ForcedFall_RecoversWithoutDefeat()
        {
            Wall(new Vector3(0f, 0.8f, 10f), new Vector3(4f, 1.6f, 4f)); // 윗면 1.6m: 공격 높이 띠(1m) 밖, 감지 높이(2m) 안
            PlaceAlice(new Vector3(0f, 0f, 3f));
            var c = Spawn(new Vector3(0f, 1.6f, 11f), 180f);
            yield return WaitSeconds(3f);
            Assert.That(c.LedgeBlocked, $"{c.Brain.State} {c.transform.position:F2}");
            Assert.That(c.transform.position.y, Is.GreaterThan(1.5f));
            Assert.That(c.transform.position.z, Is.InRange(8f, 9.3f));
            Assert.That(c.Brain.BreathsStarted, Is.EqualTo(0));
            Vector3 safe = c.transform.position;
            var body = c.GetComponent<CharacterController>();
            body.enabled = false;
            c.transform.position = new Vector3(200f, 0f, 200f); // 바닥 밖
            body.enabled = true;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("fell more than"));
            yield return WaitSeconds(1.5f);
            Assert.That(c.Motor.FallRecoveries, Is.EqualTo(1));
            Assert.That(PlanarDistance(c.transform.position, safe), Is.LessThan(0.5f));
            Assert.That((c.IsDefeated, c.Health.Current), Is.EqualTo((false, 40)));
        }

        [UnityTest]
        public IEnumerator AliceOnHead_SlidesOff_CameraIgnoresTumbler([Values(0f, 0.2f)] float offset)
        {
            var c = Spawn(new Vector3(0f, 0f, 3f), 180f);
            policy.AllowCombat = false;
            yield return Frames(3);
            PlaceAlice(new Vector3(offset, 1.6f, 3f));
            yield return WaitSeconds(1.5f);
            Assert.That(player.transform.position.y, Is.LessThan(0.05f), "Alice does not stay on its head");
            Assert.That(pc.IsGrounded);
            // 카메라와 앨리스 사이에 오뚝이가 있어도 카메라가 당겨지지 않는다(Enemy 레이어 제외).
            PlaceAlice(Vector3.zero);
            cam.SnapBehind(0f);
            c.gameObject.SetActive(false);
            yield return WaitSeconds(0.5f);
            float open = Vector3.Distance(unityCamera.transform.position, player.transform.position);
            c.gameObject.SetActive(true);
            c.GetComponent<CharacterController>().enabled = false;
            Vector3 mid = Vector3.Lerp(player.transform.position, unityCamera.transform.position, 0.5f);
            c.transform.position = new Vector3(mid.x, mid.y - 0.5f, mid.z);
            c.enabled = false;
            c.GetComponent<CharacterController>().enabled = true;
            Physics.SyncTransforms();
            yield return WaitSeconds(0.5f);
            Assert.That(Vector3.Distance(unityCamera.transform.position, player.transform.position), Is.EqualTo(open).Within(0.05f));
        }
    }
}
