#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AlicesLastHope.Dev;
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
    /// 실제 챕터 0-1 초원 게임 씬에서 1단계 게임 진행 기반(진행 상태·재시작·낙하 복구·빌더 배치)과 Q-030 시작 위치를 검증·측정한다.
    /// 씬은 Build Settings에 등록된 경로로 불러온다(DD-042, 빌드와 같은 경로). 측정 이미지는 저장소 밖(_Verification)에 저장한다.
    /// </summary>
    public sealed class Chapter0GameFlowSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        // 프로젝트 폴더의 상위 폴더 아래(저장소 밖). 예: <프로젝트 상위>/_Verification/Chapter0Step1/measure
        static string OutputFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "_Verification", "Chapter0Step1", "measure"));
        static readonly Vector3 RabbitHoleCenter = new(-33.88f, 0f, -7.44f);

        Chapter0Director director;
        FallRecovery recovery;
        PlayerController player;
        GameplayInputGate gate;
        PlayerInputReader reader;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 오프닝을 검증하지 않는 테스트: 오프닝을 이미 본 세션으로 시작한다(Direct 시작, 3단계).
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            Assert.That(StageSceneLoader.IsRegistered(ScenePath), Is.True, "meadow game scene is registered in Build Settings (DD-042)");
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            while (!op.isDone) yield return null;
            yield return null;
            Find();
        }

        void Find()
        {
            director = Object.FindFirstObjectByType<Chapter0Director>();
            recovery = Object.FindFirstObjectByType<FallRecovery>();
            player = Object.FindFirstObjectByType<PlayerController>();
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameSessionState.ResetForTests();
            var meadow = SceneManager.GetSceneByPath(ScenePath);
            var empty = SceneManager.CreateScene("Chapter0FlowTestEmpty_" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            if (meadow.IsValid() && meadow.isLoaded) yield return SceneManager.UnloadSceneAsync(meadow);
            yield return null;
        }

        static T Single<T>() where T : Object
        {
            var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(all.Length, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        static object Field(Object target, string name) =>
            target.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(target);

        // ------------------------------------------------------------------ 빌더 배치

        [UnityTest]
        public IEnumerator Builder_PlacesGameFlowComponents_WithReferences()
        {
            yield return null;
            var d = Single<Chapter0Director>();
            var r = Single<FallRecovery>();
            var g = Single<GameplayInputGate>();
            Assert.That(g.gameObject, Is.SameAs(player.gameObject), "gate lives on the meadow player instance");
            Assert.That(reader.Gate, Is.SameAs(g));
            Assert.That(d.InputGate, Is.SameAs(g));
            Assert.That(Field(r, "inputGate"), Is.SameAs(g));
            Assert.That(r.Player, Is.SameAs(player));
            Assert.That(Field(r, "playerCamera"), Is.SameAs(Object.FindFirstObjectByType<PlayerCameraController>()));
            var spawn = (Transform)Field(r, "spawnPoint");
            Assert.That(spawn, Is.Not.Null);
            Assert.That(spawn.name, Is.EqualTo("PlayerSpawn_Temp"));
            var settings = (FallRecoverySettings)Field(r, "settings");
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(settings), Is.EqualTo("Assets/_Game/Data/GameFlow/FallRecoverySettings_Meadow.asset"));
            var hazards = (Transform[])Field(r, "hazardCenters");
            Assert.That(hazards.Length, Is.EqualTo(1));
            Assert.That(hazards[0].name, Is.EqualTo("RabbitHole_Spot"));
            Assert.That(Object.FindObjectsByType<DevFallRespawn>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty, "game scene uses FallRecovery, not DevFallRespawn (Q-014)");
            var tools = Single<DevChapter0Tools>();
            Assert.That(Field(tools, "director"), Is.SameAs(d));
            Assert.That(Field(tools, "recovery"), Is.SameAs(r));
            Single<DevCursorLock>();
            Single<DevPerfBenchmark>();
            Assert.That(player.GetComponent<CharacterController>().height, Is.EqualTo(1.65f).Within(1e-3f), "165cm player rig unchanged (DD-028)");
        }

        [UnityTest]
        public IEnumerator Meadow_Unblocked_NoLockTarget_MiddleButtonFallsBackToRecenter()
        {
            yield return null;
            var lockOn = player.GetComponent<PlayerLockOn>();
            var cam = Object.FindFirstObjectByType<PlayerCameraController>();
            Assert.That(gate.IsBlocked, Is.False, "meadow starts unblocked");
            Assert.That(Object.FindObjectsByType<LockOnTarget>(FindObjectsSortMode.None), Is.Empty, "no lock-on targets in the meadow");
            Assert.That(reader.ProcessLockOnInput(true, 0, true), Is.True, "middle button finds no target and passes to recenter");
            Assert.That(lockOn.IsLocked, Is.False, "lock-on acquisition stays effectively off in the meadow");
            Assert.That(reader.ProcessLockOnInput(false, 1, true), Is.False, "wheel without a lock does nothing");
            Assert.That(lockOn.IsLocked, Is.False);
            yield return null;
            Assert.That(reader.GameplayBlocked, Is.False);
            Assert.That(cam, Is.Not.Null);
        }

        // ------------------------------------------------------------------ 재시작

        [UnityTest]
        public IEnumerator Restart_ReloadsScene_ResetsProgress_KeepsOpening_SpawnsAtStart()
        {
            var spawn = (Transform)Field(recovery, "spawnPoint");
            Vector3 spawnPos = spawn.position;
            float spawnYaw = spawn.eulerAngles.y;
            GameSessionState.MarkOpeningSeen();
            director.Progress.MarkMoveTutorialDone();
            director.Progress.MarkForestLineDone();
            director.Progress.MarkRabbitHoleEntered();
            director.Progress.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            var oldProgress = director.Progress;
            var oldDirector = director;
            var oldGate = gate;
            gate.Block(new object()); // 이전 씬에 남아 있던 다른 시스템의 제한
            player.Teleport(new Vector3(0f, 3f, -2f), 10f);
            yield return null;

            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(director.RequestRestart(), Is.False, "duplicate restart ignored");
            Assert.That(gate.IsBlockedBy(director), Is.True, "restart blocks input");
            float t = 0f;
            while ((oldDirector != null || Object.FindFirstObjectByType<Chapter0Director>() == null) && t < 20f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return null;
            Find();
            Measure($"restart took {t:F2}s");
            Assert.That(oldDirector == null, Is.True, "old scene destroyed");
            Assert.That(oldGate == null, Is.True, "old gate (and its owners) destroyed with the scene");
            Assert.That(director, Is.Not.Null);
            var p = director.Progress;
            Assert.That(p.MoveTutorialDone || p.ForestLineDone || p.RabbitHoleEntered, Is.False, "all stage progress reset");
            Assert.That(p, Is.Not.SameAs(oldProgress), "new scene owns a fresh progress object");
            // 4단계(DD-056): 재시작 직후 진행 상태는 목표 없음이고, 새 씬에서 게임플레이가 시작되면 표시 조정기가 첫 목표를 다시 설정한다.
            Assert.That(p.CurrentObjectiveId,
                Is.EqualTo(director.HasGameplayStarted ? Chapter0ObjectiveIds.ChaseRabbit : Chapter0ObjectiveIds.None),
                "objective reset; only the new scene's gameplay start may set the first objective again");
            Assert.That(GameSessionState.OpeningSeen, Is.True, "opening flag kept across restart (DD-038)");
            Assert.That(director.IsRestarting, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "new scene starts unblocked");
            Assert.That(recovery.RecoveryCount, Is.Zero);
            Vector3 flat = player.transform.position - spawnPos; flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.1f), "starts at the spawn");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(player.FacingYaw, spawnYaw)), Is.LessThan(1f));
            yield return null;
            Assert.That(reader.GameplayBlocked, Is.False, "input flows in the new scene");
        }

        [UnityTest]
        public IEnumerator Restart_LoadFailure_ReleasesInput()
        {
            director.ScenePathOverride = "Assets/_Game/Scenes/Levels/NotInBuild.unity";
            LogAssert.Expect(LogType.Error, new Regex("not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex("Restart failed"));
            string failure = null;
            director.RestartFailed += e => failure = e;
            Assert.That(director.RequestRestart(), Is.True);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(failure, Is.Not.Null);
            Assert.That(director.IsRestarting, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "failed restart never leaves a permanent block");
            Assert.That(director.LastRestartError, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator Restart_DirectorDisabledBeforeLoad_CancelsAndReleasesInput()
        {
            int loads = 0;
            void OnLoaded(Scene s, LoadSceneMode m) { if (s.path == ScenePath) loads++; }
            SceneManager.sceneLoaded += OnLoaded;
            try
            {
                var other = new object();
                gate.Block(other);
                Assert.That(director.RequestRestart(), Is.True);
                Assert.That(director.IsLoadRequested, Is.False, "load is requested one frame later");
                director.enabled = false; // 같은 프레임, 로드 요청 전
                Assert.That(director.IsRestarting, Is.False, "pending restart cancelled");
                Assert.That(gate.IsBlockedBy(director), Is.False, "the restart's own block is released");
                Assert.That(gate.IsBlockedBy(other), Is.True, "another system's block is kept");
                for (int i = 0; i < 30; i++) yield return null;
                Assert.That(loads, Is.Zero, "no scene load after cancel");
                Assert.That(director != null && director.IsLoadRequested, Is.False);

                director.enabled = true;
                for (int i = 0; i < 10; i++) yield return null;
                Assert.That(loads, Is.Zero, "cancelled restart does not resume on enable");
                gate.Unblock(other);
                Assert.That(gate.IsBlocked, Is.False);

                // 비활성 상태의 요청은 무시하고 제한을 남기지 않는다.
                director.enabled = false;
                LogAssert.Expect(LogType.Warning, new Regex("director is inactive"));
                Assert.That(director.RequestRestart(), Is.False);
                Assert.That(gate.IsBlocked, Is.False);
                director.enabled = true;
            }
            finally { SceneManager.sceneLoaded -= OnLoaded; }
        }

        [UnityTest]
        public IEnumerator Restart_AfterLoadRequested_NoDuplicateLoad_EvenIfToggled()
        {
            int loads = 0;
            void OnLoaded(Scene s, LoadSceneMode m) { if (s.path == ScenePath) loads++; }
            SceneManager.sceneLoaded += OnLoaded;
            try
            {
                var oldDirector = director;
                var oldGate = gate;
                Assert.That(director.RequestRestart(), Is.True);
                int guard = 0;
                while (!oldDirector.IsLoadRequested && guard++ < 10) yield return null;
                // 로드 요청 직후(아직 같은 씬 안): 이후 요청과 비활성화·재활성화가 두 번째 로드를 만들면 안 된다.
                if (oldDirector != null && oldDirector.IsLoadRequested)
                {
                    Assert.That(oldDirector.RequestRestart(), Is.False, "restart ignored once a load is requested");
                    oldDirector.enabled = false;
                    Assert.That(oldDirector.IsRestarting, Is.True, "an in-flight load is not reported as cancelled");
                    Assert.That(oldGate.IsBlockedBy(oldDirector), Is.True, "input stays blocked until the scene is replaced");
                    oldDirector.enabled = true;
                    Assert.That(oldDirector.RequestRestart(), Is.False, "re-enabled director does not request a second load");
                }
                else Assert.Inconclusive("scene finished loading within the request frame; toggle path not reachable");
                float t = 0f;
                while ((oldDirector != null || Object.FindFirstObjectByType<Chapter0Director>() == null) && t < 20f) { t += Time.unscaledDeltaTime; yield return null; }
                for (int i = 0; i < 30; i++) yield return null;
                Assert.That(loads, Is.EqualTo(1), "exactly one scene load");
                Find();
                Assert.That(director.IsRestarting, Is.False);
                Assert.That(gate.IsBlocked, Is.False, "new scene starts unblocked");
            }
            finally { SceneManager.sceneLoaded -= OnLoaded; }
        }

        // ------------------------------------------------------------------ 실제 맵 낙하 복구

        [UnityTest]
        public IEnumerator RealMap_FallOffMap_RecoversToSafeGround()
        {
            Time.captureDeltaTime = 1f / 60f;
            for (int i = 0; i < 60; i++) yield return null;
            Assert.That(recovery.HasSafePosition, Is.True, "standing at the spawn records a safe position");
            Vector3 safe = recovery.SafePosition;
            Vector3 voidPoint = FindVoid(player.transform.position);
            player.Teleport(voidPoint, 0f);
            // 페이드는 실시간(unscaled), 낙하와 입력 유지는 논리 시간(captureDeltaTime)으로 진행한다. 실제 프레임 속도와 무관하도록
            // 고정 프레임 수 대신 완료 상태를 기다리고, 상한은 실제 시간으로 둔다.
            float t = 0f, realStart = Time.realtimeSinceStartup;
            while (recovery.RecoveryCount < 1 && Time.realtimeSinceStartup - realStart < 6f) { t += 1f / 60f; yield return null; }
            if (recovery.RecoveryCount < 1)
                Assert.Fail($"no teleport within 6 s real time ({t:F2}s logical): {RecoveryState()}");
            // 순간 이동 뒤 페이드인(실시간 0.25 s)과 입력 유지(논리 0.2 s)가 끝나 복구가 끝날 때까지 기다린다.
            float holdStart = Time.realtimeSinceStartup;
            int holdFrames = 0;
            while (recovery.IsRecovering && Time.realtimeSinceStartup - holdStart < 3f) { holdFrames++; yield return null; }
            float holdReal = Time.realtimeSinceStartup - holdStart;
            if (recovery.IsRecovering)
                Assert.Fail($"recovery did not finish within 3 s real time after the teleport ({holdFrames} frames): {RecoveryState()}");
            Measure($"meadow fall from {voidPoint:F1}: recovered after {t:F2}s to {player.transform.position:F2} (safe {safe:F2}), reason {recovery.LastReason}; " +
                    $"teleport to recovery end {holdReal:F3}s real / {holdFrames} frames, {Time.realtimeSinceStartup - realStart:F3}s real in total");
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            Vector3 flat = player.transform.position - safe; flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.1f));
            Assert.That(player.IsGrounded, Is.True);
            Assert.That(gate.IsBlocked, Is.False);
        }

        string RecoveryState()
        {
            var fader = Object.FindFirstObjectByType<AlicesLastHope.UI.ScreenFader>();
            var fade = fader != null ? fader.Current : null;
            return $"recovering={recovery.IsRecovering}, count={recovery.RecoveryCount}, failed={recovery.HasFailed} ({recovery.LastFailure}), " +
                   $"gate owners=[{gate.DescribeOwners()}], fader alpha={(fader != null ? fader.Alpha : -1f):F3}, " +
                   $"fade={(fade != null ? $"#{fade.Id}->{fade.TargetAlpha} {fade.Status}" : "none")}";
        }

        static Vector3 FindVoid(Vector3 origin)
        {
            for (float r = 20f; r <= 400f; r += 20f)
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    Vector3 p = origin + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!Physics.Raycast(new Vector3(p.x, 500f, p.z), Vector3.down, 1000f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                        return new Vector3(p.x, origin.y + 2f, p.z);
                }
            Assert.Fail("no void found around the meadow");
            return default;
        }

        // ------------------------------------------------------------------ 초원 회귀: 복구를 켠 채 정상 플레이

        static float GroundY(float x, float z) =>
            Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;

        static Vector3 OnGround(float x, float z) => new(x, GroundY(x, z), z);

        /// <summary>
        /// 스폰→흙길→숲→토끼굴 앞 이동(주기적 점프 포함), 뿌리 틈 접근(걷기·달리기·점프), 토끼굴 둘레 돌기를 낙하 복구를 켠 채 진행한다.
        /// 매 시뮬레이션 단계마다 복구 판정도 같은 dt로 돌린다(30/60/144fps, 60fps 중 0.1초 끊김). 정상 플레이에서 복구는 0회여야 한다.
        /// </summary>
        [UnityTest]
        public IEnumerator MeadowRegression_NormalPlay_NoRecovery([Values(1f / 30f, 1f / 60f, 1f / 144f, -1f)] float frameTime)
        {
            yield return null;
            bool hitch = frameTime < 0f;
            float baseDt = hitch ? 1f / 60f : frameTime;
            recovery.enabled = false; // 판정은 아래에서 시뮬레이션과 같은 dt로 직접 돌린다.
            player.ManualSimulation = true;
            int frame = 0;
            float maxFreeFall = 0f, longestAir = 0f, air = 0f, minY = float.MaxValue;
            int unsafeRecords = 0;
            void Step(Vector3 move, bool sprint, bool jump)
            {
                float dt = hitch && frame % 30 == 29 ? 0.1f : baseDt;
                frame++;
                player.SetCommand(new PlayerCommand { move = move, sprint = sprint, jumpPressed = jump });
                player.Simulate(dt);
                recovery.Tick(dt);
                maxFreeFall = Mathf.Max(maxFreeFall, recovery.Monitor.FreeFallTimer);
                air = player.IsGrounded ? 0f : air + dt;
                longestAir = Mathf.Max(longestAir, air);
                minY = Mathf.Min(minY, player.transform.position.y);
                if (recovery.HasSafePosition && Flat(recovery.SafePosition - RabbitHoleCenter) < recovery.Settings.hazardExcludeRadius) unsafeRecords++;
            }
            int Steps(float seconds) => Mathf.Max(1, Mathf.RoundToInt(seconds / baseDt));

            // 1) 스폰에서 토끼굴 앞까지(약 1.2초마다 점프).
            int jumpEvery = Steps(1.2f);
            foreach (var wp in new[] { new Vector3(5f, 0f, -1.5f), new Vector3(-20f, 0f, 1f), new Vector3(-32.5f, 0f, -4.6f) })
                for (int i = 0; i < Steps(20f); i++)
                {
                    Vector3 d = wp - player.transform.position; d.y = 0f;
                    if (d.magnitude < 0.8f) break;
                    Step(d.normalized, true, i % jumpEvery == jumpEvery - 1);
                }
            Assert.That(Flat(player.transform.position - new Vector3(-32.5f, 0f, -4.6f)), Is.LessThan(2f), "reached the rabbit hole front");

            // 2) 뿌리 틈 접근: 걷기, 달리기, 점프하며.
            foreach (int mode in new[] { 0, 1, 2 })
            {
                player.Teleport(OnGround(-31.2f, -9f) + Vector3.up * 0.02f, 270f);
                recovery.Monitor.ResetTimers();
                for (int i = 0; i < Steps(3f); i++) Step(Vector3.left, mode >= 1, mode == 2 && i % Steps(0.8f) == 0);
            }

            // 3) 토끼굴 둘레(반경 2.3m) 8초.
            Vector3 Ring(float deg) { var p = RabbitHoleCenter + Quaternion.Euler(0f, deg, 0f) * Vector3.forward * 2.3f; return OnGround(p.x, p.z); }
            player.Teleport(Ring(45f) + Vector3.up * 0.02f, 0f);
            recovery.Monitor.ResetTimers();
            for (int i = 0; i < Steps(8f); i++)
            {
                Vector3 off = player.transform.position - RabbitHoleCenter; off.y = 0f;
                Vector3 tangent = Vector3.Cross(Vector3.up, off.normalized);
                Vector3 radial = off.normalized * Mathf.Clamp(2.3f - off.magnitude, -1f, 1f);
                Step((tangent + radial).normalized, true, false);
            }

            Measure($"meadow regression {(hitch ? "60fps + 0.1s hitch every 30 frames" : $"dt {baseDt:F4}")}: recoveries {recovery.RecoveryCount}, max free-fall timer {maxFreeFall:F2}s, longest airborne (not grounded) {longestAir:F2}s, min y {minY:F2}, safe records inside hazard {unsafeRecords}");
            Assert.That(recovery.RecoveryCount, Is.Zero, "normal play never triggers fall recovery");
            Assert.That(recovery.IsRecovering, Is.False);
            Assert.That(maxFreeFall, Is.LessThan(recovery.Settings.freeFallRecoveryTime * 0.5f), "normal play stays far from the free-fall limit");
            Assert.That(unsafeRecords, Is.Zero, "no safe position recorded inside the rabbit hole zone");
            Assert.That(recovery.HasSafePosition, Is.True);
        }

        // ------------------------------------------------------------------ 측정: killHeight, 시작 위치(Q-030)

        [UnityTest]
        public IEnumerator Measure_TerrainHeightRange_VsKillHeight()
        {
            yield return null;
            // 플레이 가능한 영역(흙길 회랑과 토끼굴 주변)을 포함하는 사각형을 0.5m 간격으로 내려 찍는다.
            float minY = float.MaxValue, maxY = float.MinValue;
            Vector3 minAt = default;
            int samples = 0;
            for (float x = -45f; x <= 60f; x += 0.5f)
                for (float z = -25f; z <= 20f; z += 0.5f)
                {
                    if (!Physics.Raycast(new Vector3(x, 60f, z), Vector3.down, out var hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (Vector3.Angle(hit.normal, Vector3.up) > 46f) continue;
                    samples++;
                    if (hit.point.y < minY) { minY = hit.point.y; minAt = hit.point; }
                    maxY = Mathf.Max(maxY, hit.point.y);
                }
            var settings = recovery.Settings;
            Measure($"walkable surface y range {minY:F2} .. {maxY:F2} ({samples} samples, lowest at {minAt:F1}); killHeight {settings.killHeight:F1}, margin {minY - settings.killHeight:F2} m");
            Assert.That(minY - settings.killHeight, Is.GreaterThan(5f), "killHeight is well below any walkable meadow surface");
        }

        [UnityTest]
        public IEnumerator Measure_SpawnPosition_Q030()
        {
            yield return null;
            var report = new StringBuilder();
            var spawn = (Transform)Field(recovery, "spawnPoint");
            Vector3 s = spawn.position;
            float yaw = spawn.eulerAngles.y;
            Vector3 toHole = RabbitHoleCenter - s; toHole.y = 0f;
            float holeYaw = Mathf.Atan2(toHole.x, toHole.z) * Mathf.Rad2Deg;
            report.AppendLine($"spawn {s:F2} yaw {yaw:F1}; rabbit hole yaw {holeYaw:F1} (diff {Mathf.DeltaAngle(yaw, holeYaw):F1}), distance {toHole.magnitude:F1} m");

            var village = GameObject.Find("Road_Block_Village");
            Vector3 v = village != null ? village.transform.position : new Vector3(57f, 2.07f, 1.2f);
            report.AppendLine($"village reference Road_Block_Village {v:F2}; spawn -> village {Flat(v - s):F1} m");

            // 나무: 이름에 tree/fir/pine/oak가 들어간 오브젝트 중 조상에 같은 이름이 없는 것(묶음 그룹 Trees_Temp·Trees_Cover 제외). 렌더러 경계로 위치·수관을 잰다.
            var treeName = new Regex("tree|fir|pine|oak", RegexOptions.IgnoreCase);
            bool IsTree(Transform t) => treeName.IsMatch(t.name) && t.name != "Trees_Temp" && t.name != "Trees_Cover";
            var trees = new System.Collections.Generic.List<(string name, Vector3 pos, Bounds bounds)>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!IsTree(t)) continue;
                bool nested = false;
                for (var p = t.parent; p != null; p = p.parent) if (IsTree(p)) { nested = true; break; }
                if (nested) continue;
                var renderers = t.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) continue;
                var b = renderers[0].bounds;
                foreach (var rr in renderers) b.Encapsulate(rr.bounds);
                string path = t.parent != null ? t.parent.name + "/" + t.name : t.name;
                trees.Add((path, new Vector3(b.center.x, t.position.y, b.center.z), b));
            }
            report.AppendLine($"trees found: {trees.Count}");
            foreach (var tr in trees.OrderBy(tr => Flat(tr.pos - v)).Take(5))
                report.AppendLine($"  nearest to village: {tr.name} at {tr.pos:F2}, village {Flat(tr.pos - v):F1} m, spawn {Flat(tr.pos - s):F1} m, canopy {tr.bounds.size:F1}");
            foreach (var tr in trees.OrderBy(tr => Flat(tr.pos - s)).Take(5))
                report.AppendLine($"  nearest to spawn: {tr.name} canopy center {tr.pos:F2}, spawn {Flat(tr.pos - s):F1} m, village {Flat(tr.pos - v):F1} m, canopy {tr.bounds.size:F1}, bearing from spawn {Mathf.Atan2(tr.pos.x - s.x, tr.pos.z - s.z) * Mathf.Rad2Deg:F0} deg");

            var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun != null)
            {
                Vector3 toSun = -sun.transform.forward;
                report.AppendLine($"directional light '{sun.name}' euler {sun.transform.eulerAngles:F1}, shadows {sun.shadows}, elevation {Mathf.Asin(toSun.y) * Mathf.Rad2Deg:F1} deg");
                foreach (float h in new[] { 0.2f, 0.9f, 1.6f })
                {
                    Vector3 o = s + Vector3.up * h;
                    bool colliderHit = Physics.Raycast(o, toSun, out var hit, 300f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    var ray = new Ray(o, toSun);
                    var boundsHits = trees.Where(tr => tr.bounds.IntersectRay(ray)).Select(tr => tr.name).ToArray();
                    report.AppendLine($"  sun ray from h={h:F1}: collider {(colliderHit ? hit.collider.name + " at " + hit.distance.ToString("F1") + "m" : "none")}; tree bounds crossed: {(boundsHits.Length > 0 ? string.Join(", ", boundsHits) : "none")}");
                }
            }
            else report.AppendLine("no directional light");

            report.AppendLine($"spawn capsule usable (165cm): {recovery.IsPositionUsable(s, out string problem)} {problem}");
            Directory.CreateDirectory(OutputFolder);
            var cam = Object.FindFirstObjectByType<PlayerCameraController>();
            cam.SnapBehind(yaw);
            for (int i = 0; i < 10; i++) yield return null;
            report.AppendLine("game view: " + Capture(Camera.main, Path.Combine(OutputFolder, "spawn_game_view.png")));
            var top = new GameObject("MeasureTopCamera").AddComponent<Camera>();
            top.transform.SetPositionAndRotation(s + new Vector3(0f, 25f, 0f), Quaternion.Euler(90f, 0f, 0f));
            top.orthographic = true;
            top.orthographicSize = 14f;
            report.AppendLine("top view (north up, 28m square around spawn): " + Capture(top, Path.Combine(OutputFolder, "spawn_top_view.png")));
            Object.Destroy(top.gameObject);
            File.WriteAllText(Path.Combine(OutputFolder, "spawn_q030.txt"), report.ToString());
            Measure("Q-030 spawn measurement\n" + report);
        }

        static float Flat(Vector3 d) { d.y = 0f; return d.magnitude; }

        static string Capture(Camera camera, string path)
        {
            if (camera == null) return "no camera";
            var rt = new RenderTexture(1280, 720, 24);
            var previous = camera.targetTexture;
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.Destroy(tex);
                return path;
            }
            catch (System.Exception e) { return "capture failed: " + e.Message; }
            finally
            {
                camera.targetTexture = previous;
                RenderTexture.active = null;
                rt.Release();
                Object.Destroy(rt);
            }
        }
    }
}
#endif
