using System.IO;
using System.Linq;
using AlicesLastHope.Dev;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 0-1 초원 게임 씬을 아트 원본 씬에서 만든다. 원본(`Assets/Alice project/1. Scene`)은 수정하지 않고 복제한 뒤,
    /// 임시 Starter Assets 플레이어·카메라(`TEMP_ThirdPersonPlayer`, 루트 `Main Camera`)를 지우고 프로젝트의 Player·PlayerCameraRig를 배치한다.
    /// 맵 모델·재질·나무·지형과 경계 배치는 그대로 두고, 투명벽 레이어만 Ignore Raycast로 바꾼다. 새 아트 패키지가 오면 같은 절차로 다시 만든다(덮어쓰기 확인).
    /// </summary>
    public static class Chapter01SceneBuilder
    {
        public const string ArtScenePath = "Assets/Alice project/1. Scene/chapter 0-1_PlaneRabbit.unity";
        public const string GameScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string TempPlayerRoot = "TEMP_ThirdPersonPlayer";
        const string WakeMarkerName = "trig_spawn_alice_wake";
        const string RabbitHoleSpotName = "RabbitHole_Spot";
        /// <summary>흰토끼 아트 패키지(Step 13-1, DD-124). 모델 프리팹은 마력숲 NPC도 같이 쓴다.</summary>
        public const string WhiteRabbitPrefabPath = "Assets/Alice project/2. Characters/RBT_WhiteRabbit/RBT_WhiteRabbit.prefab";
        public const string RabbitChasePathPrefabPath = "Assets/Alice project/2. Characters/RBT_WhiteRabbit/ChasePath/RBT_ChasePath.prefab";
        public const string RabbitChaseName = "RBT_ChasePath";
        /// <summary>숲 어둠 효과 볼륨(아트 원본, 6단계 숲 진입 판정 기준). 수정하지 않는다.</summary>
        public const string ForestVolumeName = "Forest_DarkVolume";
        /// <summary>토끼굴 상호작용 대상 오브젝트(GameFlow 아래 새로 만든다. 아트 오브젝트는 수정하지 않음).</summary>
        public const string RabbitHoleInteractionName = "RabbitHoleInteraction";
        /// <summary>토끼굴 안내 문구 [임시 Q-077].</summary>
        public const string RabbitHolePromptText = "토끼굴 들어가기";
        /// <summary>토끼굴 접근 반지름 m(DD-065·T-08).</summary>
        public const float RabbitHoleApproachRadius = 3.0f;
        /// <summary>
        /// 토끼굴 접근 원기둥 높이(합계 3.0 m, T-08) [임시]. 중심 y = RabbitHole_Spot y. 2026-12-19 Unity 실측(반지름 1.8~3.2 m, 15° 간격):
        /// 설 수 있는 방향의 지면은 중심 기준 +0.19~+0.84 m라 [-0.3, +1.0] 안이므로 기본 배분(아래 0.5, 위 2.5)을 유지한다.
        /// 남~남서(165~225°)는 고목 위(+3.6~+4.9 m)라 설 수 없다(Docs/Levels/Chapter0-1_Meadow.md).
        /// </summary>
        public const float RabbitHoleHeightBelow = 0.5f;
        public const float RabbitHoleHeightAbove = 2.5f;
        /// <summary>이동 튜토리얼 종료 마커(아트 담당자 배치, 4단계 DD-036).</summary>
        public const string TutorialEndMarkerName = "trig_UI_off_halfway";
        /// <summary>
        /// 종료선 진행 방향(yaw, 도). 마커 위치에서 잰 좌우 투명벽(+z 쪽 L_36 약 6.78 m, -z 쪽 R_38 약 5.22 m)을 잇는 선에 수직이고
        /// 시작점(+x)에서 토끼굴(-x) 쪽을 향한다 [임시, Unity 측정값 기준].
        /// </summary>
        public const float TutorialEndLineYaw = 266f;
        /// <summary>초원 낙하 복구 설정(임시값, Q-012, Q-054~Q-059). 없을 때만 만들고 이미 있으면 조정한 값을 덮어쓰지 않는다.</summary>
        public const string FallRecoverySettingsPath = "Assets/_Game/Data/GameFlow/FallRecoverySettings_Meadow.asset";

        /// <summary>
        /// 이동 제한용 투명벽 그룹(도로 경계, 토끼굴 둘레). 게임 씬에서만 Ignore Raycast 레이어로 옮겨
        /// 카메라 충돌(Deoccluder, Default만 검사)과 락온 가시선(DefaultRaycastLayers)에서 빼고, CharacterController 충돌은 유지한다(Q-031, DD-027).
        /// </summary>
        public static readonly string[] InvisibleWallGroups = { "Road_InvisibleWalls", "RabbitHole_Wall" };
        public const int InvisibleWallLayer = 2; // 내장 Ignore Raycast. 프로젝트 설정(TagManager, 충돌 행렬)은 바꾸지 않는다.

        [MenuItem("AlicesLastHope/Levels/Build Chapter 0-1 Meadow Game Scene")]
        static void BuildMenu()
        {
            if (File.Exists(GameScenePath) && !EditorUtility.DisplayDialog("Chapter 0-1",
                    GameScenePath + " 이(가) 이미 있습니다. 아트 원본에서 다시 만들까요? (게임 씬에서 직접 바꾼 내용은 사라집니다)", "다시 만들기", "취소"))
                return;
            var log = new System.Text.StringBuilder();
            Build(true, log);
            Debug.Log("[Chapter01SceneBuilder]\n" + log);
        }

        /// <summary>명령줄(배치 모드)에서 게임 씬을 아트 원본으로 다시 만든다: unity run . -- -executeMethod AlicesLastHope.Editor.Chapter01SceneBuilder.BuildFromCommandLine</summary>
        public static void BuildFromCommandLine()
        {
            var log = new System.Text.StringBuilder();
            Build(true, log);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chapter01SceneBuilder]\n" + log);
        }

        /// <summary>게임 씬을 만든다. overwrite가 false이고 이미 있으면 그대로 둔다.</summary>
        public static void Build(bool overwrite, System.Text.StringBuilder log)
        {
            if (File.Exists(GameScenePath) && !overwrite) { log.AppendLine("Kept " + GameScenePath); return; }
            if (!File.Exists(ArtScenePath)) { log.AppendLine("Missing art scene " + ArtScenePath); return; }

            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(GameScenePath).Replace('\\', '/'));
            if (File.Exists(GameScenePath))
            {
                // 다시 만들 때도 게임 씬 GUID(.meta)를 유지한다(Build Settings 등 참조 보존). 내용만 아트 원본으로 덮어쓴다.
                File.Copy(ArtScenePath, GameScenePath, true);
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceSynchronousImport);
            }
            else if (!AssetDatabase.CopyAsset(ArtScenePath, GameScenePath)) { log.AppendLine("Copy failed"); return; }

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            // 1. 임시 Starter Assets 플레이어·카메라 스택 삭제(비활성화가 아니라 삭제)
            foreach (var root in scene.GetRootGameObjects())
            {
                bool tempPlayer = root.name == TempPlayerRoot;
                bool rootMainCamera = root.GetComponent<Camera>() != null && root.CompareTag("MainCamera");
                if (!tempPlayer && !rootMainCamera) continue;
                log.AppendLine("Removed " + root.name);
                Object.DestroyImmediate(root);
            }

            // 2. 투명벽만 Ignore Raycast로: 렌더러가 없는 비트리거 BoxCollider만 옮긴다(지형·나무·토끼굴 흙·샤프트는 그대로).
            int moved = 0, skipped = 0;
            foreach (var groupName in InvisibleWallGroups)
            {
                var group = FindInScene(scene, groupName);
                if (group == null) { log.AppendLine("Missing wall group " + groupName); continue; }
                foreach (var box in group.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.isTrigger || box.GetComponent<Renderer>() != null) { skipped++; continue; }
                    box.gameObject.layer = InvisibleWallLayer;
                    moved++;
                }
            }
            log.AppendLine($"Invisible walls -> Ignore Raycast: {moved} (skipped {skipped})");

            // 3. 시작 위치: 아트 담당자의 기상 마커를 지면으로 내린 점, 토끼굴 쪽을 본다 [임시, 사용자 검수 대상]
            var wake = FindInScene(scene, WakeMarkerName);
            var hole = FindInScene(scene, RabbitHoleSpotName);
            Vector3 spawnPos = wake != null ? wake.position : Vector3.zero;
            Physics.SyncTransforms();
            if (Physics.Raycast(spawnPos + Vector3.up * 2f, Vector3.down, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point;
            float yaw = 0f;
            if (hole != null)
            {
                Vector3 d = hole.position - spawnPos; d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            }
            var spawn = new GameObject("PlayerSpawn_Temp").transform;
            spawn.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, yaw, 0f));
            log.AppendLine($"Spawn {spawnPos:F2} yaw {yaw:F1} (from {WakeMarkerName})");

            // 4. 프로젝트 플레이어와 카메라 리그
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), scene);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            PlayerPrototypeBuilder.SetRef(camController, "target", player.GetComponent<PlayerController>());

            // 5. 게임 진행 기반(1단계): 입력 제한은 이 씬의 플레이어 인스턴스에만 붙인다(공용 Player.prefab은 그대로).
            //    진행 관리자와 낙하 복구는 GameFlow 오브젝트에 둔다. 개발용 DevFallRespawn은 이 씬에서 쓰지 않는다(Q-014, Dev 씬에는 유지).
            var gate = player.AddComponent<GameplayInputGate>();
            var reader = player.GetComponent<PlayerInputReader>();
            if (reader != null) PlayerPrototypeBuilder.SetRef(reader, "gate", gate);
            var flow = new GameObject("GameFlow");
            var director = flow.AddComponent<Chapter0Director>();
            PlayerPrototypeBuilder.SetRef(director, "inputGate", gate);
            var recovery = flow.AddComponent<FallRecovery>();
            PlayerPrototypeBuilder.SetRef(recovery, "settings", EnsureFallRecoverySettings(log));
            PlayerPrototypeBuilder.SetRef(recovery, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(recovery, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(recovery, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(recovery, "spawnPoint", spawn);
            var recoverySo = new SerializedObject(recovery);
            var hazards = recoverySo.FindProperty("hazardCenters");
            hazards.arraySize = hole != null ? 1 : 0;
            if (hole != null) hazards.GetArrayElementAtIndex(0).objectReferenceValue = hole;
            recoverySo.ApplyModifiedPropertiesWithoutUndo();
            if (hole == null) log.AppendLine("Missing " + RabbitHoleSpotName + ": fall recovery has no hazard zone");
            log.AppendLine("GameFlow: Chapter0Director, FallRecovery, GameplayInputGate on Player");

            // 5-2. 공통 대사·HUD(2단계): GameHud 프리팹 인스턴스, 대사 실행기와 음성 AudioSource, 낙하 복구 페이드 어댑터.
            //      HUD 에셋은 DialogueUiBuilder가 만든다(없으면 여기서 만든다).
            if (AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath) == null) DialogueUiBuilder.BuildAll();
            var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath), scene);
            var hud = hudGo.GetComponent<AlicesLastHope.UI.GameHud>();
            var dialogueGo = new GameObject("Dialogue");
            var voice = dialogueGo.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f; // 대사 음성은 2D
            var runner = dialogueGo.AddComponent<AlicesLastHope.Dialogue.DialogueRunner>();
            PlayerPrototypeBuilder.SetRef(runner, "tuning", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueTuning>(DialogueUiBuilder.DialogueTuningPath));
            PlayerPrototypeBuilder.SetRef(runner, "view", hud.DialogueView);
            PlayerPrototypeBuilder.SetRef(runner, "voiceSource", voice);
            PlayerPrototypeBuilder.SetRef(runner, "inputGate", gate);
            var recoveryFade = flow.AddComponent<FallRecoveryFade>();
            PlayerPrototypeBuilder.SetRef(recoveryFade, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "tuning", AssetDatabase.LoadAssetAtPath<AlicesLastHope.UI.FadeTuning>(DialogueUiBuilder.FadeTuningPath));
            log.AppendLine("HUD: GameHud (DialogueView, ScreenFader), Dialogue (DialogueRunner, AudioSource), FallRecoveryFade on GameFlow");

            // 5-3. 오프닝(3단계): GameFlow에 Chapter0Opening을 두고 디렉터에 연결한다. 실제 오프닝 데이터가 없으면 데이터 빌더로 만든다.
            var openingData = AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(Chapter0OpeningDataBuilder.OpeningPath);
            if (openingData == null) { openingData = Chapter0OpeningDataBuilder.Build(); AssetDatabase.SaveAssets(); log.AppendLine("Created " + Chapter0OpeningDataBuilder.OpeningPath); }
            var opening = flow.AddComponent<Chapter0Opening>();
            PlayerPrototypeBuilder.SetRef(opening, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(opening, "sequence", openingData);
            PlayerPrototypeBuilder.SetRef(opening, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(opening, "fadeTuning", AssetDatabase.LoadAssetAtPath<AlicesLastHope.UI.FadeTuning>(DialogueUiBuilder.FadeTuningPath));
            PlayerPrototypeBuilder.SetRef(opening, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(opening, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(opening, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(opening, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(opening, "lockOn", player.GetComponent<AlicesLastHope.LockOn.PlayerLockOn>());
            PlayerPrototypeBuilder.SetRef(director, "opening", opening);
            log.AppendLine("Opening: Chapter0Opening on GameFlow (" + Chapter0OpeningDataBuilder.SequenceId + "), linked to Chapter0Director");

            // 5-4. 목표 안내·이동 튜토리얼(4단계): 표시 조정기는 GameFlow에, 종료선은 아트 마커 위치에 새 오브젝트로 둔다(마커는 수정하지 않음).
            if (hud.ObjectiveView == null || hud.TutorialView == null) throw new System.InvalidOperationException("GameHud prefab has no ObjectiveView / MovementTutorialView; rebuild Dialogue UI assets");
            var presenter = flow.AddComponent<Chapter0HudPresenter>();
            PlayerPrototypeBuilder.SetRef(presenter, "director", director);
            PlayerPrototypeBuilder.SetRef(presenter, "hud", hud);
            PlayerPrototypeBuilder.SetRef(presenter, "objectiveView", hud.ObjectiveView);
            PlayerPrototypeBuilder.SetRef(presenter, "tutorialView", hud.TutorialView);
            PlayerPrototypeBuilder.SetRef(presenter, "tuning", HudObjectiveUiBuilder.EnsureTuning());
            PlayerPrototypeBuilder.SetRef(presenter, "dialogueRunner", runner); // 게임플레이 대사 중 설명 튜토리얼만 숨김(DD-066)
            var endMarker = FindInScene(scene, TutorialEndMarkerName);
            if (endMarker == null) throw new System.InvalidOperationException("Missing " + TutorialEndMarkerName + " in " + ArtScenePath);
            var endLineGo = new GameObject("MoveTutorialEndLine");
            endLineGo.transform.SetParent(flow.transform, false);
            endLineGo.transform.SetPositionAndRotation(endMarker.position, Quaternion.Euler(0f, TutorialEndLineYaw, 0f));
            var endLine = endLineGo.AddComponent<Chapter0TutorialEndLine>();
            PlayerPrototypeBuilder.SetRef(endLine, "director", director);
            PlayerPrototypeBuilder.SetRef(endLine, "player", player.GetComponent<PlayerController>());
            log.AppendLine($"HUD objective/tutorial: Chapter0HudPresenter on GameFlow, MoveTutorialEndLine at {endMarker.position:F2} yaw {TutorialEndLineYaw:F0} (from {TutorialEndMarkerName})");

            // 5-4-1. 정식 UI(Step 18-1): 목표·조작 안내·상호작용 안내를 그린다. 초원에는 인벤토리·알림이 없다.
            OfficialUiBuilder.Install(scene, hud, null, player.GetComponent<AlicesLastHope.Combat.PlayerHealth>(), null, null, runner);
            log.AppendLine("Official UI: AliceUI_Game linked to objective / tutorial / prompt views");

            // 5-5. 공통 F키 상호작용(5단계): 이 씬의 플레이어 인스턴스에 PlayerInteractor를 붙인다(공용 Player.prefab은 그대로).
            //      안내는 GameHud의 InteractPromptView, 챕터 상태 연결은 Chapter0HudPresenter(IInteractionContext, 필수). 이번 단계에서는 실제 상호작용 대상을 배치하지 않는다.
            if (hud.InteractPromptView == null) throw new System.InvalidOperationException("GameHud prefab has no InteractPromptView; rebuild Dialogue UI assets");
            var viewCam = rig.GetComponentInChildren<Camera>(true);
            if (viewCam == null) throw new System.InvalidOperationException("Camera rig has no Camera");
            var interactor = player.AddComponent<AlicesLastHope.Interaction.PlayerInteractor>();
            PlayerPrototypeBuilder.SetRef(interactor, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(interactor, "viewCamera", viewCam);
            PlayerPrototypeBuilder.SetRef(interactor, "promptView", hud.InteractPromptView);
            PlayerPrototypeBuilder.SetRef(interactor, "context", presenter);
            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("requireContext").boolValue = true;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"Interaction: PlayerInteractor on Player (camera {viewCam.name}, context Chapter0HudPresenter, prompt InteractPromptView)");

            // 5-6. 숲 진입 대사·토끼굴 진입(6단계). 아트 오브젝트(볼륨·마커·투명벽·지형)는 수정하지 않고 GameFlow 아래 새 오브젝트만 만든다.
            //      토끼굴 대상은 씬 기본값 꺼짐(처리기 없는 대상은 수락하므로): 연출 컴포넌트가 처리기를 등록한 뒤 켠다. 일회성은 연출이 제어한다(singleUse 끔).
            var forestVolume = FindInScene(scene, ForestVolumeName);
            if (forestVolume == null) throw new System.InvalidOperationException("Missing " + ForestVolumeName + " in " + ArtScenePath);
            if (hole == null) throw new System.InvalidOperationException("Missing " + RabbitHoleSpotName + " in " + ArtScenePath);
            var forestData = AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(Chapter0OpeningDataBuilder.ForestPath);
            var rabbitData = AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(Chapter0OpeningDataBuilder.RabbitHolePath);
            if (forestData == null || rabbitData == null)
            {
                forestData = Chapter0OpeningDataBuilder.BuildForest();
                rabbitData = Chapter0OpeningDataBuilder.BuildRabbitHole();
                AssetDatabase.SaveAssets();
                log.AppendLine("Created forest / rabbit hole dialogue data");
            }
            var holeGo = new GameObject(RabbitHoleInteractionName);
            holeGo.transform.SetParent(flow.transform, false);
            holeGo.transform.SetPositionAndRotation(hole.position, Quaternion.identity);
            var holeTarget = holeGo.AddComponent<AlicesLastHope.Interaction.Interactable>();
            var holeSo = new SerializedObject(holeTarget);
            holeSo.FindProperty("promptText").stringValue = RabbitHolePromptText;
            holeSo.FindProperty("approachRadius").floatValue = RabbitHoleApproachRadius;
            holeSo.FindProperty("heightBelow").floatValue = RabbitHoleHeightBelow;
            holeSo.FindProperty("heightAbove").floatValue = RabbitHoleHeightAbove;
            holeSo.FindProperty("requireCameraAim").boolValue = false;
            holeSo.FindProperty("requireLineOfSight").boolValue = false;
            holeSo.FindProperty("singleUse").boolValue = false;
            holeSo.FindProperty("interactable").boolValue = false;
            holeSo.ApplyModifiedPropertiesWithoutUndo();
            var rabbitEntry = flow.AddComponent<Chapter0RabbitHoleEntry>();
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "interactable", holeTarget);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "sequence", rabbitData);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "fadeTuning", AssetDatabase.LoadAssetAtPath<AlicesLastHope.UI.FadeTuning>(DialogueUiBuilder.FadeTuningPath));
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "lockOn", player.GetComponent<AlicesLastHope.LockOn.PlayerLockOn>());
            PlayerPrototypeBuilder.SetRef(rabbitEntry, "director", director);
            PlayerPrototypeBuilder.SetRef(director, "rabbitHoleEntry", rabbitEntry);
            // 7단계: 토끼굴 전환 대상(거인의 방 게임 씬). 씬이 Build Settings에 없으면 전환 요청은 거절된다.
            var directorSo = new SerializedObject(director);
            directorSo.FindProperty("nextStageScenePath").stringValue = GiantRoomSceneBuilder.GameScenePath;
            directorSo.ApplyModifiedPropertiesWithoutUndo();
            var forestTrigger = flow.AddComponent<Chapter0ForestEntryTrigger>();
            PlayerPrototypeBuilder.SetRef(forestTrigger, "director", director);
            PlayerPrototypeBuilder.SetRef(forestTrigger, "player", player.transform);
            PlayerPrototypeBuilder.SetRef(forestTrigger, "forestVolume", forestVolume.gameObject);
            PlayerPrototypeBuilder.SetRef(forestTrigger, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(forestTrigger, "sequence", forestData);
            PlayerPrototypeBuilder.SetRef(forestTrigger, "rabbitHole", rabbitEntry);
            log.AppendLine($"Forest / rabbit hole: Chapter0ForestEntryTrigger ({ForestVolumeName}, {forestVolume.GetComponents<Collider>().Length} colliders), " +
                           $"{RabbitHoleInteractionName} at {hole.position:F2} (r {RabbitHoleApproachRadius}, below {RabbitHoleHeightBelow}, above {RabbitHoleHeightAbove}), Chapter0RabbitHoleEntry linked to Chapter0Director");

            // 5-7. 흰토끼 추격(Step 13-1, DD-124): 아트 패키지 경로 프리팹(26홉, 토끼 포함)을 그대로 놓고 자동 출발만 끈다.
            //      출발은 GameFlow의 Chapter0RabbitChaseStarter가 게임플레이 시작 뒤 한 번. 진행 상태·토끼굴 상호작용은 건드리지 않는다.
            BuildRabbitChase(scene, flow, director, player.transform, spawnPos, hole, log);

            // 6. 개발용 도구(커서 잠금, 챕터 0 검수 키·진단 표시). 진단 도구는 Editor·Development Build에서만 동작한다.
            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var devFlow = dev.AddComponent<DevChapter0Tools>();
            PlayerPrototypeBuilder.SetRef(devFlow, "director", director);
            PlayerPrototypeBuilder.SetRef(devFlow, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(devFlow, "reader", reader);
            PlayerPrototypeBuilder.SetRef(devFlow, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(devFlow, "interactor", interactor);
            PlayerPrototypeBuilder.SetRef(devFlow, "forestTrigger", forestTrigger);
            PlayerPrototypeBuilder.SetRef(devFlow, "cutsceneSample", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath));
            PlayerPrototypeBuilder.SetRef(devFlow, "gameplaySample", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(DialogueUiBuilder.GameplaySamplePath));

            // 7. 성능 측정 지점(실행 인자 -alh-perfbench일 때만 동작). 시작 지점, 흙길 중간, 숲, 토끼굴 앞.
            var bench = dev.AddComponent<DevPerfBenchmark>();
            PlayerPrototypeBuilder.SetRef(bench, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(bench, "playerCamera", camController);
            var benchSo = new SerializedObject(bench);
            var list = benchSo.FindProperty("spots");
            var benchSpots = new (string name, float x, float z, float yaw)[]
            {
                ("start", spawnPos.x, spawnPos.z, yaw),
                ("dirt road", 5f, -1.5f, -90f),
                ("forest", -20f, 1.0f, -90f),
                ("rabbit hole", -32.5f, -4.6f, -150f),
            };
            list.arraySize = benchSpots.Length;
            for (int i = 0; i < benchSpots.Length; i++)
            {
                var (n, x, z, y) = benchSpots[i];
                Vector3 p = new Vector3(x, 0f, z);
                if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out var g, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) p.y = g.point.y;
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = n;
                e.FindPropertyRelative("position").vector3Value = p;
                e.FindPropertyRelative("yaw").floatValue = y;
                log.AppendLine($"Bench spot {n} {p:F2}");
            }
            benchSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, GameScenePath);
            log.AppendLine("Built " + GameScenePath);
            RegisterInBuildSettings(log);
        }

        static FallRecoverySettings EnsureFallRecoverySettings(System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<FallRecoverySettings>(FallRecoverySettingsPath);
            if (existing != null) return existing;
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(FallRecoverySettingsPath).Replace('\\', '/'));
            var created = ScriptableObject.CreateInstance<FallRecoverySettings>();
            AssetDatabase.CreateAsset(created, FallRecoverySettingsPath);
            AssetDatabase.SaveAssets();
            log.AppendLine("Created " + FallRecoverySettingsPath);
            return created;
        }

        /// <summary>
        /// 초원 게임 씬을 Build Settings의 타이틀(DD-176) 바로 뒤에 등록한다(DD-042, 사용자 승인 D-2). 이미 있으면 그대로 두고, 기존 항목은 지우지 않는다.
        /// 아트 원본 씬은 등록하지 않는다. 런타임은 경로로 불러온다(StageSceneLoader).
        /// </summary>
        [MenuItem("AlicesLastHope/Levels/Register Chapter 0-1 Meadow In Build Settings")]
        public static void RegisterInBuildSettingsMenu() => RegisterInBuildSettings(new System.Text.StringBuilder());

        public static void RegisterInBuildSettings(System.Text.StringBuilder log)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(e => e.path == GameScenePath)) { log.AppendLine("Build Settings already has " + GameScenePath); return; }
            int at = scenes.FindIndex(e => e.path == AlicesLastHope.UI.OfficialPauseMenu.TitleScenePath) + 1;
            scenes.Insert(at, new EditorBuildSettingsScene(GameScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.AppendLine("Registered " + GameScenePath + " at Build Settings index " + at);
        }

        static void BuildRabbitChase(UnityEngine.SceneManagement.Scene scene, GameObject flow, Chapter0Director director, Transform player, Vector3 spawnPos, Transform hole, System.Text.StringBuilder log)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RabbitChasePathPrefabPath);
            if (prefab == null) { log.AppendLine("Missing " + RabbitChasePathPrefabPath + ": no white rabbit"); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = RabbitChaseName;
            var chase = go.GetComponent<RabbitChasePath>();
            if (chase == null || chase.rabbit == null) throw new System.InvalidOperationException(RabbitChasePathPrefabPath + " has no RabbitChasePath/rabbit");
            var so = new SerializedObject(chase);
            so.FindProperty("playOnStart").boolValue = false; // 오프닝 암전 중 출발 방지(인스턴스에서만)
            so.FindProperty("player").objectReferenceValue = player;
            so.ApplyModifiedPropertiesWithoutUndo();
            // 시작 전 자세: 경로 첫 지점에 둔다(경로 Start도 같은 곳에 둔다).
            chase.rabbit.position = chase.legs[0].start;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c); // 시각 대상(현재 0개)
            var starter = flow.AddComponent<Chapter0RabbitChaseStarter>();
            PlayerPrototypeBuilder.SetRef(starter, "director", director);
            PlayerPrototypeBuilder.SetRef(starter, "chase", chase);

            // 실측 기록: 착지점과 지면(레이캐스트) 높이 차, 시작 지점 거리.
            Physics.SyncTransforms();
            var leg = chase.legs[0];
            int n = 0; float worst = 0f; string worstAt = "";
            for (int i = 0; i < leg.hops.Count; i++)
            {
                var to = leg.hops[i].to;
                if (!Physics.Raycast(to + Vector3.up * 3f, Vector3.down, out var g, 12f, Physics.DefaultRaycastLayers & ~(1 << 2), QueryTriggerInteraction.Ignore)) { log.AppendLine($"  hop {i + 1} {to:F2}: no ground"); continue; }
                float dy = to.y - g.point.y;
                n++;
                if (i == leg.hops.Count - 1) { log.AppendLine($"  last hop (into the hole) {to:F2}: {dy:F2} m vs ground {g.collider.name}"); continue; }
                if (Mathf.Abs(dy) > Mathf.Abs(worst)) { worst = dy; worstAt = $"hop {i + 1} {to:F2} ground {g.collider.name}"; }
            }
            var bounds = new Bounds(chase.rabbit.position, Vector3.zero);
            foreach (var r in chase.rabbit.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(r.bounds);
            log.AppendLine($"  rabbit model bounds {bounds.size:F2} m (height {bounds.size.y:F2}), root scale {chase.rabbit.localScale:F2}");
            float startDist = Vector3.Distance(new Vector3(spawnPos.x, 0, spawnPos.z), new Vector3(leg.start.x, 0, leg.start.z));
            string endHole = hole != null ? $", end→hole {Vector3.Distance(leg.hops[leg.hops.Count - 1].to, hole.position):F2} m" : "";
            log.AppendLine($"White rabbit: {RabbitChaseName} ({leg.hops.Count} hops, start {leg.start:F2}, {startDist:F1} m from spawn{endHole}), playOnStart off, Chapter0RabbitChaseStarter on GameFlow; " +
                           $"landing vs ground: {n} hit, worst before the hole {worst:F2} m ({worstAt})");
        }

        static Transform FindInScene(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root.transform;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            }
            return null;
        }
    }
}
