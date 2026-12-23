using System.Collections.Generic;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using static AlicesLastHope.Tests.PlayMode.PlayerTestWorld;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 계단 하강 회귀, 이동 방향 방식, 조작감 비교 프리셋 측정. 고정 dt 시뮬레이션이다.
    /// </summary>
    public sealed class PlayerStairsAndPresetTests
    {
        PlayerTestWorld world;
        PlayerController P => world.Player;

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

        // ------------------------------------------------------------- Stairs

        [TestCase(0.2f, false)]
        [TestCase(0.2f, true)]
        [TestCase(0.3f, false)]
        [TestCase(0.3f, true)]
        public void StairDescent_StaysGroundedWithoutLandingEvents(float rise, bool sprint)
        {
            const int count = 5;
            Recreate(new Vector3(0f, rise * count + 0.05f, -1f));
            float end = world.StairsDown(rise, count, 0.6f);
            world.Settle(1f / 60f);
            int landed = 0, airborneFrames = 0, jumps = 0;
            P.Landed += () => landed++;
            P.Jumped += () => jumps++;
            const float dt = 1f / 60f;
            for (int i = 0; i < 240 && P.transform.position.z < end + 1.5f; i++)
            {
                P.SetCommand(Move(Vector3.forward, sprint));
                P.Simulate(dt);
                if (!P.IsGrounded) airborneFrames++;
            }
            Measure($"stairs {rise}m x{count} {(sprint ? "run" : "walk")}: airborne frames {airborneFrames}, landed {landed}, snaps {P.SnapCount}, end y {P.transform.position.y:F3}, speed {P.HorizontalSpeed:F3}");
            Assert.That(airborneFrames, Is.EqualTo(0));
            Assert.That(landed, Is.EqualTo(0));
            Assert.That(jumps, Is.EqualTo(0));
            Assert.That(P.transform.position.y, Is.EqualTo(0f).Within(0.01f));
            Assert.That(P.HorizontalSpeed, Is.EqualTo(sprint ? 6f : 3.5f).Within(0.05f));
        }

        [Test]
        public void StairDescent_SameAt30And144SimulatedFps()
        {
            foreach (float dt in new[] { 1f / 30f, 1f / 144f })
            {
                Recreate(new Vector3(0f, 1.55f, -1f));
                float end = world.StairsDown(0.3f, 5, 0.6f);
                world.Settle(dt);
                int airborne = 0;
                for (int i = 0; i < 2f / dt && P.transform.position.z < end + 1.5f; i++)
                {
                    P.SetCommand(Move(Vector3.forward));
                    P.Simulate(dt);
                    if (!P.IsGrounded) airborne++;
                }
                Measure($"stairs 0.3m at dt {dt:F4}: airborne frames {airborne}, end y {P.transform.position.y:F3}");
                Assert.That(airborne, Is.EqualTo(0));
                Assert.That(P.transform.position.y, Is.EqualTo(0f).Within(0.01f));
            }
        }

        [TestCase(0.5f)]
        [TestCase(1.0f)]
        public void LedgeDeeperThanSnapDistance_IsARealFall(float height)
        {
            Recreate(new Vector3(0f, height + 0.05f, -2f));
            world.Box("Ledge", new Vector3(0f, height / 2f, -3f), new Vector3(3f, height, 6f)); // 끝 z = 0
            world.Settle(1f / 60f);
            int landed = 0;
            P.Landed += () => landed++;
            bool wentAirborne = false;
            float minVertical = 0f;
            for (int i = 0; i < 120; i++)
            {
                P.SetCommand(Move(Vector3.forward));
                P.Simulate(1f / 60f);
                if (!P.IsGrounded) wentAirborne = true;
                minVertical = Mathf.Min(minVertical, P.VerticalVelocity);
            }
            Measure($"ledge {height}m: airborne {wentAirborne}, landed {landed}, min vertical speed {minVertical:F2}, snaps {P.SnapCount}");
            Assert.That(wentAirborne, Is.True);
            Assert.That(landed, Is.EqualTo(1));
            Assert.That(P.SnapCount, Is.EqualTo(0));
        }

        [Test]
        public void JumpFromStairs_IsNotSnappedDown()
        {
            Recreate(new Vector3(0f, 1.55f, -1f));
            world.StairsDown(0.3f, 5, 0.6f);
            world.Settle(1f / 60f);
            world.Run(Move(Vector3.forward), 0.5f, 1f / 60f); // 계단 중간
            float startY = P.transform.position.y;
            P.SetCommand(Move(Vector3.forward, jump: true));
            P.Simulate(1f / 120f);
            int snapsBefore = P.SnapCount;
            float apex = startY;
            while (!P.IsGrounded)
            {
                P.SetCommand(Move(Vector3.forward));
                P.Simulate(1f / 120f);
                apex = Mathf.Max(apex, P.transform.position.y);
            }
            Measure($"jump on stairs: rise {apex - startY:F3}m, snaps during air {P.SnapCount - snapsBefore}");
            Assert.That(apex - startY, Is.EqualTo(1f).Within(0.03f));
            Assert.That(P.SnapCount, Is.EqualTo(snapsBefore));
        }

        [TestCase(30f)]
        [TestCase(45f)]
        public void SlopeDescent_StaysGrounded(float angle)
        {
            float length = 8f, a = angle * Mathf.Deg2Rad;
            float rise = length * Mathf.Sin(a), run = length * Mathf.Cos(a);
            Recreate(new Vector3(0f, rise + 0.05f, -1.5f));
            var rot = Quaternion.Euler(angle, 0f, 0f); // +Z로 내려감
            Vector3 topCenter = new Vector3(0f, rise / 2f, run / 2f);
            world.Box("Ramp", topCenter - rot * Vector3.up * 0.2f, new Vector3(3f, 0.4f, length), rot);
            world.Box("Top", new Vector3(0f, rise / 2f, -1.5f), new Vector3(3f, rise, 3f));
            world.Settle(1f / 60f);
            int airborne = 0;
            world.Run(Move(Vector3.forward, true), 3f, 1f / 60f, _ => { if (!P.IsGrounded) airborne++; });
            Measure($"slope {angle} descent (run): airborne frames {airborne}, end y {P.transform.position.y:F3}");
            Assert.That(airborne, Is.EqualTo(0));
            Assert.That(P.transform.position.y, Is.LessThan(0.05f));
        }

        // ------------------------------------------------------------- Direction mode

        [TestCase(false)]
        [TestCase(true)]
        public void Reverse_DirectionModeMeasurement(bool followsFacing)
        {
            world.Tuning.moveDirectionFollowsFacing = followsFacing;
            world.Settle();
            const float dt = 1f / 144f;
            world.Run(Move(Vector3.forward), 0.5f, dt);
            float minSpeed = float.MaxValue, maxMisalign = 0f, velocityAligned = -1f, bodyAligned = -1f;
            Vector3 start = P.transform.position;
            float forwardOvershoot = 0f;
            world.Run(Move(Vector3.back), 0.4f, dt, t =>
            {
                Vector3 v = P.HorizontalVelocity;
                minSpeed = Mathf.Min(minSpeed, v.magnitude);
                forwardOvershoot = Mathf.Max(forwardOvershoot, P.transform.position.z - start.z);
                if (v.sqrMagnitude > 1e-4f)
                    maxMisalign = Mathf.Max(maxMisalign, Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, LocomotionMath.YawOf(v))));
                if (velocityAligned < 0f && Vector3.Angle(v, Vector3.back) < 1f) velocityAligned = t;
                if (bodyAligned < 0f && Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, 180f)) < 1f) bodyAligned = t;
            });
            Measure($"reverse ({(followsFacing ? "follow facing" : "instant")}): velocity aligned {velocityAligned:F3}s, body aligned {bodyAligned:F3}s, min speed {minSpeed:F3}, max body/velocity misalignment {maxMisalign:F1}°, forward travel after input {forwardOvershoot:F3}m");
            Assert.That(minSpeed, Is.EqualTo(3.5f).Within(0.05f));
            Assert.That(bodyAligned, Is.LessThanOrEqualTo(0.1f + dt));
            if (followsFacing) Assert.That(maxMisalign, Is.LessThan(2f));
            else Assert.That(velocityAligned, Is.LessThanOrEqualTo(dt + 1e-4f));
        }

        // ------------------------------------------------------------- Presets

        static readonly string[] PresetPaths =
        {
            "Assets/_Game/Data/Player/PlayerMovementTuning.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Balanced.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Smooth.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset",
        };

        static PlayerMovementTuning LoadPreset(string path)
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(path);
            Assert.That(asset, Is.Not.Null, path);
            return Object.Instantiate(asset); // 측정 중 에셋을 바꾸지 않도록 복사본 사용
#else
            Assert.Ignore("Editor only");
            return null;
#endif
        }

        [TestCaseSource(nameof(PresetPaths))]
        public void Preset_Measurements(string path)
        {
            var tuning = LoadPreset(path);
            world.Track(tuning);
            Assert.That(tuning.Validate(), Is.Empty);
            P.SetTuning(tuning);
            const float dt = 1f / 144f;
            var log = new List<string> { System.IO.Path.GetFileNameWithoutExtension(path) };

            // 걷기·달리기 속도, 가속·감속 시간
            world.Settle(dt);
            float accel = -1f;
            world.Run(Move(Vector3.forward), 0.6f, dt, t => { if (accel < 0f && P.HorizontalSpeed >= tuning.walkSpeed - 1e-3f) accel = t; });
            float walk = P.HorizontalSpeed;
            float decel = -1f;
            world.Run(default, 0.5f, dt, t => { if (decel < 0f && P.HorizontalSpeed < 1e-3f) decel = t; });
            world.Run(Move(Vector3.forward, true), 0.6f, dt);
            float run = P.HorizontalSpeed;
            float stopFromRun = -1f;
            Vector3 stopStart = P.transform.position;
            world.Run(default, 0.5f, dt, t => { if (stopFromRun < 0f && P.HorizontalSpeed < 1e-3f) stopFromRun = t; });
            log.Add($"walk {walk:F3} run {run:F3} m/s, 0→walk {accel:F3}s, walk→0 {decel:F3}s, run→0 {stopFromRun:F3}s");
            Assert.That(walk, Is.EqualTo(tuning.walkSpeed).Within(0.05f));
            Assert.That(tuning.walkSpeed, Is.EqualTo(path == PresetPaths[3] ? 1.8f : 3.5f), "Step 16 changes only the game preset");
            Assert.That(run, Is.EqualTo(6f).Within(0.05f));
            if (path == PresetPaths[3])
            {
                // 걷기 감속을 부드럽게 해도 달리다 멈추는 거리는 이전(0.21초, 0.62m)과 비슷해야 한다. 걷기 1.8m/s에서 0.31초(2.4에서 0.29초), 거리는 같다.
                Measure($"run stop {stopFromRun:F3}s, {Vector3.Distance(P.transform.position, stopStart):F3}m");
                Assert.That(stopFromRun, Is.LessThan(0.32f), "run stop time");
                Assert.That(Vector3.Distance(P.transform.position, stopStart), Is.LessThan(0.8f), "run stop distance");
            }
            Assert.That(accel, Is.EqualTo(tuning.walkAccelTime).Within(dt + 1e-3f));
            Assert.That(decel, Is.EqualTo(tuning.walkDecelTime).Within(dt + 1e-3f));

            // 지상 180도 회전
            world.Run(Move(Vector3.forward), 0.5f, dt);
            float turn = -1f;
            world.Run(Move(Vector3.back), 0.6f, dt, t => { if (turn < 0f && Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, 180f)) < 0.5f) turn = t; });
            log.Add($"ground 180 turn {turn:F3}s (moveDirectionFollowsFacing {tuning.moveDirectionFollowsFacing})");
            Assert.That(turn, Is.EqualTo(tuning.turn180Time).Within(dt + 1e-3f));
            world.Run(default, 0.5f, dt);

            // 점프 높이·체공·수평 거리
            foreach (bool sprint in new[] { false, true })
            {
                world.Run(Move(Vector3.forward, sprint), 0.6f, dt);
                float y0 = P.transform.position.y, z0 = P.transform.position.z, apex = 0f, air = 0f;
                P.SetCommand(Move(Vector3.forward, sprint, true));
                P.Simulate(dt);
                air = dt;
                while (!P.IsGrounded && air < 3f)
                {
                    P.SetCommand(Move(Vector3.forward, sprint));
                    P.Simulate(dt);
                    air += dt;
                    apex = Mathf.Max(apex, P.transform.position.y - y0);
                }
                float distance = P.transform.position.z - z0;
                log.Add($"{(sprint ? "run" : "walk")} jump: apex {apex:F3}m, air {air:F3}s, horizontal {distance:F2}m");
                Assert.That(apex, Is.EqualTo(1f).Within(0.03f));
                Assert.That(air, Is.EqualTo(tuning.jumpAirTime).Within(tuning.jumpAirTime * 0.03f + dt));
                world.Run(default, 0.5f, dt);
            }

            // 공중 방향 전환(달리기 점프 6m/s)
            foreach (float angle in new[] { 90f, 180f })
            {
                world.Run(Move(Vector3.forward, true), 0.6f, dt);
                world.Run(Move(Vector3.forward, true, true), dt, dt);
                Vector3 input = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                float t = 0f, aligned = -1f, maxAngle = 0f;
                while (!P.IsGrounded && t < 3f)
                {
                    world.Run(Move(input), dt, dt);
                    t += dt;
                    if (P.IsGrounded) break;
                    float a = Vector3.Angle(P.HorizontalVelocity, Vector3.forward);
                    maxAngle = Mathf.Max(maxAngle, a);
                    if (aligned < 0f && Vector3.Angle(P.HorizontalVelocity, input) <= 1f) aligned = t;
                }
                log.Add($"air {angle}° turn: {(aligned > 0f ? $"aligned at {aligned:F3}s" : $"not finished, turned {maxAngle:F0}° before landing")} (air accel {tuning.AirAcceleration:F1} m/s²)");
                // 공중 가속이 A와 같은 35m/s²이면 A처럼 체공 중에 방향 전환을 끝내야 한다.
                if (tuning.AirAcceleration >= 35f - 1e-3f) Assert.That(aligned, Is.GreaterThan(0f), $"air {angle} turn should finish before landing");
                world.Run(default, 0.5f, dt);
            }

            Measure(string.Join(" | ", log));
        }

        [Test]
        public void OriginalPreset_KeepsApprovedValues()
        {
            var t = LoadPreset(PresetPaths[0]);
            world.Track(t);
            Assert.That(t.walkAccelTime, Is.EqualTo(0.05f));
            Assert.That(t.walkDecelTime, Is.EqualTo(0.05f));
            Assert.That(t.turn180Time, Is.EqualTo(0.1f));
            Assert.That(t.jumpAirTime, Is.EqualTo(0.6f));
            Assert.That(t.moveDirectionFollowsFacing, Is.False);
        }

        [Test]
        public void CandidatePreset_HasRequestedValues()
        {
            var d = LoadPreset(PresetPaths[3]);
            world.Track(d);
            Assert.That(d.Validate(), Is.Empty);
            Assert.That(d.walkSpeed, Is.EqualTo(1.8f));
            Assert.That(d.runSpeed, Is.EqualTo(6f));
            Assert.That(d.walkAccelTime, Is.EqualTo(0.14f).Within(1e-5f));
            Assert.That(d.walkDecelTime, Is.EqualTo(0.16f).Within(1e-5f));
            Assert.That(d.turn180Time, Is.EqualTo(0.22f).Within(1e-5f));
            Assert.That(d.jumpHeight, Is.EqualTo(1f));
            Assert.That(d.jumpAirTime, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(d.moveDirectionFollowsFacing, Is.False);
            Assert.That(d.useIndependentAirAcceleration, Is.True);
            Assert.That(d.AirAcceleration, Is.EqualTo(35f).Within(1e-3f));
            Assert.That(d.groundSnapDistance, Is.EqualTo(0.35f).Within(1e-5f));
        }

        [Test]
        public void ExistingPresets_KeepApprovedAirAccelerationRule()
        {
            float[] expected = { 35f, 17.5f, 3.5f / 0.15f * 0.5f };
            for (int i = 0; i < 3; i++)
            {
                var t = LoadPreset(PresetPaths[i]);
                world.Track(t);
                Assert.That(t.useIndependentAirAcceleration, Is.False, PresetPaths[i]);
                Assert.That(t.airAccelRatio, Is.EqualTo(0.5f), PresetPaths[i]);
                Assert.That(t.AirAcceleration, Is.EqualTo(expected[i]).Within(1e-3f), PresetPaths[i]);
            }
            var fresh = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            world.Track(fresh);
            Assert.That(fresh.useIndependentAirAcceleration, Is.False);
            Assert.That(fresh.AirAcceleration, Is.EqualTo(fresh.GroundAcceleration * 0.5f).Within(1e-3f));
        }

        /// <summary>
        /// 즉시 방향 전환에서 몸과 이동 방향이 얼마나 오래 어긋나는지 측정한다. 몸이 이동 방향의 반대(90도 초과)를 보는 시간이
        /// 회전 시간의 절반 정도로 짧아야 뒤로 미끄러지는 인상이 줄어든다.
        /// </summary>
        [TestCase(0, 180f)]
        [TestCase(0, 90f)]
        [TestCase(3, 180f)]
        [TestCase(3, 90f)]
        [TestCase(3, 135f)]
        public void InstantTurn_BodyVelocityMisalignment(int presetIndex, float angle)
        {
            var tuning = LoadPreset(PresetPaths[presetIndex]);
            world.Track(tuning);
            P.SetTuning(tuning);
            world.Settle();
            const float dt = 1f / 144f;
            world.Run(Move(Vector3.forward), 0.5f, dt);
            Vector3 input = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            float maxMisalign = 0f, over90 = 0f, over45 = 0f, bodyAligned = -1f, minSpeed = float.MaxValue;
            world.Run(Move(input), 0.5f, dt, t =>
            {
                Vector3 v = P.HorizontalVelocity;
                minSpeed = Mathf.Min(minSpeed, v.magnitude);
                float m = Mathf.Abs(Mathf.DeltaAngle(P.FacingYaw, LocomotionMath.YawOf(v)));
                maxMisalign = Mathf.Max(maxMisalign, m);
                if (m > 90f) over90 += dt;
                if (m > 45f) over45 += dt;
                if (bodyAligned < 0f && m < 1f) bodyAligned = t;
            });
            Measure($"instant turn {angle}° ({tuning.name.Replace("(Clone)", "")}, turn180 {tuning.turn180Time}s): body aligned {bodyAligned:F3}s, max misalignment {maxMisalign:F1}°, time >90° {over90:F3}s, time >45° {over45:F3}s, min speed {minSpeed:F2}");
            float expectedTurn = tuning.turn180Time * angle / 180f;
            Assert.That(bodyAligned, Is.EqualTo(expectedTurn).Within(2f * dt + 1e-3f));
            Assert.That(over90, Is.LessThanOrEqualTo(Mathf.Max(0f, (angle - 90f) / 180f * tuning.turn180Time) + 2f * dt));
        }

        // ------------------------------------------------------------- Snap threshold and default preset D

        /// <summary>
        /// 실제로 계단처럼 붙어 내려가는 최대 턱 높이를 측정한다. groundSnapDistance(0.35m)는 "마지막으로 서 있던 면"에서
        /// 잰 추가 하강 거리라서, 캡슐 아래 반구가 모서리를 굴러 넘어가며 서 있는 판정으로 내려간 높이만큼 실제 한계가 더 크다.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void LedgeDrop_SnapThresholdMeasurement(bool sprint)
        {
            var results = new List<string>();
            float lastSnapped = 0f, firstFall = -1f;
            for (float h = 0.30f; h <= 0.501f; h += 0.02f)
            {
                Recreate(new Vector3(0f, h + 0.05f, -2f));
                world.Box("Ledge", new Vector3(0f, h / 2f, -3f), new Vector3(3f, h, 6f)); // 끝 z = 0
                world.Settle(1f / 60f);
                bool airborne = false;
                for (int i = 0; i < 90; i++)
                {
                    P.SetCommand(Move(Vector3.forward, sprint));
                    P.Simulate(1f / 60f);
                    if (!P.IsGrounded) airborne = true;
                }
                results.Add($"{h:F2}:{(airborne ? "fall" : "snap")}");
                if (!airborne) lastSnapped = h;
                else if (firstFall < 0f) firstFall = h;
            }
            Measure($"ledge snap threshold ({(sprint ? "run" : "walk")}, groundSnapDistance {world.Tuning.groundSnapDistance}m, radius {world.Tuning.radius}m): {string.Join(" ", results)}");
            Assert.That(lastSnapped, Is.GreaterThanOrEqualTo(0.30f), "a 0.3m step must be walked down");
            Assert.That(firstFall, Is.GreaterThan(0f).And.LessThanOrEqualTo(0.50f), "a 0.5m ledge must be a real fall");
        }

        /// <summary>현재 개발 기준값(D)으로 계단·실제 낙하·코요테 타임이 유지되는지 확인한다.</summary>
        [Test]
        public void DefaultPresetD_StairsLedgeAndCoyote()
        {
            PlayerMovementTuning Use()
            {
                var d = LoadPreset(PresetPaths[3]);
                world.Track(d);
                P.SetTuning(d);
                return d;
            }

            // 계단 0.3m 달리기 하강: 공중 판정 없음
            Recreate(new Vector3(0f, 1.55f, -1f));
            Use();
            float end = world.StairsDown(0.3f, 5, 0.6f);
            world.Settle(1f / 60f);
            int airborne = 0;
            for (int i = 0; i < 240 && P.transform.position.z < end + 1.5f; i++)
            {
                P.SetCommand(Move(Vector3.forward, true));
                P.Simulate(1f / 60f);
                if (!P.IsGrounded) airborne++;
            }
            Assert.That(airborne, Is.EqualTo(0), "stairs");

            // 0.5m 발판 끝: 실제 낙하
            Recreate(new Vector3(0f, 0.55f, -2f));
            Use();
            world.Box("Ledge", new Vector3(0f, 0.25f, -3f), new Vector3(3f, 0.5f, 6f));
            world.Settle(1f / 60f);
            bool fell = false;
            for (int i = 0; i < 90; i++) { P.SetCommand(Move(Vector3.forward)); P.Simulate(1f / 60f); fell |= !P.IsGrounded; }
            Assert.That(fell, Is.True, "ledge");
            Assert.That(P.SnapCount, Is.EqualTo(0));

            // 코요테 타임 0.1초: 0.08초 성공, 0.12초 실패
            foreach (float after in new[] { 0.08f, 0.12f })
            {
                Recreate(new Vector3(0f, 1.05f, -3f));
                var d = Use();
                Assert.That(d.coyoteTime, Is.EqualTo(0.1f));
                world.Box("Ledge", new Vector3(0f, 0.5f, -10f), new Vector3(4f, 1f, 20f));
                world.Settle(0.01f);
                int jumps = 0;
                P.Jumped += () => jumps++;
                int guard = 0;
                while (P.IsGrounded && guard++ < 500) { P.SetCommand(Move(Vector3.forward)); P.Simulate(0.01f); }
                int steps = Mathf.RoundToInt(after / 0.01f);
                for (int i = 1; i < steps; i++) { P.SetCommand(Move(Vector3.forward)); P.Simulate(0.01f); }
                P.SetCommand(Move(Vector3.forward, jump: true));
                P.Simulate(0.01f);
                Assert.That(jumps, Is.EqualTo(after < 0.1f ? 1 : 0), $"coyote {after}s");
            }
            Measure("default preset D: stairs airborne 0, 0.5m ledge falls, coyote 0.08s ok / 0.12s refused");
        }
    }
}
