using System.Collections;
using AlicesLastHope.LockOn;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 락온 카메라(DD-024)와 임시 마커. 실제 프리팹·Cinemachine Brain·실시간 프레임을 쓴다.
    /// 시간 기준 판정은 프레임 간격만큼 여유를 둔다. SmoothDamp maxSpeed는 엄격한 상한으로 가정하지 않고 측정만 기록한다.
    /// </summary>
    public sealed class LockOnCameraTests : LockOnFixture
    {
        [UnitySetUp]
        public IEnumerator SetUp() => SetUpWorld();

        [TearDown]
        public void TearDown() => TearDownWorld();

        [UnityTest]
        public IEnumerator Entry_TurnsToTarget_InAbout02s_ThenCollinear()
        {
            var t = MakeTarget("Side", new Vector3(3f, 0f, 5f)); // 오른쪽 앞, 화면 안
            yield return Frames();
            float startYaw = cam.Yaw;
            Assert.That(lockOn.TryAcquire(), Is.True);
            float t0 = Time.time;
            yield return null; // 카메라 Update에서 진입 보간이 시작된다
            Assert.That(cam.IsLockTransitioning, Is.True);
            while (cam.IsLockTransitioning && Time.time - t0 < 1f) yield return null;
            float entry = Time.time - t0;
            yield return WaitSeconds(0.4f);
            float err = CollinearError(t);
            Measure($"lock entry: yaw {startYaw:F1} -> {cam.Yaw:F1} (target {cam.LockDesiredYaw:F1}), transition {entry:F3}s, collinear error {err:F2} deg");
            Assert.That(entry, Is.EqualTo(0.2f).Within(0.1f));
            Assert.That(err, Is.LessThanOrEqualTo(2f), "camera-Alice-target collinear on a stationary target");
        }

        [UnityTest]
        public IEnumerator OrbitingStationaryTarget_CollinearWithin2Deg_MeasureOvershoot([Values(false, true)] bool sprint,
            [Values(0, 30, 60, 144)] int fixedFps)
        {
            // fixedFps > 0: Time.captureDeltaTime으로 게임 시간 간격을 고정한 시뮬레이션 프레임률(실제 렌더링 FPS와 무관).
            // 0: 에디터의 실제 프레임 간격(포커스·부하에 따라 흔들림). 실제 프레임은 측정만 하고 일직선 판정은 고정 간격에서 한다.
            var t = MakeTarget("T", new Vector3(0f, 0f, 3f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            yield return WaitSeconds(0.4f);
            Time.captureDeltaTime = fixedFps > 0 ? 1f / fixedFps : 0f;
            pc.ManualSimulation = false; // PlayerController(-50)가 카메라(-40)보다 먼저 움직이는 실제 순서로 시뮬레이션
            pc.SetCommand(new AlicesLastHope.Player.PlayerCommand { lockOn = true, lockInput = Vector2.right, sprint = sprint,
                lockTargetPosition = t.TargetPosition, lockStabilizeDistance = 0.3f });
            yield return WaitSeconds(1f);
            float maxErr = 0f, sumErr = 0f;
            int frames = 0;
            for (float t0 = Time.time; Time.time - t0 < 3f;)
            {
                yield return new WaitForEndOfFrame(); // Brain(LateUpdate)이 카메라를 옮긴 뒤 측정
                float e = CollinearError(t);
                maxErr = Mathf.Max(maxErr, e);
                sumErr += e;
                frames++;
            }
            pc.SetCommand(new AlicesLastHope.Player.PlayerCommand { lockOn = true, lockTargetPosition = t.TargetPosition, lockStabilizeDistance = 0.3f });
            float stopMax = 0f;
            for (float t0 = Time.time; Time.time - t0 < 1f;)
            {
                yield return new WaitForEndOfFrame(); // Brain(LateUpdate)이 카메라를 옮긴 뒤 측정
                stopMax = Mathf.Max(stopMax, CollinearError(t));
            }
            yield return WaitSeconds(0.5f);
            yield return new WaitForEndOfFrame();
            float final = CollinearError(t);
            pc.ManualSimulation = true;
            Time.captureDeltaTime = 0f;
            Vector3 o = player.transform.position - t.transform.position; o.y = 0f;
            string mode = fixedFps > 0 ? $"fixed {fixedFps}fps" : "real frames";
            Measure($"orbit stationary target r3 sprint={sprint} {mode}: steady collinear mean {sumErr / Mathf.Max(1, frames):F2} max {maxErr:F2} deg, after stop max {stopMax:F2} final {final:F2} deg, radius {o.magnitude:F3} m");
            if (fixedFps > 0) Assert.That(maxErr, Is.LessThanOrEqualTo(2f), "steady orbit keeps camera-Alice-target collinear");
            Assert.That(final, Is.LessThanOrEqualTo(2f));
            Assert.That(o.magnitude, Is.EqualTo(3f).Within(0.02f), "radius kept through deceleration");
        }

        [UnityTest]
        public IEnumerator Locked_MouseAndRecenterIgnored_ReleaseKeepsAxes()
        {
            var t = MakeTarget("T", new Vector3(-3f, 0f, 5f));
            yield return Frames();
            lockOn.TryAcquire();
            yield return WaitSeconds(0.5f);
            cam.BeginRecenter();
            yield return Frames(3);
            Assert.That(CollinearError(t), Is.LessThanOrEqualTo(2f), "recenter does not move a locked camera");
            Assert.That(cam.IsRecentering, Is.False);
            float yaw = cam.Yaw, pitch = cam.Pitch;
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            yield return WaitSeconds(0.3f);
            Measure($"release: yaw {yaw:F2} -> {cam.Yaw:F2}, pitch {pitch:F2} -> {cam.Pitch:F2}");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, cam.Yaw)), Is.LessThan(0.01f), "no auto recenter after release");
            Assert.That(cam.Pitch, Is.EqualTo(pitch).Within(0.01f));
            Assert.That(cam.IsLockTracking, Is.False);
        }

        [UnityTest]
        public IEnumerator BossRadius_SmoothlyTo6_AndBackOnRelease()
        {
            MakeBoss(new Vector3(0f, 0f, 14f));
            yield return Frames();
            float baseRadius = cam.Radius;
            Assert.That(lockOn.TryAcquire(), Is.True);
            float maxStep = 0f, prev = cam.Radius;
            for (float t0 = Time.time; Time.time - t0 < 1.5f;)
            {
                yield return null;
                maxStep = Mathf.Max(maxStep, Mathf.Abs(cam.Radius - prev));
                prev = cam.Radius;
            }
            Assert.That(cam.Radius, Is.EqualTo(6f).Within(0.05f));
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;)
            {
                yield return null;
                maxStep = Mathf.Max(maxStep, Mathf.Abs(cam.Radius - prev));
                prev = cam.Radius;
            }
            Measure($"boss radius {baseRadius:F2} -> 6 -> {cam.Radius:F2}, max per-frame radius change {maxStep:F3} m");
            Assert.That(cam.Radius, Is.EqualTo(baseRadius).Within(0.05f));
            Assert.That(maxStep, Is.LessThan(0.5f), "no radius jump");
        }

        [UnityTest]
        public IEnumerator FastOrbitingTarget_MeasureLagAndRotation()
        {
            var t = MakeTarget("Orbiter", new Vector3(0f, 0f, 4f));
            yield return Frames();
            lockOn.TryAcquire();
            yield return WaitSeconds(0.3f);
            float angle = 0f, maxErr = 0f, sumErr = 0f, maxStepDeg = 0f, prevYaw = cam.Yaw;
            int frames = 0;
            for (float t0 = Time.time; Time.time - t0 < 3f;)
            {
                angle += 120f * Time.deltaTime; // 120 deg/s, 반경 4m
                t.transform.position = Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 4f) + new Vector3(player.transform.position.x, 0f, player.transform.position.z);
                yield return null;
                float err = Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, cam.LockDesiredYaw));
                maxErr = Mathf.Max(maxErr, err);
                sumErr += err;
                maxStepDeg = Mathf.Max(maxStepDeg, Mathf.Abs(Mathf.DeltaAngle(prevYaw, cam.Yaw)));
                prevYaw = cam.Yaw;
                frames++;
            }
            Assert.That(lockOn.IsLocked, Is.True);
            float mean = sumErr / Mathf.Max(1, frames);
            Measure($"fast orbiter 120deg/s r4: mean yaw lag {mean:F2} deg, max {maxErr:F2} deg, max per-frame rotation {maxStepDeg:F2} deg over {frames} frames");
            Assert.That(mean, Is.LessThan(30f), "camera keeps up with a fast target");
            Assert.That(float.IsNaN(cam.Yaw), Is.False);
        }

        [UnityTest]
        public IEnumerator TargetMovesBehindPlayer_YawWrapsWithoutSpin()
        {
            var t = MakeTarget("T", new Vector3(0.5f, 0f, 6f));
            yield return Frames();
            lockOn.TryAcquire();
            yield return WaitSeconds(0.4f);
            t.transform.position = new Vector3(-0.5f, 0f, -6f); // 반대편(±180 경계)
            Physics.SyncTransforms();
            float travelled = 0f, prev = cam.Yaw;
            for (float t0 = Time.time; Time.time - t0 < 1.5f;)
            {
                yield return null;
                travelled += Mathf.Abs(Mathf.DeltaAngle(prev, cam.Yaw));
                prev = cam.Yaw;
            }
            float err = CollinearError(t);
            Measure($"target jumped behind: total yaw travel {travelled:F1} deg, final collinear error {err:F2} deg");
            Assert.That(travelled, Is.LessThan(200f), "takes the short way, no extra spins");
            Assert.That(err, Is.LessThanOrEqualTo(2f));
        }

        [UnityTest]
        public IEnumerator VeryCloseTarget_KeepsLastYaw()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 3f));
            yield return Frames();
            lockOn.TryAcquire();
            yield return WaitSeconds(0.4f);
            float yaw = cam.Yaw;
            t.transform.position = player.transform.position + new Vector3(0.2f, 0f, -0.1f); // 0.22m: 안정화 거리 안
            Physics.SyncTransforms();
            yield return WaitSeconds(0.4f);
            Measure($"very close target: yaw {yaw:F2} -> {cam.Yaw:F2}");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, cam.Yaw)), Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator HighTarget_PitchStaysInLimits_AndFramingReported()
        {
            var t = MakeTarget("High", new Vector3(0f, 3f, 6f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            yield return WaitSeconds(0.8f);
            Measure($"high target (center +4m at 6m): pitch {cam.Pitch:F1} (desired {cam.LockDesiredPitch:F1}), framing feasible {cam.LockFramingFeasible}");
            Assert.That(cam.Pitch, Is.InRange(-10f, 60f));
            Assert.That(cam.Pitch, Is.LessThan(15f), "lowers pitch to show a high target");
            Vector3 vp = unityCamera.WorldToViewportPoint(t.TargetPosition);
            Assert.That(vp.z, Is.GreaterThan(0f));
            Assert.That(vp.y, Is.InRange(0f, 1f), "target body center on screen");
        }

        [UnityTest]
        public IEnumerator ReleaseWhilePulledInByWall_NoCameraJump()
        {
            Wall(new Vector3(0f, 1.5f, -2f), new Vector3(6f, 3f, 0.3f)); // 카메라와 앨리스 사이 벽
            var t = MakeTarget("T", new Vector3(0f, 0f, 6f));
            yield return WaitSeconds(0.5f);
            lockOn.TryAcquire();
            yield return WaitSeconds(0.5f);
            Vector3 before = unityCamera.transform.position;
            float pulled = Vector3.Distance(before, player.transform.position + Vector3.up);
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            float maxStep = 0f;
            Vector3 prev = before;
            for (int i = 0; i < 20; i++)
            {
                yield return null;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(prev, unityCamera.transform.position));
                prev = unityCamera.transform.position;
            }
            Measure($"release while pulled in (camera {pulled:F2} m from pivot): max per-frame camera move {maxStep:F3} m");
            Assert.That(pulled, Is.LessThan(3.5f), "wall actually pulls the camera in");
            Assert.That(maxStep, Is.LessThan(0.2f));
        }

        // ---------------------------------------------------------------- marker

        [UnityTest]
        public IEnumerator Marker_FollowsTarget_SameFrame_HidesOnRelease()
        {
            Assert.That(marker, Is.Not.Null);
            var image = marker.GetComponentInChildren<Image>(true);
            Assert.That(image.raycastTarget, Is.False);
            Assert.That(rig.GetComponentInChildren<GraphicRaycaster>(true), Is.Null);
            Assert.That(Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None), Is.Empty);
            var t = MakeTarget("T", new Vector3(1f, 0f, 6f));
            yield return Frames();
            Assert.That(marker.IsShown, Is.False);
            lockOn.TryAcquire();
            Assert.That(marker.ShownTarget, Is.SameAs(t), "updates immediately on acquire");
            yield return new WaitForEndOfFrame();
            Vector3 expected = unityCamera.WorldToScreenPoint(t.TargetPosition);
            Assert.That(marker.IsShown, Is.True);
            Assert.That(Vector2.Distance(marker.ScreenPosition, expected), Is.LessThan(1f), "matches the camera after the Brain update (no one-frame lag)");
            float scale = image.canvas.scaleFactor;
            Measure($"marker size {image.rectTransform.sizeDelta.x} units x scale {scale:F3} = {image.rectTransform.sizeDelta.x * scale:F1} px at {Screen.height}p");
            Assert.That(scale, Is.EqualTo(Screen.height / 1080f).Within(0.01f), "scales with screen height");
            Assert.That(marker.Alpha, Is.EqualTo(1f));
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            Assert.That(marker.IsShown, Is.False, "hidden immediately on release");
            Assert.That(image.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator Marker_OccludedIsFaded_OffscreenIsHidden()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 6f));
            yield return Frames();
            lockOn.TryAcquire();
            Wall(new Vector3(0f, 1.5f, 3f), new Vector3(1.5f, 3f, 0.3f));
            yield return Frames(3);
            Assert.That(lockOn.CurrentTargetVisible, Is.False);
            Assert.That(marker.Alpha, Is.EqualTo(lockOn.Tuning.occludedMarkerAlpha).Within(1e-4f));
            lockOn.ManualTick = true; // 가림 해제 타이머를 멈추고 화면 밖 상태만 본다
            cam.enabled = false;      // 카메라 추적을 멈춰 대상이 화면 밖에 남게 한다
            t.transform.position = new Vector3(0f, 0f, -8f);
            Physics.SyncTransforms();
            yield return Frames(3);
            Assert.That(lockOn.IsLocked, Is.True);
            Assert.That(marker.IsShown, Is.False, "off screen: marker hidden, lock kept");
            cam.enabled = true;
        }
    }
}
