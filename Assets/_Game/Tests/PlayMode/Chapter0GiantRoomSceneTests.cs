#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AliceGiantRoom;
using AliceLevel;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 7-1 실제 거인의 방 플레이 씬 검증(도착·초기 상태·카메라·재시작·낙하·렌더 원복). 씬이 크므로 테스트마다 필요한 로드만 한다.
    /// 모든 대기는 실제 시간 상한을 두고, 실패 시 상태를 남긴다. 등산 경로의 실제 조작 통과는 여기서 다루지 않는다(7-1 보고서·사용자 검수).
    /// </summary>
    public sealed class Chapter0GiantRoomSceneTests
    {
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string MeadowPath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string ArrivalPath = "Assets/_Game/Data/Dialogue/Chapter0_GiantRoomArrival.asset";

        int loads;
        Chapter0Director director;
        GameHud hud;
        DialogueRunner runner;
        PlayerController player;
        GameplayInputGate gate;
        FallRecovery recovery;
        GiantRoomView view;
        Chapter0HudPresenter presenter;
        RenderPipelineAsset grPipeline;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen(); // 초원 오프닝을 본 세션(토끼굴로 들어온 상황)
            loads = 0;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try
            {
                var empty = SceneManager.CreateScene("GiantRoomSceneTestEmpty_" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
                }
                yield return null;
            }
            finally { GameSessionState.ResetForTests(); }
        }

        static T InScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != GiantRoomPath) return;
            loads++;
            director = InScene<Chapter0Director>(scene);
            hud = InScene<GameHud>(scene);
            runner = InScene<DialogueRunner>(scene);
            player = InScene<PlayerController>(scene);
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            view = InScene<GiantRoomView>(scene);
            presenter = InScene<Chapter0HudPresenter>(scene);
            var setup = InScene<GiantRoomRenderSetup>(scene);
            grPipeline = setup != null ? setup.pipeline : null;
            var reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null) runner.FocusOverride = true;
        }

        string Diag() => director == null ? "no director" :
            $"opening={director.Opening?.State}/{director.Opening?.Result} issue='{director.Opening?.LastIssue}' started={director.HasGameplayStarted} " +
            $"gate=[{(gate != null ? gate.DescribeOwners() : "-")}] alpha={(hud != null ? hud.ScreenFader.Alpha : -1f):F2} dialogue={(runner != null ? runner.State.ToString() : "-")} " +
            $"player={(player != null ? player.transform.position.ToString("F2") : "-")} recovering={(recovery != null && recovery.IsRecovering)} count={(recovery != null ? recovery.RecoveryCount : -1)}";

        IEnumerator WaitUntil(Func<bool> done, float realCap, string what, Action eachFrame = null)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {Diag()}");
                eachFrame?.Invoke();
                yield return null;
            }
        }

        IEnumerator LoadGiantRoom(int expectedLoads)
        {
            var op = SceneManager.LoadSceneAsync(GiantRoomPath, LoadSceneMode.Single);
            yield return WaitUntil(() => op.isDone && loads >= expectedLoads, 120f, "Giant's Room load");
        }

        static int ScreenCameras() => Camera.allCameras.Count(c => c.targetTexture == null && c.cameraType == CameraType.Game);

        [UnityTest]
        public IEnumerator Arrival_InitialState_Cameras_FirstObjective_Restart_Fall()
        {
            // 첫 렌더 프레임부터 도착 연출 페이드 인 전까지 완전 암전인지 실제 카메라 프레임으로 확인한다.
            int black = 0, lit = 0;
            bool fadeInSeen = false;
            float firstFrameAlpha = -1f;
            void OnCamera(ScriptableRenderContext _, Camera cam)
            {
                if (cam.cameraType != CameraType.Game || cam.targetTexture != null || cam.gameObject.scene.path != GiantRoomPath) return;
                if (director == null || director.Opening == null) return;
                if (firstFrameAlpha < 0f) firstFrameAlpha = hud.ScreenFader.Alpha;
                if (director.Opening.State == Chapter0OpeningState.FadingIn) fadeInSeen = true; // 대사 전 페이드 인(enum 순서상 Dialogue < FadingIn이라 래치로 판단)
                if (fadeInSeen) return;
                if (hud.ScreenFader.Alpha >= 0.999f) black++; else lit++;
            }
            RenderPipelineManager.beginCameraRendering += OnCamera;
            try
            {
                yield return LoadGiantRoom(1);
                Assert.That(director, Is.Not.Null);
                Assert.That(director.IntroPolicy, Is.EqualTo(Chapter0IntroPolicy.ArrivalOncePerSession));
                Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
                Assert.That(director.Opening.Sequence, Is.SameAs(UnityEditor.AssetDatabase.LoadAssetAtPath<DialogueSequence>(ArrivalPath)));
                Assert.That(director.Opening.FadeInBeforeDialogue, Is.True);

                // 초기 상태: 침수 전·다리 없음·문 경로 벽 켬(맵 저장값과 무관), 맵 진행 스크립트 꺼짐
                var scene = SceneManager.GetSceneByPath(GiantRoomPath);
                var state = InScene<GiantRoomState>(scene);
                Assert.That(state.flooded || state.bridgePlaced, Is.False, "dry, no bridge");
                Assert.That(view.Current.DoorPathOpen, Is.False);
                Assert.That(view.DoorPathWalls.activeInHierarchy, Is.True, "door path walls on");
                Assert.That(state.dryState.activeSelf && !state.floodedState.activeSelf, Is.True);
                Assert.That(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AliceProgressNode>(true)).Count(n => n.enabled), Is.Zero, "map progress scripts disabled");
                Assert.That(ScreenCameras(), Is.EqualTo(1), "one screen camera (map reference camera off)");
                Assert.That(Camera.main, Is.Not.Null);
                Assert.That(Camera.main.gameObject.scene, Is.EqualTo(scene));
                Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled), Is.EqualTo(1));
                Assert.That(QualitySettings.renderPipeline, Is.SameAs(grPipeline), "Giant's Room render pipeline while the scene is open");

                // 도착: GR-01~03 컷신 → 조작, 시청 기록
                int lines = 0;
                runner.LineStarted += (s, i) => { if (s == director.Opening.Sequence) lines++; };
                yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 60f, "free control after the arrival");
            }
            finally { RenderPipelineManager.beginCameraRendering -= OnCamera; }
            Assert.That(lit, Is.Zero, "no lit frame before the arrival fade-in");
            Assert.That(firstFrameAlpha, Is.GreaterThanOrEqualTo(0.999f), "the first rendered frame of the Giant's Room is fully black (blackout prepared in Awake)");
            TestContext.WriteLine($"[measure] GR first frame alpha {firstFrameAlpha:F3}, black frames before fade-in {black}");
            Assert.That(director.Opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), Diag());
            Assert.That(GameSessionState.GiantRoomArrivalSeen, Is.True);
            Assert.That(hud.ScreenFader.Alpha, Is.EqualTo(0f));

            // 첫 목표·튜토리얼 없음
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            yield return WaitUntil(() => hud.ObjectiveView.Alpha > 0.5f, 2f, "first objective shown");
            Assert.That(hud.TutorialView.Alpha, Is.EqualTo(0f), "no movement tutorial");
            Assert.That(presenter.ShowFirstUseTutorial, Is.False, "no first-use F tutorial");
            Assert.That(player.IsGrounded, Is.True, "standing at the spawn");

            // 낙하: 높은 가구 높이(약 7.6 m)에서 바닥으로 떨어지는 정상 낙하는 복구하지 않는다.
            var spawnPos = player.transform.position;
            player.Teleport(spawnPos + Vector3.up * 7.6f, player.FacingYaw);
            yield return WaitUntil(() => player.IsGrounded, 5f, "landing after a 7.6 m fall");
            Assert.That(recovery.RecoveryCount, Is.Zero, "normal fall not treated as recovery");
            Assert.That(player.transform.position.y, Is.LessThan(spawnPos.y + 7f), "came down (landed on the floor or a lower surface)");
            // 맵 하한(-20) 아래로 떨어지면 복구한다.
            player.Teleport(new Vector3(spawnPos.x, -25f, spawnPos.z), player.FacingYaw);
            yield return WaitUntil(() => recovery.RecoveryCount == 1 && !recovery.IsRecovering, 10f, "recovery below the kill height");
            Assert.That(player.transform.position.y, Is.GreaterThan(-14.5f), "back on the floor");

            // 검수 도구: 문 경로 벽 가역 해제(진행 상태 아님)
            var dev = Object.FindFirstObjectByType<DevGiantRoomTools>();
            Assert.That(dev, Is.Not.Null);
            dev.SetDoorPathOpen(true);
            Assert.That(view.DoorPathWalls.activeSelf, Is.False);
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor), "progress untouched");
            dev.SetDoorPathOpen(false);
            Assert.That(view.DoorPathWalls.activeSelf, Is.True);

            // 검수·성능 지점: 모두 설 수 있는 바닥/가구 위(캡슐이 겹치지 않음)
            var bench = Object.FindFirstObjectByType<DevPerfBenchmark>();
            Assert.That(dev.Spots.Count, Is.EqualTo(3));
            Assert.That(bench.Spots.Count, Is.EqualTo(4));
            foreach (var (name, pos) in dev.Spots.Select(x => (x.name, x.position)).Concat(bench.Spots.Select(x => (x.name, x.position))))
            {
                Assert.That(Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore), Is.True, name + " has ground");
                Assert.That(Mathf.Abs(hit.point.y - pos.y), Is.LessThan(0.2f), name + " at ground height");
                var blockers = Physics.OverlapCapsule(hit.point + Vector3.up * 0.33f, hit.point + Vector3.up * 1.4f, 0.22f, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => c.GetComponentInParent<CharacterController>() == null).ToArray(); // 플레이어 자신(스폰 지점)은 제외
                Assert.That(blockers, Is.Empty, name + " capsule free");
            }

            // 같은 스테이지 재시작: 도착 연출 생략, 진행·낙하 초기화, 초기 상태 다시 적용
            dev.SetDoorPathOpen(true);
            var oldDirector = director;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitUntil(() => loads >= 2 && director != oldDirector, 120f, "restart load");
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct), "arrival skipped on a same-stage restart");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "free control after restart");
            Assert.That(recovery.RecoveryCount, Is.Zero, "fresh recovery state");
            Assert.That(view.DoorPathWalls.activeSelf, Is.True, "initial walls again");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            Assert.That(hud.ScreenFader.Alpha, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator LeavingGiantRoom_RestoresMeadowRendering()
        {
            GameSessionState.MarkGiantRoomArrivalSeen(); // 도착 연출 생략(빠른 로드)
            yield return LoadGiantRoom(1);
            Assert.That(QualitySettings.renderPipeline, Is.SameAs(grPipeline));
            Assert.That(Shader.GetGlobalFloat("_AliceNoBackdropBlur"), Is.EqualTo(1f));
            var op = SceneManager.LoadSceneAsync(MeadowPath, LoadSceneMode.Single);
            yield return WaitUntil(() => op.isDone, 60f, "meadow load");
            yield return null;
            Assert.That(QualitySettings.renderPipeline, Is.Not.SameAs(grPipeline), "Giant's Room pipeline restored on leaving");
            Assert.That(GraphicsSettings.currentRenderPipeline, Is.Not.Null);
            Assert.That(GraphicsSettings.currentRenderPipeline.name, Is.EqualTo("PC_RPAsset"));
            Assert.That(Shader.GetGlobalFloat("_AliceNoBackdropBlur"), Is.EqualTo(0f), "meadow backdrop blur back on");
            Assert.That(RenderSettings.skybox, Is.Not.Null);
            Assert.That(RenderSettings.skybox.name, Is.EqualTo("Meadow_Sky"));
        }
    }
}
#endif
