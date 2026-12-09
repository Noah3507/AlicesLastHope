using System.Collections.Generic;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using static AlicesLastHope.Tests.PlayMode.PlayerTestWorld;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Phase 1 최종 검수 결함의 회귀 테스트.
    /// - Q-024: 걸을 수 있는 경사(45도, 허용 오차 1도)보다 가파른 면은 지면이 아니다. 점프 가능 상태와 코요테 시간을 회복하지 않는다.
    /// - 긴 프레임(히치): 한 번의 이동 처리를 MaxSimulationStep 이하로 나눠 0.5m 이상 턱을 계단 하강으로 오인하지 않는다.
    /// </summary>
    public sealed class PlayerSteepSlopeAndHitchTests
    {
        PlayerTestWorld world;
        PlayerController P => world.Player;
        const float Dt = 1f / 60f;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [SetUp] public void SetUp() => world = Create(Vector3.zero);
        [TearDown] public void TearDown() => world.Destroy();

        void Recreate(Vector3 spawn, float yaw = 0f)
        {
            world.Destroy();
            world = Create(spawn, yaw);
        }

        // ------------------------------------------------------------- Q-024 steep surfaces

        [TestCase(50f)]
        [TestCase(60f)]
        [TestCase(75f)]
        public void SteepSlope_RepeatedJumpsDoNotClimb(float angle)
        {
            Recreate(new Vector3(0f, 0.05f, -1f));
            world.Ramp(angle);
            world.Settle(Dt);
            var jumpStarts = new List<float>();
            P.Jumped += () => jumpStarts.Add(P.transform.position.y);
            float maxY = 0f;
            int groundedAboveFloor = 0;
            for (int i = 0; i < 480; i++)
            {
                P.SetCommand(Move(Vector3.forward, true, i % 12 == 0)); // 0.2초마다 점프 입력, 계속 경사 쪽으로 달림
                P.Simulate(Dt);
                maxY = Mathf.Max(maxY, P.transform.position.y);
                if (P.IsGrounded && P.transform.position.y > 0.05f) groundedAboveFloor++;
            }
            float highestStart = jumpStarts.Count > 0 ? Mathf.Max(jumpStarts.ToArray()) : 0f;
            Measure($"steep {angle}° repeated jumps: jumps {jumpStarts.Count}, highest jump start y {highestStart:F3}, max y {maxY:F3}, grounded frames above floor {groundedAboveFloor}");
            Assert.That(jumpStarts.Count, Is.GreaterThan(0), "jumps from the flat floor must still work");
            Assert.That(highestStart, Is.LessThan(0.02f), "no jump may start from the steep face");
            Assert.That(groundedAboveFloor, Is.EqualTo(0), "the steep face must never count as ground");
            Assert.That(maxY, Is.LessThanOrEqualTo(world.Tuning.jumpHeight + 0.02f), "must not rise above a single jump from the floor");
        }

        [Test]
        public void SteepSlope_ContactDoesNotRestoreJump_ButFloorDoes()
        {
            Recreate(new Vector3(0f, 0.05f, -1f));
            world.Ramp(60f);
            world.Settle(Dt);
            int jumps = 0;
            P.Jumped += () => jumps++;
            world.Run(Move(Vector3.forward, true, true), Dt, Dt); // 경사 쪽으로 점프
            bool touchedSlope = false;
            int framesOnFace = 0;
            for (int i = 0; i < 240 && !(touchedSlope && P.IsGrounded); i++)
            {
                // 경사면에 닿아 있는 동안 매 프레임 점프를 눌러도 다시 점프하면 안 된다.
                P.SetCommand(Move(Vector3.forward, true, true));
                P.Simulate(Dt);
                if (P.transform.position.z > 0.8f && P.transform.position.y > 0.05f) { touchedSlope = true; framesOnFace++; }
            }
            Measure($"steep 60° contact: frames on face {framesOnFace}, jumps {jumps}, grounded {P.IsGrounded}, y {P.transform.position.y:F3}");
            Assert.That(touchedSlope, Is.True, "test setup: the player should reach the steep face");
            Assert.That(jumps, Is.EqualTo(1), "steep contact must not restore the jump");
            Assert.That(P.IsGrounded, Is.True, "the player should slide back to the floor");
            Assert.That(P.transform.position.y, Is.LessThan(0.02f));

            world.Run(Move(Vector3.back, false, true), Dt, Dt); // 바닥에 돌아오면 다시 점프할 수 있다
            Assert.That(jumps, Is.EqualTo(2), "landing on walkable ground restores the jump");
        }

        [Test]
        public void SteepSlope_ContactDoesNotRefreshCoyoteTime()
        {
            // 높이 2m 발판(끝 z = 0) 바로 앞에 아래로 내려가는 60도 면. 점프 없이 걸어 나가 가파른 면에 닿아도
            // 코요테 시간(0.1초)이 지나면 점프할 수 없어야 한다.
            Recreate(new Vector3(0f, 2.05f, -2f));
            world.Box("Platform", new Vector3(0f, 1f, -3f), new Vector3(3f, 2f, 6f));
            float a = 60f * Mathf.Deg2Rad;
            var rot = Quaternion.Euler(60f, 0f, 0f); // +Z로 내려가는 면
            Vector3 top = new Vector3(0f, 2f - 0.6f * Mathf.Sin(a) / 2f, 0.6f * Mathf.Cos(a) / 2f + 0.05f);
            world.Box("SteepDown", top - rot * Vector3.up * 0.2f, new Vector3(3f, 0.4f, 0.6f), rot);
            world.Settle(Dt);
            int jumps = 0;
            P.Jumped += () => jumps++;
            int guard = 0;
            while (P.IsGrounded && guard++ < 300) { P.SetCommand(Move(Vector3.forward)); P.Simulate(Dt); }
            float airTime = 0f;
            bool groundedWhileOnFace = false;
            while (airTime < 0.3f)
            {
                P.SetCommand(Move(Vector3.forward));
                P.Simulate(Dt);
                airTime += Dt;
                if (P.IsGrounded && P.transform.position.y > 0.05f) groundedWhileOnFace = true;
            }
            P.SetCommand(Move(Vector3.forward, jump: true));
            P.Simulate(Dt);
            Measure($"walk off onto steep 60° face: grounded on face {groundedWhileOnFace}, jump after 0.3s accepted {jumps > 0}");
            Assert.That(groundedWhileOnFace, Is.False);
            Assert.That(jumps, Is.EqualTo(0), "coyote time must not be refreshed by steep contact");
        }

        [TestCase(60f, false)]
        [TestCase(60f, true)]
        [TestCase(75f, true)]
        public void SteepSlope_PlayerSlidesDownAndDoesNotStick(float angle, bool pushIntoSlope)
        {
            Recreate(new Vector3(0f, 0.05f, -1f));
            float a = angle * Mathf.Deg2Rad;
            world.Ramp(angle);
            // 경사면 위 약 1.5m 높이에 붙여 놓는다.
            float h = 1.5f;
            float z = 1f + h / Mathf.Tan(a);
            P.Teleport(new Vector3(0f, h + 0.3f, z - 0.45f), 0f);
            Physics.SyncTransforms();
            float time = 0f, maxY = 0f;
            while (time < 3f && !(P.IsGrounded && P.transform.position.y < 0.02f))
            {
                P.SetCommand(pushIntoSlope ? Move(Vector3.forward, true) : default);
                P.Simulate(Dt);
                time += Dt;
                maxY = Mathf.Max(maxY, P.transform.position.y);
            }
            Measure($"steep {angle}° slide (push {pushIntoSlope}): reached floor in {time:F2}s, y {P.transform.position.y:F3}, max y {maxY:F2}");
            Assert.That(P.IsGrounded, Is.True, "must reach walkable ground");
            Assert.That(P.transform.position.y, Is.LessThan(0.02f), "must not stick on the steep face");
            Assert.That(time, Is.LessThan(2f));
        }

        [TestCase(60f)]
        [TestCase(75f)]
        public void SteepSlope_WalkingIntoBaseStaysGroundedOnFloor(float angle)
        {
            Recreate(new Vector3(0f, 0.05f, -1f));
            world.Ramp(angle);
            world.Settle(Dt);
            int landed = 0, airborne = 0;
            P.Landed += () => landed++;
            float maxY = 0f;
            world.Run(Move(Vector3.forward, true), 2f, Dt, _ =>
            {
                if (!P.IsGrounded) airborne++;
                maxY = Mathf.Max(maxY, P.transform.position.y);
            });
            Measure($"walk into steep {angle}° base: airborne frames {airborne}, landed {landed}, max y {maxY:F3}, z {P.transform.position.z:F3}");
            Assert.That(maxY, Is.LessThan(world.Tuning.stepOffset + 0.05f), "must not walk up the steep face");
            Assert.That(airborne, Is.EqualTo(0), "pushing into a steep face from the floor must not flicker airborne");
            Assert.That(landed, Is.EqualTo(0));
            Assert.That(P.transform.position.y, Is.LessThan(0.02f));
        }

        [TestCase(30f)]
        [TestCase(45f)]
        public void WalkableSlope_JumpAndLandOnSlope(float angle)
        {
            Recreate(new Vector3(0f, 0.05f, -1f));
            world.Ramp(angle);
            world.Settle(Dt);
            int jumps = 0, landed = 0;
            P.Jumped += () => jumps++;
            P.Landed += () => landed++;
            world.Run(Move(Vector3.forward), 1.2f, Dt); // 경사 위로 올라간다
            float startY = P.transform.position.y;
            Assert.That(P.IsGrounded, Is.True, "should stand on the walkable slope");
            Assert.That(startY, Is.GreaterThan(0.5f));
            world.Run(Move(Vector3.forward, false, true), Dt, Dt);
            world.Run(Move(Vector3.forward), 1.0f, Dt);
            Assert.That(jumps, Is.EqualTo(1));
            Assert.That(landed, Is.EqualTo(1));
            Assert.That(P.IsGrounded, Is.True, "should land on the walkable slope");
            world.Run(Move(Vector3.forward, false, true), Dt, Dt);
            Measure($"walkable {angle}°: start y {startY:F2}, jumps {jumps}, landed {landed}");
            Assert.That(jumps, Is.EqualTo(2), "jump is restored on a walkable slope");
        }

        /// <summary>
        /// 상자 모서리의 접촉 법선도 가파른 면으로 분류되므로, 상자 위로 뛰어오르는 동작이 막히지 않는지 확인한다.
        /// 점프 거리 2.0m는 모서리를 여유 있게 넘고, 1.5m는 발이 모서리를 스치는 경우다.
        /// </summary>
        [TestCase(0.9f, 2.0f, true)]
        [TestCase(0.9f, 1.5f, false)]
        [TestCase(0.5f, 1.2f, true)]
        public void JumpOntoBox_LandsOnTopOrFallsBackWithoutSticking(float height, float jumpDistance, bool mustLandOnTop)
        {
            Recreate(new Vector3(0f, 0.05f, -4f));
            world.Box("Box", new Vector3(0f, height / 2f, 3f), new Vector3(3f, height, 2f)); // 앞면 z = 2
            world.Settle(Dt);
            float jumpZ = 2f - jumpDistance;
            int guard = 0;
            while (P.transform.position.z < jumpZ && guard++ < 600) { P.SetCommand(Move(Vector3.forward, true)); P.Simulate(Dt); }
            P.SetCommand(Move(Vector3.forward, true, true));
            P.Simulate(Dt);
            float time = 0f;
            while (!P.IsGrounded && time < 2f) { P.SetCommand(Move(Vector3.forward, true)); P.Simulate(Dt); time += Dt; }
            bool onTop = P.IsGrounded && Mathf.Abs(P.transform.position.y - height) < 0.02f;
            Measure($"jump onto {height}m box from {jumpDistance}m: grounded {P.IsGrounded} after {time:F2}s, y {P.transform.position.y:F3}, on top {onTop}");
            Assert.That(P.IsGrounded, Is.True, "must land somewhere (top or floor) without sticking to the edge");
            if (mustLandOnTop) Assert.That(onTop, Is.True);
        }

        // ------------------------------------------------------------- Long frames (hitch)

        [Test]
        public void Simulate_SplitsLongFramesWithoutChangingTotalTime()
        {
            world.Settle(Dt);
            P.Simulate(1f / 30f);
            Assert.That(P.LastSubStepCount, Is.EqualTo(1), "30fps frames are not split");
            P.Simulate(0.1f);
            Assert.That(P.LastSubStepCount, Is.EqualTo(3));
            P.Simulate(0.2f);
            Assert.That(P.LastSubStepCount, Is.EqualTo(5));

            // 같은 총 시간: 0.1초 프레임 10번과 1/60초 60번이 같은 거리를 간다(가속 구간 이후 등속).
            world.Run(Move(Vector3.forward, true), 1f, Dt);
            float z0 = P.transform.position.z;
            world.Run(Move(Vector3.forward, true), 1f, 0.1f);
            float hitchDistance = P.transform.position.z - z0;
            Measure($"run 1s with 0.1s frames: distance {hitchDistance:F3}m");
            Assert.That(hitchDistance, Is.EqualTo(6f).Within(0.01f));
        }

        [TestCase(0.5f, 0.1f, false)]
        [TestCase(0.5f, 0.1f, true)]
        [TestCase(0.5f, 0.2f, true)]
        [TestCase(1.0f, 0.1f, true)]
        [TestCase(1.0f, 0.2f, true)]
        public void Hitch_LedgeIsStillARealFall(float height, float frame, bool sprint)
        {
            Recreate(new Vector3(0f, height + 0.05f, -2f));
            world.Box("Ledge", new Vector3(0f, height / 2f, -3f), new Vector3(3f, height, 6f)); // 끝 z = 0
            world.Settle(Dt);
            int landed = 0;
            P.Landed += () => landed++;
            bool airborne = false;
            int snaps = P.SnapCount;
            for (int i = 0; i < 40; i++)
            {
                // 모서리 근처에서만 긴 프레임
                float dt = P.transform.position.z > -1.2f && P.transform.position.z < 1.2f ? frame : Dt;
                P.SetCommand(Move(Vector3.forward, sprint));
                P.Simulate(dt);
                if (!P.IsGrounded) airborne = true;
            }
            Measure($"hitch {frame}s at {height}m ledge ({(sprint ? "run" : "walk")}): airborne {airborne}, landed {landed}, snaps {P.SnapCount - snaps}, end y {P.transform.position.y:F3}");
            // 긴 프레임 하나 안에서 떨어지고 착지할 수 있으므로 프레임 단위 공중 판정 대신 착지 이벤트로 낙하를 확인한다.
            Assert.That(landed, Is.EqualTo(1), "a ledge deeper than the snap distance must be a fall (one landing)");
            Assert.That(P.SnapCount - snaps, Is.EqualTo(0));
            Assert.That(P.transform.position.y, Is.EqualTo(0f).Within(0.01f));
        }

        [TestCase(0.5f, 1f / 30f)]
        [TestCase(0.5f, 1f / 144f)]
        [TestCase(1.0f, 1f / 30f)]
        [TestCase(1.0f, 1f / 144f)]
        public void Ledge_IsARealFallAtCommonFrameRates(float height, float dt)
        {
            Recreate(new Vector3(0f, height + 0.05f, -2f));
            world.Box("Ledge", new Vector3(0f, height / 2f, -3f), new Vector3(3f, height, 6f));
            world.Settle(dt);
            int landed = 0;
            P.Landed += () => landed++;
            bool airborne = false;
            world.Run(Move(Vector3.forward, true), 1.5f, dt, _ => airborne |= !P.IsGrounded);
            Assert.That(airborne, Is.True);
            Assert.That(landed, Is.EqualTo(1));
        }

        [TestCase(0.2f, 0.1f, false)]
        [TestCase(0.2f, 0.1f, true)]
        [TestCase(0.3f, 0.1f, false)]
        [TestCase(0.3f, 0.1f, true)]
        [TestCase(0.3f, 0.2f, true)]
        public void Hitch_StairDescentStaysGrounded(float rise, float frame, bool sprint)
        {
            const int count = 5;
            Recreate(new Vector3(0f, rise * count + 0.05f, -1f));
            float end = world.StairsDown(rise, count, 0.6f);
            world.Settle(Dt);
            int landed = 0, airborne = 0;
            P.Landed += () => landed++;
            for (int i = 0; i < 120 && P.transform.position.z < end + 1.5f; i++)
            {
                P.SetCommand(Move(Vector3.forward, sprint));
                P.Simulate(frame);
                if (!P.IsGrounded) airborne++;
            }
            Measure($"hitch {frame}s stairs {rise}m ({(sprint ? "run" : "walk")}): airborne frames {airborne}, landed {landed}, end y {P.transform.position.y:F3}");
            Assert.That(airborne, Is.EqualTo(0));
            Assert.That(landed, Is.EqualTo(0));
            Assert.That(P.transform.position.y, Is.EqualTo(0f).Within(0.01f));
        }

        [TestCase(0.1f)]
        [TestCase(0.2f)]
        public void Hitch_JumpHeightAndAirTimeUnchanged(float frame)
        {
            world.Settle(Dt);
            var t = world.Tuning;
            float y0 = P.transform.position.y, time = 0f, maxError = 0f;
            P.SetCommand(Move(Vector3.zero, jump: true));
            do
            {
                P.Simulate(frame);
                P.SetCommand(default);
                time += frame;
                // 긴 프레임을 나눠 처리해도 프레임 경계의 높이는 해석해와 같아야 한다(시간을 버리지 않음).
                if (!P.IsGrounded)
                {
                    float expected = t.JumpVelocity * time - 0.5f * t.Gravity * time * time;
                    maxError = Mathf.Max(maxError, Mathf.Abs(P.transform.position.y - y0 - expected));
                }
            } while (!P.IsGrounded && time < 3f);
            Measure($"jump with {frame}s frames: max trajectory error {maxError:F4}m, landed after {time:F2}s (target {t.jumpAirTime}s)");
            Assert.That(maxError, Is.LessThan(0.005f));
            Assert.That(time, Is.GreaterThanOrEqualTo(t.jumpAirTime - 1e-3f));
            Assert.That(time, Is.LessThan(t.jumpAirTime + frame + 1e-3f));
        }
    }
}
