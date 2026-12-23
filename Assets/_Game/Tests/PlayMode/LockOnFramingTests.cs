using System.Collections;
using AlicesLastHope.LockOn;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 락온 상하 각도 구도(Q-029 임시 구현)의 실제 출력 카메라 검사. 사용자 플레이에서 발견된 구역 12(높은 곳에서 낮은 대상) 회귀 포함.
    /// 판정은 목표 상하 각도가 아니라 Cinemachine Brain이 카메라를 옮긴 뒤(WaitForEndOfFrame)의 실제 카메라에서 한다.
    /// "보인다" = 대상 기준점이 화면 안에 있고, 화면 세로로 앨리스 몸(CharacterController) 범위 밖에 있으며, 카메라에서 기준점까지 지형·벽이 없다.
    /// </summary>
    public sealed class LockOnFramingTests : LockOnFixture
    {
        // 마커 반지름(1080p 28px의 절반 = 뷰포트 0.013)보다 조금 작게 둔다. 실제 카메라는 계단 보정 등으로 명목 위치와 조금 다를 수 있다.
        const float MinViewportSeparation = 0.012f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SetUpWorld();
            // 락온은 보류 중이고(DD-090) 화면 배치는 3.5m까지만 확인했다. 게임 거리 3.2m에서는 5m 대상과 벽 가림 구도를 다시 조정해야 한다(Q-145).
            cam.DistanceOverride = 3.5f;
            while (Mathf.Abs(cam.Radius - 3.5f) > 1e-3f) yield return null;
        }

        [TearDown]
        public void TearDown() => TearDownWorld();

        struct ScreenSample
        {
            public Vector3 target;
            public float feet, head;
            public bool environmentClear;
            public float Separation => target.y >= head ? target.y - head : target.y <= feet ? feet - target.y : -Mathf.Min(head - target.y, target.y - feet);
        }

        ScreenSample Sample(LockOnTarget t)
        {
            var body = player.GetComponent<CharacterController>();
            Vector3 center = player.transform.position + body.center;
            var s = new ScreenSample
            {
                target = unityCamera.WorldToViewportPoint(t.TargetPosition),
                feet = unityCamera.WorldToViewportPoint(center - Vector3.up * (body.height * 0.5f)).y,
                head = unityCamera.WorldToViewportPoint(center + Vector3.up * (body.height * 0.5f)).y,
                environmentClear = true,
            };
            Vector3 from = unityCamera.transform.position, delta = t.TargetPosition - from;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(player.transform) || hit.collider.GetComponentInParent<LockOnTarget>() != null) continue;
                s.environmentClear = false;
            }
            return s;
        }

        void AssertBothVisible(LockOnTarget t, string label)
        {
            var s = Sample(t);
            Measure($"{label}: pitch {cam.Pitch:F1} (desired {cam.LockDesiredPitch:F1}, feasible {cam.LockFramingFeasible}, view {cam.LockTargetInView}), " +
                    $"target viewport ({s.target.x:F3}, {s.target.y:F3}), Alice feet {s.feet:F3} head {s.head:F3}, separation {s.Separation:F3}, environment clear {s.environmentClear}, " +
                    $"camera {unityCamera.transform.position:F2}");
            Assert.That(s.target.z, Is.GreaterThan(0f), $"{label}: target in front of camera");
            Assert.That(s.target.x, Is.InRange(0f, 1f), $"{label}: target on screen (x)");
            Assert.That(s.target.y, Is.InRange(0f, 1f), $"{label}: target on screen (y)");
            Assert.That(s.feet, Is.InRange(0f, 1f), $"{label}: Alice on screen (feet)");
            Assert.That(s.head, Is.InRange(0f, 1f), $"{label}: Alice on screen (head)");
            Assert.That(s.Separation, Is.GreaterThanOrEqualTo(MinViewportSeparation), $"{label}: target point not hidden behind Alice");
            Assert.That(s.environmentClear, Is.True, $"{label}: no terrain between camera and target point");
        }

        IEnumerator PlacePlayer(Vector3 feet)
        {
            pc.Teleport(feet, 0f);
            Physics.SyncTransforms();
            Settle();
            cam.SnapBehind(0f);
            yield return WaitSeconds(0.2f);
        }

        IEnumerator LockAndSettle(float seconds = 0.8f)
        {
            Assert.That(lockOn.TryAcquire(), Is.True, "lock acquired");
            yield return WaitSeconds(seconds);
            yield return new WaitForEndOfFrame(); // Brain(LateUpdate)이 카메라를 옮긴 뒤 측정
        }

        /// <summary>구역 12와 같은 배치: 2m 단(앞 끝 z 1.5) 위의 앨리스, 5m 앞 바닥의 낮은 대상(높이 0.6m).</summary>
        LockOnTarget BuildDeckWithLowTarget(float targetX = 0f, string name = "Low")
        {
            if (GameObject.Find("Deck") == null) Wall(new Vector3(0f, 1f, -0.5f), new Vector3(5f, 2f, 4f)).name = "Deck";
            return MakeTarget(name, new Vector3(targetX, 0f, 5f), height: 0.6f, diameter: 0.8f);
        }

        [UnityTest]
        public IEnumerator SameHeightTarget_BothVisible_PitchUnchanged()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 5f));
            yield return Frames();
            yield return LockAndSettle();
            AssertBothVisible(t, "same height 5m");
            // 앨리스 165cm(DD-028)에서는 15도일 때 머리 윗부분이 대상 기준점 화면 여백(28px)에 닿아 1도 올린다(회전 중심 1.2m, DD-029 측정 16도).
            // Step 16 후보 카메라 거리 3.5m에서는 머리가 화면에서 더 커져 17도가 된다(거리 4m에서 16도).
            Assert.That(cam.Pitch, Is.InRange(15f - 0.5f, 15f + 2.5f), "already visible target stays at (or within 2.5 deg of) the preferred pitch");
        }

        [UnityTest]
        public IEnumerator HighPlatformTarget_BothVisible()
        {
            Wall(new Vector3(0f, 1.5f, 8f), new Vector3(3f, 3f, 3f));
            var t = MakeTarget("High", new Vector3(0f, 3f, 7.5f));
            yield return Frames();
            yield return LockAndSettle();
            AssertBothVisible(t, "3m platform 7.5m");
        }

        [UnityTest]
        public IEnumerator LowTargetFromDeck_Zone12_BothVisible()
        {
            var t = BuildDeckWithLowTarget();
            yield return PlacePlayer(new Vector3(0f, 2f, 0f));
            yield return LockAndSettle();
            AssertBothVisible(t, "zone 12 low target from 2m deck");
            Assert.That(cam.LockTargetInView, Is.True);
            Assert.That(cam.Pitch, Is.InRange(-10f, 60f));
        }

        [UnityTest]
        public IEnumerator LowTargetFromDeckEdge_BothVisible()
        {
            var t = BuildDeckWithLowTarget();
            yield return PlacePlayer(new Vector3(0f, 2f, 1.3f));
            yield return LockAndSettle();
            AssertBothVisible(t, "low target from deck edge");
        }

        [UnityTest]
        public IEnumerator LargeHeightDifference_5mTower_BothVisible()
        {
            Wall(new Vector3(0f, 2.5f, -0.5f), new Vector3(5f, 5f, 4f));
            var t = MakeTarget("Ground", new Vector3(0f, 0f, 7f));
            yield return PlacePlayer(new Vector3(0f, 5f, 1.2f));
            yield return LockAndSettle();
            AssertBothVisible(t, "target 5m below (tower edge)");
        }

        [UnityTest]
        public IEnumerator TallTarget_BothVisible()
        {
            var tall = ScriptableObject.CreateInstance<LockOnTargetProfile>();
            tall.framingHeight = 5f;
            extras.Add(tall);
            var t = MakeTarget("Tall", new Vector3(0f, 0f, 5f), tall, height: 5f, diameter: 1.4f);
            yield return Frames();
            yield return LockAndSettle();
            AssertBothVisible(t, "5m tall target");
        }

        [UnityTest]
        public IEnumerator Boss_BothVisible_Radius6()
        {
            var t = MakeBoss(new Vector3(0f, 0f, 14f));
            yield return Frames();
            yield return LockAndSettle(1.5f);
            AssertBothVisible(t, "boss 14m");
            Assert.That(cam.Radius, Is.EqualTo(6f).Within(0.05f));
        }

        [UnityTest]
        public IEnumerator NarrowCorridor_BothVisible_NoCameraJump()
        {
            Wall(new Vector3(-1.25f, 1.5f, 2f), new Vector3(0.3f, 3f, 20f));
            Wall(new Vector3(1.25f, 1.5f, 2f), new Vector3(0.3f, 3f, 20f));
            var t = MakeTarget("InCorridor", new Vector3(0f, 0f, 7f), diameter: 0.8f);
            yield return WaitSeconds(0.3f);
            Assert.That(lockOn.TryAcquire(), Is.True);
            float maxStep = 0f;
            Vector3 prev = unityCamera.transform.position;
            for (float t0 = Time.time; Time.time - t0 < 1f;)
            {
                yield return new WaitForEndOfFrame();
                maxStep = Mathf.Max(maxStep, Vector3.Distance(prev, unityCamera.transform.position));
                prev = unityCamera.transform.position;
            }
            Measure($"corridor: max per-frame camera move {maxStep:F3} m");
            AssertBothVisible(t, "narrow corridor");
            Assert.That(maxStep, Is.LessThan(0.2f));
        }

        [UnityTest]
        public IEnumerator TargetBehindWallFromAlice_CameraDoesNotChaseOverWall()
        {
            // 앨리스도 대상을 보지 못하는 가림(벽 뒤)은 기존 규칙만 쓴다: 높은 각도로 벽 위를 넘겨 보지 않는다(가림 해제 타이머가 처리).
            var t = MakeTarget("T", new Vector3(0f, 0f, 6f));
            yield return Frames();
            yield return LockAndSettle();
            float before = cam.Pitch;
            Wall(new Vector3(0f, 1.5f, 3f), new Vector3(3f, 3f, 0.3f));
            float maxDiff = 0f;
            for (float t0 = Time.time; Time.time - t0 < 1.2f;)
            {
                yield return null;
                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(cam.Pitch - before));
            }
            Measure($"target behind wall from Alice: pitch {before:F1}, max change {maxDiff:F2}, alice sees {lockOn.CurrentTargetVisible}, view {cam.LockTargetInView}, locked {lockOn.IsLocked}");
            Assert.That(lockOn.IsLocked, Is.True, "still locked before the 2s occlusion release");
            Assert.That(lockOn.CurrentTargetVisible, Is.False);
            Assert.That(maxDiff, Is.LessThan(0.5f), "camera keeps the old framing rule");
        }

        [UnityTest]
        public IEnumerator Orbit_TargetStaysVisibleEveryFrame_Fixed60()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 3f));
            yield return Frames();
            yield return LockAndSettle(0.5f);
            Time.captureDeltaTime = 1f / 60f;
            pc.ManualSimulation = false;
            pc.SetCommand(new AlicesLastHope.Player.PlayerCommand { lockOn = true, lockInput = Vector2.right, lockTargetPosition = t.TargetPosition, lockStabilizeDistance = 0.3f });
            yield return WaitSeconds(0.5f);
            float minSep = float.MaxValue, maxCollinear = 0f;
            bool alwaysOnScreen = true, alwaysClear = true;
            for (float t0 = Time.time; Time.time - t0 < 3f;)
            {
                yield return new WaitForEndOfFrame();
                var s = Sample(t);
                minSep = Mathf.Min(minSep, s.Separation);
                maxCollinear = Mathf.Max(maxCollinear, CollinearError(t));
                alwaysOnScreen &= s.target.z > 0f && s.target.x >= 0f && s.target.x <= 1f && s.target.y >= 0f && s.target.y <= 1f;
                alwaysClear &= s.environmentClear;
            }
            pc.SetCommand(default);
            pc.ManualSimulation = true;
            Time.captureDeltaTime = 0f;
            Measure($"orbit r3 fixed 60fps: min separation {minSep:F3}, max collinear {maxCollinear:F2} deg, pitch {cam.Pitch:F1}");
            Assert.That(alwaysOnScreen, Is.True);
            Assert.That(alwaysClear, Is.True);
            Assert.That(minSep, Is.GreaterThanOrEqualTo(MinViewportSeparation), "target point never behind Alice while orbiting");
            Assert.That(maxCollinear, Is.LessThanOrEqualTo(2f));
        }

        [UnityTest]
        public IEnumerator LowTargets_EntrySwitchRelease_CameraContinuous_Fixed60()
        {
            var left = BuildDeckWithLowTarget(-1.5f, "LowL");
            var right = BuildDeckWithLowTarget(1.5f, "LowR");
            yield return PlacePlayer(new Vector3(0f, 2f, 0f));
            Time.captureDeltaTime = 1f / 60f;
            yield return new WaitForEndOfFrame();
            Quaternion prev = unityCamera.transform.rotation;
            float entryMax = 0f, switchMax = 0f, releaseMax = 0f;

            Assert.That(lockOn.TryAcquire(), Is.True);
            var first = lockOn.CurrentTarget;
            for (int i = 0; i < 60; i++)
            {
                yield return new WaitForEndOfFrame();
                entryMax = Mathf.Max(entryMax, Quaternion.Angle(prev, unityCamera.transform.rotation));
                prev = unityCamera.transform.rotation;
            }
            AssertBothVisible(first, "low target after entry");

            Assert.That(lockOn.TrySwitch(first == left ? 1 : -1), Is.True);
            var second = lockOn.CurrentTarget;
            Assert.That(second, Is.Not.EqualTo(first));
            for (int i = 0; i < 60; i++)
            {
                yield return new WaitForEndOfFrame();
                switchMax = Mathf.Max(switchMax, Quaternion.Angle(prev, unityCamera.transform.rotation));
                prev = unityCamera.transform.rotation;
            }
            AssertBothVisible(second, "low target after switch");

            float yaw = cam.Yaw, pitch = cam.Pitch;
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            for (int i = 0; i < 30; i++)
            {
                yield return new WaitForEndOfFrame();
                releaseMax = Mathf.Max(releaseMax, Quaternion.Angle(prev, unityCamera.transform.rotation));
                prev = unityCamera.transform.rotation;
            }
            Time.captureDeltaTime = 0f;
            Measure($"low targets fixed 60fps: max per-frame camera rotation entry {entryMax:F2}, switch {switchMax:F2}, release {releaseMax:F3} deg; release axes yaw {yaw:F2}->{cam.Yaw:F2} pitch {pitch:F2}->{cam.Pitch:F2}");
            Assert.That(entryMax, Is.LessThan(5f), "no camera snap on entry");
            Assert.That(switchMax, Is.LessThan(5f), "no camera snap on switch");
            Assert.That(releaseMax, Is.LessThan(0.01f), "camera stays put on release");
            Assert.That(cam.Pitch, Is.EqualTo(pitch).Within(0.01f), "release keeps the axes");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, cam.Yaw)), Is.LessThan(0.01f));
        }
    }
}
