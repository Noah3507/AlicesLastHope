using System.Collections;
using AlicesLastHope.Dev;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static AlicesLastHope.Tests.PlayMode.PlayerTestWorld;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 실제 CharacterController로 이동·점프·공중 규칙을 검증한다. 프레임률 케이스는 고정 deltaTime 시뮬레이션이며
    /// 실제 렌더링 FPS가 아니다. 측정 속도는 transform 이동량/시간으로 구한다.
    /// </summary>
    public sealed class PlayerMovementTests
    {
        const float SpeedTolerance = 0.05f;
        PlayerTestWorld world;
        PlayerController P => world.Player;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [SetUp] public void SetUp() => world = Create(Vector3.zero);
        [TearDown] public void TearDown() => world.Destroy();

        float MeasureSpeed(PlayerCommand command, float settleSeconds, float sampleSeconds, float dt)
        {
            world.Run(command, settleSeconds, dt);
            Vector3 start = P.transform.position;
            world.Run(command, sampleSeconds, dt);
            Vector3 d = P.transform.position - start;
            d.y = 0f;
            return d.magnitude / sampleSeconds;
        }

        // ------------------------------------------------------------- Ground

        [Test]
        public void Walk_ReachesThreePointFiveMetersPerSecond()
        {
            world.Settle();
            float speed = MeasureSpeed(Move(Vector3.forward), 0.3f, 0.5f, 1f / 60f);
            Measure($"walk measured {speed:F3} m/s");
            Assert.That(speed, Is.EqualTo(3.5f).Within(SpeedTolerance));
        }

        [Test]
        public void Run_ReachesSixMetersPerSecond()
        {
            world.Settle();
            float speed = MeasureSpeed(Move(Vector3.forward, sprint: true), 0.3f, 0.5f, 1f / 60f);
            Measure($"run measured {speed:F3} m/s");
            Assert.That(speed, Is.EqualTo(6f).Within(SpeedTolerance));
        }

        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        public void Walk_AccelerationTakesAboutFiftyMilliseconds(float dt)
        {
            world.Settle();
            float reached = -1f;
            world.Run(Move(Vector3.forward), 0.3f, dt, t =>
            {
                if (reached < 0f && P.HorizontalSpeed >= 3.5f - 1e-3f) reached = t;
            });
            Measure($"dt {dt:F4}: walk speed reached at {reached:F4}s");
            Assert.That(reached, Is.EqualTo(0.05f).Within(dt + 1e-3f));
        }

        [Test]
        public void Diagonal_SpeedEqualsStraightSpeed()
        {
            world.Settle();
            Vector3 diagonal = LocomotionMath.CameraRelativeMove(new Vector2(1f, 1f), 0f);
            float speed = MeasureSpeed(Move(diagonal), 0.3f, 0.5f, 1f / 60f);
            Measure($"diagonal measured {speed:F3} m/s");
            Assert.That(speed, Is.EqualTo(3.5f).Within(SpeedTolerance));
        }

        [Test]
        public void ShiftRelease_ReturnsToWalkWithinPointOneSeconds()
        {
            world.Settle();
            const float dt = 1f / 120f;
            world.Run(Move(Vector3.forward, sprint: true), 0.5f, dt);
            float reached = -1f;
            world.Run(Move(Vector3.forward), 0.3f, dt, t =>
            {
                if (reached < 0f && P.HorizontalSpeed <= 3.5f + 1e-3f) reached = t;
            });
            Measure($"run→walk at {reached:F4}s");
            Assert.That(reached, Is.LessThanOrEqualTo(0.1f + dt));
            Assert.That(P.HorizontalSpeed, Is.EqualTo(3.5f).Within(1e-3f));
        }

        [Test]
        public void SprintWithoutDirection_DoesNotMove()
        {
            world.Settle();
            Vector3 start = P.transform.position;
            world.Run(new PlayerCommand { sprint = true }, 0.5f, 1f / 60f);
            Assert.That(Vector3.Distance(start, P.transform.position), Is.LessThan(1e-3f));
        }

        [Test]
        public void Stop_StopsQuicklyAndKeepsFacing()
        {
            world.Settle();
            const float dt = 1f / 120f;
            world.Run(Move(Vector3.right), 0.5f, dt);
            Assert.That(P.FacingYaw, Is.EqualTo(90f).Within(0.5f));
            float stopped = -1f;
            world.Run(default, 0.2f, dt, t => { if (stopped < 0f && P.HorizontalSpeed < 1e-4f) stopped = t; });
            Vector3 rest = P.transform.position;
            world.Run(default, 0.5f, dt);
            Measure($"stopped after {stopped:F4}s");
            Assert.That(stopped, Is.LessThanOrEqualTo(0.05f + dt));
            Assert.That(Vector3.Distance(rest, P.transform.position), Is.LessThan(1e-3f));
            Assert.That(P.FacingYaw, Is.EqualTo(90f).Within(0.5f));
        }

        [Test]
        public void Ground_180DegreeTurnCompletesWithinPointOneSeconds()
        {
            world.Settle();
            const float dt = 1f / 144f;
            world.Run(Move(Vector3.forward), 0.3f, dt);
            float done = -1f;
            world.Run(Move(Vector3.back), 0.3f, dt, t =>
            {
                if (done < 0f && Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, 180f)) < 0.5f) done = t;
            });
            Measure($"ground 180 turn {done:F4}s");
            Assert.That(done, Is.GreaterThan(0f));
            Assert.That(done, Is.LessThanOrEqualTo(0.1f + dt));
        }

        // ------------------------------------------------------------- Jump

        struct JumpResult { public float apex, rawAirTime, interpolatedAirTime; }

        JumpResult MeasureJump(float dt, PlayerCommand during)
        {
            float startY = P.transform.position.y;
            float apex = 0f, t = 0f, prevY = 0f, prevV = 0f, prevT = 0f;
            var press = during; press.jumpPressed = true;
            P.SetCommand(press);
            P.Simulate(dt);
            t = dt;
            Assert.That(P.IsGrounded, Is.False, "Jump did not start");
            while (!P.IsGrounded && t < 3f)
            {
                prevY = P.transform.position.y - startY;
                prevV = P.VerticalVelocity;
                prevT = t;
                apex = Mathf.Max(apex, prevY);
                P.SetCommand(during);
                P.Simulate(dt);
                t += dt;
            }
            // 마지막 공중 샘플에서 같은 높이에 닿는 시각을 등가속도 식으로 보간한다.
            float g = world.Tuning.Gravity;
            float disc = prevV * prevV + 2f * g * prevY;
            float tCross = prevT + (prevV + Mathf.Sqrt(Mathf.Max(0f, disc))) / g;
            return new JumpResult { apex = apex, rawAirTime = t, interpolatedAirTime = tCross };
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void Jump_HeightAndAirTimeMatchTargetAcrossSimulatedFrameRates(int fps)
        {
            float dt = 1f / fps;
            world.Settle(dt);
            var r = MeasureJump(dt, default);
            Measure($"{fps} fps (fixed dt simulation): apex {r.apex:F4} m, air time raw {r.rawAirTime:F4}s / interpolated {r.interpolatedAirTime:F4}s");
            Assert.That(r.apex, Is.EqualTo(1f).Within(0.03f));
            Assert.That(r.interpolatedAirTime, Is.EqualTo(0.6f).Within(0.6f * 0.03f));
            Assert.That(r.rawAirTime, Is.EqualTo(0.6f).Within(dt + 0.6f * 0.03f));
        }

        [Test]
        public void Jump_HeightIsSameForWalkAndRun()
        {
            world.Settle();
            world.Run(Move(Vector3.forward), 0.3f, 1f / 60f);
            var walk = MeasureJump(1f / 60f, Move(Vector3.forward));
            world.Settle();
            world.Run(Move(Vector3.forward, true), 0.3f, 1f / 60f);
            var run = MeasureJump(1f / 60f, Move(Vector3.forward, true));
            Measure($"walk apex {walk.apex:F4}, run apex {run.apex:F4}");
            Assert.That(walk.apex, Is.EqualTo(run.apex).Within(0.005f));
        }

        PlayerTestWorld CoyoteSetup(out int jumps)
        {
            // 높이 1m 발판, 끝은 z = 0. 발판 위 z = -3에서 시작해 +Z로 걷는다.
            world.Destroy();
            world = Create(new Vector3(0f, 1.05f, -3f));
            world.Box("Ledge", new Vector3(0f, 0.5f, -10f), new Vector3(4f, 1f, 20f));
            world.Settle(0.01f);
            jumps = 0;
            return world;
        }

        int WalkOffAndPressJumpAfter(float secondsAfterLeaving, out float jumpStartY, out float apexRise)
        {
            int jumps = 0;
            P.Jumped += () => jumps++;
            const float dt = 0.01f;
            int guard = 0;
            while (P.IsGrounded && guard++ < 500) { P.SetCommand(Move(Vector3.forward)); P.Simulate(dt); }
            Assert.That(P.IsGrounded, Is.False, "Never left the ledge");
            int steps = Mathf.RoundToInt(secondsAfterLeaving / dt);
            for (int i = 1; i < steps; i++) { P.SetCommand(Move(Vector3.forward)); P.Simulate(dt); }
            P.SetCommand(Move(Vector3.forward, jump: true));
            P.Simulate(dt);
            jumpStartY = P.LastJumpStartY;
            float apex = P.transform.position.y;
            for (int i = 0; i < 100; i++) { P.SetCommand(Move(Vector3.forward)); P.Simulate(dt); apex = Mathf.Max(apex, P.transform.position.y); }
            apexRise = apex - jumpStartY;
            return jumps;
        }

        [Test]
        public void Coyote_JumpAtEightyMillisecondsSucceeds()
        {
            CoyoteSetup(out _);
            int jumps = WalkOffAndPressJumpAfter(0.08f, out float startY, out float rise);
            Measure($"coyote 0.08s: jumps {jumps}, start y {startY:F3}, rise {rise:F4}");
            Assert.That(jumps, Is.EqualTo(1));
            Assert.That(rise, Is.EqualTo(1f).Within(0.03f));
        }

        [Test]
        public void Coyote_JumpAtHundredTwentyMillisecondsFails()
        {
            CoyoteSetup(out _);
            int jumps = WalkOffAndPressJumpAfter(0.12f, out _, out _);
            Assert.That(jumps, Is.EqualTo(0));
        }

        [Test]
        public void Coyote_CannotAddJumpAfterJumping()
        {
            world.Settle();
            int jumps = 0;
            P.Jumped += () => jumps++;
            const float dt = 0.01f;
            world.Run(Move(Vector3.forward, jump: true), 0.05f, dt);
            world.Run(Move(Vector3.forward, jump: true), 0.01f, dt); // 공중 0.05초에 다시 누름
            Assert.That(jumps, Is.EqualTo(1));
        }

        [Test]
        public void Jump_PressBeforeLandingIsNotBufferedAndHoldDoesNotRepeat()
        {
            world.Settle();
            int jumps = 0;
            P.Jumped += () => jumps++;
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.zero, jump: true), 0.55f, dt); // 점프, 착지 직전까지
            Assert.That(P.IsGrounded, Is.False);
            world.Run(Move(Vector3.zero, jump: true), dt, dt);  // 착지 약 0.05초 전 입력
            // 키를 계속 누르고 있음 = 새 입력 없음. 착지 후에도 다시 점프하지 않아야 한다.
            bool landed = false;
            world.Run(default, 0.5f, dt, _ => { if (P.IsGrounded) landed = true; else if (landed) Assert.Fail("Jumped again after landing"); });
            Assert.That(landed, Is.True);
            Assert.That(jumps, Is.EqualTo(1));
            // 착지 후 새로 누르면 점프한다.
            world.Run(Move(Vector3.zero, jump: true), dt, dt);
            Assert.That(jumps, Is.EqualTo(2));
        }

        [Test]
        public void Jump_StopsRisingAtCeiling()
        {
            // 천장 아래면을 머리 위 0.2m에 둔다(캡슐 높이 기준, DD-028 이전에는 1.6m).
            float ceilingBottom = P.GetComponent<CharacterController>().height + 0.2f;
            world.Box("Ceiling", new Vector3(0f, ceilingBottom + 0.15f, 0f), new Vector3(4f, 0.3f, 4f));
            world.Settle();
            float maxY = 0f, airTime = 0f;
            const float dt = 1f / 120f;
            world.Run(Move(Vector3.zero, jump: true), dt, dt);
            while (!P.IsGrounded && airTime < 2f)
            {
                world.Run(default, dt, dt);
                airTime += dt;
                maxY = Mathf.Max(maxY, P.transform.position.y);
            }
            Measure($"ceiling {ceilingBottom:F2}m: max foot y {maxY:F3}, air time {airTime:F3}s");
            Assert.That(maxY, Is.LessThan(0.2f + 0.05f));
            Assert.That(airTime, Is.LessThan(0.45f), "Should fall right after hitting the ceiling");
        }

        // ------------------------------------------------------------- Air

        [Test]
        public void Air_RunJumpKeepsSixMetersPerSecondWithoutInput()
        {
            world.Settle();
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.forward, true), 0.5f, dt);
            world.Run(Move(Vector3.forward, true, jump: true), dt, dt);
            float min = float.MaxValue, max = 0f;
            Vector3 start = P.transform.position; float time = 0f;
            while (!P.IsGrounded && time < 1f)
            {
                world.Run(default, dt, dt);
                time += dt;
                if (!P.IsGrounded) { min = Mathf.Min(min, P.HorizontalSpeed); max = Mathf.Max(max, P.HorizontalSpeed); }
            }
            Vector3 d = P.transform.position - start; d.y = 0f;
            Measure($"run jump: speed {min:F3}~{max:F3} m/s, displacement speed {d.magnitude / time:F3} m/s");
            Assert.That(min, Is.EqualTo(6f).Within(SpeedTolerance));
            Assert.That(max, Is.EqualTo(6f).Within(SpeedTolerance));
            Assert.That(d.magnitude / time, Is.EqualTo(6f).Within(SpeedTolerance));
        }

        [Test]
        public void Air_WalkJumpKeepsTakeoffSpeed_AndIgnoresShift()
        {
            world.Settle();
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.forward), 0.5f, dt);
            world.Run(Move(Vector3.forward, jump: true), dt, dt);
            float max = 0f, min = float.MaxValue;
            for (int i = 0; i < 30 && !P.IsGrounded; i++)
            {
                // 전반은 입력 해제, 후반은 Shift+전진: 둘 다 3.5 유지
                world.Run(i < 15 ? default : Move(Vector3.forward, sprint: true), dt, dt);
                if (!P.IsGrounded) { max = Mathf.Max(max, P.HorizontalSpeed); min = Mathf.Min(min, P.HorizontalSpeed); }
            }
            Measure($"walk jump speed {min:F3}~{max:F3}");
            Assert.That(min, Is.EqualTo(3.5f).Within(SpeedTolerance));
            Assert.That(max, Is.EqualTo(3.5f).Within(SpeedTolerance));
        }

        [Test]
        public void Air_StandingJumpAcceleratesOnlyToThreePointFive()
        {
            world.Settle();
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.zero, jump: true), dt, dt);
            float max = 0f;
            for (int i = 0; i < 40 && !P.IsGrounded; i++)
            {
                world.Run(Move(Vector3.right, sprint: true), dt, dt);
                if (!P.IsGrounded) max = Mathf.Max(max, P.HorizontalSpeed);
            }
            Measure($"standing jump max air speed {max:F3}");
            Assert.That(max, Is.EqualTo(3.5f).Within(SpeedTolerance));
        }

        [TestCase(90f)]
        [TestCase(180f)]
        public void Air_TurnMeasurement(float angle)
        {
            world.Settle();
            const float dt = 1f / 144f;
            world.Run(Move(Vector3.forward, true), 0.5f, dt);
            world.Run(Move(Vector3.forward, true, jump: true), dt, dt);
            Vector3 input = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            float t = 0f, aligned = -1f, minSpeed = float.MaxValue, maxSpeed = 0f, maxAccel = 0f, maxFacingError = 0f;
            Vector3 prevV = P.HorizontalVelocity;
            while (!P.IsGrounded && t < 1f)
            {
                world.Run(Move(input, sprint: false), dt, dt);
                t += dt;
                if (P.IsGrounded) break;
                Vector3 v = P.HorizontalVelocity;
                minSpeed = Mathf.Min(minSpeed, v.magnitude);
                maxSpeed = Mathf.Max(maxSpeed, v.magnitude);
                maxAccel = Mathf.Max(maxAccel, (v - prevV).magnitude / dt);
                prevV = v;
                if (aligned < 0f && Vector3.Angle(v, input) <= 1f) aligned = t;
                if (t > 0.05f) maxFacingError = Mathf.Max(maxFacingError, Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, LocomotionMath.YawOf(v))));
            }
            Measure($"air {angle}° turn at 6 m/s: aligned at {aligned:F3}s (air time {t:F3}s), speed {minSpeed:F3}~{maxSpeed:F3} m/s, max accel {maxAccel:F2} m/s², max facing error {maxFacingError:F2}°");
            Assert.That(minSpeed, Is.EqualTo(6f).Within(SpeedTolerance));
            Assert.That(maxSpeed, Is.EqualTo(6f).Within(SpeedTolerance));
            Assert.That(maxAccel, Is.LessThanOrEqualTo(world.Tuning.AirAcceleration * 1.02f));
            Assert.That(aligned, Is.GreaterThan(0f), "Did not finish turning before landing");
            Assert.That(maxFacingError, Is.LessThan(5f), "Body should face actual horizontal velocity in the air");
        }

        // ------------------------------------------------------------- Terrain

        [TestCase(0.2f, true)]
        [TestCase(0.3f, true)]
        [TestCase(0.4f, false)]
        public void Step_ClimbsOnlyUpToStepOffset(float height, bool climbs)
        {
            world.Box("Step", new Vector3(0f, height / 2f, 2.5f), new Vector3(3f, height, 2f));
            world.Settle();
            float maxY = 0f;
            world.Run(Move(Vector3.forward), 1.2f, 1f / 60f, _ => maxY = Mathf.Max(maxY, P.transform.position.y));
            Measure($"step {height}: max y {maxY:F3}, z {P.transform.position.z:F3}");
            if (climbs) Assert.That(maxY, Is.EqualTo(height).Within(0.03f));
            else Assert.That(maxY, Is.LessThan(0.05f));
        }

        [TestCase(30f, true)]
        [TestCase(45f, true)]
        [TestCase(50f, false)]
        public void Slope_ClimbsUpToSlopeLimit(float angle, bool climbs)
        {
            float length = 8f;
            var rot = Quaternion.Euler(-angle, 0f, 0f);
            float a = angle * Mathf.Deg2Rad;
            Vector3 topCenter = new Vector3(0f, length * Mathf.Sin(a) / 2f, 1f + length * Mathf.Cos(a) / 2f);
            world.Box("Ramp", topCenter - rot * Vector3.up * 0.2f, new Vector3(3f, 0.4f, length), rot);
            world.Settle();
            float y = 0f;
            world.Run(Move(Vector3.forward), 3f, 1f / 60f, _ => y = Mathf.Max(y, P.transform.position.y));
            Measure($"slope {angle}: max y {y:F3}");
            if (climbs) Assert.That(y, Is.GreaterThan(1.5f));
            else Assert.That(y, Is.LessThan(0.5f));
        }

        [Test]
        public void Wall_NoPenetrationOrJitter()
        {
            world.Box("Wall", new Vector3(0f, 1.5f, 3f), new Vector3(6f, 3f, 1f)); // 앞면 z = 2.5
            world.Settle();
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.forward, true), 1f, dt);
            float minZ = float.MaxValue, maxZ = float.MinValue;
            world.Run(Move(Vector3.forward, true), 1f, dt, _ =>
            {
                minZ = Mathf.Min(minZ, P.transform.position.z);
                maxZ = Mathf.Max(maxZ, P.transform.position.z);
            });
            Measure($"wall: z {minZ:F4}~{maxZ:F4}");
            Assert.That(maxZ, Is.LessThanOrEqualTo(2.5f - world.Tuning.radius + 0.001f));
            Assert.That(maxZ - minZ, Is.LessThan(0.005f));
            Assert.That(P.transform.position.y, Is.LessThan(0.05f));
        }

        [Test]
        public void Wall_AirSpeedDoesNotAccumulateIntoWall()
        {
            world.Box("Wall", new Vector3(0f, 1.5f, 1.5f), new Vector3(6f, 3f, 1f));
            world.Settle();
            const float dt = 1f / 60f;
            world.Run(Move(Vector3.forward, true), 0.3f, dt);
            world.Run(Move(Vector3.forward, true, jump: true), dt, dt);
            world.Run(Move(Vector3.forward), 0.2f, dt);
            Assert.That(P.HorizontalSpeed, Is.LessThan(0.5f), "Velocity into the wall should be removed in the air");
        }

        [UnityTest]
        public IEnumerator DevRespawn_ResetsStateAndControlWorks()
        {
            world.Destroy();
            world = Create(new Vector3(150f, 0f, 0f)); // 지면 밖에서 시작해 추락
            var respawnGo = new GameObject("DevFallRespawn");
            world.Track(respawnGo);
            var respawn = respawnGo.AddComponent<DevFallRespawn>();
            const float dt = 1f / 60f;
            for (int i = 0; i < 300 && respawn.RespawnCount == 0; i++)
            {
                P.SetCommand(Move(Vector3.forward, true));
                P.Simulate(dt);
                yield return null; // DevFallRespawn.LateUpdate 실행
            }
            Assert.That(respawn.RespawnCount, Is.EqualTo(1));
            Assert.That(P.HorizontalSpeed, Is.EqualTo(0f));
            Assert.That(P.VerticalVelocity, Is.EqualTo(0f));
            Assert.That(Vector3.Distance(P.transform.position, Vector3.zero), Is.LessThan(0.01f));
            world.Settle();
            Assert.That(P.IsGrounded, Is.True);
            float speed = MeasureSpeed(Move(Vector3.forward), 0.3f, 0.5f, dt);
            Assert.That(speed, Is.EqualTo(3.5f).Within(SpeedTolerance));
            int jumps = 0; P.Jumped += () => jumps++;
            world.Run(Move(Vector3.zero, jump: true), dt, dt);
            Assert.That(jumps, Is.EqualTo(1));
        }
    }
}
