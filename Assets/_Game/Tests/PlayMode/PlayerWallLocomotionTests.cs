using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using static AlicesLastHope.Tests.PlayMode.PlayerTestWorld;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 벽에 막혔을 때 이동 애니메이션 속력(<see cref="PlayerController.LocomotionSpeed"/>)이 실제 이동을 따르는지 검증한다(기획 요청: 투명벽 제자리 달리기 제거).
    /// 명령 속력(<see cref="PlayerController.HorizontalSpeed"/>)과 가감속은 바뀌지 않아야 한다. 개발 기준 D 프리셋을 쓴다.
    /// Animator Locomotion → Idle 전이 조건은 Speed &lt; 0.5다.
    /// </summary>
    public sealed class PlayerWallLocomotionTests
    {
        const float Dt = 1f / 60f;
        const float IdleThreshold = 0.5f;
        PlayerTestWorld world;
        PlayerController P => world.Player;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        void Create(Vector3 spawn, float yaw = 0f)
        {
            world = PlayerTestWorld.Create(spawn, yaw);
#if UNITY_EDITOR
            var d = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>("Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset");
            Assert.That(d, Is.Not.Null);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(d), world.Tuning);
            P.SetTuning(world.Tuning);
#endif
            world.Settle();
        }

        [TearDown] public void TearDown() => world?.Destroy();

        /// <summary>앞면이 z = 2.5인 벽. invisible이면 렌더러를 지운 투명벽(콜라이더만)이다.</summary>
        void Wall(bool invisible, float x = 0f, float width = 12f)
        {
            var w = world.Box("Wall", new Vector3(x, 2f, 3f), new Vector3(width, 4f, 1f));
            if (invisible) Object.DestroyImmediate(w.GetComponent<MeshRenderer>());
        }

        float MaxLocomotion(PlayerCommand c, float seconds)
        {
            float max = 0f;
            world.Run(c, seconds, Dt, _ => max = Mathf.Max(max, P.LocomotionSpeed));
            return max;
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void BlockedHeadOn_IdleWhileHolding_RecoversOnRelease(bool invisible, bool sprint)
        {
            Create(Vector3.zero);
            Wall(invisible);
            var forward = Move(Vector3.forward, sprint);
            world.Run(forward, 1.5f, Dt); // 벽에 닿고 계속 누른다
            float blocked = MaxLocomotion(forward, 1f);
            Measure($"head-on invisible={invisible} sprint={sprint}: locomotion max {blocked:F3}, commanded {P.HorizontalSpeed:F2}, z {P.transform.position.z:F3}");
            Assert.That(P.transform.position.z, Is.GreaterThan(2.0f), "Player should be against the wall");
            Assert.That(blocked, Is.LessThan(0.05f), "Fully blocked movement must play Idle");
            Assert.That(P.IsGrounded, Is.True);

            // 명령 속력은 그대로(가감속 규칙·점프 도약 속력 의미 유지)
            float expected = sprint ? world.Tuning.runSpeed : world.Tuning.walkSpeed;
            Assert.That(P.HorizontalSpeed, Is.EqualTo(expected).Within(0.05f));

            // 입력을 놓으면 Idle 유지
            Assert.That(MaxLocomotion(default, 0.5f), Is.LessThan(0.05f));

            // 벽에서 벗어나면 실제 속력 애니메이션으로 회복
            world.Run(Move(Vector3.back, sprint), 1f, Dt);
            Assert.That(P.LocomotionSpeed, Is.EqualTo(expected).Within(0.1f));
            Assert.That(P.LocomotionSpeed, Is.EqualTo(P.HorizontalSpeed).Within(0.05f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SlidingAlongWall_KeepsActualSpeed(bool invisible)
        {
            Create(Vector3.zero);
            Wall(invisible, width: 40f);
            var diagonal = Move(new Vector3(1f, 0f, 1f).normalized, true);
            world.Run(diagonal, 1.5f, Dt);
            float min = float.MaxValue, max = 0f;
            Vector3 start = P.transform.position;
            world.Run(diagonal, 1f, Dt, _ => { min = Mathf.Min(min, P.LocomotionSpeed); max = Mathf.Max(max, P.LocomotionSpeed); });
            float measured = (P.transform.position - start).magnitude / 1f;
            Measure($"slide invisible={invisible}: locomotion {min:F2}~{max:F2}, measured {measured:F2}, commanded {P.HorizontalSpeed:F2}");
            Assert.That(min, Is.GreaterThan(IdleThreshold), "Sliding must not drop to Idle");
            Assert.That(max, Is.LessThan(P.HorizontalSpeed - 0.5f), "Sliding animation follows the slower actual speed");
            Assert.That((min + max) / 2f, Is.EqualTo(measured).Within(0.2f));
        }

        [Test]
        public void LockOnMovementIntoWall_IdleAndRecovers()
        {
            Create(Vector3.zero);
            Wall(true);
            var target = new Vector3(0f, 0f, 10f);
            var c = new PlayerCommand { lockOn = true, lockInput = Vector2.up, lockTargetPosition = target, lockStabilizeDistance = 0.3f, sprint = true };
            world.Run(c, 1.5f, Dt);
            float blocked = MaxLocomotion(c, 1f);
            Measure($"lock-on into wall: locomotion max {blocked:F3}, commanded {P.HorizontalSpeed:F2}");
            Assert.That(blocked, Is.LessThan(0.05f));

            // 대상 기준 A/D로 벽을 따라 움직이면 실제 속력
            c.lockInput = Vector2.right;
            world.Run(c, 0.5f, Dt);
            float min = float.MaxValue;
            world.Run(c, 0.5f, Dt, _ => min = Mathf.Min(min, P.LocomotionSpeed));
            Assert.That(min, Is.GreaterThan(IdleThreshold));

            c.lockInput = Vector2.down;
            world.Run(c, 1f, Dt);
            Assert.That(P.LocomotionSpeed, Is.EqualTo(P.HorizontalSpeed).Within(0.1f));
        }

        [Test]
        public void JumpIntoWall_LandsIntoIdle()
        {
            Create(Vector3.zero);
            Wall(true);
            world.Run(Move(Vector3.forward, true), 1.5f, Dt);
            world.Run(Move(Vector3.forward, true, jump: true), Dt, Dt);
            Assert.That(P.IsGrounded, Is.False);
            world.Run(Move(Vector3.forward, true), 1.5f, Dt);
            Assert.That(P.IsGrounded, Is.True);
            Assert.That(MaxLocomotion(Move(Vector3.forward, true), 0.5f), Is.LessThan(0.05f));
        }

        [TestCase(10f)]
        [TestCase(18.4f)]
        [TestCase(30f)]
        public void Slope_NoIdleFlicker(float angle)
        {
            Create(Vector3.zero);
            world.Ramp(angle, 12f);
            var c = Move(Vector3.forward, true);
            world.Run(c, 0.6f, Dt);
            float min = float.MaxValue;
            world.Run(c, 1.2f, Dt, _ => min = Mathf.Min(min, P.LocomotionSpeed));
            Measure($"slope {angle}: locomotion min {min:F2}, commanded {P.HorizontalSpeed:F2}, y {P.transform.position.y:F2}");
            Assert.That(P.transform.position.y, Is.GreaterThan(1f), "Should be climbing");
            Assert.That(min, Is.GreaterThan(P.HorizontalSpeed * Mathf.Cos(angle * Mathf.Deg2Rad) - 0.3f));
        }

        [TestCase(0.3f, false)]
        [TestCase(0.3f, true)]
        public void StairsUpAndDown_NoIdleFlicker(float rise, bool sprint)
        {
            Create(new Vector3(0f, 0f, 6f), 180f);
            float end = world.StairsDown(rise, 5, 0.6f);
            var up = Move(Vector3.back, sprint);
            world.Run(up, 0.5f, Dt);
            float minUp = float.MaxValue, maxY = 0f;
            // 윗 발판(z -3 ~ 1) 안에서 멈추도록 계단 구간만 이동한다.
            for (int i = 0; i < 240 && P.transform.position.z > -1.5f; i++)
                world.Run(up, Dt, Dt, _ => { minUp = Mathf.Min(minUp, P.LocomotionSpeed); maxY = Mathf.Max(maxY, P.transform.position.y); });
            Measure($"stairs up rise {rise} sprint {sprint}: locomotion min {minUp:F2}, max y {maxY:F2} (end z {end:F2})");
            Assert.That(maxY, Is.GreaterThan(rise * 5f - 0.05f), "Should reach the top");
            Assert.That(minUp, Is.GreaterThan(IdleThreshold));

            var down = Move(Vector3.forward, sprint);
            world.Run(down, 0.3f, Dt);
            float minDown = float.MaxValue;
            world.Run(down, 2f, Dt, _ => { if (P.transform.position.z < end) minDown = Mathf.Min(minDown, P.LocomotionSpeed); });
            Measure($"stairs down: locomotion min {minDown:F2}");
            Assert.That(minDown, Is.GreaterThan(IdleThreshold));
        }

        [Test]
        public void OpenGround_LocomotionEqualsCommanded()
        {
            Create(Vector3.zero);
            float maxDiff = 0f;
            world.Run(Move(Vector3.forward), 1f, Dt, _ => maxDiff = Mathf.Max(maxDiff, Mathf.Abs(P.LocomotionSpeed - P.HorizontalSpeed)));
            world.Run(Move(Vector3.right, true), 1f, Dt, _ => maxDiff = Mathf.Max(maxDiff, Mathf.Abs(P.LocomotionSpeed - P.HorizontalSpeed)));
            world.Run(default, 1f, Dt, _ => maxDiff = Mathf.Max(maxDiff, Mathf.Abs(P.LocomotionSpeed - P.HorizontalSpeed)));
            Measure($"open ground: max |locomotion - commanded| {maxDiff:F3}");
            Assert.That(maxDiff, Is.LessThan(0.6f), "Only turning (direction change) may differ briefly");
            Assert.That(P.LocomotionSpeed, Is.LessThan(0.01f));
        }
    }
}
