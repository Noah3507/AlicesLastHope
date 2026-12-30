using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AliceLevel;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 1-1 마력숲 게임 씬을 아트 원본 씬에서 만든다(Step 11, 거인의 방 빌더와 같은 방식). 원본(`Assets/Alice project/1. Scene/MagicForest_Map.unity`)은
    /// 수정하지 않고 복제한 뒤 참고용 맵 카메라와 맵 진행 스크립트(AliceTriggerZone 등)를 끄고, 프로젝트의 Player·카메라 리그·GameFlow·HUD·인벤토리·
    /// 전투 정책·마력숲 흐름·조우(아기 인형)·개발 도구를 배치하고 마지막에 장난감 장식(Step 19-1)을 얹는다. 맵 모델·재질·조명·안개/분위기(MagicForestAtmosphere·Mood)·볼륨은 그대로 둔다.
    /// 다시 실행해도 같은 결과다(게임 씬 GUID 유지, 낙하 설정·임시 재질은 없을 때만 만든다). 전역 품질·URP 설정은 바꾸지 않는다.
    /// 명령줄: -executeMethod AlicesLastHope.Editor.MagicForestSceneBuilder.BuildFromCommandLine
    /// </summary>
    public static class MagicForestSceneBuilder
    {
        public const string ArtScenePath = "Assets/Alice project/1. Scene/MagicForest_Map.unity";
        public const string GameScenePath = "Assets/_Game/Scenes/Levels/Chapter1-1_MagicForest.unity";
        public const string FallRecoverySettingsPath = "Assets/_Game/Data/GameFlow/MagicForest_FallRecovery.asset";
        public const string PlaceholderFolder = "Assets/_Game/Art/Forest";
        public const string RabbitMaterialPath = PlaceholderFolder + "/M_ForestPlaceholder_Rabbit.mat";
        public const string HorseMaterialPath = PlaceholderFolder + "/M_ForestPlaceholder_Horse.mat";
        /// <summary>맵 하한 이탈 높이 [임시 Q-120]. 숲길 최저 경유점 y −6.2(다리 아래 개울), 지형은 그보다 높거나 비슷하다. 여유를 두고 −30.</summary>
        public const float KillHeight = -30f;

        public const string MapRootName = "MagicForest";
        public const string SpawnName = "PlayerSpawn";
        public const string MapCameraName = "Main Camera";
        public const string FinaleTriggerName = "TRG_Cutscene_AfterLastBridge";
        public const string FlowRootName = "GameFlow";
        public const string ForestRootName = "ForestEncounters";
        /// <summary>기획자의 장난감 장식 프리팹(Step 19-1). 좌표가 프리팹 안에 월드 좌표로 들어 있어 원점에 그대로 둔다.</summary>
        public const string ToysPrefabPath = "Assets/Alice project/Toy_Patch/Forest_Toys.prefab";
        public const string ToysRootName = "Toy Decorations";

        /// <summary>조우 위치(숲길 길이 비율)와 적 수 [임시 D4: 합계 2/2/3/2/3, 위치·수는 지형에 맞춰 조정]. Step 14: 2~5번은 아기 1마리를 오뚝이로 바꿨다. 최소 간격 20m.</summary>
        public static readonly (float fraction, int babies, int tumblers)[] EncounterPlan =
        {
            (0.15f, 2, 0), (0.30f, 1, 1), (0.45f, 2, 1), (0.60f, 1, 1), (0.75f, 2, 1),
        };
        public const float MinEncounterSpacing = 20f;
        public const float FlatRadius = 2f;
        public const float MaxFlatDelta = 0.6f;
        /// <summary>NPC(흰 토끼·흔들말 임시 지점)의 숲길 거리와 NPC 대화 전 임시 벽 거리(m).</summary>
        public const float NpcDistance = 9f;
        public const string NpcRabbitName = "NpcWhiteRabbit";
        public const float NpcGateDistance = 15f;
        /// <summary>체크포인트는 조우 중심보다 이만큼 앞(m), 아기 인형은 이만큼 뒤(m).</summary>
        public const float CheckpointBack = 8f;
        public const float EnemyAhead = 7f;
        /// <summary>오뚝이는 조우 중심에서 이만큼 뒤(m)를 먼저 찾는다(아기 뒤, 감지 10m 안팎).</summary>
        public const float TumblerAhead = 10.5f;
        /// <summary>조우 구역 폭(숲길을 가로지르는 방향) 최대·최소(m) [임시 Q-123].</summary>
        public const float ZoneMaxWidth = 30f;
        public const float ZoneMinWidth = 12f;

        const int IgnoreRaycastLayer = 2;
        static int GroundMask => ~(1 << IgnoreRaycastLayer);

        [MenuItem("AlicesLastHope/Levels/Build Chapter 1-1 Magic Forest Game Scene")]
        static void BuildMenu()
        {
            if (File.Exists(GameScenePath) && !EditorUtility.DisplayDialog("Chapter 1-1",
                    GameScenePath + " 이(가) 이미 있습니다. 아트 원본에서 다시 만들까요? (게임 씬에서 직접 바꾼 내용은 사라집니다)", "다시 만들기", "취소"))
                return;
            var log = new StringBuilder();
            Build(log);
            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            Debug.Log("[MagicForestSceneBuilder]\n" + log);
        }

        public static void BuildFromCommandLine()
        {
            var log = new StringBuilder();
            try
            {
                Build(log);
                AssetDatabase.SaveAssets();
                Debug.Log("[MagicForestSceneBuilder]\n" + log);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.Log("[MagicForestSceneBuilder] partial log\n" + log);
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build(StringBuilder log)
        {
            var prevPipeline = QualitySettings.renderPipeline;
            float prevLodBias = QualitySettings.lodBias;
            CombatHudBuilder.ConfigureSprites();
            try { BuildScene(log); }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (QualitySettings.renderPipeline != prevPipeline) { QualitySettings.renderPipeline = prevPipeline; log.AppendLine("WARNING: quality pipeline changed during build; restored"); }
                if (!Mathf.Approximately(QualitySettings.lodBias, prevLodBias)) { QualitySettings.lodBias = prevLodBias; log.AppendLine("WARNING: lodBias changed during build; restored"); }
            }
        }

        // ------------------------------------------------------------------ 씬

        static void BuildScene(StringBuilder log)
        {
            if (!File.Exists(ArtScenePath)) throw new FileNotFoundException("Missing art scene", ArtScenePath);
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(GameScenePath).Replace('\\', '/'));
            if (File.Exists(GameScenePath))
            {
                File.Copy(ArtScenePath, GameScenePath, true); // 게임 씬 GUID(.meta) 유지, 내용만 원본으로
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceSynchronousImport);
            }
            else if (!AssetDatabase.CopyAsset(ArtScenePath, GameScenePath)) throw new System.InvalidOperationException("Copy failed");

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // 1. 참고용 맵 카메라 끄기(MainCamera·AudioListener 중복 방지).
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == MapCameraName && root.GetComponent<Camera>() != null) { root.SetActive(false); log.AppendLine("Disabled map camera " + root.name); }

            // 2. 맵 진행 스크립트 끄기(진행 권한은 ForestFlow 하나, D: AliceLevelEvents 미사용). 위치·형상(트리거 박스)은 재사용한다.
            int disabled = 0;
            foreach (var node in Object.FindObjectsByType<AliceProgressNode>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            {
                if (node.gameObject.scene != scene) continue;
                log.AppendLine($"Map node {node.GetType().Name} {HierarchyPath(node.transform)} @ {node.transform.position:F2} enabled={node.enabled}");
                if (node.enabled) { node.enabled = false; disabled++; }
            }
            log.AppendLine("Disabled map progress components: " + disabled);

            // 3. 레이어 점검: 맵 아트가 Enemy(8) 레이어를 쓰지 않아야 아기 인형 판정과 섞이지 않는다. 투명벽은 레이어 2.
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            var onEnemy = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => t.gameObject.layer == enemyLayer).ToList();
            log.AppendLine($"Map objects on Enemy layer ({enemyLayer}): {onEnemy.Count}");
            if (onEnemy.Count > 0) throw new System.InvalidOperationException("Map art uses the Enemy layer: " + string.Join(", ", onEnemy.Take(5).Select(HierarchyPath)));
            var mapRoot = FindRoot(scene, MapRootName) ?? throw new System.InvalidOperationException("Missing " + MapRootName);
            var walls = mapRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("InvisibleWalls"));
            if (walls != null)
            {
                var wallCols = walls.GetComponentsInChildren<Collider>(true);
                log.AppendLine($"InvisibleWalls: {wallCols.Length} colliders, layers [{string.Join(",", wallCols.Select(c => c.gameObject.layer).Distinct())}], triggers {wallCols.Count(c => c.isTrigger)}");
            }
            LogAtmosphere(mapRoot, log);

            // 4. 숲길(ChasePath)·도착 지점.
            var path = ChasePath.FromScene(mapRoot);
            log.AppendLine($"ChasePath: {path.Count} points, length {path.Length:F1} m");
            var spawnMarker = FindRoot(scene, SpawnName) ?? throw new System.InvalidOperationException("Missing " + SpawnName);
            float spawnYaw = spawnMarker.eulerAngles.y;
            Vector3 spawnFeet = Ground(spawnMarker.position, 3f, 10f) ?? spawnMarker.position;
            var arrivalSpawn = new GameObject("ArrivalSpawn").transform;
            arrivalSpawn.SetPositionAndRotation(spawnFeet, Quaternion.Euler(0f, spawnYaw, 0f));
            log.AppendLine($"PlayerSpawn marker {spawnMarker.position:F2} yaw {spawnYaw:F1} → floor {spawnFeet:F2} (Δy {spawnFeet.y - spawnMarker.position.y:F2}); path start dir yaw {path.YawAt(0f):F1}");

            // 5. 플레이어·카메라 리그.
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(spawnFeet, Quaternion.Euler(0f, spawnYaw, 0f));
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), scene);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            PlayerPrototypeBuilder.SetRef(camController, "target", player.GetComponent<PlayerController>());
            var viewCam = rig.GetComponentInChildren<Camera>(true) ?? throw new System.InvalidOperationException("Camera rig has no Camera");
            GiantRoomSceneBuilder.ConfigureCamera(viewCam, log);
            log.AppendLine($"Player tag '{player.tag}', camera tag '{viewCam.tag}'");
            CheckSingletons(scene, log);

            // 6. GameFlow(거인의 방과 같은 구성): 입력 제한·디렉터·낙하 복구·HUD·대사·목표·상호작용.
            var playerController = player.GetComponent<PlayerController>();
            var health = player.GetComponent<PlayerHealth>() ?? throw new System.InvalidOperationException("Player prefab has no PlayerHealth");
            var lockOn = player.GetComponent<AlicesLastHope.LockOn.PlayerLockOn>();
            var gate = player.AddComponent<GameplayInputGate>();
            var reader = player.GetComponent<PlayerInputReader>();
            if (reader != null) PlayerPrototypeBuilder.SetRef(reader, "gate", gate);
            var flowRoot = new GameObject(FlowRootName);
            arrivalSpawn.SetParent(flowRoot.transform, true);
            var director = flowRoot.AddComponent<Chapter0Director>();
            PlayerPrototypeBuilder.SetRef(director, "inputGate", gate);
            var directorSo = new SerializedObject(director);
            directorSo.FindProperty("introPolicy").enumValueIndex = (int)Chapter0IntroPolicy.StageFlow; // 디렉터 도입 연출 없음(ForestFlow가 도착을 맡음)
            directorSo.FindProperty("startWithTutorialsDone").boolValue = true;
            directorSo.FindProperty("nextStageScenePath").stringValue = string.Empty;
            directorSo.ApplyModifiedPropertiesWithoutUndo();

            var recovery = flowRoot.AddComponent<FallRecovery>();
            PlayerPrototypeBuilder.SetRef(recovery, "settings", EnsureFallRecoverySettings(log));
            PlayerPrototypeBuilder.SetRef(recovery, "player", playerController);
            PlayerPrototypeBuilder.SetRef(recovery, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(recovery, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(recovery, "spawnPoint", arrivalSpawn);

            if (AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath) == null) throw new System.InvalidOperationException("GameHud prefab missing");
            var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath), scene);
            var hud = hudGo.GetComponent<GameHud>();
            var dialogueGo = new GameObject("Dialogue");
            var voice = dialogueGo.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            var runner = dialogueGo.AddComponent<DialogueRunner>();
            PlayerPrototypeBuilder.SetRef(runner, "tuning", AssetDatabase.LoadAssetAtPath<DialogueTuning>(DialogueUiBuilder.DialogueTuningPath));
            PlayerPrototypeBuilder.SetRef(runner, "view", hud.DialogueView);
            PlayerPrototypeBuilder.SetRef(runner, "voiceSource", voice);
            PlayerPrototypeBuilder.SetRef(runner, "inputGate", gate);
            var fadeTuning = AssetDatabase.LoadAssetAtPath<FadeTuning>(DialogueUiBuilder.FadeTuningPath);
            var recoveryFade = flowRoot.AddComponent<FallRecoveryFade>();
            PlayerPrototypeBuilder.SetRef(recoveryFade, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "tuning", fadeTuning);

            if (hud.ObjectiveView == null || hud.TutorialView == null || hud.InteractPromptView == null)
                throw new System.InvalidOperationException("GameHud prefab is missing objective / tutorial / prompt views");
            var presenter = flowRoot.AddComponent<Chapter0HudPresenter>();
            PlayerPrototypeBuilder.SetRef(presenter, "director", director);
            PlayerPrototypeBuilder.SetRef(presenter, "hud", hud);
            PlayerPrototypeBuilder.SetRef(presenter, "objectiveView", hud.ObjectiveView);
            PlayerPrototypeBuilder.SetRef(presenter, "tutorialView", hud.TutorialView);
            PlayerPrototypeBuilder.SetRef(presenter, "tuning", HudObjectiveUiBuilder.EnsureTuning());
            PlayerPrototypeBuilder.SetRef(presenter, "dialogueRunner", runner);
            var presenterSo = new SerializedObject(presenter);
            presenterSo.FindProperty("initialObjectiveId").stringValue = Chapter0ObjectiveIds.None; // ForestFlow가 페이드 인 뒤 목표를 정한다
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            var interactor = player.AddComponent<PlayerInteractor>();
            PlayerPrototypeBuilder.SetRef(interactor, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(interactor, "viewCamera", viewCam);
            PlayerPrototypeBuilder.SetRef(interactor, "promptView", hud.InteractPromptView);
            PlayerPrototypeBuilder.SetRef(interactor, "context", presenter);
            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("requireContext").boolValue = true;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            // 7. 스테이지 HUD(별도 캔버스, GameHud 프리팹 수정 없음): 알림·안내, 인벤토리, 흰 화면, HP(D8), 완료 화면(D9).
            var hudCanvas = GiantRoomInteractionBuilder.Canvas("ForestHud", GiantRoomInteractionBuilder.StageHudSortingOrder);
            var notices = GiantRoomInteractionBuilder.BuildNoticeView(hudCanvas.transform, runner, hud.ScreenFader);
            var white = GiantRoomInteractionBuilder.BuildWhite(hudCanvas.transform);
            var inventory = player.AddComponent<PlayerInventory>();
            var itemUse = player.AddComponent<PlayerItemUse>();
            GiantRoomInteractionBuilder.Set(itemUse, ("inventory", inventory), ("health", health), ("combat", player.GetComponent<PlayerCombat>()), ("gate", gate));
            // 체력·단축 칸·크로노·안내·인벤토리는 정식 UI가 그린다(Step 18-1).
            var official = OfficialUiBuilder.Install(scene, hud, notices, health, inventory, itemUse, runner);
            var completionCanvas = GiantRoomInteractionBuilder.Canvas("ForestCompletion", GiantRoomInteractionBuilder.CompletionSortingOrder);
            var completion = GiantRoomInteractionBuilder.BuildCompletion(completionCanvas.transform, white);
            PlayerPrototypeBuilder.SetRef(presenter, "noticeView", notices);
            log.AppendLine("Stage HUD: ForestHud (notice/hint channel, white), AliceUI_Game (official HUD + inventory), ForestCompletion");

            var inventoryController = flowRoot.AddComponent<InventoryController>();
            GiantRoomInteractionBuilder.Set(inventoryController, ("inventory", inventory), ("view", official.GetComponent<OfficialInventoryView>()), ("director", director), ("player", playerController),
                ("recovery", recovery), ("dialogueRunner", runner), ("fader", hud.ScreenFader),
                ("itemUse", itemUse), ("presenter", presenter), ("notices", notices));
            var cutscenes = flowRoot.AddComponent<StageCutsceneRunner>();
            GiantRoomInteractionBuilder.Set(cutscenes, ("director", director), ("recovery", recovery), ("lockOn", lockOn), ("dialogueRunner", runner),
                ("fader", hud.ScreenFader), ("fadeTuning", fadeTuning), ("player", playerController), ("playerCamera", camController),
                ("noticeView", notices), ("inventory", inventoryController));

            // 8. 전투 정책: 세션 해금(첫 조우)이 있어야 켜진다(로컬 해금 없음), 락온은 막는다(보류 결정 유지).
            var policyGo = new GameObject("CombatPolicy");
            policyGo.transform.SetParent(flowRoot.transform, false);
            var policy = policyGo.AddComponent<CombatScenePolicy>();
            var policySo = new SerializedObject(policy);
            policySo.FindProperty("allowCombat").boolValue = true;
            policySo.FindProperty("localUnlock").boolValue = false;
            policySo.FindProperty("blockLockOn").boolValue = true;
            policySo.FindProperty("lockOn").objectReferenceValue = lockOn;
            policySo.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine("CombatScenePolicy: allow=true localUnlock=false blockLockOn=true");

            // 9. NPC 임시 지점(D5)·NPC 대화 전 임시 벽·조우·경기장 입구.
            var forestRoot = new GameObject(ForestRootName);
            forestRoot.transform.SetParent(flowRoot.transform, false);
            var (npcTarget, npcMarker) = BuildNpc(forestRoot.transform, path, log);
            var npcGate = BuildNpcGate(forestRoot.transform, path, log);
            var encounters = BuildEncounters(forestRoot.transform, path, log);
            var finaleZone = FindChild(mapRoot, FinaleTriggerName)?.GetComponent<BoxCollider>() ?? throw new System.InvalidOperationException("Missing " + FinaleTriggerName + " BoxCollider");
            float finaleDist = path.NearestDistance(finaleZone.transform.TransformPoint(finaleZone.center));
            var finaleApproach = new GameObject("FinaleApproach").transform;
            finaleApproach.SetParent(forestRoot.transform, false);
            // 개발 도구 이동 지점: 입구 앞 8~24m에서 평지이고 앨리스 캡슐이 다리·벽과 겹치지 않는 곳.
            float approachDist = finaleDist - 8f;
            for (float back = 8f; back <= 24f; back += 1f)
            {
                float dd = finaleDist - back;
                Vector3 g = Ground(path.PointAt(dd), 4f, 12f) ?? path.PointAt(dd);
                if (FlatDelta(path, dd) <= MaxFlatDelta && CapsuleClear(g)) { approachDist = dd; break; }
            }
            PlaceOnPath(finaleApproach, path, approachDist);
            if (!CapsuleClear(finaleApproach.position)) log.AppendLine("WARNING: finale approach overlaps geometry");
            log.AppendLine($"Finale trigger {HierarchyPath(finaleZone.transform)} @ {finaleZone.transform.position:F2} size {Vector3.Scale(finaleZone.size, finaleZone.transform.lossyScale):F2} trigger={finaleZone.isTrigger} layer {finaleZone.gameObject.layer}; path distance {finaleDist:F1} ({finaleDist / path.Length:P0}); approach {finaleApproach.position:F2}");
            float lastEnc = encounters.Count > 0 ? path.NearestDistance(encounters[^1].Zone.transform.position) : 0f;
            if (lastEnc > finaleDist - 15f) throw new System.InvalidOperationException($"Last encounter ({lastEnc:F1} m) is too close to the finale trigger ({finaleDist:F1} m)");

            // 10. 마력숲 흐름.
            var dialogues = ForestDataBuilder.BuildDialogues();
            AssetDatabase.SaveAssets();
            GiantRoomDataBuilder.BuildItems();
            var items = GiantRoomDataBuilder.LoadCatalog();
            if (items.Any(i => i == null)) throw new System.InvalidOperationException("Item definitions missing");
            var chrono = forestRoot.AddComponent<ForestChronoDrops>();
            GiantRoomInteractionBuilder.Set(chrono, ("tuning", InventoryUiBuilder.EnsureChronoTuning()), ("prefab", InventoryUiBuilder.EnsureChronoPrefab()),
                ("inventory", inventory), ("player", playerController), ("recovery", recovery));
            var flow = flowRoot.AddComponent<ForestFlow>();
            GiantRoomInteractionBuilder.Set(flow, ("director", director), ("cutscenes", cutscenes), ("dialogueRunner", runner), ("inventory", inventory),
                ("inventoryController", inventoryController), ("notices", notices), ("completion", completion), ("recovery", recovery),
                ("player", playerController), ("playerCamera", camController), ("health", health), ("fader", hud.ScreenFader), ("fadeTuning", fadeTuning),
                ("arrivalSpawn", arrivalSpawn), ("npcTarget", npcTarget), ("npcMarker", npcMarker), ("npcGate", npcGate),
                ("finaleZone", finaleZone), ("finaleApproach", finaleApproach), ("chronoDrops", chrono));
            var flowSo = new SerializedObject(flow);
            var catalog = flowSo.FindProperty("itemCatalog");
            catalog.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) catalog.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            var encList = flowSo.FindProperty("encounters");
            encList.arraySize = encounters.Count;
            for (int i = 0; i < encounters.Count; i++) encList.GetArrayElementAtIndex(i).objectReferenceValue = encounters[i];
            flowSo.FindProperty("dialogues.arrival").objectReferenceValue = dialogues.arrival;
            flowSo.FindProperty("dialogues.npcMeet").objectReferenceValue = dialogues.npcMeet;
            flowSo.FindProperty("dialogues.chase").objectReferenceValue = dialogues.chase;
            flowSo.FindProperty("dialogues.finale").objectReferenceValue = dialogues.finale;
            var encLines = flowSo.FindProperty("dialogues.encounters");
            encLines.arraySize = dialogues.encounters.Count;
            for (int i = 0; i < dialogues.encounters.Count; i++) encLines.GetArrayElementAtIndex(i).objectReferenceValue = dialogues.encounters[i];
            flowSo.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"ForestFlow wired: {encounters.Count} encounters, items {string.Join("/", items.Select(i => i.id))}, dialogues {dialogues.All().Count()}");

            // 11. 개발 도구(Editor·Development Build 전용).
            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var devFlow = dev.AddComponent<DevChapter0Tools>();
            PlayerPrototypeBuilder.SetRef(devFlow, "director", director);
            PlayerPrototypeBuilder.SetRef(devFlow, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(devFlow, "reader", reader);
            PlayerPrototypeBuilder.SetRef(devFlow, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(devFlow, "interactor", interactor);
            PlayerPrototypeBuilder.SetRef(devFlow, "cutsceneSample", AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath));
            PlayerPrototypeBuilder.SetRef(devFlow, "gameplaySample", AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.GameplaySamplePath));
            var devForest = dev.AddComponent<DevForestTools>();
            PlayerPrototypeBuilder.SetRef(devForest, "flow", flow);

            // 12. 장난감 장식(Step 19-1). 충돌체가 지면 탐색에 잡히면 승인된 조우·체크포인트 위치가 바뀌므로 반드시 모든 위치 계산이 끝난 뒤에 넣는다.
            AddToys(scene, new[] { arrivalSpawn, npcTarget.transform, finaleApproach }.Concat(encounters.Select(e => e.Checkpoint)), encounters.SelectMany(e => e.Enemies).Select(e => e.transform), finaleZone, log);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, GameScenePath);
            log.AppendLine("Built " + GameScenePath);
            RegisterInBuildSettings(log);
        }

        /// <summary>장난감 프리팹을 연결된 인스턴스로 원점에 하나 두고, 승인된 위치와 겹치면 빌드를 실패시킨다(위치를 자동으로 옮기지 않는다).</summary>
        static void AddToys(Scene scene, IEnumerable<Transform> playerSpots, IEnumerable<Transform> enemySpots, BoxCollider finaleZone, StringBuilder log)
        {
            if (FindRoot(scene, ToysRootName) != null) throw new System.InvalidOperationException(ToysRootName + " already exists in the art scene");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ToysPrefabPath) ?? throw new System.InvalidOperationException("Missing " + ToysPrefabPath);
            var toys = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            toys.name = ToysRootName;
            toys.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
            var colliders = toys.GetComponentsInChildren<Collider>(true);
            log.AppendLine($"{ToysRootName}: {toys.transform.childCount} children, {colliders.Length} colliders, {toys.GetComponentsInChildren<Light>(true).Length} lights");

            var problems = new List<string>();
            void Check(Transform spot, float radius, float height)
            {
                Vector3 feet = spot.position;
                foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * (radius + 0.05f), feet + Vector3.up * Mathf.Max(radius + 0.05f, height - radius), radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
                    if (c.transform.IsChildOf(toys.transform)) problems.Add($"{HierarchyPath(spot)} @ {feet:F2} overlaps {HierarchyPath(c.transform)}");
            }
            foreach (var t in playerSpots) Check(t, 0.3f, 1.65f);
            foreach (var t in enemySpots) Check(t, 0.5f, 1.2f);
            foreach (var c in colliders)
                if (c.bounds.Intersects(finaleZone.bounds) && Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, finaleZone, finaleZone.transform.position, finaleZone.transform.rotation, out _, out _))
                    problems.Add($"{HierarchyPath(c.transform)} stands inside the arena entrance trigger");
            if (problems.Count > 0) throw new System.InvalidOperationException("Toy decorations overlap approved positions:\n" + string.Join("\n", problems));
        }

        static void LogAtmosphere(Transform mapRoot, StringBuilder log)
        {
            var atm = mapRoot.GetComponent<AliceFX.MagicForestAtmosphere>();
            var mood = mapRoot.GetComponent<AliceFX.MagicForestMood>();
            log.AppendLine($"Atmosphere: {(atm != null ? $"fog={atm.fog} {atm.fogStart}-{atm.fogEnd}, lake {atm.lakeFogStart}-{atm.lakeFogEnd}" : "missing")}; Mood: {(mood != null ? "present" : "missing")} (scene-scoped fog/light/volume; global _AliceNoBackdropBlur reset in OnDisable)");
        }

        static void CheckSingletons(Scene scene, StringBuilder log)
        {
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(false)).ToList();
            int cams = all.OfType<Camera>().Count(c => c.enabled && c.gameObject.activeInHierarchy && c.CompareTag("MainCamera"));
            int listeners = all.OfType<AudioListener>().Count(l => l.enabled && l.gameObject.activeInHierarchy);
            int systems = all.OfType<UnityEngine.EventSystems.EventSystem>().Count();
            log.AppendLine($"Active MainCamera {cams}, AudioListener {listeners}, EventSystem {systems}");
            if (cams != 1 || listeners != 1 || systems > 1) throw new System.InvalidOperationException($"Duplicate camera/listener/event system (cams {cams}, listeners {listeners}, systems {systems})");
        }

        // ------------------------------------------------------------------ NPC·벽

        static (Interactable target, GameObject marker) BuildNpc(Transform parent, ChasePath path, StringBuilder log)
        {
            var go = new GameObject("NpcTarget_RabbitAndHorse");
            go.transform.SetParent(parent, false);
            PlaceOnPath(go.transform, path, NpcDistance);
            go.transform.rotation = Quaternion.Euler(0f, path.YawAt(NpcDistance) + 180f, 0f); // 앨리스 쪽을 봄
            var look = new GameObject("LookPoint").transform;
            look.SetParent(go.transform, false);
            look.localPosition = new Vector3(0f, 1.0f, 0f);
            var target = go.AddComponent<Interactable>();
            var so = new SerializedObject(target);
            so.FindProperty("promptText").stringValue = ForestFlow.NpcPrompt;
            so.FindProperty("approachRadius").floatValue = 3.5f;
            so.FindProperty("heightBelow").floatValue = 1.0f;
            so.FindProperty("heightAbove").floatValue = 2.0f;
            so.FindProperty("lookPoint").objectReferenceValue = look;
            so.FindProperty("requireCameraAim").boolValue = true;
            so.FindProperty("requireLineOfSight").boolValue = false; // 임시 표시물이 가리지 않게
            so.FindProperty("singleUse").boolValue = false;
            so.FindProperty("interactable").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 임시 표시(D5): 흰 토끼(작은 흰 구) + 흔들말(갈색 캡슐) + 은은한 점광원. 충돌 없음. Step 13에서 실제 모델로 바꾼다.
            var marker = new GameObject("NpcPlaceholder");
            marker.transform.SetParent(go.transform, false);
            var right = go.transform.right;
            Primitive(PrimitiveType.Capsule, "HorsePlaceholder", marker.transform, go.transform.position + right * 0.7f + Vector3.up * 0.75f, new Vector3(0.7f, 0.75f, 0.7f), EnsureMaterial(HorseMaterialPath, new Color(0.62f, 0.42f, 0.26f)));
            // Step 13-1(DD-125): 흰 구 대신 초원과 같은 흰토끼 모델. 표시물(marker) 아래라 기존 NPC 표시 정책(대화 확정 시 끔)을 그대로 따른다.
            var rabbitPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Chapter01SceneBuilder.WhiteRabbitPrefabPath);
            if (rabbitPrefab != null)
            {
                var rabbit = (GameObject)PrefabUtility.InstantiatePrefab(rabbitPrefab, marker.transform);
                rabbit.name = NpcRabbitName;
                var p = go.transform.position - right * 0.6f;
                if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var g, 6f, Physics.DefaultRaycastLayers & ~(1 << 2), QueryTriggerInteraction.Ignore)) p.y = g.point.y;
                rabbit.transform.SetPositionAndRotation(p, go.transform.rotation);
                foreach (var c in rabbit.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                rabbit.AddComponent<AlicesLastHope.Characters.RabbitStillPose>();
                log.AppendLine($"NPC white rabbit model @ {p:F2} (still pose: hop first frame)");
            }
            else
            {
                Primitive(PrimitiveType.Sphere, "RabbitPlaceholder", marker.transform, go.transform.position - right * 0.6f + Vector3.up * 0.4f, new Vector3(0.45f, 0.6f, 0.45f), EnsureMaterial(RabbitMaterialPath, new Color(0.95f, 0.95f, 0.92f)));
                log.AppendLine("Missing " + Chapter01SceneBuilder.WhiteRabbitPrefabPath + ": rabbit placeholder sphere");
            }
            var lightGo = new GameObject("PlaceholderLight");
            lightGo.transform.SetParent(marker.transform, false);
            lightGo.transform.position = go.transform.position + Vector3.up * 2.2f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 6f;
            light.intensity = 2f;
            light.color = new Color(1f, 0.93f, 0.75f);
            light.shadows = LightShadows.None;
            log.AppendLine($"NPC target @ {go.transform.position:F2} (path {NpcDistance} m), prompt '{ForestFlow.NpcPrompt}', r 3.5");
            return (target, marker);
        }

        static void Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            p.name = name;
            Object.DestroyImmediate(p.GetComponent<Collider>());
            p.transform.SetParent(parent, true);
            p.transform.position = position;
            p.transform.localScale = scale;
            var r = p.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        internal static Material EnsureMaterial(string path, Color color)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            PlayerPrototypeBuilder.EnsureFolder(PlaceholderFolder);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? throw new System.InvalidOperationException("URP Unlit shader not found");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        /// <summary>NPC 대화 전 숲길을 막는 임시 벽(레이어 2, 투명벽과 같음). 대화 뒤 ForestFlow가 끈다.</summary>
        static GameObject BuildNpcGate(Transform parent, ChasePath path, StringBuilder log)
        {
            var go = new GameObject("NpcGate");
            go.transform.SetParent(parent, false);
            go.layer = IgnoreRaycastLayer;
            PlaceOnPath(go.transform, path, NpcGateDistance);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(18f, 6f, 0.6f);
            box.center = new Vector3(0f, 2.5f, 0f);
            log.AppendLine($"NPC gate wall @ {go.transform.position:F2} (path {NpcGateDistance} m) size {box.size}");
            return go;
        }

        // ------------------------------------------------------------------ 조우

        static List<ForestEncounter> BuildEncounters(Transform parent, ChasePath path, StringBuilder log)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollBuilder.PrefabPath) ?? throw new System.InvalidOperationException("Missing " + BabyDollBuilder.PrefabPath);
            var tumblerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TumblerBuilder.PrefabPath) ?? throw new System.InvalidOperationException("Missing " + TumblerBuilder.PrefabPath);
            var result = new List<ForestEncounter>();
            float prev = float.NegativeInfinity;
            for (int i = 0; i < EncounterPlan.Length; i++)
            {
                var (fraction, babies, tumblers) = EncounterPlan[i];
                float want = fraction * path.Length;
                float d = FindFlat(path, want, Mathf.Max(prev + MinEncounterSpacing, want - 12f), want + 12f, out float delta, out bool ok);
                if (!ok) log.AppendLine($"WARNING: encounter {i + 1}: no flat {FlatRadius * 2}m area within ±12 m of {want:F1} m; using best {d:F1} m (Δ{delta:F2})");
                prev = d;
                string id = "mf.enc" + (i + 1);
                var root = new GameObject($"Encounter{i + 1}_{id}");
                root.transform.SetParent(parent, false);
                PlaceOnPath(root.transform, path, d);

                var zoneGo = new GameObject("Zone");
                zoneGo.layer = IgnoreRaycastLayer;
                zoneGo.transform.SetParent(root.transform, false);
                var zone = zoneGo.AddComponent<BoxCollider>();
                zone.isTrigger = true;
                // 숲길을 가로질러 투명벽 너머까지 덮어 돌아 지나갈 수 없게 한다. 다른 숲길 구간(경로 거리 25m 넘게 떨어진 곳)을 덮지 않을 때까지 좁힌다.
                zone.size = new Vector3(ZoneMaxWidth, 6f, 6f);
                zone.center = new Vector3(0f, 2.5f, 0f);
                Physics.SyncTransforms();
                while (zone.size.x > ZoneMinWidth && CoversOtherPath(zone, path, d)) zone.size = new Vector3(zone.size.x - 2f, zone.size.y, zone.size.z);
                Physics.SyncTransforms();
                if (CoversOtherPath(zone, path, d)) log.AppendLine($"WARNING: encounter {i + 1} zone still covers another path section at width {zone.size.x}");

                // 체크포인트: 구역 앞 6~14m에서 평지(다리·개울 경사 제외)를 고른다.
                var checkpoint = new GameObject("Checkpoint").transform;
                checkpoint.SetParent(root.transform, false);
                float cpd = FindFlat(path, d - CheckpointBack, d - CheckpointBack - 6f, d - 6f, out float cpDelta, out bool cpOk);
                if (!cpOk) log.AppendLine($"WARNING: encounter {i + 1}: checkpoint not flat (Δ{cpDelta:F2}) at {cpd:F1} m");
                PlaceOnPath(checkpoint, path, cpd);
                if (!CapsuleClear(checkpoint.position)) log.AppendLine($"WARNING: encounter {i + 1}: checkpoint overlaps geometry");

                var enemies = new List<EncounterEnemy>();
                void Place(GameObject source, string name, Vector3 spot)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(source, root.scene);
                    go.transform.SetParent(root.transform, true);
                    go.name = name;
                    go.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, path.YawAt(d) + 180f, 0f)); // 앨리스가 오는 쪽을 봄
                    go.SetActive(false);
                    enemies.Add(go.GetComponent<EncounterEnemy>());
                }
                for (int k = 0; k < babies; k++)
                    Place(prefab, $"BabyDoll_{i + 1}_{k + 1}", EnemySpot(path, d + EnemyAhead + (k % 2) * 1.5f, babies == 1 ? 0f : (k == 0 ? -1.5f : 1.5f)));
                for (int k = 0; k < tumblers; k++)
                    Place(tumblerPrefab, $"Tumbler_{i + 1}_{k + 1}", TumblerSpot(path, d, i + 1, log));
                var enc = root.AddComponent<ForestEncounter>();
                var so = new SerializedObject(enc);
                so.FindProperty("encounterId").stringValue = id;
                so.FindProperty("zone").objectReferenceValue = zone;
                so.FindProperty("checkpoint").objectReferenceValue = checkpoint;
                var list = so.FindProperty("enemies");
                list.arraySize = enemies.Count;
                for (int k = 0; k < enemies.Count; k++) list.GetArrayElementAtIndex(k).objectReferenceValue = enemies[k];
                so.ApplyModifiedPropertiesWithoutUndo();
                result.Add(enc);
                log.AppendLine($"Encounter {i + 1} '{id}': path {d:F1} m ({d / path.Length:P0}, plan {fraction:P0}) center {root.transform.position:F2} flatΔ {delta:F2} " +
                               $"zone {zone.size.x:F0}×{zone.size.z:F0} m, checkpoint {checkpoint.position:F2} yaw {checkpoint.eulerAngles.y:F0}, babies {babies} tumblers {tumblers}: {string.Join(" ", enemies.Select(e => e.name + e.transform.position.ToString("F2")))}");
            }
            for (int i = 1; i < result.Count; i++)
            {
                float gap = Vector3.Distance(result[i].transform.position, result[i - 1].transform.position);
                log.AppendLine($"Encounter spacing {i}→{i + 1}: straight {gap:F1} m");
            }
            return result;
        }

        /// <summary>want 근처에서 반지름 2m 안의 지면 높이 차가 가장 작은 숲길 지점(투명벽이 폭 4m 안에 없어야 함). 조건을 만족하는 가장 가까운 지점을 우선한다.</summary>
        static float FindFlat(ChasePath path, float want, float min, float max, out float delta, out bool ok)
        {
            float best = Mathf.Clamp(want, min, max), bestDelta = float.MaxValue;
            for (int step = 0; step <= 24; step++)
            {
                float off = (step % 2 == 0 ? 1 : -1) * (step + 1) / 2 * 1f;
                float d = want + off;
                if (d < min || d > max || d <= 0f || d >= path.Length) continue;
                float dl = FlatDelta(path, d);
                if (dl <= MaxFlatDelta && WidthClear(path, d)) { delta = dl; ok = true; return d; }
                if (dl < bestDelta) { bestDelta = dl; best = d; }
            }
            delta = bestDelta;
            ok = false;
            return best;
        }

        /// <summary>앨리스 캡슐(높이 1.65m, 반지름 0.3m 근사)이 트리거가 아닌 콜라이더와 겹치지 않는지.</summary>
        static bool CapsuleClear(Vector3 feet)
        {
            const float r = 0.3f, h = 1.65f;
            return Physics.OverlapCapsule(feet + Vector3.up * (r + 0.05f), feet + Vector3.up * (h - r), r, Physics.AllLayers, QueryTriggerInteraction.Ignore).Length == 0;
        }

        static bool CoversOtherPath(BoxCollider zone, ChasePath path, float d)
        {
            for (float x = 0f; x <= path.Length; x += 1f)
            {
                if (Mathf.Abs(x - d) <= 25f) continue;
                Vector3 p = (Ground(path.PointAt(x), 4f, 12f) ?? path.PointAt(x)) + Vector3.up * 0.5f;
                if ((zone.ClosestPoint(p) - p).sqrMagnitude < 1e-6f) return true;
            }
            return false;
        }

        static float FlatDelta(ChasePath path, float d)
        {
            Vector3 c = path.PointAt(d);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i <= 8; i++)
            {
                Vector3 p = i == 8 ? c : c + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * FlatRadius;
                var g = Ground(p, 4f, 12f);
                if (g == null) return float.MaxValue;
                lo = Mathf.Min(lo, g.Value.y);
                hi = Mathf.Max(hi, g.Value.y);
            }
            return hi - lo;
        }

        static bool WidthClear(ChasePath path, float d)
        {
            Vector3 c = (Ground(path.PointAt(d), 4f, 12f) ?? path.PointAt(d)) + Vector3.up * 0.8f;
            Vector3 side = Quaternion.Euler(0f, path.YawAt(d) + 90f, 0f) * Vector3.forward;
            int walls = 1 << IgnoreRaycastLayer;
            return !Physics.Linecast(c, c + side * FlatRadius, walls, QueryTriggerInteraction.Ignore)
                && !Physics.Linecast(c, c - side * FlatRadius, walls, QueryTriggerInteraction.Ignore);
        }

        /// <summary>숲길 위 d 지점에서 옆으로 lateral만큼(투명벽에 막히면 줄임) 떨어진 지면.</summary>
        static Vector3 EnemySpot(ChasePath path, float d, float lateral)
        {
            d = Mathf.Clamp(d, 0f, path.Length);
            Vector3 c = Ground(path.PointAt(d), 4f, 12f) ?? path.PointAt(d);
            Vector3 side = Quaternion.Euler(0f, path.YawAt(d) + 90f, 0f) * Vector3.forward;
            int walls = 1 << IgnoreRaycastLayer;
            for (float l = lateral; Mathf.Abs(l) > 0.01f; l *= 0.5f)
            {
                Vector3 p = c + side * l;
                if (Physics.Linecast(c + Vector3.up * 0.8f, p + Vector3.up * 0.8f, walls, QueryTriggerInteraction.Ignore)) continue;
                var g = Ground(p, 4f, 12f);
                if (g != null && Mathf.Abs(g.Value.y - c.y) < 0.8f) return g.Value;
            }
            return c;
        }

        /// <summary>
        /// 오뚝이 자리: 조우 중심 뒤 9~13m의 숲길 근처에서 평지, 중심과의 높이 차 0.6m 이하, 몸이 겹치지 않음, 앞쪽 가림 없음, 앞쪽 옆 공간 1.5m를 모두 만족하는 첫 지점.
        /// 없으면 조건을 가장 많이 만족하는 지점을 쓰고 경고를 남긴다.
        /// </summary>
        static Vector3 TumblerSpot(ChasePath path, float d, int number, StringBuilder log)
        {
            Vector3 center = Ground(path.PointAt(d), 4f, 12f) ?? path.PointAt(d);
            Vector3 best = center;
            int bestScore = -1;
            string bestNote = "";
            foreach (float along in new[] { 0f, -0.5f, 0.5f, -1f, 1f, -1.5f, 1.5f, 2f, 2.5f })
                foreach (float lateral in new[] { 0f, 1f, -1f, 2f, -2f })
                {
                    float at = d + TumblerAhead + along;
                    if (at >= path.Length) continue;
                    Vector3 p = EnemySpot(path, at, lateral);
                    float height = Mathf.Abs(p.y - center.y), flat = FlatDelta(path, at);
                    bool level = height <= MaxFlatDelta, even = flat <= MaxFlatDelta;
                    bool clear = Physics.OverlapCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 0.7f, 0.33f, Physics.AllLayers, QueryTriggerInteraction.Ignore).Length == 0;
                    // 앨리스가 맞게 되는 앞쪽 2~5m 숲길 지점까지 브레스 높이로 막히지 않고, 그 자리 양옆이 1.5m 이상 열려 있어야 한다.
                    bool open = true, side = true;
                    for (float back = 2f; back <= 5f; back += 1f)
                    {
                        Vector3 q = Ground(path.PointAt(at - back), 4f, 12f) ?? path.PointAt(at - back);
                        open &= !Physics.Linecast(p + Vector3.up * 0.85f, q + Vector3.up * 0.85f, GroundMask, QueryTriggerInteraction.Ignore);
                        Vector3 s = Quaternion.Euler(0f, path.YawAt(at - back) + 90f, 0f) * Vector3.forward * 1.5f;
                        side &= !Physics.Linecast(q + Vector3.up * 0.85f, q + Vector3.up * 0.85f + s, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                             && !Physics.Linecast(q + Vector3.up * 0.85f, q + Vector3.up * 0.85f - s, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                    }
                    int score = (clear ? 16 : 0) + (open ? 8 : 0) + (level ? 4 : 0) + (even ? 2 : 0) + (side ? 1 : 0);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = p;
                    bestNote = $"ahead {TumblerAhead + along:F1} lateral {lateral:F0} Δcenter {height:F2} flat {flat:F2} clear {clear} open {open} side {side}";
                    if (score == 31) { log.AppendLine($"Tumbler {number}: {p:F2} {bestNote}"); return p; }
                }
            log.AppendLine($"WARNING: tumbler {number}: no spot meets every condition; using {best:F2} {bestNote}");
            return best;
        }

        static void PlaceOnPath(Transform t, ChasePath path, float d)
        {
            d = Mathf.Clamp(d, 0f, path.Length);
            Vector3 p = path.PointAt(d);
            t.SetPositionAndRotation(Ground(p, 4f, 12f) ?? p, Quaternion.Euler(0f, path.YawAt(d), 0f));
        }

        /// <summary>위에서 아래로 지면을 찾는다(투명벽·트리거 제외).</summary>
        static Vector3? Ground(Vector3 p, float above, float depth)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * above, Vector3.down, above + depth, GroundMask, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return null;
            return hits.OrderBy(h => h.distance).First().point;
        }

        // ------------------------------------------------------------------ 기타

        static FallRecoverySettings EnsureFallRecoverySettings(StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<FallRecoverySettings>(FallRecoverySettingsPath);
            if (existing != null) { log.AppendLine($"Kept {FallRecoverySettingsPath} (killHeight {existing.killHeight})"); return existing; }
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(FallRecoverySettingsPath).Replace('\\', '/'));
            var created = ScriptableObject.CreateInstance<FallRecoverySettings>();
            created.killHeight = KillHeight;
            AssetDatabase.CreateAsset(created, FallRecoverySettingsPath);
            AssetDatabase.SaveAssets();
            log.AppendLine($"Created {FallRecoverySettingsPath} (killHeight {KillHeight})");
            return created;
        }

        /// <summary>마력숲 게임 씬을 Build Settings 끝에 한 번 등록한다(기존 순서 유지). 아트 원본은 등록하지 않는다.</summary>
        public static void RegisterInBuildSettings(StringBuilder log)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(e => e.path == GameScenePath)) { log.AppendLine("Build Settings already has " + GameScenePath); return; }
            scenes.Add(new EditorBuildSettingsScene(GameScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.AppendLine("Registered " + GameScenePath + " in Build Settings");
        }

        static Transform FindRoot(Scene scene, string name) => scene.GetRootGameObjects().FirstOrDefault(r => r.name == name)?.transform;
        static Transform FindChild(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;

        /// <summary>숲길 경유점(WP_000~WP_090) 꺾은선. 거리 → 위치·방향.</summary>
        public sealed class ChasePath
        {
            readonly List<Vector3> points;
            readonly List<float> cumulative;
            public int Count => points.Count;
            public float Length => cumulative[^1];

            public ChasePath(List<Vector3> pts)
            {
                if (pts == null || pts.Count < 2) throw new System.InvalidOperationException("ChasePath needs at least 2 points");
                points = pts;
                cumulative = new List<float> { 0f };
                for (int i = 1; i < pts.Count; i++) cumulative.Add(cumulative[^1] + Vector3.Distance(Flat(pts[i - 1]), Flat(pts[i])));
            }

            public static ChasePath FromScene(Transform mapRoot)
            {
                var root = mapRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("ChasePath")) ?? throw new System.InvalidOperationException("Missing ChasePath");
                var wps = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("WP_")).OrderBy(t => t.name, System.StringComparer.Ordinal).Select(t => t.position).ToList();
                return new ChasePath(wps);
            }

            static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

            int Segment(float d)
            {
                d = Mathf.Clamp(d, 0f, Length);
                for (int i = 1; i < cumulative.Count; i++) if (d <= cumulative[i]) return i;
                return cumulative.Count - 1;
            }

            public Vector3 PointAt(float d)
            {
                int i = Segment(d);
                float seg = cumulative[i] - cumulative[i - 1];
                float t = seg <= 1e-4f ? 0f : (Mathf.Clamp(d, 0f, Length) - cumulative[i - 1]) / seg;
                return Vector3.Lerp(points[i - 1], points[i], t);
            }

            public float YawAt(float d)
            {
                int i = Segment(d);
                Vector3 dir = Flat(points[i] - points[i - 1]);
                for (int j = i + 1; dir.sqrMagnitude < 1e-6f && j < points.Count; j++) dir = Flat(points[j] - points[j - 1]);
                return Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            }

            /// <summary>p에 가장 가까운 숲길 지점의 거리.</summary>
            public float NearestDistance(Vector3 p)
            {
                float best = 0f, bestSq = float.MaxValue;
                Vector3 fp = Flat(p);
                for (int i = 1; i < points.Count; i++)
                {
                    Vector3 a = Flat(points[i - 1]), b = Flat(points[i]);
                    Vector3 ab = b - a;
                    float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(fp - a, ab) / ab.sqrMagnitude);
                    float sq = (a + ab * t - fp).sqrMagnitude;
                    if (sq < bestSq) { bestSq = sq; best = cumulative[i - 1] + (cumulative[i] - cumulative[i - 1]) * t; }
                }
                return best;
            }
        }
    }
}
