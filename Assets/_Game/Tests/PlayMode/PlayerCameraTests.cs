using System.Collections;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 실제 Player·PlayerCameraRig 프리팹과 Cinemachine Brain으로 카메라와 근접 반투명을 검증한다.
    /// 실시간 프레임을 사용하므로 시간 기준 판정은 프레임 간격만큼 여유를 둔다.
    /// </summary>
    public sealed class PlayerCameraTests
    {
        GameObject player, rig, ground;
        readonly System.Collections.Generic.List<GameObject> extras = new();
        PlayerController pc;
        PlayerCameraController cam;
        Transform pivot;
        Camera unityCamera;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
#if UNITY_EDITOR
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0, -0.5f, 0);
            ground.transform.localScale = new Vector3(100, 1, 100);
            var playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player/Player.prefab");
            var rigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab");
            player = Object.Instantiate(playerPrefab);
            pc = player.GetComponent<PlayerController>();
            player.GetComponent<PlayerInputReader>().enabled = false; // 키보드 대신 테스트가 명령을 넣는다
            pc.ManualSimulation = true;
            pivot = player.transform.Find("CameraPivot");
            rig = Object.Instantiate(rigPrefab);
            cam = rig.GetComponentInChildren<PlayerCameraController>();
            cam.Bind(pc);
            unityCamera = rig.GetComponentInChildren<Camera>();
            Physics.SyncTransforms();
#endif
            yield return null;
            yield return null;
            Settle();
            cam.SnapBehind(pc.FacingYaw);
            yield return WaitSeconds(0.1f);
        }

        [TearDown]
        public void TearDown()
        {
            // 안전망(N-2): 시간 고정 테스트가 자기 try/finally 밖에서 중단돼도 다음 테스트로 고정 프레임 시간이 새지 않게 한다.
            Time.captureDeltaTime = 0f;
            foreach (var go in extras) if (go != null) Object.Destroy(go);
            extras.Clear();
            Object.Destroy(rig);
            Object.Destroy(player);
            Object.Destroy(ground);
        }

        void Settle()
        {
            for (int i = 0; i < 30; i++) { pc.SetCommand(default); pc.Simulate(1f / 60f); }
        }

        static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
            yield return null;
        }

        float CameraDistance => Vector3.Distance(unityCamera.transform.position, pivot.position);

        GameObject Wall(string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            extras.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        [UnityTest]
        public IEnumerator Default_OrbitMatchesSpec()
        {
            yield return null;
            Vector3 d = unityCamera.transform.position - pivot.position;
            Measure($"distance {d.magnitude:F3}, horizontal {new Vector2(d.x, d.z).magnitude:F3}, cam height from feet {unityCamera.transform.position.y - player.transform.position.y:F3}, pitch {cam.Pitch:F2}");
            Assert.That(pivot.position.y - player.transform.position.y, Is.EqualTo(cam.Tuning.pivotHeight).Within(1e-3f));
            Assert.That(d.magnitude, Is.EqualTo(3.2f).Within(0.01f));
            Assert.That(cam.Pitch, Is.EqualTo(15f).Within(0.01f));
            Assert.That(new Vector2(d.x, d.z).magnitude, Is.EqualTo(3.091f).Within(0.01f));
            Assert.That(unityCamera.transform.position.y - player.transform.position.y, Is.EqualTo(2.028f).Within(0.01f)); // 1.2 + 3.2·sin15° (Step 16 2차 검수, 이전 거리 4에서 2.235)
            // 등 뒤: 카메라는 캐릭터 정면 반대쪽
            Assert.That(Vector3.Dot(d.normalized, player.transform.forward), Is.LessThan(-0.9f));
        }

        [UnityTest]
        public IEnumerator Pitch_IsClampedBetweenMinusTenAndSixty()
        {
            cam.AddLookInput(new Vector2(0f, -100000f)); // 마우스 아래 → 카메라 위로
            yield return null;
            Assert.That(cam.Pitch, Is.EqualTo(60f).Within(0.01f));
            cam.AddLookInput(new Vector2(0f, 100000f));
            yield return null;
            Assert.That(cam.Pitch, Is.EqualTo(-10f).Within(0.01f));
            yield return null;
            Vector3 d = unityCamera.transform.position - pivot.position;
            float elevation = Mathf.Asin(d.y / d.magnitude) * Mathf.Rad2Deg;
            Measure($"-10 limit: elevation {elevation:F2}°, distance {d.magnitude:F3}");
            Assert.That(elevation, Is.EqualTo(-10f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator Recenter_TakesPointTwoSecondsAndUsesShortestPath()
        {
            pc.Teleport(player.transform.position, -170f);
            Settle();
            cam.SnapBehind(170f);
            cam.AddLookInput(new Vector2(0f, -200f)); // 수직 각도 변경
            yield return null;
            float startYaw = cam.Yaw;
            cam.BeginRecenter();
            float t0 = Time.time, maxDeviation = 0f;
            bool sawMidway = false;
            while (cam.IsRecentering && Time.time - t0 < 1f)
            {
                yield return null;
                float fromStart = Mathf.Abs(Mathf.DeltaAngle(startYaw, cam.Yaw));
                maxDeviation = Mathf.Max(maxDeviation, fromStart);
                if (fromStart > 2f && fromStart < 18f) sawMidway = true;
            }
            float duration = Time.time - t0;
            Measure($"recenter duration {duration:F3}s, final yaw {cam.Yaw:F2}, pitch {cam.Pitch:F2}, max yaw travel {maxDeviation:F2}°");
            Assert.That(duration, Is.EqualTo(0.2f).Within(0.05f));
            Assert.That(Mathf.DeltaAngle(cam.Yaw, -170f), Is.EqualTo(0f).Within(0.1f));
            Assert.That(cam.Pitch, Is.EqualTo(15f).Within(0.1f));
            Assert.That(maxDeviation, Is.LessThanOrEqualTo(20.5f), "Must take the 20° shortest path, not 340°");
            Assert.That(sawMidway, Is.True, "Recenter should interpolate, not teleport");
        }

        [UnityTest]
        public IEnumerator Camera_DoesNotAutoRotateWhileMovingOrIdle()
        {
            float yaw0 = cam.Yaw, pitch0 = cam.Pitch;
            for (int i = 0; i < 60; i++)
            {
                pc.SetCommand(PlayerTestWorld.Move(Quaternion.Euler(0f, 90f, 0f) * Vector3.forward, true));
                pc.Simulate(1f / 60f);
                yield return null;
            }
            Assert.That(Mathf.Abs(pc.FacingYaw - 90f), Is.LessThan(1f));
            Assert.That(cam.Yaw, Is.EqualTo(yaw0).Within(0.01f));
            pc.SetCommand(default);
            yield return WaitSeconds(1.5f);
            Assert.That(cam.Yaw, Is.EqualTo(yaw0).Within(0.01f));
            Assert.That(cam.Pitch, Is.EqualTo(pitch0).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator Collision_WallPullsCameraInAndRestores()
        {
            // 카메라 뒤 2m 지점에 벽
            var wall = Wall("Wall", new Vector3(0f, 1.5f, -2f), new Vector3(6f, 4f, 0.4f));
            yield return WaitSeconds(0.2f);
            float pulled = CameraDistance;
            float camZ = unityCamera.transform.position.z;
            Measure($"wall: distance {pulled:F3}, camera z {camZ:F3}");
            Assert.That(pulled, Is.LessThan(2.0f));
            Assert.That(camZ, Is.GreaterThan(-1.8f), "Camera must stay in front of the wall face");
            Object.Destroy(wall);
            extras.Remove(wall);
            Physics.SyncTransforms();
            float t0 = Time.time, restored = -1f;
            while (Time.time - t0 < 3f)
            {
                yield return null;
                if (CameraDistance > cam.Tuning.distance - 0.01f) { restored = Time.time - t0; break; }
            }
            Measure($"restored to 4m after {restored:F3}s");
            Assert.That(restored, Is.GreaterThan(0f));
        }

        [UnityTest]
        public IEnumerator Collision_NoDistanceJitterWhileHoldingAgainstWall()
        {
            Wall("Wall", new Vector3(0f, 1.5f, -2f), new Vector3(6f, 4f, 0.4f));
            yield return WaitSeconds(0.5f);
            float min = float.MaxValue, max = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                min = Mathf.Min(min, CameraDistance);
                max = Mathf.Max(max, CameraDistance);
            }
            Measure($"distance {min:F4}~{max:F4}");
            Assert.That(max - min, Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator Collision_FloorKeepsCameraOutOfRisingGround()
        {
            // 캐릭터 뒤쪽으로 20도 오르는 언덕. -10도 시점의 기본 카메라 위치(z ≈ -3.94, y ≈ 0.31)는 언덕 안쪽이다.
            const float angle = 20f;
            var rot = Quaternion.Euler(angle, 0f, 0f); // -Z 방향으로 오름
            float a = angle * Mathf.Deg2Rad, length = 10f;
            Vector3 topCenter = new Vector3(0f, length * Mathf.Sin(a) / 2f, -1f - length * Mathf.Cos(a) / 2f);
            var hill = Wall("Hill", topCenter - rot * Vector3.up * 0.25f, new Vector3(10f, 0.5f, length));
            hill.transform.rotation = rot;
            Physics.SyncTransforms();
            cam.AddLookInput(new Vector2(0f, 100000f));
            yield return WaitSeconds(0.3f);
            Vector3 p = unityCamera.transform.position;
            float surfaceY = Mathf.Max(0f, (-p.z - 1f) * Mathf.Tan(a));
            bool overlapping = Physics.CheckSphere(p, 0.05f, ~0, QueryTriggerInteraction.Ignore);
            Measure($"rising ground: camera {p}, surface y at camera {surfaceY:F3}, distance {CameraDistance:F3}, pitch {cam.Pitch:F2}, overlapping {overlapping}");
            Assert.That(overlapping, Is.False, "Camera must not be inside the ground");
            Assert.That(p.y, Is.GreaterThan(surfaceY));
            Assert.That(CameraDistance, Is.LessThan(cam.Tuning.distance));
        }

        [UnityTest]
        public IEnumerator Fade_BecomesTransparentNearAndRestoresOriginalMaterials()
        {
            var fade = player.GetComponentInChildren<CameraProximityFade>();
            var renderers = player.GetComponentsInChildren<Renderer>();
            var originals = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++) originals[i] = renderers[i].sharedMaterials;

            // 카메라 뒤 0.9m에 벽 → 거리 약 0.7m
            var wall = Wall("NearWall", new Vector3(0f, 1.5f, -0.9f), new Vector3(6f, 4f, 0.2f));
            yield return WaitSeconds(0.4f);
            float near = CameraDistance;
            Measure($"near wall: distance {near:F3}, opacity {fade.CurrentOpacity:F3}");
            Assert.That(near, Is.LessThan(1f));
            Assert.That(fade.CurrentOpacity, Is.LessThan(0.99f));
            Assert.That(fade.CurrentOpacity, Is.GreaterThanOrEqualTo(0.3f - 1e-3f));
            var mat = renderers[0].sharedMaterial;
            Assert.That(mat, Is.Not.SameAs(originals[0][0]), "Faded material copy expected while transparent");
            Assert.That(mat.renderQueue, Is.GreaterThanOrEqualTo(3000), "Must render in the transparent queue");
            Assert.That(mat.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"), Is.True);
            Assert.That(originals[0][0].renderQueue, Is.LessThan(3000), "Original material must remain opaque");
            int copies = fade.CreatedMaterialCount;

            for (int cycle = 0; cycle < 4; cycle++)
            {
                wall.SetActive(false); Physics.SyncTransforms();
                yield return WaitSeconds(0.5f);
                Assert.That(fade.CurrentOpacity, Is.EqualTo(1f));
                for (int i = 0; i < renderers.Length; i++)
                    CollectionAssert.AreEqual(originals[i], renderers[i].sharedMaterials, "Original shared materials must be restored");
                wall.SetActive(true); Physics.SyncTransforms();
                yield return WaitSeconds(0.4f);
                Assert.That(fade.CurrentOpacity, Is.LessThan(0.99f));
            }
            Measure($"material copies after 5 fade cycles: {fade.CreatedMaterialCount} (first cycle {copies})");
            Assert.That(fade.CreatedMaterialCount, Is.EqualTo(copies), "Copies must not accumulate");
        }

        // ------------------------------------------------------------- Step smoothing / sensitivity

        IEnumerator DriveStairs(float rise, int count, System.Action<float> perFrame)
        {
            // +Z로 내려가는 계단. 카메라가 계단 위쪽 뒤편에 있도록 플레이어는 +Z를 본다.
            float top = rise * count;
            Wall("StairTop", new Vector3(0f, top / 2f, -1f), new Vector3(3f, top, 4f));
            for (int i = 1; i < count; i++)
            {
                float h = rise * (count - i);
                Wall($"Stair{i}", new Vector3(0f, h / 2f, 1f + (i - 1) * 0.6f + 0.3f), new Vector3(3f, h, 0.6f));
            }
            pc.Teleport(new Vector3(0f, top + 0.05f, -1f), 0f);
            Settle();
            cam.SnapBehind(0f);
            yield return WaitSeconds(0.2f);
            float end = 1f + (count - 1) * 0.6f + 1.5f;
            for (int i = 0; i < 3000 && player.transform.position.z < end; i++) // 느린 걷기로도 계단을 다 내려갈 만큼
            {
                pc.SetCommand(PlayerTestWorld.Move(Vector3.forward));
                pc.Simulate(Time.deltaTime > 0f ? Mathf.Min(Time.deltaTime, 1f / 30f) : 1f / 60f);
                yield return null;
                perFrame?.Invoke(Time.deltaTime);
            }
        }

        [UnityTest]
        public IEnumerator Stairs_CameraAndVisualHeightChangeSmoothly()
        {
            var smoother = player.GetComponent<GroundStepSmoother>();
            Assert.That(smoother, Is.Not.Null, "Player prefab should have GroundStepSmoother");
            var visual = player.transform.Find("Visual");
            var cams = new System.Collections.Generic.List<float>();
            var roots = new System.Collections.Generic.List<float>();
            float maxOffset = 0f;
            yield return DriveStairs(0.3f, 5, _ =>
            {
                cams.Add(pivot.position.y);
                roots.Add(player.transform.position.y + 1f);
                maxOffset = Mathf.Max(maxOffset, Mathf.Abs(smoother.Offset));
            });
            pc.SetCommand(default);
            yield return WaitSeconds(0.6f);
            // 높이 변화의 꺾임 정도(2차 차분 합)와 프레임당 최대 변화량을 루트와 비교한다.
            float Rough(System.Collections.Generic.List<float> ys) { float r = 0f; for (int i = 2; i < ys.Count; i++) r += Mathf.Abs(ys[i] - 2f * ys[i - 1] + ys[i - 2]); return r; }
            float MaxStep(System.Collections.Generic.List<float> ys) { float m = 0f; for (int i = 1; i < ys.Count; i++) m = Mathf.Max(m, Mathf.Abs(ys[i] - ys[i - 1])); return m; }
            Assert.That(roots[0] - roots[^1], Is.EqualTo(1.5f).Within(0.05f), "walked down all the stairs");
            float rootRough = Rough(roots), pivotRough = Rough(cams);
            Measure($"stairs 0.3m: root max step {MaxStep(roots):F3}m/frame, pivot max step {MaxStep(cams):F3}m/frame, roughness root {rootRough:F3} / pivot {pivotRough:F3}, max offset {maxOffset:F3}m, final offset {smoother.Offset:F4}, frames {roots.Count}");
            Assert.That(pivotRough, Is.LessThan(rootRough * 0.6f), "Camera pivot height should change more smoothly than the root");
            Assert.That(maxOffset, Is.LessThanOrEqualTo(0.45f));
            Assert.That(Mathf.Abs(smoother.Offset), Is.LessThan(0.001f), "Smoothing must settle");
            Assert.That(pivot.position.y - player.transform.position.y, Is.EqualTo(cam.Tuning.pivotHeight).Within(0.001f));
            Assert.That(visual.position.y - player.transform.position.y, Is.EqualTo(0f).Within(0.001f));
        }

        /// <summary>
        /// 긴 프레임(0.1초)에서도 계단 높이 보정이 루트보다 크게 튀지 않고 정착하며, 실제 낙하에는 보정이 생기지 않는다.
        /// </summary>
        [UnityTest]
        public IEnumerator Hitch_StepSmoothingHasNoAbnormalJumps()
        {
            var smoother = player.GetComponent<GroundStepSmoother>();
            Time.captureDeltaTime = 0.1f;
            try
            {
                // 계단 0.3m를 0.1초 프레임으로 내려간다.
                float top = 1.5f;
                Wall("StairTop", new Vector3(0f, top / 2f, -1f), new Vector3(3f, top, 4f));
                for (int i = 1; i < 5; i++)
                {
                    float h = 0.3f * (5 - i);
                    Wall($"Stair{i}", new Vector3(0f, h / 2f, 1f + (i - 1) * 0.6f + 0.3f), new Vector3(3f, h, 0.6f));
                }
                pc.Teleport(new Vector3(0f, top + 0.05f, -1f), 0f);
                Settle();
                yield return null;
                float maxOffset = 0f, maxRootStep = 0f, maxPivotStep = 0f;
                float prevRoot = player.transform.position.y, prevPivot = pivot.position.y;
                for (int i = 0; i < 30 && player.transform.position.z < 5f; i++)
                {
                    pc.SetCommand(PlayerTestWorld.Move(Vector3.forward, true));
                    pc.Simulate(0.1f);
                    yield return null;
                    maxOffset = Mathf.Max(maxOffset, Mathf.Abs(smoother.Offset));
                    maxRootStep = Mathf.Max(maxRootStep, Mathf.Abs(player.transform.position.y - prevRoot));
                    maxPivotStep = Mathf.Max(maxPivotStep, Mathf.Abs(pivot.position.y - prevPivot));
                    prevRoot = player.transform.position.y;
                    prevPivot = pivot.position.y;
                }
                pc.SetCommand(default);
                for (int i = 0; i < 10; i++) { pc.Simulate(0.1f); yield return null; }
                Measure($"hitch stairs: root max step {maxRootStep:F3}m, pivot max step {maxPivotStep:F3}m, max offset {maxOffset:F3}m, final offset {smoother.Offset:F4}");
                Assert.That(maxOffset, Is.LessThanOrEqualTo(0.45f));
                Assert.That(maxPivotStep, Is.LessThanOrEqualTo(maxRootStep + 0.001f), "camera pivot must not jump more than the root");
                Assert.That(Mathf.Abs(smoother.Offset), Is.LessThan(0.001f));
                Assert.That(pivot.position.y - player.transform.position.y, Is.EqualTo(cam.Tuning.pivotHeight).Within(0.001f));

                // 0.5m 턱에서 실제 낙하: 보정이 생기면 안 된다.
                Wall("Ledge", new Vector3(10f, 0.25f, -3f), new Vector3(3f, 0.5f, 6f));
                pc.Teleport(new Vector3(10f, 0.55f, -2f), 0f);
                Settle();
                yield return null;
                float fallOffset = 0f;
                for (int i = 0; i < 15; i++)
                {
                    pc.SetCommand(PlayerTestWorld.Move(Vector3.forward, true));
                    pc.Simulate(0.1f);
                    yield return null;
                    fallOffset = Mathf.Max(fallOffset, Mathf.Abs(smoother.Offset));
                }
                Measure($"hitch 0.5m ledge fall: max smoothing offset {fallOffset:F4}");
                Assert.That(fallOffset, Is.LessThan(0.001f), "a real fall must not be smoothed like a stair");
            }
            finally { Time.captureDeltaTime = 0f; }
        }

        [UnityTest]
        public IEnumerator Slope_DoesNotLagCameraOrVisual()
        {
            var smoother = player.GetComponent<GroundStepSmoother>();
            float angle = 30f, length = 8f, a = angle * Mathf.Deg2Rad;
            var rot = Quaternion.Euler(-angle, 0f, 0f);
            Vector3 center = new Vector3(0f, length * Mathf.Sin(a) / 2f, 1f + length * Mathf.Cos(a) / 2f) - rot * Vector3.up * 0.2f;
            var ramp = Wall("Ramp", center, new Vector3(3f, 0.4f, length));
            ramp.transform.rotation = rot;
            Physics.SyncTransforms();
            yield return null;
            float maxOffset = 0f, maxY = 0f;
            for (int i = 0; i < 120; i++)
            {
                pc.SetCommand(PlayerTestWorld.Move(Vector3.forward, true));
                pc.Simulate(1f / 60f);
                yield return null;
                if (!pc.IsGrounded) break; // 경사로 끝(위쪽 발판 없음)에서 멈춘다
                maxOffset = Mathf.Max(maxOffset, Mathf.Abs(smoother.Offset));
                maxY = Mathf.Max(maxY, player.transform.position.y);
            }
            Measure($"slope 30 run up: max y {maxY:F2}, max smoothing offset {maxOffset:F4}");
            Assert.That(maxY, Is.GreaterThan(3f));
            Assert.That(maxOffset, Is.LessThan(0.02f));
        }

        [UnityTest]
        public IEnumerator Jump_CameraPivotFollowsRootExactly()
        {
            var smoother = player.GetComponent<GroundStepSmoother>();
            pc.SetCommand(PlayerTestWorld.Move(Vector3.zero, jump: true));
            pc.Simulate(1f / 60f);
            float maxError = 0f;
            for (int i = 0; i < 40 && !pc.IsGrounded; i++)
            {
                pc.SetCommand(default);
                pc.Simulate(1f / 60f);
                yield return null;
                maxError = Mathf.Max(maxError, Mathf.Abs(pivot.position.y - player.transform.position.y - cam.Tuning.pivotHeight));
            }
            Measure($"jump: max pivot height error {maxError:F4}m, offset {smoother.Offset:F4}");
            Assert.That(maxError, Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator Sensitivity_ScaleAndFrameIndependence()
        {
            Assert.That(cam.SensitivityScale, Is.EqualTo(1f));
            float y0 = cam.Yaw;
            cam.AddLookInput(new Vector2(100f, 0f));
            float single = Mathf.DeltaAngle(y0, cam.Yaw);
            cam.SnapBehind(0f);
            yield return null;
            y0 = cam.Yaw;
            for (int i = 0; i < 10; i++) { cam.AddLookInput(new Vector2(10f, 0f)); yield return null; }
            float split = Mathf.DeltaAngle(y0, cam.Yaw);
            cam.SnapBehind(0f);
            cam.SensitivityScale = 1.5f;
            y0 = cam.Yaw;
            float p0 = cam.Pitch;
            cam.AddLookInput(new Vector2(100f, -100f));
            float scaledYaw = Mathf.DeltaAngle(y0, cam.Yaw), scaledPitch = cam.Pitch - p0;
            Measure($"sensitivity: 100px = {single:F2}° (one frame) / {split:F2}° (10 frames), x1.5 = {scaledYaw:F2}° yaw, {scaledPitch:F2}° pitch, effective {cam.EffectiveSensitivity:F3}°/px");
            Assert.That(split, Is.EqualTo(single).Within(1e-3f));
            Assert.That(single, Is.EqualTo(100f * cam.Tuning.mouseSensitivity).Within(1e-3f));
            Assert.That(scaledYaw, Is.EqualTo(single * 1.5f).Within(1e-3f));
            Assert.That(scaledPitch, Is.EqualTo(single * 1.5f).Within(1e-3f));
        }

        [UnityTest]
        public IEnumerator Collision_PullInDampingComparison_NeverShowsBehindWall([Values(0f, 0.05f)] float pullIn)
        {
            // 실제 프레임 속도와 무관하게 같은 조건(초당 300도, 프레임 1/60 s, 90프레임 = 450도)을 검증하도록 프레임 시간을 고정한다.
            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                cam.SetCollisionPullInTime(pullIn);
                Wall("SideWall", new Vector3(-2f, 1.5f, 0f), new Vector3(0.4f, 4f, 12f)); // 면 x = -1.8
                yield return WaitSeconds(0.2f);
                float minGap = float.MaxValue, maxPull = 0f, prev = CameraDistance;
                for (int i = 0; i < 90; i++)
                {
                    // 빠르게(초당 300도) 카메라를 벽 쪽으로 돌린다.
                    cam.AddLookInput(new Vector2(300f * Time.deltaTime / cam.EffectiveSensitivity, 0f));
                    yield return null;
                    minGap = Mathf.Min(minGap, unityCamera.transform.position.x - (-1.8f));
                    maxPull = Mathf.Max(maxPull, prev - CameraDistance);
                    prev = CameraDistance;
                }
                Measure($"pull-in damping {pullIn}s: min camera gap to wall face {minGap:F3}m, max pull-in per frame {maxPull:F3}m");
                Assert.That(minGap, Is.GreaterThan(0f), "Camera must stay in front of the wall face");
            }
            finally
            {
                if (cam != null) cam.SetCollisionPullInTime(-1f);
                Time.captureDeltaTime = previousCapture;
            }
        }
    }
}
