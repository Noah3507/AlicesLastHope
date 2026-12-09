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
            Assert.That(pivot.position.y - player.transform.position.y, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(d.magnitude, Is.EqualTo(4f).Within(0.01f));
            Assert.That(cam.Pitch, Is.EqualTo(15f).Within(0.01f));
            Assert.That(new Vector2(d.x, d.z).magnitude, Is.EqualTo(3.864f).Within(0.01f));
            Assert.That(unityCamera.transform.position.y - player.transform.position.y, Is.EqualTo(2.035f).Within(0.01f));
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
                if (CameraDistance > 3.99f) { restored = Time.time - t0; break; }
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
            Assert.That(CameraDistance, Is.LessThan(4f));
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
    }
}
