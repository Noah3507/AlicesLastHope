using System.Collections.Generic;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    public sealed class LockOnMathTests
    {
        static LockOnCandidate C(int id, float x, float y, float distance = 5f, float z = 5f, float offAxis = 0f)
        {
            var vp = new Vector3(x, y, z);
            return new LockOnCandidate
            {
                id = id, viewport = vp, distance = distance, inFront = z > 0.05f,
                onScreen = LockOnMath.IsOnScreen(vp, 0.05f), offAxisAngle = offAxis,
            };
        }

        // ---------------------------------------------------------------- screen & initial selection

        [Test]
        public void ScreenCenterDistance_IsAspectCorrected()
        {
            // 16:9에서 가로 0.1 차이는 세로 0.1 차이보다 1.78배 멀다.
            float horizontal = LockOnMath.ScreenCenterDistance(new Vector3(0.6f, 0.5f, 1f), 16f / 9f);
            float vertical = LockOnMath.ScreenCenterDistance(new Vector3(0.5f, 0.6f, 1f), 16f / 9f);
            Assert.That(horizontal, Is.EqualTo(0.1f * 16f / 9f).Within(1e-5f));
            Assert.That(vertical, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void SelectInitial_PicksClosestToScreenCenter_AspectCorrected()
        {
            // 가로 0.08(×1.78 = 0.142) vs 세로 0.12: 종횡비를 무시하면 가로가 가까워 보이지만 실제로는 세로 후보가 가깝다.
            var list = new List<LockOnCandidate> { C(1, 0.58f, 0.5f), C(2, 0.5f, 0.62f) };
            Assert.That(LockOnMath.SelectInitial(list, 16f / 9f), Is.EqualTo(1));
            Assert.That(LockOnMath.SelectInitial(list, 1f), Is.EqualTo(0));
        }

        [Test]
        public void SelectInitial_Tie_PrefersCloser3D_ThenLowerId()
        {
            var list = new List<LockOnCandidate> { C(9, 0.6f, 0.5f, 7f), C(5, 0.4f, 0.5f, 4f) };
            Assert.That(LockOnMath.SelectInitial(list, 1.6f), Is.EqualTo(1), "same screen distance -> closer 3D");
            list = new List<LockOnCandidate> { C(9, 0.6f, 0.5f, 4f), C(5, 0.4f, 0.5f, 4f) };
            Assert.That(LockOnMath.SelectInitial(list, 1.6f), Is.EqualTo(1), "full tie -> lower id");
            list.Reverse();
            Assert.That(LockOnMath.SelectInitial(list, 1.6f), Is.EqualTo(0), "order independent");
        }

        [Test]
        public void SelectInitial_IgnoresOffscreenWhenOnscreenExists_UsesOffAxisFallback()
        {
            var off = C(1, 1.4f, 0.5f, 30f, 5f, offAxis: 50f);
            var on = C(2, 0.9f, 0.5f, 8f);
            Assert.That(LockOnMath.SelectInitial(new List<LockOnCandidate> { off, on }, 1.78f), Is.EqualTo(1));
            var offNear = C(3, -0.3f, 0.5f, 20f, 5f, offAxis: 35f);
            var behind = C(4, 0.5f, 0.5f, 10f, -3f, offAxis: 170f); // 카메라 뒤: 투영 좌표는 중앙처럼 보이지만 쓰지 않는다
            Assert.That(behind.onScreen, Is.False);
            Assert.That(LockOnMath.SelectInitial(new List<LockOnCandidate> { off, behind, offNear }, 1.78f), Is.EqualTo(2));
        }

        [Test]
        public void SelectInitial_Empty_ReturnsMinusOne()
        {
            Assert.That(LockOnMath.SelectInitial(new List<LockOnCandidate>(), 1.78f), Is.EqualTo(-1));
        }

        [Test]
        public void IsOnScreen_Bounds_AndBehindCamera()
        {
            Assert.That(LockOnMath.IsOnScreen(new Vector3(0f, 0f, 1f), 0.05f), Is.True);
            Assert.That(LockOnMath.IsOnScreen(new Vector3(1f, 1f, 1f), 0.05f), Is.True);
            Assert.That(LockOnMath.IsOnScreen(new Vector3(1.001f, 0.5f, 1f), 0.05f), Is.False);
            Assert.That(LockOnMath.IsOnScreen(new Vector3(0.5f, -0.001f, 1f), 0.05f), Is.False);
            Assert.That(LockOnMath.IsOnScreen(new Vector3(0.5f, 0.5f, -1f), 0.05f), Is.False);
            Assert.That(LockOnMath.IsOnScreen(new Vector3(0.5f, 0.5f, 0.04f), 0.05f), Is.False);
        }

        // ---------------------------------------------------------------- switching

        [Test]
        public void SelectSwitch_Right_PicksNearestToRight_NoWrap()
        {
            var cur = C(10, 0.5f, 0.5f);
            var list = new List<LockOnCandidate> { C(1, 0.2f, 0.5f), C(2, 0.8f, 0.5f), C(3, 0.62f, 0.4f), C(4, 0.35f, 0.5f) };
            Assert.That(LockOnMath.SelectSwitch(list, cur, +1), Is.EqualTo(2));
            Assert.That(LockOnMath.SelectSwitch(list, cur, -1), Is.EqualTo(3));
            var rightmost = C(11, 0.9f, 0.5f);
            Assert.That(LockOnMath.SelectSwitch(list, rightmost, +1), Is.EqualTo(-1), "no wrap to the left side");
            var leftmost = C(12, 0.1f, 0.5f);
            Assert.That(LockOnMath.SelectSwitch(list, leftmost, -1), Is.EqualTo(-1), "no wrap to the right side");
        }

        [Test]
        public void SelectSwitch_SameScreenX_UsesLowerYAsLeft_ThenId()
        {
            var cur = C(10, 0.5f, 0.5f);
            var above = C(1, 0.5f + LockOnMath.ScreenEpsilon * 0.5f, 0.7f);
            var below = C(2, 0.5f, 0.3f);
            var list = new List<LockOnCandidate> { above, below };
            Assert.That(LockOnMath.SelectSwitch(list, cur, +1), Is.EqualTo(0), "higher on screen counts as right");
            Assert.That(LockOnMath.SelectSwitch(list, cur, -1), Is.EqualTo(1), "lower on screen counts as left");
            // 같은 x·y면 id 순서. 반복하면 순환 없이 끝에서 멈춘다.
            var a = C(20, 0.5f, 0.5f); var b = C(21, 0.5f, 0.5f);
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { b }, a, +1), Is.EqualTo(0));
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { a }, b, +1), Is.EqualTo(-1));
        }

        [Test]
        public void SelectSwitch_IgnoresBehindCamera_AndNoCandidateKeepsCurrent()
        {
            var cur = C(10, 0.5f, 0.5f);
            var behind = C(1, 0.9f, 0.5f, z: -2f);
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { behind }, cur, +1), Is.EqualTo(-1));
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate>(), cur, +1), Is.EqualTo(-1));
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { C(2, 0.9f, 0.5f) }, cur, 0), Is.EqualTo(-1));
            var curBehind = C(10, 0.5f, 0.5f, z: -1f);
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { C(2, 0.9f, 0.5f) }, curBehind, +1), Is.EqualTo(-1));
        }

        [Test]
        public void SelectSwitch_OffscreenButInFront_IsComparable()
        {
            var cur = C(10, 0.5f, 0.5f);
            Assert.That(LockOnMath.SelectSwitch(new List<LockOnCandidate> { C(1, 1.3f, 0.5f) }, cur, +1), Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- timers

        [Test]
        public void DistanceTimer_ReleasesOnlyAfterExceedingLimit_AndResets()
        {
            float timer = 0f;
            for (int i = 0; i < 30; i++) Assert.That(LockOnMath.StepDistanceTimer(ref timer, true, 0.1f, 3f), Is.False, $"step {i}");
            Assert.That(timer, Is.EqualTo(3f).Within(1e-4f), "exactly 3 s does not release");
            Assert.That(LockOnMath.StepDistanceTimer(ref timer, true, 0.01f, 3f), Is.True, "beyond 3 s releases");
            timer = 2.9f;
            Assert.That(LockOnMath.StepDistanceTimer(ref timer, false, 0.1f, 3f), Is.False);
            Assert.That(timer, Is.Zero, "back inside resets");
        }

        [Test]
        public void OcclusionTimer_ReleasesWhenReachingLimit_AndResets()
        {
            float timer = 0f;
            for (int i = 0; i < 19; i++) Assert.That(LockOnMath.StepOcclusionTimer(ref timer, true, 0.1f, 2f), Is.False, $"step {i}");
            Assert.That(LockOnMath.StepOcclusionTimer(ref timer, true, 0.1f, 2f), Is.True, "2 s continuous occlusion releases");
            timer = 1.9f;
            Assert.That(LockOnMath.StepOcclusionTimer(ref timer, false, 0.1f, 2f), Is.False);
            Assert.That(timer, Is.Zero, "visible again resets");
        }

        [Test]
        public void Timers_AreIndependent()
        {
            float dist = 0f, occ = 0f;
            for (int i = 0; i < 15; i++)
            {
                LockOnMath.StepDistanceTimer(ref dist, true, 0.1f, 3f);
                LockOnMath.StepOcclusionTimer(ref occ, i % 2 == 0, 0.1f, 2f); // 가림이 계속 끊긴다
            }
            Assert.That(dist, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(occ, Is.LessThanOrEqualTo(0.1f + 1e-4f));
        }

        // ---------------------------------------------------------------- profiles

        [Test]
        public void Profile_Defaults_MatchSpec_AndValidate()
        {
            var p = ScriptableObject.CreateInstance<LockOnTargetProfile>();
            try
            {
                Assert.That(p.useInitialDistanceLimit, Is.True);
                Assert.That(p.initialLockDistance, Is.EqualTo(10f));
                Assert.That(p.releaseDistance, Is.EqualTo(15f));
                Assert.That(p.releaseTime, Is.EqualTo(3f));
                Assert.That(p.occlusionReleaseTime, Is.EqualTo(2f));
                Assert.That(p.requireOnScreenForInitialLock, Is.True);
                Assert.That(p.Validate(), Is.Empty);
                p.releaseDistance = 5f;
                p.occlusionReleaseTime = 0f;
                Assert.That(p.Validate().Count, Is.EqualTo(2), "invalid config is reported");
            }
            finally { Object.DestroyImmediate(p); }
        }

        [Test]
        public void Tuning_EnterTimeIsSpecValue()
        {
            var t = ScriptableObject.CreateInstance<LockOnTuning>();
            try { Assert.That(t.enterTime, Is.EqualTo(0.2f)); }
            finally { Object.DestroyImmediate(t); }
        }

        // ---------------------------------------------------------------- yaw

        [Test]
        public void TryHorizontalYaw_SignAndStabilization()
        {
            Assert.That(LockOnMath.TryHorizontalYaw(Vector3.zero, new Vector3(5f, 3f, 0f), 0.6f, out float yaw), Is.True);
            Assert.That(yaw, Is.EqualTo(90f).Within(1e-4f), "+X is yaw +90 (Unity clockwise from above)");
            Assert.That(LockOnMath.TryHorizontalYaw(Vector3.zero, new Vector3(0f, 0f, -5f), 0.6f, out yaw), Is.True);
            Assert.That(Mathf.Abs(yaw), Is.EqualTo(180f).Within(1e-4f));
            Assert.That(LockOnMath.TryHorizontalYaw(Vector3.zero, new Vector3(0.3f, 5f, 0.3f), 0.6f, out _), Is.False, "directly above -> keep previous");
        }

        // ---------------------------------------------------------------- target-relative movement

        [Test]
        public void TargetRelativeMove_Directions()
        {
            Vector3 fwd = Vector3.forward;
            Vector3 pos = Vector3.zero, target = new Vector3(10f, 0f, 0f); // 대상은 +X
            Vector3 w = LocomotionMath.TargetRelativeMove(new Vector2(0f, 1f), pos, target, ref fwd, 0.3f);
            Assert.That(Vector3.Distance(w, Vector3.right), Is.LessThan(1e-5f), "W = toward target");
            Vector3 s = LocomotionMath.TargetRelativeMove(new Vector2(0f, -1f), pos, target, ref fwd, 0.3f);
            Assert.That(Vector3.Distance(s, Vector3.left), Is.LessThan(1e-5f), "S = away");
            Vector3 d = LocomotionMath.TargetRelativeMove(new Vector2(1f, 0f), pos, target, ref fwd, 0.3f);
            Assert.That(Vector3.Distance(d, Vector3.back), Is.LessThan(1e-5f), "D = right of the facing-target view (facing +X, right is -Z)");
            Vector3 a = LocomotionMath.TargetRelativeMove(new Vector2(-1f, 0f), pos, target, ref fwd, 0.3f);
            Assert.That(Vector3.Distance(a, Vector3.forward), Is.LessThan(1e-5f));
        }

        [Test]
        public void TargetRelativeMove_DiagonalIsNormalized_AndIgnoresHeight()
        {
            Vector3 fwd = Vector3.forward;
            Vector3 m = LocomotionMath.TargetRelativeMove(new Vector2(1f, 1f), Vector3.zero, new Vector3(0f, 8f, 5f), ref fwd, 0.3f);
            Assert.That(m.magnitude, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(m.y, Is.Zero);
            Assert.That(Vector3.Dot(m, Vector3.forward), Is.EqualTo(Mathf.Sqrt(0.5f)).Within(1e-5f), "diagonal keeps radial component");
        }

        [Test]
        public void TargetRelativeMove_UnderStabilizeDistance_KeepsLastDirection()
        {
            Vector3 fwd = Vector3.zero;
            LocomotionMath.TargetRelativeMove(Vector2.up, Vector3.zero, new Vector3(0f, 0f, 3f), ref fwd, 0.3f);
            Assert.That(Vector3.Distance(fwd, Vector3.forward), Is.LessThan(1e-5f));
            // 대상 바로 옆(0.1m): 방향이 뒤집히지 않고 직전 방향을 쓴다.
            Vector3 m = LocomotionMath.TargetRelativeMove(Vector2.up, Vector3.zero, new Vector3(0.1f, 0f, -0.05f), ref fwd, 0.3f);
            Assert.That(Vector3.Distance(m, Vector3.forward), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(fwd, Vector3.forward), Is.LessThan(1e-5f));
        }

        [Test]
        public void OrbitDisplacement_PureTangent_PreservesRadius()
        {
            Vector3 target = new Vector3(2f, 0f, 3f);
            foreach (float r in new[] { 3f, 5f })
            foreach (float speed in new[] { 3.5f, 6f })
            foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 144f, 0.04f })
            {
                Vector3 pos = target + new Vector3(0f, 0f, -r);
                Vector3 fwd = Vector3.forward;
                for (int i = 0; i < Mathf.RoundToInt(10f / dt); i++)
                {
                    Vector3 dir = LocomotionMath.TargetRelativeMove(Vector2.right, pos, target, ref fwd, 0.3f);
                    pos += LocomotionMath.OrbitDisplacement(pos, target, dir, speed * dt, 0.3f);
                }
                Vector3 o = pos - target; o.y = 0f;
                Assert.That(o.magnitude, Is.EqualTo(r).Within(1e-3f), $"r={r} v={speed} dt={dt}");
            }
        }

        [Test]
        public void OrbitDisplacement_DirectionSign_AndArcLength()
        {
            Vector3 target = Vector3.zero, pos = new Vector3(0f, 0f, -4f); // 대상은 +Z 방향
            Vector3 fwd = Vector3.forward;
            Vector3 right = LocomotionMath.TargetRelativeMove(Vector2.right, pos, target, ref fwd, 0.3f);
            Vector3 disp = LocomotionMath.OrbitDisplacement(pos, target, right, 0.1f, 0.3f);
            Assert.That(disp.x, Is.GreaterThan(0.099f), "D moves to the right (+X when facing +Z)");
            Assert.That(disp.magnitude, Is.EqualTo(2f * 4f * Mathf.Sin(0.1f / 8f)).Within(1e-5f), "chord of arc length s");
        }

        [Test]
        public void OrbitDisplacement_Radial_ChangesRadiusBySpeed_AndDiagonalKeepsBoth()
        {
            Vector3 target = Vector3.zero, pos = new Vector3(0f, 0f, -5f);
            Vector3 toward = Vector3.forward;
            Vector3 d = LocomotionMath.OrbitDisplacement(pos, target, toward, 0.2f, 0.3f);
            Assert.That(Vector3.Distance(d, new Vector3(0f, 0f, 0.2f)), Is.LessThan(1e-5f));
            Vector3 diag = new Vector3(1f, 0f, 1f).normalized;
            Vector3 dd = LocomotionMath.OrbitDisplacement(pos, target, diag, 0.2f, 0.3f);
            Vector3 after = pos + dd;
            Assert.That(after.magnitude, Is.EqualTo(5f - 0.2f * Mathf.Sqrt(0.5f)).Within(1e-4f));
            Assert.That(after.x, Is.GreaterThan(0f));
        }

        [Test]
        public void OrbitDisplacement_NearTarget_FallsBackToLinear()
        {
            Vector3 d = LocomotionMath.OrbitDisplacement(new Vector3(0.1f, 0f, 0f), Vector3.zero, Vector3.forward, 0.05f, 0.3f);
            Assert.That(Vector3.Distance(d, new Vector3(0f, 0f, 0.05f)), Is.LessThan(1e-6f));
            Assert.That(LocomotionMath.OrbitDisplacement(Vector3.one, Vector3.zero, Vector3.zero, 1f, 0.3f), Is.EqualTo(Vector3.zero));
        }

        // ---------------------------------------------------------------- framing pitch

        static LockOnMath.FramingInput Framing(Vector3 target, float halfHeight, float prev = float.NaN) => new LockOnMath.FramingInput
        {
            pivot = new Vector3(0f, 1f, 0f), target = target, targetHalfHeight = halfHeight, yaw = 0f, radius = 4f,
            verticalFov = 60f, safeFraction = 0.8f, minPitch = -10f, maxPitch = 60f, preferredPitch = 15f,
            previousPitch = prev, hysteresis = 1.5f,
        };

        [Test]
        public void FramingPitch_NormalTarget_UsesPreferred()
        {
            float pitch = LockOnMath.SolveFramingPitch(Framing(new Vector3(0f, 1f, 5f), 0.7f), out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(pitch, Is.EqualTo(15f).Within(1e-4f));
        }

        [Test]
        public void FramingPitch_HighTarget_LowersPitch_WithinLimits()
        {
            var input = Framing(new Vector3(0f, 6f, 4f), 0.7f);
            Assert.That(LockOnMath.FramingOverflow(input, 15f), Is.GreaterThan(0f), "preferred pitch cannot frame a high close target");
            float pitch = LockOnMath.SolveFramingPitch(input, out bool ok);
            Assert.That(pitch, Is.LessThan(15f));
            Assert.That(pitch, Is.InRange(-10f, 60f));
            if (ok) Assert.That(LockOnMath.FramingOverflow(input, pitch), Is.LessThanOrEqualTo(0f));
        }

        [Test]
        public void FramingPitch_Impossible_ReportsAndStaysInLimits()
        {
            var input = Framing(new Vector3(0f, 30f, 1.5f), 0.7f); // 바로 머리 위
            float pitch = LockOnMath.SolveFramingPitch(input, out bool ok);
            Assert.That(ok, Is.False);
            Assert.That(pitch, Is.InRange(-10f, 60f));
        }

        [Test]
        public void FramingPitch_Hysteresis_KeepsPreviousFeasiblePitch()
        {
            var input = Framing(new Vector3(0f, 1f, 5f), 0.7f, prev: 14f);
            Assert.That(LockOnMath.SolveFramingPitch(input, out _), Is.EqualTo(14f).Within(1e-4f));
            input.previousPitch = 10f;
            Assert.That(LockOnMath.SolveFramingPitch(input, out _), Is.EqualTo(15f).Within(1e-4f), "outside hysteresis -> preferred");
        }

        [Test]
        public void FramingPitch_InvalidRange_IsHandled()
        {
            var input = Framing(new Vector3(0f, 1f, 5f), 0.7f);
            input.minPitch = 60f; input.maxPitch = -10f; // 뒤집힌 범위
            float pitch = LockOnMath.SolveFramingPitch(input, out _);
            Assert.That(pitch, Is.InRange(-10f, 60f));
            input.minPitch = 20f; input.maxPitch = 20f;
            Assert.That(LockOnMath.SolveFramingPitch(input, out _), Is.EqualTo(20f).Within(1e-4f));
        }
    
        // ---------------------------------------------------------------- 구도 시야 확인 (구역 12 낮은 대상 회귀)

        /// <summary>앨리스가 2m 단 위(발 y 2, 회전 중심 y 3)에 있고 대상이 5m 앞 바닥(기준점 y 0.3)에 있는 구역 12 배치.</summary>
        static LockOnMath.FramingInput LowTargetFromDeck(float prev = float.NaN, float aliceHeight = 1.4f)
        {
            var input = Framing(new Vector3(0f, 0.3f, 5f), 0.7f, prev);
            input.pivot = new Vector3(0f, 3f, 0f);
            input.playerBottom = new Vector3(0f, 2.03f, 0f);
            input.playerTop = new Vector3(0f, 2.03f + aliceHeight, 0f);
            input.playerSeparation = 28f / 1080f;
            return input;
        }

        /// <summary>구역 12의 2m 단(중심 (0,1,-0.5), 크기 5×2×4)이 카메라 → 대상 기준점 선을 막는지.</summary>
        static bool DeckClear(Vector3 cameraPosition, Vector3 targetPoint)
        {
            var deck = new Bounds(new Vector3(0f, 1f, -0.5f), new Vector3(5f, 2f, 4f));
            Vector3 d = targetPoint - cameraPosition;
            if (deck.Contains(cameraPosition)) return false;
            return !deck.IntersectRay(new Ray(cameraPosition, d.normalized), out float hit) || hit > d.magnitude;
        }

        static LockOnMath.FramingInput WithPlayer(LockOnMath.FramingInput input)
        {
            input.playerBottom = input.pivot + new Vector3(0f, -0.97f, 0f);
            input.playerTop = input.pivot + new Vector3(0f, 0.43f, 0f);
            input.playerSeparation = 28f / 1080f;
            return input;
        }

        [Test]
        public void FramingPitch_LowTargetFromDeck_PreferredPitchHidesTargetBehindAlice()
        {
            var input = LowTargetFromDeck();
            Assert.That(LockOnMath.FramingOverflow(input, 15f), Is.LessThanOrEqualTo(0f), "old rule: 15 deg looks fine (target inside safe area)");
            Assert.That(LockOnMath.ClearOfPlayer(input, 15f), Is.False, "but the target point is inside Alice's screen span");
            Assert.That(LockOnMath.SolveFramingPitch(input, out _), Is.EqualTo(15f).Within(1e-4f), "overload without visibility keeps the old result");
        }

        [TestCase(1.4f)]
        [TestCase(1.65f)] // DD-028 앨리스 165cm: 머리가 0.25m 높아져 대상을 가리는 화면 범위가 넓어진다.
        public void FramingPitch_LowTargetFromDeck_WithVisibility_RaisesPitchUntilClear(float aliceHeight)
        {
            var input = LowTargetFromDeck(aliceHeight: aliceHeight);
            Vector3 tp = input.target;
            Assert.That(DeckClear(LockOnMath.FramingCameraPosition(input, 15f), tp), Is.False, "the deck edge also blocks the camera at 15 deg");
            float pitch = LockOnMath.SolveFramingPitch(input, c => DeckClear(c, tp), out bool ok, out bool visible);
            TestContext.WriteLine($"zone 12 deck framing, Alice {aliceHeight:F2} m: pitch {pitch:F1}");
            Assert.That(ok, Is.True);
            Assert.That(visible, Is.True);
            Assert.That(pitch, Is.GreaterThan(15f).And.LessThanOrEqualTo(60f));
            Assert.That(LockOnMath.ClearOfPlayer(input, pitch), Is.True);
            Assert.That(DeckClear(LockOnMath.FramingCameraPosition(input, pitch), tp), Is.True);
            Assert.That(LockOnMath.FramingOverflow(input, pitch), Is.LessThanOrEqualTo(0f));
            for (float p = pitch - 1f; p > 15f - (pitch - 15f); p -= 1f)
                Assert.That(LockOnMath.ClearOfPlayer(input, p) && DeckClear(LockOnMath.FramingCameraPosition(input, p), tp), Is.False,
                    $"no visible pitch closer to the preferred one ({p})");
        }

        [Test]
        public void FramingPitch_LowTargetWithoutTerrain_LowerPitchShowsTargetBelowAlice()
        {
            // 지형이 없으면 카메라를 낮춰 대상이 화면에서 앨리스 발 아래에 보이는 각도도 허용된다(선호 각도에 더 가까운 쪽).
            var input = LowTargetFromDeck();
            float pitch = LockOnMath.SolveFramingPitch(input, _ => true, out _, out bool visible);
            Assert.That(visible, Is.True);
            Assert.That(pitch, Is.LessThan(15f).And.GreaterThanOrEqualTo(-10f));
            Assert.That(LockOnMath.ClearOfPlayer(input, pitch), Is.True);
        }

        [Test]
        public void FramingPitch_NormalTarget_WithVisibility_Unchanged()
        {
            var input = WithPlayer(Framing(new Vector3(0f, 1f, 5f), 0.7f));
            Assert.That(LockOnMath.SolveFramingPitch(input, _ => true, out bool ok, out bool visible), Is.EqualTo(15f).Within(1e-4f));
            Assert.That(ok && visible, Is.True);
        }

        [Test]
        public void FramingPitch_LineOfSightBlockedBelow30_PicksClosestClearPitch()
        {
            var input = WithPlayer(Framing(new Vector3(0f, 1f, 5f), 0.7f));
            int calls = 0;
            float pitch = LockOnMath.SolveFramingPitch(input, camPos =>
            {
                calls++;
                return camPos.y >= input.pivot.y + 4f * Mathf.Sin(30f * Mathf.Deg2Rad) - 1e-3f;
            }, out _, out bool visible);
            Assert.That(visible, Is.True);
            Assert.That(pitch, Is.EqualTo(30f).Within(1e-4f));
            Assert.That(calls, Is.LessThan(40), "stops at the first clear pitch");
        }

        [Test]
        public void FramingPitch_NoClearPitch_FallsBackToOldRule()
        {
            var input = LowTargetFromDeck();
            float pitch = LockOnMath.SolveFramingPitch(input, _ => false, out bool ok, out bool visible);
            Assert.That(visible, Is.False);
            Assert.That(pitch, Is.EqualTo(LockOnMath.SolveFramingPitch(input, out bool ok2)).Within(1e-4f));
            Assert.That(ok, Is.EqualTo(ok2));
        }

        [Test]
        public void FramingPitch_WithVisibility_HysteresisKeepsClearPreviousPitch()
        {
            var first = LowTargetFromDeck();
            Vector3 tp = first.target;
            float pitch = LockOnMath.SolveFramingPitch(first, c => DeckClear(c, tp), out _, out _);
            var next = LowTargetFromDeck(prev: pitch + 1f);
            Assert.That(LockOnMath.SolveFramingPitch(next, c => DeckClear(c, tp), out _, out _), Is.EqualTo(pitch + 1f).Within(1e-4f));
            var hidden = LowTargetFromDeck(prev: pitch - 1f); // 1도 아래는 가려진다(위 테스트)
            Assert.That(LockOnMath.SolveFramingPitch(hidden, c => DeckClear(c, tp), out _, out _), Is.EqualTo(pitch).Within(1e-4f), "hidden previous pitch is not kept");
        }
    }
}
