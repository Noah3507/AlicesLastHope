#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    /// Step 11 실제 마력숲 플레이 씬: 첫 프레임 암전·전환 보호 해제(D11), 인벤토리 이월(D13), NPC(F) → 추격, 조우 진입 → 전투 해금·안내·HP 표시(D6·D8),
    /// 정리·보상 1회(D7), 사망 → 체크포인트 재시작(D2), 경기장 입구 → 완료 화면 → Enter → 초원 새 게임(D9·D12), 연출 실행기 보호(Q-118).
    /// 상호작용은 가상 키보드 F·Enter(실제 경로)로 하고, 조우 정리는 개발 도구(실제 피해 경로)를 쓴다.
    /// </summary>
    public sealed class MagicForestSceneTests
    {
        const string ForestPath = GiantRoomFlow.ForestScenePath;
        const string MeadowPath = ForestFlow.MeadowScenePath;
        const string TeaspoonId = "item.teaspoon";
        const string RulerId = "item.folding_ruler";

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        int loads, meadowLoads;
        float firstFrameAlpha = -1f;
        bool firstFrameGateBlocked, firstFrameEnemiesSuspended, firstFrameDamageSuppressed;

        Chapter0Director director;
        GameHud hud;
        DialogueRunner runner;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        FallRecovery recovery;
        PlayerInteractor interactor;
        PlayerCameraController camCtl;
        ForestFlow flow;
        ForestHpHud hpHud;
        readonly List<string> sequencesStarted = new();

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
                InputSystem.AddDevice<Mouse>();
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
            Assert.That(Interactable.Active.Count, Is.Zero, "no targets left after unloading");
            Assert.That(EnemyActivity.IsSuspended, Is.False, "no enemy suspension left after unloading (D11)");
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUpInput()
        {
            try { if (fixtureActive) { fixtureActive = false; input.TearDown(); } }
            finally { InputFixtureActions.Restore(); }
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
            if (scene.path == MeadowPath) { meadowLoads++; return; }
            if (scene.path != ForestPath) return;
            loads++;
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
            hpHud = InScene<ForestHpHud>(scene);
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

        string Diag()
        {
            if (flow == null) return "no flow";
            var c = flow.Cutscenes;
            return $"progress=({flow.Progress}) objective={director?.Progress?.CurrentObjectiveId} cutscene={c?.CurrentId ?? "-"}:{c?.CurrentStepLabel} last={c?.LastId}/{c?.LastResult} issue='{c?.LastIssue}' refusal='{c?.LastRefusal}' " +
                   $"dialogue={(runner != null && runner.CurrentSequence != null ? runner.CurrentSequence.sequenceId + "#" + runner.LineIndex : "-")} gate=[{(gate != null ? gate.DescribeOwners() : "-")}] " +
                   $"alpha={(hud != null ? hud.ScreenFader.Alpha : -1f):F2} displayed={(interactor != null && interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")} " +
                   $"pos={(player != null ? player.transform.position.ToString("F2") : "-")} hp={(flow.Health != null ? flow.Health.Current : -1)} lines=[{string.Join(",", sequencesStarted)}] frame={Time.frameCount}";
        }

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

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        IEnumerator Tap(params Key[] keys)
        {
            Press(keys);
            yield return null;
            Release(keys);
            yield return null;
        }

        IEnumerator LoadForest()
        {
            int expected = loads + 1;
            var op = SceneManager.LoadSceneAsync(ForestPath, LoadSceneMode.Single);
            yield return WaitUntil(() => op.isDone && loads >= expected, 180f, "Magic Forest load");
            Assert.That(flow, Is.Not.Null, "ForestFlow in the play scene");
            yield return WaitFreeControl();
        }

        IEnumerator WaitFreeControl() =>
            WaitUntil(() => director.HasGameplayStarted && flow.ArrivalFinished && !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 30f, "free control");

        // Step 13-1(DD-125): NPC 자리의 흰토끼 모델(표시물 아래)
        Transform NpcRabbit => flow.NpcMarker != null ? flow.NpcMarker.transform.Find("NpcWhiteRabbit") : null;

        void AssertNpcRabbitShown()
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

        bool Idle => flow.Cutscenes != null && !flow.Cutscenes.IsRunning && !gate.IsBlocked && !recovery.IsRecovering;

        int Count(DialogueSequence seq) => sequencesStarted.Count(id => id == seq.sequenceId);

        void Teleport(Vector3 feet, float yaw)
        {
            player.Teleport(feet + Vector3.up * 0.02f, yaw);
            camCtl.SnapBehind(yaw);
        }

        static float YawTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        IEnumerator StandAt(Interactable target)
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
        void StandIn(BoxCollider zone)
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

        IEnumerator EnterEncounter(ForestEncounter e)
        {
            StandIn(e.Zone);
            yield return WaitUntil(() => e.IsActive, 5f, "enter " + e.Id);
        }

        IEnumerator ClearEncounter(ForestEncounter e)
        {
            Assert.That(flow.DevKillActiveEncounter(), Is.GreaterThan(0), "dev kill uses the real damage path");
            yield return WaitUntil(() => e.IsCleared, 10f, "clear " + e.Id);
        }

        // ------------------------------------------------------------------ 도착·이월

        [UnityTest]
        public IEnumerator Arrival_BlackFirstFrame_ReleasesAllOwnership_Objective_LineOnce_TeaspoonRestored_CombatLocked()
        {
            yield return LoadForest();
            Assert.That(firstFrameAlpha, Is.GreaterThanOrEqualTo(0.999f), "black from the first frame");
            Assert.That(firstFrameGateBlocked && firstFrameEnemiesSuspended && firstFrameDamageSuppressed, Is.True,
                $"transition protection from the first frame (gate {firstFrameGateBlocked}, enemies {firstFrameEnemiesSuspended}, damage {firstFrameDamageSuppressed})");
            Assert.That(flow.HoldsArrivalOwnership, Is.False);
            Assert.That(EnemyActivity.IsSuspended, Is.False, "enemy suspension released");
            Assert.That(flow.Health.IsDamageSuppressed, Is.False, "damage suppression released");
            Assert.That(recovery.IsSuspended, Is.False, "fall recovery resumed");
            Assert.That(Vector3.Distance(player.transform.position, flow.ArrivalSpawn.position), Is.LessThan(0.5f), "starts at PlayerSpawn");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ForestGetWatch));
            yield return WaitUntil(() => Count(flow.Dialogues.arrival) == 1, 10f, "arrival line");

            // D13: 티스푼은 식별자로 복원, 공격할 때만 보임(Step 8)
            Assert.That(flow.PlayerInventory.Items.Select(i => i.id), Is.EquivalentTo(new[] { RulerId, TeaspoonId }));
            Assert.That(flow.PlayerInventory.IsUnlocked, Is.True);
            Assert.That(flow.UnresolvedItems, Is.Empty);
            var weapon = player.GetComponentInChildren<PlayerWeaponVisual>();
            Assert.That(weapon.HasWeaponItem, Is.True);
            Assert.That(weapon.Renderers[0].forceRenderingOff, Is.True, "teaspoon hidden while not attacking");

            // 전투 해금 전: 전투 불가·HP 숨김, NPC 전에는 조우가 시작되지 않는다
            Assert.That(GameSessionState.CombatUnlocked, Is.False);
            Assert.That(CombatScenePolicy.CombatAllowedNow, Is.False);
            Assert.That(hpHud.Visible, Is.False, "HP hidden before unlock (D8)");
            Assert.That(flow.NpcGate.activeSelf && flow.NpcMarker.activeSelf, Is.True);
            var e1 = flow.Encounters[0];
            Assert.That(e1.Enemies.All(b => !b.gameObject.activeSelf), "babies inactive until the encounter starts");
            StandIn(e1.Zone);
            yield return Frames(10);
            Assert.That(e1.IsActive, Is.False, "no encounter before talking to the rabbit");
            Assert.That(flow.Encounters.Count, Is.EqualTo(5));
            Assert.That(flow.Encounters.Select(e => e.EnemyCount), Is.EqualTo(new[] { 2, 2, 3, 2, 3 }));
            Assert.That(Count(flow.Dialogues.arrival), Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ NPC → 추격 → 조우·해금·보상

        [UnityTest]
        public IEnumerator Npc_F_Chase_Encounter_UnlocksCombat_TutorialOnce_HpHud_ClearReward_Once()
        {
            yield return LoadForest();
            yield return WaitUntil(() => Count(flow.Dialogues.arrival) == 1, 10f, "arrival line started");
            yield return WaitUntil(() => runner.CurrentSequence == null && Idle, 20f, "arrival line done");
            Assert.That(flow.NpcTarget.PromptText, Is.EqualTo(ForestFlow.NpcPrompt));
            AssertNpcRabbitShown();
            yield return StandAt(flow.NpcTarget);
            int before = flow.NpcTarget.SuccessCount;
            yield return Tap(Key.F);
            yield return WaitUntil(() => flow.NpcTarget.SuccessCount > before, 3f, "F accepted");
            yield return WaitUntil(() => flow.Cutscenes.IsRunning, 5f, "npc cutscene");
            Assert.That(flow.Cutscenes.HoldsEnemySuspend && EnemyActivity.IsSuspended, Is.True, "enemies suspended during the cutscene (D11)");
            Assert.That(flow.Cutscenes.HoldsDamageSuppression && flow.Health.IsDamageSuppressed, Is.True, "damage suppressed during the cutscene (D11)");
            yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 60f, "npc cutscene end");
            Assert.That(flow.Cutscenes.HoldsEnemySuspend || flow.Cutscenes.HoldsDamageSuppression, Is.False);
            Assert.That(EnemyActivity.IsSuspended || flow.Health.IsDamageSuppressed, Is.False, "protection released after the cutscene");
            Assert.That(flow.Progress.NpcMet, Is.True);
            Assert.That(flow.NpcMarker.activeSelf || flow.NpcGate.activeSelf, Is.False, "rabbit and horse ran away, path open");
            Assert.That(NpcRabbit.gameObject.activeInHierarchy, Is.False, "white rabbit hidden after the talk");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ForestChaseHorse));
            Assert.That(Count(flow.Dialogues.npcMeet), Is.EqualTo(1));
            yield return WaitUntil(() => Count(flow.Dialogues.chase) == 1, 10f, "chase line");
            Assert.That(flow.NpcTarget.IsAvailable, Is.False, "talk once");

            // 첫 조우: 해금 + 안내 30초 + HP 표시 + 아기 2마리 + 진입 대사
            var e1 = flow.Encounters[0];
            yield return EnterEncounter(e1);
            Assert.That(GameSessionState.CombatUnlocked && CombatScenePolicy.CombatAllowedNow, Is.True, "combat unlocked on the first encounter");
            Assert.That(flow.Notices.HintText, Is.EqualTo(ForestFlow.CombatTutorialText));
            Assert.That(GameSessionState.ForestCheckpoint, Is.EqualTo(e1.Id));
            Assert.That(e1.Enemies.Count(b => b.gameObject.activeInHierarchy), Is.EqualTo(2));
            yield return Frames(3);
            Assert.That(hpHud.Visible, Is.True, "HP HUD shown after unlock (D8)");
            var keycaps = UnityEngine.Object.FindAnyObjectByType<HintKeycaps>();
            Assert.That(keycaps != null && keycaps.RowsVisible, Is.True, "combat hint shows the mouse / R keycaps (Step 12)");
            Assert.That(flow.Notices.HintLabel.enabled, Is.False, "keycap rows replace the plain hint text on screen");
            Assert.That(hpHud.Text, Is.EqualTo($"HP {flow.Health.Current}/{flow.Health.Max}"));
            Assert.That(flow.LastGameplayLine, Is.EqualTo(flow.Dialogues.encounters[0].sequenceId));
            Assert.That(runner.IsPlaying && runner.CurrentMode == DialoguePlayMode.Gameplay, Is.True, "encounter line is gameplay dialogue");
            Assert.That(EnemyActivity.IsSuspended || flow.Health.IsDamageSuppressed, Is.False, "gameplay dialogue does not stop enemies (D11)");
            Assert.That(gate.IsBlocked, Is.False, "gameplay dialogue does not block input");
            // HP 표시는 실제 값을 따른다(피해·회복)
            flow.Health.TryApplyDamage(new DamageInfo(15, e1.Enemies[0].gameObject, e1.Enemies[0].transform.position, 9101, 0f));
            yield return Frames(2);
            Assert.That(flow.Health.Current, Is.EqualTo(flow.Health.Max - 15));
            Assert.That(hpHud.Text, Is.EqualTo($"HP {flow.Health.Max - 15}/{flow.Health.Max}"));
            Assert.That(hpHud.FillRatio, Is.EqualTo((flow.Health.Max - 15) / (float)flow.Health.Max).Within(0.01f));
            flow.Health.TryHeal(15);
            yield return Frames(2);
            Assert.That(hpHud.Text, Is.EqualTo($"HP {flow.Health.Max}/{flow.Health.Max}"));
            yield return ClearEncounter(e1);
            Assert.That(GameSessionState.HeartPotionCount, Is.Zero, "no reward for encounter 1");

            // 순서 강제 없음(D3): 3번째 조우를 먼저 정리 → 보상 1회
            var e3 = flow.Encounters[2];
            yield return EnterEncounter(e3);
            Assert.That(e3.Enemies.Count(b => b.gameObject.activeInHierarchy), Is.EqualTo(3));
            yield return ClearEncounter(e3);
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(ForestFlow.RewardPotions));
            Assert.That(flow.Notices.NoticeText, Is.EqualTo(ForestFlow.RewardNotice));
            Assert.That(GameSessionState.TryClaimForestReward(5), Is.False, "reward claimed once");
            Assert.That(flow.Health.Current, Is.LessThanOrEqualTo(flow.Health.Max), "no auto heal from the reward (D7)");
        }

        // ------------------------------------------------------------------ 사망 → 체크포인트

        [UnityTest]
        public IEnumerator Death_RestartsAtCheckpoint_ClearedKept_PartialReset_HpFull_TeaspoonKept_NoRepeatTutorial()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            yield return LoadForest();
            Assert.That(NpcRabbit != null && !NpcRabbit.gameObject.activeInHierarchy, Is.True, "talked already: no rabbit on (re)entry");
            var e1 = flow.Encounters[0];
            yield return EnterEncounter(e1);
            yield return ClearEncounter(e1);
            var e2 = flow.Encounters[1];
            yield return EnterEncounter(e2);
            Assert.That(GameSessionState.ForestCheckpoint, Is.EqualTo(e2.Id));
            var doll = e2.Enemies[0];
            doll.Health.TryApplyDamage(new DamageInfo(1000, player.gameObject, player.transform.position, 9001, 0f));
            yield return WaitUntil(() => e2.DefeatedCount == 1, 5f, "one of encounter 2 defeated");

            Assert.That(flow.Health.Kill(player.gameObject), Is.True);
            yield return Frames(2);
            Assert.That(flow.Cutscenes.TryRun(new CutsceneScript("TEST-WHILE-DEAD-0")), Is.False);
            Assert.That(flow.Cutscenes.TryRun(new CutsceneScript("TEST-WHILE-DEAD")), Is.False, "no new cutscene while dead (D11)");
            Assert.That(flow.Cutscenes.LastRefusal, Does.Contain("dead"));
            int loadsBefore = loads;
            yield return WaitUntil(() => director.IsRestarting, 30f, "director restart requested");
            Assert.That(director.LeaveTargetPath, Is.EqualTo(ForestPath), "restart goes through the director (ForestFlow handler), same scene");
            Assert.That(GameSessionState.HasCarriedInventory, Is.True, "session kept (not a new game)");
            yield return WaitUntil(() => loads > loadsBefore, 60f, "restart after death");
            yield return WaitFreeControl();

            var r1 = flow.Encounters[0];
            var r2 = flow.Encounters[1];
            Assert.That(flow.StartCheckpoint, Is.EqualTo(r2.Id));
            Assert.That(Vector3.Distance(player.transform.position, r2.Checkpoint.position), Is.LessThan(0.6f), "restart at the encounter 2 entrance");
            Assert.That(r1.IsCleared && r1.Enemies.All(b => !b.gameObject.activeSelf), Is.True, "cleared encounter stays cleared, no respawn");
            Assert.That(flow.Progress.StateOf(r2.Id), Is.EqualTo(ForestEncounterState.Pending), "partial encounter resets");
            Assert.That(r2.Enemies.All(b => !b.gameObject.activeSelf), "partial encounter babies wait again");
            Assert.That(flow.Health.Current, Is.EqualTo(flow.Health.Max), "HP full");
            Assert.That(flow.Health.IsAlive, Is.True);
            Assert.That(flow.PlayerInventory.Items.Any(i => i.id == TeaspoonId), Is.True, "teaspoon kept");
            Assert.That(GameSessionState.CombatUnlocked, Is.True, "unlock kept");
            // Step 12: 재시작 뒤 첫 표시는 Max/Max, 사망 때의 잔상·위험 상태가 남지 않는다.
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.True, "HP HUD back after the restart fade");
            Assert.That(hpHud.Text, Is.EqualTo($"HP {flow.Health.Max}/{flow.Health.Max}"), "Max/Max after the restart");
            Assert.That(hpHud.FillRatio, Is.EqualTo(1f).Within(0.01f));
            Assert.That(hpHud.TrailRatio, Is.EqualTo(1f).Within(0.01f), "no leftover damage trail");
            Assert.That(hpHud.IsDanger || hpHud.ShowsDangerArt, Is.False, "no leftover danger frame");
            yield return EnterEncounter(r2);
            Assert.That(flow.Notices.HintText, Is.Not.EqualTo(ForestFlow.CombatTutorialText), "tutorial not shown again after the restart");
            Assert.That(r2.Enemies.Count(b => b.gameObject.activeInHierarchy && b.Health.Current == b.Health.Max), Is.EqualTo(2), "all babies back at full HP");
            Assert.That(sequencesStarted.Count(id => id == flow.Dialogues.encounters[1].sequenceId), Is.EqualTo(1), "encounter line once per session");

            // Step 12(DD-066): 게임플레이 대사 중에는 보이고, 컷씬 모드 대사 중에는 숨고, 끝나면 현재 HP로 다시 보인다.
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "encounter line done");
            yield return WaitUntil(() => !flow.Health.IsHitInvulnerable, 5f, "hit i-frames over");
            Assert.That(flow.Health.TryApplyDamage(new DamageInfo(20, r2.Enemies[0].gameObject, r2.Enemies[0].transform.position, 9201, 0f)), Is.EqualTo(DamageResult.Applied));
            Assert.That(hpHud.TrailRatio, Is.GreaterThan(hpHud.FillRatio + 0.05f), "trail shown before the cutscene");
            Assert.That(runner.Play(flow.Dialogues.npcMeet, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.True, "visible during gameplay dialogue");
            runner.Interrupt();
            Assert.That(runner.Play(flow.Dialogues.npcMeet, DialoguePlayMode.Cutscene), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.False, "hidden during cutscene dialogue");
            Assert.That(hpHud.Suppressed, Is.True);
            runner.Interrupt();
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.True, "back after the cutscene dialogue");
            Assert.That(hpHud.Text, Is.EqualTo($"HP {flow.Health.Current}/{flow.Health.Max}"));
            Assert.That(hpHud.FillRatio, Is.EqualTo(flow.Health.Current / (float)flow.Health.Max).Within(0.01f), "current HP shown at once");
            Assert.That(hpHud.TrailRatio, Is.EqualTo(hpHud.FillRatio).Within(0.01f), "no trail carried over from the hidden time");
        }

        // ------------------------------------------------------------------ 경기장 입구 → 완료 → 새 게임

        [UnityTest]
        public IEnumerator Finale_Trigger_Dialogue_CompletionScreen_Enter_NewGame_NoSessionLeak()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            yield return LoadForest();
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ForestChaseHorse));
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.True, "HP HUD shown before the finale (unlocked, no fade)");
            StandIn(flow.FinaleZone);
            yield return WaitUntil(() => flow.Cutscenes.CurrentId == "C1-MF-FINALE", 5f, "finale cutscene");
            Assert.That(flow.Cutscenes.HoldsEnemySuspend && flow.Cutscenes.HoldsDamageSuppression, Is.True);
            yield return WaitUntil(() => runner.IsPlaying && runner.CurrentMode == DialoguePlayMode.Cutscene, 10f, "finale cutscene dialogue");
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.False, "HP HUD hidden in the finale cutscene (DD-066)");
            yield return WaitUntil(() => flow.WaitingForNewGame && flow.Completion.CompletionVisible, 120f, "completion screen");
            Assert.That(Count(flow.Dialogues.finale), Is.EqualTo(1));
            Assert.That(GameSessionState.ForestCompleted, Is.True);
            Assert.That(flow.Completion.TitleLabel.text, Is.EqualTo(ForestFlow.CompletionTitle));
            Assert.That(flow.Completion.BodyLabel.text, Is.EqualTo(ForestFlow.CompletionBody));
            Assert.That(flow.Completion.PromptLabel.text, Is.EqualTo(ForestFlow.CompletionPrompt));
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
            yield return Frames(10);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => meadowLoads > 0, 120f, "meadow new game");
            Assert.That(GameSessionState.OpeningSeen || GameSessionState.CombatUnlocked || GameSessionState.ForestCompleted || GameSessionState.ForestNpcMet
                        || GameSessionState.GiantRoomCompleted || GameSessionState.HasCarriedInventory, Is.False, "fresh session in the meadow (D12)");
            Assert.That(GameSessionState.CarriedItemIds, Is.Empty);
            Assert.That(GameSessionState.HeartPotionCount, Is.Zero);
            yield return Frames(5);
            Assert.That(EnemyActivity.IsSuspended, Is.False);
            var meadowHealth = UnityEngine.Object.FindAnyObjectByType<PlayerHealth>();
            Assert.That(meadowHealth == null || !meadowHealth.IsDamageSuppressed, Is.True, "no damage suppression leaks into the meadow");
            Assert.That(CombatScenePolicy.CombatAllowedNow, Is.False, "combat locked again in the meadow");
        }

        // ------------------------------------------------------------------ 연출 실행기 보호(Q-118) 실패·중단·중첩 경로

        static IEnumerator FailRoutine(CutsceneContext ctx, string why)
        {
            yield return null;
            ctx.Fail(why);
        }

        static IEnumerator WaitForever(CutsceneContext ctx)
        {
            while (true) yield return null;
        }

        [UnityTest]
        public IEnumerator Npc_AbortBeforeCommit_RabbitStays_TalkAgain_RabbitHidden()
        {
            GameSessionState.MarkForestArrivalSeen();
            yield return LoadForest();
            AssertNpcRabbitShown();
            yield return StandAt(flow.NpcTarget);
            int before = flow.NpcTarget.SuccessCount;
            yield return Tap(Key.F);
            yield return WaitUntil(() => flow.NpcTarget.SuccessCount > before, 3f, "F accepted");
            yield return WaitUntil(() => flow.Cutscenes.IsRunning && runner.CurrentSequence == flow.Dialogues.npcMeet, 10f, "npc dialogue under blackout");
            Assert.That(flow.Progress.NpcMet, Is.False);
            flow.Cutscenes.enabled = false; // 확정 전 중단
            yield return null;
            flow.Cutscenes.enabled = true;
            yield return Frames(2);
            Assert.That(flow.Progress.NpcMet, Is.False, "not committed");
            Assert.That(flow.NpcMarker.activeSelf && flow.NpcGate.activeSelf, Is.True, "NPC and gate kept");
            AssertNpcRabbitShown();

            // 다시 대화하면 정상 확정 → 토끼 숨김(한 마리, 다시 생기지 않음)
            yield return WaitUntil(() => Idle && runner.CurrentSequence == null && hud.ScreenFader.Alpha <= 0.001f && flow.NpcTarget.IsAvailable, 20f, "free again");
            yield return StandAt(flow.NpcTarget);
            before = flow.NpcTarget.SuccessCount;
            yield return Tap(Key.F);
            yield return WaitUntil(() => flow.NpcTarget.SuccessCount > before, 3f, "F accepted again");
            yield return WaitUntil(() => flow.Progress.NpcMet && !flow.Cutscenes.IsRunning, 60f, "npc talk done");
            Assert.That(NpcRabbit.gameObject.activeInHierarchy, Is.False, "rabbit hidden after the talk");
            Assert.That(flow.NpcMarker.GetComponentsInChildren<AlicesLastHope.Characters.RabbitStillPose>(true).Length, Is.EqualTo(1), "no duplicate rabbit");
        }

        [UnityTest]
        public IEnumerator CutsceneRunner_Protection_ReleasedOnFailBeforeAfterCommit_Abort_OtherOwnerKept()
        {
            GameSessionState.MarkForestArrivalSeen();
            yield return LoadForest();
            var c = flow.Cutscenes;
            var other = new object();
            Assert.That(EnemyActivity.Suspend(other) && flow.Health.SuppressDamage(other), Is.True, "another owner holds both first");

            // 확정 전 실패
            var before = new CutsceneScript("TEST-FAIL-BEFORE");
            before.Add(CutsceneStep.Custom("fail", ctx => FailRoutine(ctx, "test before")));
            Assert.That(c.TryRun(before), Is.True, c.LastRefusal);
            Assert.That(c.HoldsEnemySuspend && c.HoldsDamageSuppression, Is.True);
            yield return WaitUntil(() => !c.IsRunning, 10f, "fail before commit");
            Assert.That(c.LastResult, Is.EqualTo(CutsceneResult.FailedBeforeCommit));
            Assert.That(c.HoldsEnemySuspend || c.HoldsDamageSuppression, Is.False, "released after failure before commit");
            Assert.That(EnemyActivity.IsSuspendedBy(other) && flow.Health.IsDamageSuppressed, Is.True, "the other owner's hold is untouched");

            // 확정 뒤 실패
            bool committed = false, afterFix = false;
            var after = new CutsceneScript("TEST-FAIL-AFTER");
            after.Add(CutsceneStep.Commit("commit", () => committed = true));
            after.Add(CutsceneStep.Custom("fail", ctx => FailRoutine(ctx, "test after")));
            after.AfterCommitFailure = () => afterFix = true;
            Assert.That(c.TryRun(after), Is.True, c.LastRefusal);
            yield return WaitUntil(() => !c.IsRunning, 10f, "fail after commit");
            Assert.That(c.LastResult, Is.EqualTo(CutsceneResult.FailedAfterCommit));
            Assert.That(committed && afterFix, Is.True);
            Assert.That(c.HoldsEnemySuspend || c.HoldsDamageSuppression, Is.False, "released after failure after commit");

            // 비활성화로 중단
            var forever = new CutsceneScript("TEST-ABORT");
            forever.Add(CutsceneStep.Custom("wait", WaitForever));
            Assert.That(c.TryRun(forever), Is.True, c.LastRefusal);
            yield return Frames(3);
            Assert.That(c.HoldsEnemySuspend, Is.True);
            c.enabled = false;
            yield return null;
            Assert.That(c.HoldsEnemySuspend || c.HoldsDamageSuppression, Is.False, "released on abort (disable)");
            c.enabled = true;

            EnemyActivity.Resume(other);
            flow.Health.ReleaseDamageSuppression(other);
            yield return Frames(2);
            Assert.That(EnemyActivity.IsSuspended || flow.Health.IsDamageSuppressed, Is.False, "nothing left after every path");
            Assert.That(gate.IsBlocked, Is.False, "input released");
        }

        // ------------------------------------------------------------------ 구조·동선(정적 검사: 실제 입력 완주가 아님)

        [UnityTest]
        public IEnumerator Structure_SingleCameraListener_RouteGrounded_MarkersClear_KillHeightBelowRoute()
        {
            yield return LoadForest();
            var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => c.isActiveAndEnabled && c.CompareTag("MainCamera")).ToList();
            Assert.That(cams.Count, Is.EqualTo(1), "one active MainCamera");
            Assert.That(Camera.main, Is.SameAs(cams[0]));
            Assert.That(UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled), Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length, Is.LessThanOrEqualTo(1));
            Assert.That(RenderSettings.fog, Is.True, "forest fog on");

            // 숲길 경유점 사이 1m 간격: 3m 안에 설 수 있는 지면이 있다(경유점은 흔들말 추격선이라 통나무 다리 옆 개울로 1~1.5m 비껴 지나간다).
            flow.CommitNpcMet(); // NPC 전 임시 벽 해제(정규 진행과 같음)
            Physics.SyncTransforms();
            var wps = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith("WP_") && t.parent != null && t.parent.name.StartsWith("ChasePath")).OrderBy(t => t.name, StringComparer.Ordinal).Select(t => t.position).ToList();
            Assert.That(wps.Count, Is.GreaterThan(50));
            var cc = player.GetComponent<CharacterController>();
            player.transform.position += Vector3.up * 200f; // 탐침이 앨리스 자신을 맞히지 않게 잠시 치운다
            Physics.SyncTransforms();
            int samples = 0, offset = 0;
            var bad = new List<string>();
            float lowest = float.MaxValue;
            for (int i = 1; i < wps.Count; i++)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(wps[i - 1], wps[i])));
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = Vector3.Lerp(wps[i - 1], wps[i], k / (float)n);
                    samples++;
                    bool ok = false;
                    string last = "no ground";
                    for (float r = 0f; r <= 3f && !ok; r += 0.75f)
                        for (int a = 0; a < (r == 0f ? 1 : 12) && !ok; a++)
                        {
                            Vector3 q = p + Quaternion.Euler(0f, a * 30f, 0f) * Vector3.forward * r;
                            if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                            lowest = Mathf.Min(lowest, hit.point.y);
                            if (recovery.IsPositionUsable(hit.point, out string why)) { ok = true; if (r > 0f) offset++; }
                            else last = why;
                        }
                    if (!ok) bad.Add($"{p:F1} ({last})");
                }
            }
            player.transform.position -= Vector3.up * 200f;
            Physics.SyncTransforms();
            TestContext.WriteLine($"route samples {samples}, {offset} needed a sideways spot (bridges), lowest ground {lowest:F2}");
            Assert.That(bad, Is.Empty, $"route samples {samples} with no usable spot within 3 m: " + string.Join("; ", bad.Take(10)));
            Assert.That(recovery.Settings.killHeight, Is.LessThan(lowest - 5f), $"kill height below the route (lowest {lowest:F2})");

            // 도착·체크포인트·입구 직전 마커: 바닥 위, 캡슐이 벽·지형과 겹치지 않음
            var markers = new List<Transform> { flow.ArrivalSpawn, flow.FinaleApproach };
            markers.AddRange(flow.Encounters.Select(e => e.Checkpoint));
            foreach (var m in markers)
            {
                Vector3 bottom = m.position + Vector3.up * (cc.radius + 0.05f);
                Vector3 top = m.position + Vector3.up * (cc.height - cc.radius);
                var hits = Physics.OverlapCapsule(bottom, top, cc.radius * 0.95f, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(player.transform) && c.GetComponentInParent<EncounterEnemy>() == null).ToList();
                Assert.That(hits, Is.Empty, $"{m.name} @ {m.position:F2} overlaps {string.Join(",", hits.Select(h => h.name))}");
                Assert.That(Physics.Raycast(m.position + Vector3.up, Vector3.down, 1.3f, ~(1 << 2), QueryTriggerInteraction.Ignore), Is.True, m.name + " on the ground");
            }
            // 조우 구성(Step 14): 1번 아기 2, 2~5번 아기 1~2 + 오뚝이 1. 직렬화 참조가 모두 살아 있다.
            Assert.That(flow.Encounters.Select(e => e.Enemies.Count(x => x is BabyDollController)), Is.EqualTo(new[] { 2, 1, 2, 1, 2 }));
            Assert.That(flow.Encounters.Select(e => e.Enemies.Count(x => x is TumblerController)), Is.EqualTo(new[] { 0, 1, 1, 1, 1 }));
            // 적 위치: 지면 위
            foreach (var e in flow.Encounters)
                foreach (var b in e.Enemies)
                    Assert.That(Physics.Raycast(b.transform.position + Vector3.up, Vector3.down, 1.5f, ~((1 << 2) | (1 << b.gameObject.layer)), QueryTriggerInteraction.Ignore), Is.True, b.name + " grounded");
        }

        // ------------------------------------------------------------------ 직접 실행(개발 진입)

        [UnityTest]
        public IEnumerator DirectEntry_WithoutCarriedInventory_StartsCleanly_DevGrantWeapon()
        {
            GameSessionState.StartNewGame(); // 마력숲을 바로 연 경우: 세션 기록 없음
            yield return LoadForest();
            Assert.That(flow.PlayerInventory.Items, Is.Empty);
            Assert.That(flow.DevGrantWeapon(), Is.True);
            Assert.That(flow.PlayerInventory.Items.Any(i => i.id == TeaspoonId), Is.True);
            Assert.That(GameSessionState.CarriedItemIds, Does.Contain(TeaspoonId), "saved so a death restart keeps it");
            Assert.That(flow.DevTeleportToEncounter(4), Is.True);
            yield return Frames(3);
            Assert.That(Vector3.Distance(player.transform.position, flow.Encounters[4].Checkpoint.position), Is.LessThan(0.6f));
            Assert.That(flow.Progress.NpcMet, Is.True, "dev jump commits the NPC talk");
        }
    }
}
#endif
