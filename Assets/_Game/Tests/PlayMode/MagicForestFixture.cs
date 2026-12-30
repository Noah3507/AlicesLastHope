#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Arena;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 실제 마력숲 플레이 씬을 여는 PlayMode 공통 준비(Step 11 테스트에서 분리, Step 15): 세션 초기화, 가상 키보드·마우스, 씬 참조, 자리 이동·조우 진입 도우미.
    /// </summary>
    public abstract class MagicForestFixture
    {
        protected const string ForestPath = GiantRoomFlow.ForestScenePath;
        protected const string MeadowPath = ForestFlow.MeadowScenePath;
        protected const string ArenaPath = ForestFlow.ArenaScenePath;
        protected const string TeaspoonId = "item.teaspoon";
        protected const string RulerId = "item.folding_ruler";

        readonly InputTestFixture input = new();
        protected Keyboard keyboard;
        protected Mouse mouse;
        bool fixtureActive;
        protected readonly HashSet<Key> held = new();
        protected int loads, meadowLoads, arenaLoads;
        protected float firstFrameAlpha = -1f;
        protected bool firstFrameGateBlocked, firstFrameEnemiesSuspended, firstFrameDamageSuppressed;

        protected Chapter0Director director;
        protected GameHud hud;
        protected DialogueRunner runner;
        protected PlayerController player;
        protected PlayerInputReader reader;
        protected GameplayInputGate gate;
        protected FallRecovery recovery;
        protected PlayerInteractor interactor;
        protected PlayerCameraController camCtl;
        protected ForestFlow flow;
        protected ArenaFlow arena;
        protected OfficialCombatHud hpHud;
        protected readonly List<string> sequencesStarted = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            GameSessionState.MarkGiantRoomArrivalSeen();
            GameSessionState.MarkGiantRoomCompleted();
            GameSessionState.SaveInventory(new[] { RulerId, TeaspoonId }, true); // 거인의 방 탈출 확정과 같은 저장(D13)
            InputFixtureActions.Remember();
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUpInput();
                throw;
            }
            held.Clear();
            sequencesStarted.Clear();
            loads = 0;
            meadowLoads = 0;
            arenaLoads = 0;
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
                if (reader != null) reader.InputAllowedOverride = null;
                var empty = SceneManager.CreateScene("MagicForestTestEmpty_" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
                }
                yield return null;
            }
            finally
            {
                GameSessionState.ResetForTests();
                CleanUpInput();
            }
            Assert.That(GamePause.IsPaused, Is.False, "no pause left after unloading");
            Assert.That(Interactable.Active.Count, Is.Zero, "no targets left after unloading");
            Assert.That(EnemyActivity.IsSuspended, Is.False, "no enemy suspension left after unloading (D11)");
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUpInput()
        {
            try { if (fixtureActive) { fixtureActive = false; input.TearDown(); } }
            finally { InputFixtureActions.Restore(); }
        }

        protected static T InScene<T>(Scene scene) where T : Component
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
            if (scene.path == MeadowPath) { meadowLoads++; return; }
            if (scene.path != ForestPath && scene.path != ArenaPath) return;
            if (scene.path == ForestPath) loads++; else arenaLoads++;
            director = InScene<Chapter0Director>(scene);
            hud = InScene<GameHud>(scene);
            runner = InScene<DialogueRunner>(scene);
            player = InScene<PlayerController>(scene);
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            interactor = player != null ? player.GetComponent<PlayerInteractor>() : null;
            camCtl = InScene<PlayerCameraController>(scene);
            flow = InScene<ForestFlow>(scene);
            arena = InScene<ArenaFlow>(scene);
            hpHud = InScene<OfficialCombatHud>(scene);
            // Awake 직후(첫 렌더 전) 상태: 첫 프레임부터 암전·보호(D11)
            firstFrameAlpha = hud != null ? hud.ScreenFader.Alpha : -1f;
            firstFrameGateBlocked = gate != null && gate.IsBlocked;
            firstFrameEnemiesSuspended = EnemyActivity.IsSuspended;
            firstFrameDamageSuppressed = flow != null && flow.Health != null && flow.Health.IsDamageSuppressed;
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null)
            {
                runner.FocusOverride = true;
                runner.SequenceStarted += s => sequencesStarted.Add(s.sequenceId);
            }
        }

        protected string Diag()
        {
            if (flow == null) return arena == null ? "no flow" : $"arena arrival={arena.ArrivalFinished} cutscene={arena.Cutscenes.CurrentId ?? "-"} issue='{arena.Cutscenes.LastIssue}' gate=[{gate.DescribeOwners()}] alpha={hud.ScreenFader.Alpha:F2} pos={player.transform.position:F2} prompt={(interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")} hp={arena.Health.Current}";
            var c = flow.Cutscenes;
            return $"progress=({flow.Progress}) objective={director?.Progress?.CurrentObjectiveId} cutscene={c?.CurrentId ?? "-"}:{c?.CurrentStepLabel} last={c?.LastId}/{c?.LastResult} issue='{c?.LastIssue}' refusal='{c?.LastRefusal}' " +
                   $"dialogue={(runner != null && runner.CurrentSequence != null ? runner.CurrentSequence.sequenceId + "#" + runner.LineIndex : "-")} gate=[{(gate != null ? gate.DescribeOwners() : "-")}] " +
                   $"alpha={(hud != null ? hud.ScreenFader.Alpha : -1f):F2} displayed={(interactor != null && interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")} " +
                   $"pos={(player != null ? player.transform.position.ToString("F2") : "-")} hp={(flow.Health != null ? flow.Health.Current : -1)} lines=[{string.Join(",", sequencesStarted)}] frame={Time.frameCount}";
        }

        protected IEnumerator WaitUntil(Func<bool> done, float realCap, string what, Action eachFrame = null)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {Diag()}");
                eachFrame?.Invoke();
                yield return null;
            }
        }

        protected static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        protected void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        protected void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        protected void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        protected IEnumerator Tap(params Key[] keys)
        {
            Press(keys);
            yield return null;
            Release(keys);
            yield return null;
        }

        protected IEnumerator LoadForest()
        {
            int expected = loads + 1;
            var op = SceneManager.LoadSceneAsync(ForestPath, LoadSceneMode.Single);
            yield return WaitUntil(() => op.isDone && loads >= expected, 180f, "Magic Forest load");
            Assert.That(flow, Is.Not.Null, "ForestFlow in the play scene");
            yield return WaitFreeControl();
        }

        protected IEnumerator WaitFreeControl() =>
            WaitUntil(() => director.HasGameplayStarted && flow.ArrivalFinished && !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 30f, "free control");

        // Step 13-1(DD-125): NPC 자리의 흰토끼 모델(표시물 아래)
        protected Transform NpcRabbit => flow.NpcMarker != null ? flow.NpcMarker.transform.Find("NpcWhiteRabbit") : null;

        protected void AssertNpcRabbitShown()
        {
            var r = NpcRabbit;
            Assert.That(r, Is.Not.Null, "white rabbit model under the NPC marker");
            Assert.That(r.gameObject.activeInHierarchy, Is.True, "rabbit shown before the talk");
            Assert.That(flow.NpcMarker.transform.Find("RabbitPlaceholder"), Is.Null, "placeholder sphere replaced");
            Assert.That(r.GetComponent<AlicesLastHope.Characters.RabbitStillPose>(), Is.Not.Null);
            var anim = r.GetComponentInChildren<Animator>();
            Assert.That(anim != null && anim.speed == 0f && !anim.applyRootMotion, Is.True, "still pose (no hopping in place)");
            Assert.That(r.GetComponentsInChildren<Collider>(true), Is.Empty, "no collision");
            foreach (var rend in r.GetComponentsInChildren<Renderer>(true))
                foreach (var m in rend.sharedMaterials) Assert.That(m != null && m.shader.isSupported, Is.True, rend.name + " renders");
            Assert.That(UnityEngine.Object.FindObjectsByType<RabbitChasePath>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty, "meadow chase path not in the forest");
            Vector3 d = r.position - flow.NpcTarget.transform.position; d.y = 0f;
            Assert.That(d.magnitude, Is.LessThan(1.5f), "at the NPC point");
            Assert.That(Mathf.Abs(r.position.y - flow.NpcTarget.transform.position.y), Is.LessThan(0.3f), "on the path ground, not on a prop");
        }

        protected bool Idle => flow.Cutscenes != null && !flow.Cutscenes.IsRunning && !gate.IsBlocked && !recovery.IsRecovering;

        protected int Count(DialogueSequence seq) => sequencesStarted.Count(id => id == seq.sequenceId);

        protected void Teleport(Vector3 feet, float yaw)
        {
            player.Teleport(feet + Vector3.up * 0.02f, yaw);
            camCtl.SnapBehind(yaw);
        }

        protected static float YawTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        protected IEnumerator StandAt(Interactable target)
        {
            Physics.SyncTransforms();
            Vector3 c = target.ApproachCenter;
            for (float r = 1.2f; r <= target.ApproachRadius * 0.85f; r += 0.4f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI * 2f / 16f;
                    Vector3 top = c + new Vector3(Mathf.Sin(a) * r, target.HeightAbove + 0.6f, Mathf.Cos(a) * r);
                    if (!Physics.Raycast(top, Vector3.down, out var hit, target.HeightAbove + target.HeightBelow + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(player.transform)) continue;
                    float dy = hit.point.y - c.y;
                    if (dy < -target.HeightBelow + 0.05f || dy > target.HeightAbove - 0.05f) continue;
                    if (!recovery.IsPositionUsable(hit.point, out _)) continue;
                    Teleport(hit.point, YawTo(hit.point, target.LookPoint));
                    yield return Frames(4);
                    if (interactor.DisplayedTarget == target) yield break;
                }
            }
            Assert.Fail($"no stand spot shows the prompt for {target.name}: {Diag()}");
        }

        /// <summary>구역(트리거 박스) 안의 설 수 있는 곳으로 옮긴다(ClosestPoint 판정과 같은 탐침).</summary>
        protected void StandIn(BoxCollider zone)
        {
            Physics.SyncTransforms();
            var b = zone.bounds;
            for (int ix = 0; ix < 9; ix++)
            for (int iz = 0; iz < 9; iz++)
            {
                float x = Mathf.Lerp(b.min.x, b.max.x, (ix + 0.5f) / 9f);
                float z = Mathf.Lerp(b.min.z, b.max.z, (iz + 0.5f) / 9f);
                var top = new Vector3(x, b.max.y + 0.5f, z);
                if (!Physics.Raycast(top, Vector3.down, out var hit, b.size.y + 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.transform.IsChildOf(player.transform)) continue;
                if (!ForestFlow.Inside(zone, hit.point + Vector3.up * 0.5f)) continue;
                if (!recovery.IsPositionUsable(hit.point, out _)) continue;
                Teleport(hit.point, player.FacingYaw);
                return;
            }
            Assert.Fail($"no standing spot inside {zone.name}: {Diag()}");
        }

        protected IEnumerator EnterEncounter(ForestEncounter e)
        {
            StandIn(e.Zone);
            yield return WaitUntil(() => e.IsActive, 5f, "enter " + e.Id);
        }

        protected IEnumerator ClearEncounter(ForestEncounter e)
        {
            Assert.That(flow.DevKillActiveEncounter(), Is.GreaterThan(0), "dev kill uses the real damage path");
            yield return WaitUntil(() => e.IsCleared, 10f, "clear " + e.Id);
        }
    }
}
#endif
