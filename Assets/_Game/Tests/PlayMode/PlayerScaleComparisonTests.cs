#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 앨리스 신장 변경(DD-028) 구도 확인. 실제 게임 씬과 락온 테스트 씬에서 실제 카메라(Cinemachine 출력)로 앨리스 몸의 화면 범위를 잰다.
    /// Explicit 캡처 테스트는 같은 위치의 화면을 PNG로 저장해 변경 전후를 비교하는 용도다(환경 변수 ALH_SHOT_DIR, 없으면 temporaryCachePath).
    /// </summary>
    public sealed class PlayerScaleComparisonTests
    {
        const string MeadowPath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string LockOnScenePath = "Assets/_Game/Scenes/Dev/LockOnTest.unity";

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSessionState.ResetForTests();
            var empty = SceneManager.CreateScene("ScaleTestEmpty_" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
            }
            yield return null;
        }

        static IEnumerator Load(string path)
        {
            // 오프닝을 검증하지 않는 테스트: 오프닝을 이미 본 세션으로 시작한다(Direct 시작, 3단계).
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        struct Framing
        {
            public float feet, head, cameraDistance;
            public Vector3 camera;
            public override string ToString() => $"Alice feet {feet:F3} head {head:F3} (span {head - feet:F3}), camera {camera:F2}, pivot→camera {cameraDistance:F2} m";
        }

        static Framing Sample(PlayerController player, Camera camera)
        {
            var body = player.GetComponent<CharacterController>();
            Vector3 foot = player.transform.position;
            Vector3 pivot = player.transform.Find("CameraPivot").position;
            return new Framing
            {
                feet = camera.WorldToViewportPoint(foot).y,
                head = camera.WorldToViewportPoint(foot + Vector3.up * body.height).y,
                camera = camera.transform.position,
                cameraDistance = Vector3.Distance(camera.transform.position, pivot),
            };
        }

        static IEnumerator Place(PlayerController player, PlayerCameraController cam, Vector3 foot, float yaw)
        {
            player.Teleport(foot, yaw);
            cam.SnapBehind(yaw);
            float t = 0f;
            while (t < 0.6f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForEndOfFrame();
        }

        static string ShotDirectory()
        {
            string dir = System.Environment.GetEnvironmentVariable("ALH_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.temporaryCachePath, "ScaleShots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        static void Capture(Camera camera, string name)
        {
            var rt = new RenderTexture(1280, 720, 24);
            var previous = camera.targetTexture;
            camera.targetTexture = rt;
            camera.Render();
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            camera.targetTexture = previous;
            string path = Path.Combine(ShotDirectory(), name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Measure("saved " + path);
        }

        /// <summary>시작 지점 기본 카메라(거리 4m, 15도)에서 앨리스 전신이 화면 안에 있고 너무 작거나 크지 않다.</summary>
        [UnityTest]
        public IEnumerator Meadow_DefaultCamera_FramesWholeAlice()
        {
            yield return Load(MeadowPath);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var cam = Object.FindFirstObjectByType<PlayerCameraController>();
            var camera = Camera.main;
            var spawn = GameObject.Find("PlayerSpawn_Temp").transform;
            yield return Place(player, cam, spawn.position, spawn.eulerAngles.y);
            var f = Sample(player, camera);
            Measure($"meadow spawn default camera (capsule {player.GetComponent<CharacterController>().height:F2} m): {f}");
            Assert.That(f.feet, Is.GreaterThan(0.05f), "feet on screen");
            Assert.That(f.head, Is.LessThan(0.95f), "head on screen");
            Assert.That(f.head - f.feet, Is.InRange(0.15f, 0.6f), "Alice neither tiny nor filling the screen");
        }

        [UnityTest, Explicit("Writes comparison screenshots")]
        public IEnumerator Capture_ScaleComparisonShots()
        {
            yield return Load(MeadowPath);
            var player = Object.FindFirstObjectByType<PlayerController>();
            var cam = Object.FindFirstObjectByType<PlayerCameraController>();
            var camera = Camera.main;
            string tag = $"{Mathf.RoundToInt(player.GetComponent<CharacterController>().height * 100f)}cm";
            var spawn = GameObject.Find("PlayerSpawn_Temp").transform;
            var shots = new (string name, Vector3 foot, float yaw)[]
            {
                ("meadow_spawn", spawn.position, spawn.eulerAngles.y),
                ("meadow_road_wall", new Vector3(15f, 0f, 0f), 150f),
                ("meadow_rabbit_hole", new Vector3(-31.5f, 0f, -6.5f), 260f),
            };
            foreach (var s in shots)
            {
                Vector3 foot = s.foot;
                if (foot.y == 0f && Physics.Raycast(new Vector3(foot.x, 30f, foot.z), Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    foot.y = hit.point.y + 0.02f;
                yield return Place(player, cam, foot, s.yaw);
                Measure($"{tag} {s.name}: {Sample(player, camera)}");
                Capture(camera, $"{tag}_{s.name}");
            }

            yield return Load(LockOnScenePath);
            player = Object.FindFirstObjectByType<PlayerController>();
            cam = Object.FindFirstObjectByType<PlayerCameraController>();
            camera = Camera.main;
            var reader = player.GetComponent<PlayerInputReader>();
            if (reader != null) reader.enabled = false;
            var lockOn = player.GetComponent<PlayerLockOn>();
            var zone = GameObject.Find("Spawn_12_Low target").transform;
            var target = Object.FindObjectsByType<LockOnTarget>(FindObjectsSortMode.None)
                .OrderBy(t => Vector3.Distance(t.transform.position, zone.position)).First();
            Vector3 to = target.transform.position - zone.position; to.y = 0f;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            yield return Place(player, cam, zone.position, yaw);
            Assert.That(lockOn.TryAcquire(), Is.True, "lock on the low target");
            float time = 0f;
            while (time < 1.5f) { time += Time.deltaTime; yield return null; }
            yield return new WaitForEndOfFrame();
            var f = Sample(player, camera);
            var tp = camera.WorldToViewportPoint(target.TargetPosition);
            Measure($"{tag} zone 12 low target locked: pitch {cam.Pitch:F1}, target viewport ({tp.x:F3}, {tp.y:F3}), {f}");
            Capture(camera, $"{tag}_lockon_zone12");
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
        }
    }
}
#endif
