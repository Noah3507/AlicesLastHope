using System.IO;
using System.Linq;
using System.Text;
using AliceGiantRoom;
using AliceLevel;
using AlicesLastHope.Dev;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 0-2 거인의 방 게임 씬을 아트 원본 씬에서 만든다(7-1, 초원 빌더 패턴). 원본(`Assets/Alice project/GiantRoom_Map`)은 수정하지 않고 복제한 뒤
    /// 참고용 맵 카메라를 끄고, 맵의 진행 스크립트(AliceInteractable·AliceTriggerZone·AliceProgressGate)를 끈 채 위치·형상만 남기고,
    /// 프로젝트의 Player·카메라 리그·GameFlow·GameHud·개발 도구를 배치한다. 맵 모델·재질·조명·라이트맵·프로브·렌더 설정 컴포넌트는 그대로 둔다.
    /// 다시 실행해도 같은 결과다(게임 씬 GUID 유지, 낙하 설정 에셋은 없을 때만 만든다).
    /// 명령줄: unity run . -- -executeMethod AlicesLastHope.Editor.GiantRoomSceneBuilder.BuildFromCommandLine
    /// </summary>
    public static class GiantRoomSceneBuilder
    {
        public const string ArtScenePath = "Assets/Alice project/GiantRoom_Map/chapter 0-2_1_GiantRoom_Map.unity";
        public const string GameScenePath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        /// <summary>거인의 방 낙하 복구 설정(7-1). 없을 때만 만들고 조정한 값을 덮어쓰지 않는다.</summary>
        public const string FallRecoverySettingsPath = "Assets/_Game/Data/GameFlow/GiantRoom_FallRecovery.asset";
        /// <summary>
        /// 맵 하한 이탈 높이 시작값 [임시 Q-085]. 실측(2026-12-19): 걸을 수 있는 최저 실내 바닥 y −14.0, 바닥 껍데기(Shell_Floor) −15.05,
        /// 침수 후 수면 −7.90. 가장 높은 가구에서 떨어져도 바닥(−14)에 먼저 닿으므로 −20이면 정상 낙하를 오판하지 않는다.
        /// </summary>
        public const float KillHeight = -20f;

        const string MapCameraPrefix = "MapCamera";
        const string MapRootName = "GiantRoom";
        const string SpawnMarkerPath = "GiantRoom/LevelMarkers/PlayerSpawn";
        const string DoorPathWallsPath = "GiantRoom/DryState/InvisibleWalls_DoorPath";

        [MenuItem("AlicesLastHope/Levels/Build Chapter 0-2 Giant Room Game Scene")]
        static void BuildMenu()
        {
            if (File.Exists(GameScenePath) && !EditorUtility.DisplayDialog("Chapter 0-2",
                    GameScenePath + " 이(가) 이미 있습니다. 아트 원본에서 다시 만들까요? (게임 씬에서 직접 바꾼 내용은 사라집니다)", "다시 만들기", "취소"))
                return;
            var log = new StringBuilder();
            Build(log);
            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single); // 편집 모드 적용은 꺼져 있어 QualitySettings를 바꾸지 않는다
            Debug.Log("[GiantRoomSceneBuilder]\n" + log);
        }

        public static void BuildFromCommandLine()
        {
            var log = new StringBuilder();
            try
            {
                Build(log);
                AssetDatabase.SaveAssets();
                Debug.Log("[GiantRoomSceneBuilder]\n" + log);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.Log("[GiantRoomSceneBuilder] partial log\n" + log);
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 맵의 GiantRoomRenderSetup은 [ExecuteAlways]라 씬을 에디터에서 열기만 해도 QualitySettings(파이프라인·LOD Bias·비등방성)를 바꾼다.
        /// 빌더가 끝나면 원래 값으로 되돌려 ProjectSettings에 맵 값이 저장되지 않게 한다.
        /// </summary>
        public static void Build(StringBuilder log)
        {
            var prevPipeline = QualitySettings.renderPipeline;
            float prevLodBias = QualitySettings.lodBias;
            var prevAniso = QualitySettings.anisotropicFiltering;
            try { BuildScene(log); }
            finally
            {
                // 씬을 닫아 OnDisable 복원을 먼저 거친 뒤, 확실히 하려고 처음 값으로 다시 맞춘다.
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (QualitySettings.renderPipeline != prevPipeline) QualitySettings.renderPipeline = prevPipeline;
                QualitySettings.lodBias = prevLodBias;
                QualitySettings.anisotropicFiltering = prevAniso;
                log.AppendLine($"Quality restored: pipeline={(prevPipeline != null ? prevPipeline.name : "none")} lodBias={prevLodBias} aniso={prevAniso}");
            }
        }

        static void BuildScene(StringBuilder log)
        {
            if (!File.Exists(ArtScenePath)) throw new FileNotFoundException("Missing art scene", ArtScenePath);
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(GameScenePath).Replace('\\', '/'));
            if (File.Exists(GameScenePath))
            {
                // 다시 만들 때도 게임 씬 GUID(.meta)를 유지한다(Build Settings 등 참조 보존). 내용만 아트 원본으로 덮어쓴다.
                File.Copy(ArtScenePath, GameScenePath, true);
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceSynchronousImport);
            }
            else if (!AssetDatabase.CopyAsset(ArtScenePath, GameScenePath)) throw new System.InvalidOperationException("Copy failed");

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            // 0. 렌더 설정: 플레이 씬 사본만 에디터(편집 모드) 적용을 끈다. 플레이 중에는 그대로 맵 전용 파이프라인을 쓰고 나갈 때 되돌린다.
            //    편집 모드에서 씬을 여는 것만으로 QualitySettings가 바뀌어 프로젝트 설정에 저장되는 것을 막는다(아트 원본은 그대로).
            foreach (var setup in Object.FindObjectsByType<AliceGiantRoom.GiantRoomRenderSetup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (setup.gameObject.scene != scene) continue;
                var so = new SerializedObject(setup);
                so.FindProperty("applyInEditor").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine($"Render setup {HierarchyPath(setup.transform)}: applyInEditor=false (play mode only), pipeline={(setup.pipeline != null ? setup.pipeline.name : "none")}");
            }

            // 1. 참고용 맵 카메라 끄기(MainCamera 태그·AudioListener 중복 방지). 참고 카메라(RefCam_*)는 원래 Camera 컴포넌트가 꺼져 있다.
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.name.StartsWith(MapCameraPrefix)) continue;
                root.SetActive(false);
                log.AppendLine("Disabled " + root.name);
            }
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (cam.gameObject.scene == scene && cam.enabled && cam.gameObject.activeInHierarchy)
                    log.AppendLine("Active map camera left: " + HierarchyPath(cam.transform));

            // 2. 맵 진행 스크립트: 연결 목록을 남기고 끈다(진행 권한은 GameFlow 하나, 위치·형상은 그대로 재사용).
            int disabled = 0;
            foreach (var node in Object.FindObjectsByType<AliceProgressNode>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            {
                if (node.gameObject.scene != scene) continue;
                log.AppendLine($"Map node {node.GetType().Name} {HierarchyPath(node.transform)} @ {node.transform.position:F2} " +
                               $"requires=[{string.Join(", ", (node.requires ?? new AliceProgressNode[0]).Where(r => r != null).Select(r => r.name))}] {Describe(node)}");
                if (node.enabled) { node.enabled = false; disabled++; }
            }
            log.AppendLine("Disabled map progress components: " + disabled);

            // 3. 맵 상태: 플레이 씬 저장값을 게임 시작 상태(침수 전·다리 없음)로 둔다. 런타임은 GiantRoomView가 다시 적용한다.
            var mapState = FindInScene(scene, MapRootName)?.GetComponent<GiantRoomState>();
            if (mapState == null) throw new System.InvalidOperationException("Missing GiantRoomState on " + MapRootName);
            mapState.SetState(false, false);
            EditorUtility.SetDirty(mapState);
            var doorWalls = FindByPath(scene, DoorPathWallsPath);
            if (doorWalls == null) throw new System.InvalidOperationException("Missing " + DoorPathWallsPath);
            doorWalls.gameObject.SetActive(true);
            log.AppendLine($"GiantRoomState saved flooded=False bridgePlaced=False; {DoorPathWallsPath} on ({doorWalls.GetComponentsInChildren<Collider>(true).Length} colliders, layer {doorWalls.GetComponentsInChildren<Collider>(true).Select(c => c.gameObject.layer).DefaultIfEmpty(-1).First()})");

            // 3-1. 원본 아트 국소 보정(7-2): 장롱 아래쪽 손잡이 두 조각이 문 앞에 떠 있는 결함. 파생 메시를 이 씬 인스턴스에만 연결한다.
            GiantRoomArtFixes.ApplyWardrobeKnobFix(scene, log);

            // 4. 플레이어·카메라 리그: 맵 마커 PlayerSpawn(쿠션 앞, 문 쪽을 봄).
            var spawn = FindByPath(scene, SpawnMarkerPath);
            if (spawn == null) throw new System.InvalidOperationException("Missing " + SpawnMarkerPath);
            float yaw = spawn.eulerAngles.y;
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(spawn.position, Quaternion.Euler(0f, yaw, 0f));
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), scene);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            PlayerPrototypeBuilder.SetRef(camController, "target", player.GetComponent<PlayerController>());
            var viewCam = rig.GetComponentInChildren<Camera>(true);
            if (viewCam == null) throw new System.InvalidOperationException("Camera rig has no Camera");
            ConfigureCamera(viewCam, log);
            log.AppendLine($"Player at {spawn.position:F2} yaw {yaw:F1} ({SpawnMarkerPath})");

            // 5. GameFlow(초원과 같은 구성): 입력 제한·디렉터·낙하 복구·HUD·대사·도착 연출·목표·상호작용.
            var gate = player.AddComponent<GameplayInputGate>();
            var reader = player.GetComponent<PlayerInputReader>();
            if (reader != null) PlayerPrototypeBuilder.SetRef(reader, "gate", gate);
            var flow = new GameObject("GameFlow");
            var director = flow.AddComponent<Chapter0Director>();
            PlayerPrototypeBuilder.SetRef(director, "inputGate", gate);
            var directorSo = new SerializedObject(director);
            directorSo.FindProperty("introPolicy").enumValueIndex = (int)Chapter0IntroPolicy.ArrivalOncePerSession;
            directorSo.FindProperty("startWithTutorialsDone").boolValue = true;
            directorSo.FindProperty("nextStageScenePath").stringValue = string.Empty; // 다음 스테이지 연결은 7-2(U-9)
            directorSo.ApplyModifiedPropertiesWithoutUndo();

            var recovery = flow.AddComponent<FallRecovery>();
            PlayerPrototypeBuilder.SetRef(recovery, "settings", EnsureFallRecoverySettings(log));
            PlayerPrototypeBuilder.SetRef(recovery, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(recovery, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(recovery, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(recovery, "spawnPoint", spawn);

            if (AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath) == null) DialogueUiBuilder.BuildAll();
            var hudGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath), scene);
            var hud = hudGo.GetComponent<AlicesLastHope.UI.GameHud>();
            var dialogueGo = new GameObject("Dialogue");
            var voice = dialogueGo.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            var runner = dialogueGo.AddComponent<AlicesLastHope.Dialogue.DialogueRunner>();
            PlayerPrototypeBuilder.SetRef(runner, "tuning", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueTuning>(DialogueUiBuilder.DialogueTuningPath));
            PlayerPrototypeBuilder.SetRef(runner, "view", hud.DialogueView);
            PlayerPrototypeBuilder.SetRef(runner, "voiceSource", voice);
            PlayerPrototypeBuilder.SetRef(runner, "inputGate", gate);
            var recoveryFade = flow.AddComponent<FallRecoveryFade>();
            var fadeTuning = AssetDatabase.LoadAssetAtPath<AlicesLastHope.UI.FadeTuning>(DialogueUiBuilder.FadeTuningPath);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(recoveryFade, "tuning", fadeTuning);

            // 5-1. 도착 연출(U-12 임시): 암전 → 착지음 자리(비어 있음) → 페이드 인 → GR-01~03 컷신 → 조작. Chapter0Opening 재사용.
            var arrivalData = AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(Chapter0OpeningDataBuilder.GiantRoomArrivalPath);
            if (arrivalData == null) { arrivalData = Chapter0OpeningDataBuilder.BuildGiantRoomArrival(); AssetDatabase.SaveAssets(); log.AppendLine("Created " + Chapter0OpeningDataBuilder.GiantRoomArrivalPath); }
            var sfxGo = new GameObject("Sfx");
            sfxGo.transform.SetParent(flow.transform, false);
            var sfx = sfxGo.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.loop = false;
            sfx.spatialBlend = 0f;
            var arrival = flow.AddComponent<Chapter0Opening>();
            PlayerPrototypeBuilder.SetRef(arrival, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(arrival, "sequence", arrivalData);
            PlayerPrototypeBuilder.SetRef(arrival, "fader", hud.ScreenFader);
            PlayerPrototypeBuilder.SetRef(arrival, "fadeTuning", fadeTuning);
            PlayerPrototypeBuilder.SetRef(arrival, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(arrival, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(arrival, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(arrival, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(arrival, "lockOn", player.GetComponent<AlicesLastHope.LockOn.PlayerLockOn>());
            PlayerPrototypeBuilder.SetRef(arrival, "sfxSource", sfx);
            var arrivalSo = new SerializedObject(arrival);
            arrivalSo.FindProperty("fadeInBeforeDialogue").boolValue = true;
            arrivalSo.ApplyModifiedPropertiesWithoutUndo();
            PlayerPrototypeBuilder.SetRef(director, "opening", arrival);
            log.AppendLine("Arrival: Chapter0Opening (fadeInBeforeDialogue, " + Chapter0OpeningDataBuilder.GiantRoomArrivalSequenceId + ", landing clip slot empty) linked to Chapter0Director (ArrivalOncePerSession, tutorials done)");

            if (hud.ObjectiveView == null || hud.TutorialView == null || hud.InteractPromptView == null)
                throw new System.InvalidOperationException("GameHud prefab is missing objective / tutorial / prompt views; rebuild Dialogue UI assets");
            var presenter = flow.AddComponent<Chapter0HudPresenter>();
            PlayerPrototypeBuilder.SetRef(presenter, "director", director);
            PlayerPrototypeBuilder.SetRef(presenter, "hud", hud);
            PlayerPrototypeBuilder.SetRef(presenter, "objectiveView", hud.ObjectiveView);
            PlayerPrototypeBuilder.SetRef(presenter, "tutorialView", hud.TutorialView);
            PlayerPrototypeBuilder.SetRef(presenter, "tuning", HudObjectiveUiBuilder.EnsureTuning());
            PlayerPrototypeBuilder.SetRef(presenter, "dialogueRunner", runner);
            var presenterSo = new SerializedObject(presenter);
            presenterSo.FindProperty("initialObjectiveId").stringValue = Chapter0ObjectiveIds.GiantRoomOpenDoor;
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            var interactor = player.AddComponent<AlicesLastHope.Interaction.PlayerInteractor>();
            PlayerPrototypeBuilder.SetRef(interactor, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(interactor, "viewCamera", viewCam);
            PlayerPrototypeBuilder.SetRef(interactor, "promptView", hud.InteractPromptView);
            PlayerPrototypeBuilder.SetRef(interactor, "context", presenter);
            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("requireContext").boolValue = true;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            var view = flow.AddComponent<GiantRoomView>();
            PlayerPrototypeBuilder.SetRef(view, "state", mapState);
            PlayerPrototypeBuilder.SetRef(view, "doorPathWalls", doorWalls.gameObject);
            log.AppendLine("GameFlow: Chapter0Director, FallRecovery(+Fade), Chapter0Opening(arrival), Chapter0HudPresenter(first objective " + Chapter0ObjectiveIds.GiantRoomOpenDoor + "), PlayerInteractor, GiantRoomView");

            // 5-2. 7-2 상호작용·퍼즐·탈출: 대상·구역·HUD(별도 캔버스)·인벤토리·연출 실행기·GiantRoomFlow.
            var roomFlow = GiantRoomInteractionBuilder.Build(new GiantRoomInteractionBuilder.Context
            {
                scene = scene,
                flowRoot = flow,
                director = director,
                recovery = recovery,
                runner = runner,
                hud = hud,
                presenter = presenter,
                view = view,
                mapState = mapState,
                player = player.GetComponent<PlayerController>(),
                playerCamera = camController,
                fadeTuning = fadeTuning,
                lockOn = player.GetComponent<AlicesLastHope.LockOn.PlayerLockOn>(),
            }, log);

            // 6. 개발 도구(Editor·Development Build 전용).
            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var devFlow = dev.AddComponent<DevChapter0Tools>();
            PlayerPrototypeBuilder.SetRef(devFlow, "director", director);
            PlayerPrototypeBuilder.SetRef(devFlow, "recovery", recovery);
            PlayerPrototypeBuilder.SetRef(devFlow, "reader", reader);
            PlayerPrototypeBuilder.SetRef(devFlow, "dialogueRunner", runner);
            PlayerPrototypeBuilder.SetRef(devFlow, "interactor", interactor);
            PlayerPrototypeBuilder.SetRef(devFlow, "cutsceneSample", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath));
            PlayerPrototypeBuilder.SetRef(devFlow, "gameplaySample", AssetDatabase.LoadAssetAtPath<AlicesLastHope.Dialogue.DialogueSequence>(DialogueUiBuilder.GameplaySamplePath));
            var devRoom = dev.AddComponent<DevGiantRoomTools>();
            PlayerPrototypeBuilder.SetRef(devRoom, "view", view);
            PlayerPrototypeBuilder.SetRef(devRoom, "director", director);
            PlayerPrototypeBuilder.SetRef(devRoom, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(devRoom, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(devRoom, "flow", roomFlow);
            WriteSpots(new SerializedObject(devRoom), "spots", ReviewSpots, log, "Review spot");

            var bench = dev.AddComponent<DevPerfBenchmark>();
            PlayerPrototypeBuilder.SetRef(bench, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(bench, "playerCamera", camController);
            var benchSpots = new (string, Vector3, float)[] { ("spawn", spawn.position, yaw) }.Concat(BenchSpots).ToArray();
            WriteSpots(new SerializedObject(bench), "spots", benchSpots, log, "Bench spot");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, GameScenePath);
            log.AppendLine("Built " + GameScenePath);
            RegisterInBuildSettings(log);
        }

        /// <summary>
        /// 등산 검수 출발 지점(Ctrl+Shift+J/K/L). 모두 바닥에서 시작하며 경로를 건너뛰지 않는다(7-1 실측, Docs/Levels/Chapter0-2_GiantRoom.md).
        /// 지점은 초기 경로 벽(통로) 밖이다. 두 문 조사 뒤의 정상 흐름을 재현하려면 Ctrl+Shift+O로 벽을 잠시 연다.
        /// </summary>
        public static readonly (string name, Vector3 position, float yaw)[] ReviewSpots =
        {
            ("desk_climb_start (floor, laundry piles ahead)", new Vector3(-3.2f, -14f, 17.6f), 152f),
            ("sofa_climb_start (floor, book stacks ahead)", new Vector3(-29.0f, -14f, 25.9f), 241f),
            ("dining_floor (floor below sofa/dining chairs)", new Vector3(-41.5f, -14f, 33.5f), 300f),
        };

        /// <summary>성능 측정 지점(스폰 외, 7-1 실측 위치).</summary>
        public static readonly (string name, Vector3 position, float yaw)[] BenchSpots =
        {
            ("desk_top_overview", new Vector3(2.5f, -6.98f, 6.5f), 225f),
            ("sofa_top", new Vector3(-44.6f, -7.05f, 30.0f), 135f),
            ("mirror_floor", new Vector3(12.1f, -14f, 31.5f), 90f),
        };

        static void WriteSpots(SerializedObject so, string field, (string name, Vector3 position, float yaw)[] spots, StringBuilder log, string label)
        {
            var list = so.FindProperty(field);
            list.arraySize = spots.Length;
            for (int i = 0; i < spots.Length; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = spots[i].name;
                e.FindPropertyRelative("position").vector3Value = spots[i].position;
                e.FindPropertyRelative("yaw").floatValue = spots[i].yaw;
                log.AppendLine($"{label} {spots[i].name} {spots[i].position:F2} yaw {spots[i].yaw:F0}");
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 이 씬의 카메라 인스턴스만 설정한다(프리팹·초원은 그대로): 후처리 켬, Volume Mask에 Default 포함, HDR 켬, AA 없음.
        /// FOV 60·근평면 0.05는 프리팹 값을 쓴다(U-11, 근평면 비교는 7-1 보고).
        /// URP 타입을 직접 참조하지 않도록 직렬화 속성으로 설정한다(Editor 어셈블리 참조를 늘리지 않음).
        /// </summary>
        internal static void ConfigureCamera(Camera cam, StringBuilder log)
        {
            cam.allowHDR = true;
            var dataType = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (dataType == null) throw new System.InvalidOperationException("URP camera data type not found");
            var data = cam.GetComponent(dataType) ?? cam.gameObject.AddComponent(dataType);
            var so = new SerializedObject(data);
            so.FindProperty("m_RenderPostProcessing").boolValue = true;
            var mask = so.FindProperty("m_VolumeLayerMask");
            mask.intValue |= 1; // Default
            so.FindProperty("m_Antialiasing").intValue = 0; // None
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"Camera {cam.name}: post=on volumeMask={mask.intValue} hdr={cam.allowHDR} aa=None fov={cam.fieldOfView} near={cam.nearClipPlane} far={cam.farClipPlane}");
        }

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

        /// <summary>거인의 방 게임 씬을 Build Settings 끝에 등록한다(사용자 허용 범위: 플레이 씬 등록만). 이미 있으면 그대로 둔다. 아트 원본은 등록하지 않는다.</summary>
        public static void RegisterInBuildSettings(StringBuilder log)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(e => e.path == GameScenePath)) { log.AppendLine("Build Settings already has " + GameScenePath); return; }
            scenes.Add(new EditorBuildSettingsScene(GameScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.AppendLine("Registered " + GameScenePath + " in Build Settings");
        }

        static string Describe(AliceProgressNode node)
        {
            UnityEventBase evt = node switch
            {
                AliceInteractable i => i.onInteract,
                AliceTriggerZone z => z.onEnter,
                AliceProgressGate g => g.onComplete,
                _ => null,
            };
            var sb = new StringBuilder();
            if (evt != null)
            {
                int n = evt.GetPersistentEventCount();
                sb.Append($"events={n}");
                for (int i = 0; i < n; i++)
                    sb.Append($" [{(evt.GetPersistentTarget(i) != null ? evt.GetPersistentTarget(i).name : "null")}.{evt.GetPersistentMethodName(i)}]");
            }
            static string Names(GameObject[] a) => a == null ? "" : string.Join(", ", a.Where(g => g != null).Select(g => g.name));
            switch (node)
            {
                case AliceInteractable i: sb.Append($" radius={i.radius} oneShot={i.oneShot} hide=[{Names(i.hideOnInteract)}] show=[{Names(i.showOnInteract)}]"); break;
                case AliceTriggerZone z:
                    var box = z.GetComponent<BoxCollider>();
                    sb.Append($" oneShot={z.oneShot} box center={box.center:F2} size={box.size:F2} rotY={z.transform.eulerAngles.y:F0} scale={z.transform.lossyScale:F2}");
                    break;
                case AliceProgressGate g: sb.Append($" hide=[{Names(g.hideOnComplete)}] show=[{Names(g.showOnComplete)}]"); break;
            }
            return sb.ToString();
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

        internal static Transform FindByPath(UnityEngine.SceneManagement.Scene scene, string path)
        {
            var parts = path.Split('/');
            var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == parts[0]);
            if (root == null) return null;
            var t = root.transform;
            for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
            return t;
        }

        static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;
    }
}
