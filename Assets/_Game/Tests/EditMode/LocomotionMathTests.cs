using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    public sealed class LocomotionMathTests
    {
        PlayerMovementTuning tuning;
        PlayerCameraTuning cameraTuning;

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            cameraTuning = ScriptableObject.CreateInstance<PlayerCameraTuning>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(tuning);
            Object.DestroyImmediate(cameraTuning);
        }

        [Test]
        public void Jump_GravityAndLaunchVelocity_FromHeightAndAirTime()
        {
            Assert.That(JumpMath.Gravity(1f, 0.6f), Is.EqualTo(22.2222f).Within(1e-3f));
            Assert.That(JumpMath.LaunchVelocity(1f, 0.6f), Is.EqualTo(6.6667f).Within(1e-3f));
            // 해석해 검증: v0²/(2g) = h, 2·v0/g = T
            float g = tuning.Gravity, v0 = tuning.JumpVelocity;
            Assert.That(v0 * v0 / (2f * g), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(2f * v0 / g, Is.EqualTo(0.6f).Within(1e-4f));
        }

        [TestCase(0f, 0f, 1f, 0f, 0f, 1f)]      // W, 카메라 북쪽 → +Z
        [TestCase(0f, -1f, 0f, -1f, 0f, 0f)]    // A → 화면 왼쪽(-X)
        [TestCase(0f, 0f, -1f, 0f, 0f, -1f)]    // S → 카메라 쪽(-Z)
        [TestCase(90f, 0f, 1f, 1f, 0f, 0f)]     // 카메라가 +X를 보면 W → +X
        [TestCase(180f, 1f, 0f, -1f, 0f, 0f)]   // 카메라가 -Z를 보면 D → -X
        public void CameraRelativeMove_UsesCameraYaw(float yaw, float ix, float iy, float ex, float ey, float ez)
        {
            Vector3 move = LocomotionMath.CameraRelativeMove(new Vector2(ix, iy), yaw);
            Assert.That(Vector3.Distance(move, new Vector3(ex, ey, ez)), Is.LessThan(1e-4f), move.ToString());
        }

        [Test]
        public void CameraRelativeMove_DiagonalIsNormalized()
        {
            Vector3 move = LocomotionMath.CameraRelativeMove(new Vector2(1f, 1f), 37f);
            Assert.That(move.magnitude, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(move.y, Is.EqualTo(0f));
        }

        [Test]
        public void CameraRelativeMove_IgnoresCameraPitch()
        {
            // 입력 리더는 카메라 회전의 yaw만 넘긴다. 상하 각도가 달라도 yaw는 같다.
            float yawFlat = Quaternion.Euler(0f, 30f, 0f).eulerAngles.y;
            float yawPitched = Quaternion.Euler(60f, 30f, 0f).eulerAngles.y;
            float yawLookUp = Quaternion.Euler(-10f, 30f, 0f).eulerAngles.y;
            Assert.That(yawPitched, Is.EqualTo(yawFlat).Within(1e-3f));
            Assert.That(yawLookUp, Is.EqualTo(yawFlat).Within(1e-3f));
        }

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        public void GroundSpeed_WalkAccelerationTime(float dt)
        {
            float speed = 0f, t = 0f;
            while (speed < tuning.walkSpeed - 1e-4f && t < 1f) { speed = LocomotionMath.StepGroundSpeed(speed, tuning.walkSpeed, tuning, dt); t += dt; }
            Assert.That(t, Is.EqualTo(0.05f).Within(dt + 1e-4f));
            Assert.That(speed, Is.EqualTo(3.5f).Within(1e-4f));
        }

        [Test]
        public void GroundSpeed_WalkToRunAndBack_TakeAboutPointOneSeconds()
        {
            const float dt = 1f / 240f;
            float speed = tuning.walkSpeed, t = 0f;
            while (speed < tuning.runSpeed - 1e-4f) { speed = LocomotionMath.StepGroundSpeed(speed, tuning.runSpeed, tuning, dt); t += dt; }
            Assert.That(t, Is.EqualTo(0.1f).Within(dt + 1e-4f));
            t = 0f;
            while (speed > tuning.walkSpeed + 1e-4f) { speed = LocomotionMath.StepGroundSpeed(speed, tuning.walkSpeed, tuning, dt); t += dt; }
            Assert.That(t, Is.EqualTo(0.1f).Within(dt + 1e-4f));
        }

        [Test]
        public void GroundSpeed_StepIsFrameRateIndependentAcrossWalkBoundary()
        {
            // 0 → 달리기: 0.05초(걷기 도달) + 0.1초(달리기 도달). 큰 dt로 한 번에 경계를 넘어도 같은 결과.
            float bigStep = LocomotionMath.StepGroundSpeed(0f, tuning.runSpeed, tuning, 0.1f);
            float small = 0f;
            for (int i = 0; i < 100; i++) small = LocomotionMath.StepGroundSpeed(small, tuning.runSpeed, tuning, 0.001f);
            Assert.That(bigStep, Is.EqualTo(small).Within(1e-3f));
            Assert.That(bigStep, Is.EqualTo(3.5f + 25f * 0.05f).Within(1e-3f));
        }

        [Test]
        public void Air_NoInput_KeepsVelocity()
        {
            var v = new Vector3(4f, 0f, 3f);
            var result = LocomotionMath.StepAirVelocity(v, Vector3.zero, 6f, tuning.AirAcceleration, tuning.airDirectionMinSpeed, 1f / 60f);
            Assert.That(result, Is.EqualTo(v));
        }

        [Test]
        public void Air_AccelerationIsHalfOfGroundWalkAcceleration()
        {
            Assert.That(tuning.GroundAcceleration, Is.EqualTo(70f).Within(1e-3f));
            Assert.That(tuning.AirAcceleration, Is.EqualTo(35f).Within(1e-3f));
        }

        [Test]
        public void Air_StandingJump_AcceleratesToCapOnly()
        {
            float cap = LocomotionMath.AirSpeedCap(0f, tuning);
            Assert.That(cap, Is.EqualTo(3.5f));
            Vector3 v = Vector3.zero;
            const float dt = 1f / 60f;
            float maxStepAccel = 0f;
            for (int i = 0; i < 60; i++)
            {
                Vector3 next = LocomotionMath.StepAirVelocity(v, Vector3.right, cap, tuning.AirAcceleration, tuning.airDirectionMinSpeed, dt);
                maxStepAccel = Mathf.Max(maxStepAccel, (next - v).magnitude / dt);
                v = next;
            }
            Assert.That(v.magnitude, Is.EqualTo(3.5f).Within(1e-4f));
            Assert.That(maxStepAccel, Is.LessThanOrEqualTo(tuning.AirAcceleration + 1e-3f));
        }

        [Test]
        public void Air_SpeedCapIsTakeoffSpeedWhenFasterThanStandingCap()
        {
            Assert.That(LocomotionMath.AirSpeedCap(6f, tuning), Is.EqualTo(6f));
            Assert.That(LocomotionMath.AirSpeedCap(2f, tuning), Is.EqualTo(3.5f));
            // 상한보다 빠르게 가속하지 않는다.
            var v = LocomotionMath.StepAirVelocity(new Vector3(0, 0, 6f), Vector3.forward, 6f, tuning.AirAcceleration, 0.1f, 0.1f);
            Assert.That(v.magnitude, Is.EqualTo(6f).Within(1e-4f));
        }

        [TestCase(90f)]
        [TestCase(180f)]
        public void Air_TurnPreservesSpeedAndLimitsAcceleration(float turnAngle)
        {
            const float dt = 1f / 144f;
            Vector3 v = new Vector3(0f, 0f, 6f);
            Vector3 input = Quaternion.Euler(0f, turnAngle, 0f) * Vector3.forward;
            float t = 0f, minSpeed = float.MaxValue, maxStepAccel = 0f;
            while (Vector3.Angle(v, input) > 1f && t < 2f)
            {
                Vector3 next = LocomotionMath.StepAirVelocity(v, input, 6f, tuning.AirAcceleration, 0.1f, dt);
                maxStepAccel = Mathf.Max(maxStepAccel, (next - v).magnitude / dt);
                minSpeed = Mathf.Min(minSpeed, next.magnitude);
                v = next;
                t += dt;
            }
            float expected = turnAngle * Mathf.Deg2Rad * 6f / tuning.AirAcceleration;
            TestContext.WriteLine($"air turn {turnAngle}: time {t:F3}s (expected {expected:F3}s), min speed {minSpeed:F3}, max accel {maxStepAccel:F2} m/s²");
            Assert.That(minSpeed, Is.EqualTo(6f).Within(1e-3f));
            Assert.That(maxStepAccel, Is.LessThanOrEqualTo(tuning.AirAcceleration * 1.01f));
            Assert.That(t, Is.EqualTo(expected).Within(0.02f));
        }

        [Test]
        public void CameraTuning_PitchClampAndDefaults()
        {
            Assert.That(cameraTuning.ClampPitch(-45f), Is.EqualTo(-10f));
            Assert.That(cameraTuning.ClampPitch(85f), Is.EqualTo(60f));
            Assert.That(cameraTuning.ClampPitch(15f), Is.EqualTo(15f));
            Assert.That(cameraTuning.defaultPitch, Is.EqualTo(15f));
            Assert.That(cameraTuning.distance, Is.EqualTo(3.2f));
            Assert.That(cameraTuning.pivotHeight, Is.EqualTo(1.2f)); // DD-029 (DD-011의 1m에서 변경)
            // 기본 위치: 수평 약 3.86m, 발 기준 높이 약 2.24m(DD-029 이전 2.04m)
            float rad = cameraTuning.defaultPitch * Mathf.Deg2Rad;
            Assert.That(cameraTuning.distance * Mathf.Cos(rad), Is.EqualTo(3.091f).Within(0.01f));
            Assert.That(cameraTuning.pivotHeight + cameraTuning.distance * Mathf.Sin(rad), Is.EqualTo(2.028f).Within(0.01f));
        }

        [Test]
        public void CameraTuning_TargetOpacity()
        {
            Assert.That(cameraTuning.TargetOpacity(4f), Is.EqualTo(1f));
            Assert.That(cameraTuning.TargetOpacity(1f), Is.EqualTo(1f));
            Assert.That(cameraTuning.TargetOpacity(0.75f), Is.EqualTo(0.65f).Within(1e-4f));
            Assert.That(cameraTuning.TargetOpacity(0.5f), Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(cameraTuning.TargetOpacity(0.1f), Is.EqualTo(0.3f).Within(1e-4f));
        }
    }
}
