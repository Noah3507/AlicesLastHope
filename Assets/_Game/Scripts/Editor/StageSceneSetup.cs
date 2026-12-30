using System.IO;
using System.Linq;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 전투 스테이지(마력숲·경기장) 빌더가 함께 쓰는 배치: 플레이어·카메라 리그·GameFlow·HUD·정식 UI·인벤토리·연출 실행기·전투 정책·공용 개발 도구.
    /// Step 11 마력숲 빌더의 코드를 그대로 옮긴 것이며, 스테이지마다 다른 진행 흐름은 각 빌더가 붙인다.
    /// </summary>
    static class StageSceneSetup
    {
        internal const string FlowRootName = "GameFlow";
        internal const int IgnoreRaycastLayer = 2;
        internal static int GroundMask => ~(1 << IgnoreRaycastLayer);

        internal sealed class Stage
        {
            public GameObject FlowRoot;
            public Chapter0Director Director;
            public FallRecovery Recovery;
            public GameHud Hud;
            public DialogueRunner Runner;
            public FadeTuning FadeTuning;
            public PlayerController Player;
            public PlayerInputReader Reader;
            public PlayerCameraController PlayerCamera;
            public PlayerHealth Health;
            public PlayerInteractor Interactor;
            public PlayerInventory Inventory;
            public InventoryController InventoryController;
            public StageNoticeView Notices;
            public StageCompletionView Completion;
            public StageCutsceneRunner Cutscenes;
        }

        internal static Stage Place(Scene scene, Transform arrivalSpawn, FallRecoverySettings fallSettings, string hudCanvasName, string completionCanvasName, StringBuilder log)
        {
            // 플레이어·카메라 리그.
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(arrivalSpawn.position, arrivalSpawn.rotation);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), scene);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            PlayerPrototypeBuilder.SetRef(camController, "target", player.GetComponent<PlayerController>());
            var viewCam = rig.GetComponentInChildren<Camera>(true) ?? throw new System.InvalidOperationException("Camera rig has no Camera");
            GiantRoomSceneBuilder.ConfigureCamera(viewCam, log);
            log.AppendLine($"Player tag '{player.tag}', camera tag '{viewCam.tag}'");
            CheckSingletons(scene, log);

            // GameFlow(거인의 방과 같은 구성): 입력 제한·디렉터·낙하 복구·HUD·대사·목표·상호작용.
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
            directorSo.FindProperty("introPolicy").enumValueIndex = (int)Chapter0IntroPolicy.StageFlow; // 디렉터 도입 연출 없음(스테이지 흐름이 도착을 맡음)
            directorSo.FindProperty("startWithTutorialsDone").boolValue = true;
            directorSo.FindProperty("nextStageScenePath").stringValue = string.Empty;
            directorSo.ApplyModifiedPropertiesWithoutUndo();

            var recovery = flowRoot.AddComponent<FallRecovery>();
            PlayerPrototypeBuilder.SetRef(recovery, "settings", fallSettings);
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
            presenterSo.FindProperty("initialObjectiveId").stringValue = Chapter0ObjectiveIds.None; // 스테이지 흐름이 페이드 인 뒤 목표를 정한다
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            var interactor = player.AddComponent<PlayerInteractor>();
            PlayerPrototypeBuilder.SetRef(interactor, "inputGate", gate);
            PlayerPrototypeBuilder.SetRef(interactor, "viewCamera", viewCam);
            PlayerPrototypeBuilder.SetRef(interactor, "promptView", hud.InteractPromptView);
            PlayerPrototypeBuilder.SetRef(interactor, "context", presenter);
            var interactorSo = new SerializedObject(interactor);
            interactorSo.FindProperty("requireContext").boolValue = true;
            interactorSo.ApplyModifiedPropertiesWithoutUndo();

            // 스테이지 HUD(별도 캔버스, GameHud 프리팹 수정 없음): 알림·안내, 인벤토리, 흰 화면, HP(D8), 완료 화면(D9).
            var hudCanvas = GiantRoomInteractionBuilder.Canvas(hudCanvasName, GiantRoomInteractionBuilder.StageHudSortingOrder);
            var notices = GiantRoomInteractionBuilder.BuildNoticeView(hudCanvas.transform, runner, hud.ScreenFader);
            var white = GiantRoomInteractionBuilder.BuildWhite(hudCanvas.transform);
            var inventory = player.AddComponent<PlayerInventory>();
            var itemUse = player.AddComponent<PlayerItemUse>();
            GiantRoomInteractionBuilder.Set(itemUse, ("inventory", inventory), ("health", health), ("combat", player.GetComponent<PlayerCombat>()), ("gate", gate));
            // 체력·단축 칸·크로노·안내·인벤토리는 정식 UI가 그린다(Step 18-1).
            var official = OfficialUiBuilder.Install(scene, hud, notices, health, inventory, itemUse, runner);
            var completionCanvas = GiantRoomInteractionBuilder.Canvas(completionCanvasName, GiantRoomInteractionBuilder.CompletionSortingOrder);
            var completion = GiantRoomInteractionBuilder.BuildCompletion(completionCanvas.transform, white);
            PlayerPrototypeBuilder.SetRef(presenter, "noticeView", notices);
            log.AppendLine($"Stage HUD: {hudCanvasName} (notice/hint channel, white), AliceUI_Game (official HUD + inventory), {completionCanvasName}");

            var inventoryController = flowRoot.AddComponent<InventoryController>();
            GiantRoomInteractionBuilder.Set(inventoryController, ("inventory", inventory), ("view", official.GetComponent<OfficialInventoryView>()), ("director", director), ("player", playerController),
                ("recovery", recovery), ("dialogueRunner", runner), ("fader", hud.ScreenFader),
                ("itemUse", itemUse), ("presenter", presenter), ("notices", notices));
            var cutscenes = flowRoot.AddComponent<StageCutsceneRunner>();
            GiantRoomInteractionBuilder.Set(cutscenes, ("director", director), ("recovery", recovery), ("lockOn", lockOn), ("dialogueRunner", runner),
                ("fader", hud.ScreenFader), ("fadeTuning", fadeTuning), ("player", playerController), ("playerCamera", camController),
                ("noticeView", notices), ("inventory", inventoryController));

            // 전투 정책: 세션 해금(첫 조우)이 있어야 켜진다(로컬 해금 없음), 락온은 막는다(보류 결정 유지).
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

            return new Stage
            {
                FlowRoot = flowRoot, Director = director, Recovery = recovery, Hud = hud, Runner = runner, FadeTuning = fadeTuning,
                Player = playerController, Reader = reader, PlayerCamera = camController, Health = health, Interactor = interactor,
                Inventory = inventory, InventoryController = inventoryController, Notices = notices, Completion = completion, Cutscenes = cutscenes,
            };
        }

        /// <summary>공용 개발 도구(Editor·Development Build 전용). 스테이지 전용 도구는 돌려받은 오브젝트에 붙인다.</summary>
        internal static GameObject AddDevTools(Stage s)
        {
            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var devFlow = dev.AddComponent<DevChapter0Tools>();
            PlayerPrototypeBuilder.SetRef(devFlow, "director", s.Director);
            PlayerPrototypeBuilder.SetRef(devFlow, "recovery", s.Recovery);
            PlayerPrototypeBuilder.SetRef(devFlow, "reader", s.Reader);
            PlayerPrototypeBuilder.SetRef(devFlow, "dialogueRunner", s.Runner);
            PlayerPrototypeBuilder.SetRef(devFlow, "interactor", s.Interactor);
            PlayerPrototypeBuilder.SetRef(devFlow, "cutsceneSample", AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath));
            PlayerPrototypeBuilder.SetRef(devFlow, "gameplaySample", AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.GameplaySamplePath));
            return dev;
        }

        internal static void CheckSingletons(Scene scene, StringBuilder log)
        {
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(false)).ToList();
            int cams = all.OfType<Camera>().Count(c => c.enabled && c.gameObject.activeInHierarchy && c.CompareTag("MainCamera"));
            int listeners = all.OfType<AudioListener>().Count(l => l.enabled && l.gameObject.activeInHierarchy);
            int systems = all.OfType<UnityEngine.EventSystems.EventSystem>().Count();
            log.AppendLine($"Active MainCamera {cams}, AudioListener {listeners}, EventSystem {systems}");
            if (cams != 1 || listeners != 1 || systems > 1) throw new System.InvalidOperationException($"Duplicate camera/listener/event system (cams {cams}, listeners {listeners}, systems {systems})");
        }

        internal static FallRecoverySettings EnsureFallRecoverySettings(string path, float killHeight, StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<FallRecoverySettings>(path);
            if (existing != null) { log.AppendLine($"Kept {path} (killHeight {existing.killHeight})"); return existing; }
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var created = ScriptableObject.CreateInstance<FallRecoverySettings>();
            created.killHeight = killHeight;
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            log.AppendLine($"Created {path} (killHeight {killHeight})");
            return created;
        }

        /// <summary>게임 씬을 Build Settings 끝에 한 번 등록한다(기존 순서 유지). 아트 원본은 등록하지 않는다.</summary>
        internal static void RegisterInBuildSettings(string scenePath, StringBuilder log)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(e => e.path == scenePath)) { log.AppendLine("Build Settings already has " + scenePath); return; }
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.AppendLine("Registered " + scenePath + " in Build Settings");
        }

        /// <summary>앨리스 캡슐(높이 1.65m, 반지름 0.3m 근사)이 트리거가 아닌 콜라이더와 겹치지 않는지.</summary>
        internal static bool CapsuleClear(Vector3 feet)
        {
            const float r = 0.3f, h = 1.65f;
            return Physics.OverlapCapsule(feet + Vector3.up * (r + 0.05f), feet + Vector3.up * (h - r), r, Physics.AllLayers, QueryTriggerInteraction.Ignore).Length == 0;
        }

        /// <summary>위에서 아래로 지면을 찾는다(투명벽·트리거 제외).</summary>
        internal static Vector3? Ground(Vector3 p, float above, float depth)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * above, Vector3.down, above + depth, GroundMask, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return null;
            return hits.OrderBy(h => h.distance).First().point;
        }

        internal static Transform FindRoot(Scene scene, string name) => scene.GetRootGameObjects().FirstOrDefault(r => r.name == name)?.transform;
        internal static Transform FindChild(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        internal static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;
    }
}
