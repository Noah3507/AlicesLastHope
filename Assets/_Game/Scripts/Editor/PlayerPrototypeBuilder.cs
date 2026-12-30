using System.Collections.Generic;
using System.IO;
using AlicesLastHope.Dev;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using Unity.Cinemachine;
using AlicesLastHope.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 플레이어 프로토타입 에셋(튜닝 데이터, Animator Controller, 프리팹, 이동 테스트 씬)을 재생성 가능하게 만든다.
    /// 기본 메뉴는 없는 에셋만 만든다. 덮어쓰기 메뉴는 확인 창을 거친다. 사람이 수정한 에셋을 임의로 덮어쓰지 않는다.
    /// </summary>
    public static class PlayerPrototypeBuilder
    {
        /// <summary>시각 모델(Step 8 정식 앨리스, Generic). 이전 임시 모델 Quaternius UAL1_Standard는 에셋만 남아 있고 쓰지 않는다.</summary>
        public const string ModelPath = AliceCharacterImport.ModelPath;
        public const string MovementTuningPath = "Assets/_Game/Data/Player/PlayerMovementTuning.asset";
        public const string CameraTuningPath = "Assets/_Game/Data/Player/PlayerCameraTuning.asset";
        public const string CombatTuningPath = "Assets/_Game/Data/Player/PlayerCombatTuning.asset";
        public const string BalancedPresetPath = "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Balanced.asset";
        public const string SmoothPresetPath = "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Smooth.asset";
        public const string CandidatePresetPath = "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset";
        /// <summary>
        /// Player.prefab이 기본으로 참조하는 이동 튜닝. 2026-12-10 사용자 직접 플레이 후 D를 개발 기준값으로 채택(DESIGN_DECISIONS DD-018).
        /// 기획 승인 원본(A)은 MovementTuningPath에 그대로 보존한다.
        /// </summary>
        public const string DefaultMovementTuningPath = CandidatePresetPath;
        public const string ControllerPath = "Assets/_Game/Animation/Player/PlayerLocomotion.controller";
        public const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player/Player.prefab";
        public const string CameraRigPrefabPath = "Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab";
        public const string ScenePath = "Assets/_Game/Scenes/Dev/PlayerMovementTest.unity";
        const string SceneMaterialFolder = "Assets/_Game/Scenes/Dev/PlayerMovementTest_Materials";

        /// <summary>
        /// 시각 모델 목표 키 m. 최종 앨리스 165cm(DD-028, 아트 담당자 답변)에 맞춘다. 기존 1127 명세 1.4칸은 초기 임시값이었다.
        /// 캡슐 높이는 이동 튜닝 데이터(`PlayerMovementTuning.height`)가 정하며 같은 값이어야 한다(PlayerAssetTests).
        /// </summary>
        public const float VisualHeight = 1.65f;

        [MenuItem("AlicesLastHope/Dev/Player Prototype/Build Missing Assets")]
        public static void BuildMissing() => BuildAll(false);

        [MenuItem("AlicesLastHope/Dev/Player Prototype/Rebuild All (Overwrite)")]
        static void RebuildWithConfirm()
        {
            if (EditorUtility.DisplayDialog("Rebuild player prototype",
                    "Overwrite the Animator Controller, Player prefabs and PlayerMovementTest scene? Tuning assets are kept.",
                    "Overwrite", "Cancel"))
                BuildAll(true);
        }

        /// <summary>전체 생성. overwrite가 false면 이미 있는 에셋은 건너뛴다. 튜닝 에셋은 항상 보존한다.</summary>
        public static string BuildAll(bool overwrite)
        {
            var log = new System.Text.StringBuilder();
            ConfigureModelImport(log);
            var movement = EnsureAsset<PlayerMovementTuning>(MovementTuningPath, log);
            var cameraTuning = EnsureAsset<PlayerCameraTuning>(CameraTuningPath, log);
            EnsureComparisonPresets(log);
            var defaultMovement = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(DefaultMovementTuningPath) ?? movement;
            var controller = BuildAnimatorController(overwrite, log);
            BuildWalkCompareController(overwrite, log);
            var player = BuildPlayerPrefab(overwrite, defaultMovement, cameraTuning, controller, log);
            var rig = BuildCameraRigPrefab(overwrite, cameraTuning, log);
            BuildTestScene(overwrite, player, rig, log);
            LockOnTestBuilder.BuildScene(overwrite, player, rig, log);
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayerPrototypeBuilder]\n" + log);
            return log.ToString();
        }

        // ---------------------------------------------------------------- Model import

        /// <summary>정식 앨리스 모델·애니메이션·재질 임포트 설정(Step 8, Generic). 원본 FBX·PNG는 바꾸지 않는다.</summary>
        public static void ConfigureModelImport(System.Text.StringBuilder log) => log.Append(AliceCharacterImport.Configure());

        // ---------------------------------------------------------------- Data

        static T EnsureAsset<T>(string path, System.Text.StringBuilder log) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) { log.AppendLine("Kept " + path); return existing; }
            EnsureFolder(Path.GetDirectoryName(path));
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            log.AppendLine("Created " + path);
            return asset;
        }

        /// <summary>
        /// 조작감 비교용 프리셋(B Balanced, C Smooth). 확정 기획값이 아니다(Q-020). 이미 있으면 보존한다.
        /// </summary>
        public static void EnsureComparisonPresets(System.Text.StringBuilder log)
        {
            EnsurePreset(BalancedPresetPath, 0.10f, 0.12f, 0.18f, 0.7f, log);
            EnsurePreset(SmoothPresetPath, 0.15f, 0.18f, 0.25f, 0.8f, log);
            EnsureCandidatePreset(log);
        }

        /// <summary>
        /// 최종 후보 D(2026-12-10 직접 플레이 피드백): B의 지상 가감속·회전·체공 + 즉시 방향 전환 + 독립 공중 가속 35m/s²(A와 같음).
        /// 확정 기획값이 아니다(Q-020, Q-023). 이미 있으면 보존한다. 걷기 속도·지상 가감속·몸 회전은 Step 16 후보 M1이다.
        /// </summary>
        static void EnsureCandidatePreset(System.Text.StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(CandidatePresetPath) != null) { log.AppendLine("Kept " + CandidatePresetPath); return; }
            EnsureFolder(Path.GetDirectoryName(CandidatePresetPath));
            var t = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            t.walkSpeed = 1.6f;
            t.walkAccelTime = 0.14f;
            t.walkDecelTime = 0.16f;
            t.runStopDeceleration = 3.5f / 0.12f; // 달리다 멈추는 감속은 이전 값 그대로
            t.turn180Time = 0.22f;
            t.jumpAirTime = 0.7f;
            t.moveDirectionFollowsFacing = false;
            t.useIndependentAirAcceleration = true;
            t.airAccelerationValue = 35f;
            AssetDatabase.CreateAsset(t, CandidatePresetPath);
            log.AppendLine("Created " + CandidatePresetPath);
        }

        static void EnsurePreset(string path, float accel, float decel, float turn180, float airTime, System.Text.StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(path) != null) { log.AppendLine("Kept " + path); return; }
            EnsureFolder(Path.GetDirectoryName(path));
            var t = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            t.walkAccelTime = accel;
            t.walkDecelTime = decel;
            t.turn180Time = turn180;
            t.jumpAirTime = airTime;
            t.moveDirectionFollowsFacing = true;
            AssetDatabase.CreateAsset(t, path);
            log.AppendLine("Created " + path);
        }

        /// <summary>
        /// 기존 프리팹과 테스트 씬을 다시 만들지 않고 계단 보정 컴포넌트와 개발용 프리셋 전환기만 추가한다.
        /// </summary>
        [MenuItem("AlicesLastHope/Dev/Player Prototype/Apply Non-destructive Updates")]
        public static string ApplyNonDestructiveUpdates()
        {
            var log = new System.Text.StringBuilder();
            EnsureComparisonPresets(log);

            var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (contents.GetComponent<GroundStepSmoother>() == null)
                {
                    AddStepSmoother(contents);
                    PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                    log.AppendLine("Added GroundStepSmoother to " + PlayerPrefabPath);
                }
                else log.AppendLine("GroundStepSmoother already on " + PlayerPrefabPath);
                if (SetDefaultMovementTuning(contents, log)) PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                if (LockOnTestBuilder.EnsurePlayerLockOn(contents, log)) PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            log.Append(ApplyVisualHeight());

            var rigContents = PrefabUtility.LoadPrefabContents(CameraRigPrefabPath);
            try
            {
                if (LockOnTestBuilder.EnsureMarker(rigContents, log)) PrefabUtility.SaveAsPrefabAsset(rigContents, CameraRigPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(rigContents); }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (Object.FindFirstObjectByType<DevTuningPresetSwitcher>() == null)
            {
                var dev = GameObject.Find("DevTools") ?? new GameObject("DevTools");
                AddPresetSwitcher(dev, Object.FindFirstObjectByType<PlayerController>(), Object.FindFirstObjectByType<PlayerCameraController>());
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.AppendLine("Added DevTuningPresetSwitcher to " + ScenePath);
            }
            else
            {
                if (EnsureSwitcherEntries(Object.FindFirstObjectByType<DevTuningPresetSwitcher>()))
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    log.AppendLine("Added missing presets to DevTuningPresetSwitcher in " + ScenePath);
                }
                else log.AppendLine("DevTuningPresetSwitcher already complete in " + ScenePath);
            }
            LockOnTestBuilder.BuildScene(false, AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath),
                AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefabPath), log);
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayerPrototypeBuilder] " + log);
            return log.ToString();
        }

        /// <summary>프리팹이 기획 원본(A)을 참조하고 있으면 개발 기준 튜닝(D)으로 바꾼다. 다른 에셋을 참조하면 그대로 둔다.</summary>
        static bool SetDefaultMovementTuning(GameObject root, System.Text.StringBuilder log)
        {
            var pc = root.GetComponent<PlayerController>();
            var original = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(MovementTuningPath);
            var target = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(DefaultMovementTuningPath);
            if (pc == null || target == null || pc.Tuning != original) { log.AppendLine("Kept movement tuning reference on " + PlayerPrefabPath); return false; }
            SetRef(pc, "tuning", target);
            log.AppendLine("Player.prefab movement tuning -> " + DefaultMovementTuningPath);
            return true;
        }

        static void AddStepSmoother(GameObject root)
        {
            var smoother = root.AddComponent<GroundStepSmoother>();
            SetRef(smoother, "controller", root.GetComponent<PlayerController>());
            var so = new SerializedObject(smoother);
            var targets = so.FindProperty("targets");
            targets.arraySize = 2;
            targets.GetArrayElementAtIndex(0).objectReferenceValue = root.transform.Find("CameraPivot");
            targets.GetArrayElementAtIndex(1).objectReferenceValue = root.transform.Find("Visual");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddPresetSwitcher(GameObject host, PlayerController player, PlayerCameraController camController)
        {
            var switcher = host.AddComponent<DevTuningPresetSwitcher>();
            SetRef(switcher, "player", player);
            SetRef(switcher, "playerCamera", camController);
            EnsureSwitcherEntries(switcher);
        }

        static readonly (string name, string path, float sensitivity)[] SwitcherEntries =
        {
            ("A Original", MovementTuningPath, 1f),
            ("B Balanced", BalancedPresetPath, 1.5f),
            ("C Smooth", SmoothPresetPath, 1.5f),
            ("D Candidate", CandidatePresetPath, 1f),
        };

        /// <summary>전환기 프리셋 목록 뒤에 빠진 항목만 추가한다. 기존 항목은 바꾸지 않는다. 추가했으면 true.</summary>
        static bool EnsureSwitcherEntries(DevTuningPresetSwitcher switcher)
        {
            var so = new SerializedObject(switcher);
            var presets = so.FindProperty("presets");
            int start = presets.arraySize;
            if (start >= SwitcherEntries.Length) return false;
            presets.arraySize = SwitcherEntries.Length;
            for (int i = start; i < SwitcherEntries.Length; i++)
            {
                var e = presets.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("displayName").stringValue = SwitcherEntries[i].name;
                e.FindPropertyRelative("movement").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(SwitcherEntries[i].path);
                e.FindPropertyRelative("sensitivityScale").floatValue = SwitcherEntries[i].sensitivity;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        // ---------------------------------------------------------------- Animator

        /// <summary>
        /// 시각 모델 스케일. 앨리스 모델은 원본이 1.65m라 약 1.0이다. 무기(티스푼) 렌더러는 키 계산에서 뺀다.
        /// </summary>
        public static float VisualScale => VisualHeight / SourceModelHeight();

        /// <summary>이전 이동 표시와 비교하는 컨트롤러(개발 검수 전용, DevLocomotionCompare). Step 16부터 Step 15까지의 A안(3.5m/s에 Run_F)을 담는다. 게임 기본은 <see cref="ControllerPath"/>.</summary>
        public const string WalkCompareControllerPath = "Assets/_Game/Animation/Player/Dev/PlayerLocomotion_WalkB.controller";

        public static AnimatorController BuildAnimatorController(bool overwrite, System.Text.StringBuilder log)
            => BuildController(ControllerPath, BlendKind.Game, overwrite, log);

        /// <summary>걷기·달리기 후보 비교 컨트롤러(개발 검수 전용). 게임 기본과 같고 걷기·달리기 자리만 후보를 고르는 Blend Tree다.</summary>
        public const string RunCompareControllerPath = "Assets/_Game/Animation/Player/Dev/PlayerLocomotion_RunCompare.controller";

        public static AnimatorController BuildRunCompareController(bool overwrite, System.Text.StringBuilder log)
            => BuildController(RunCompareControllerPath, BlendKind.RunCompare, overwrite, log);

        enum BlendKind { Game, Previous, RunCompare }

        /// <summary>달리기 후보(보폭을 넓힌 클립인지, 배속). 0번은 게임 기본과 같다. 순서는 <see cref="DevLocomotionCompare.RunCandidateNames"/>와 같다.</summary>
        public static readonly (bool stride, float rate)[] RunCandidates = { (false, RunPlayback), (false, 1.25f), (true, 1.25f), (true, 1.4f) };

        /// <summary>
        /// 걷기 재생 배속(1.6m/s에서 x1.0, 사용자 최종 선택 A안). 디딘 발에 완전히 맞추면 x1.05이지만 약 7% 미끄러짐을 두고 여유 있는 걸음 수를 택했다.
        /// </summary>
        static float WalkPlayback(float speed) => speed / (GracefulWalkUnitSpeed * VisualScale);

        static AnimationClip WalkClipOf(DevLocomotionCompare.WalkClip clip) => clip switch
        {
            DevLocomotionCompare.WalkClip.Source => AliceCharacterImport.LoadClip("ALC_Walk_F"),
            DevLocomotionCompare.WalkClip.Wide => AliceCharacterImport.LoadStrideWalk(),
            _ => AliceCharacterImport.LoadGracefulWalk(),
        };

        public static AnimatorController BuildWalkCompareController(bool overwrite, System.Text.StringBuilder log)
            => BuildController(WalkCompareControllerPath, BlendKind.Previous, overwrite, log);

        /// <summary>
        /// 컨트롤러를 임시 경로에 새로 만들고, 기존 것과 구성(파라미터·상태·클립·Blend Tree·전이)이 같으면 버린다(반복 실행해도 변경 없음).
        /// 다르면 기존 파일 내용만 바꿔 GUID를 유지한다(프리팹 참조 보존).
        /// </summary>
        static AnimatorController BuildController(string path, BlendKind kind, bool overwrite, System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && !overwrite) { log.AppendLine("Kept " + path); return existing; }
            string dir = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(dir);
            string tmp = dir + "/__build_" + Path.GetFileName(path);
            AssetDatabase.DeleteAsset(tmp);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(tmp);
            string summary = Populate(ac, kind);
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            if (existing != null && ControllerSignature(existing) == ControllerSignature(ac))
            {
                AssetDatabase.DeleteAsset(tmp);
                log.AppendLine($"Controller already current: {path}");
                return existing;
            }
            if (existing == null)
            {
                AssetDatabase.MoveAsset(tmp, path);
                log.AppendLine($"Built {path} ({summary})");
            }
            else
            {
                File.Copy(tmp, path, true);
                AssetDatabase.DeleteAsset(tmp);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                log.AppendLine($"Updated {path} in place, GUID kept ({summary})");
            }
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        }

        // 앨리스 클립 원래 이동 속도 m/s(적용 명세 3장 권장 이동 속도, 원본 1.65m 기준). 클립 자체는 제자리다.
        const float WalkClipSpeed = 1.2f;
        const float RunClipSpeed = 2.8f; // 이전(Step 15까지) 이동 표시의 배속 기준으로만 쓴다. 현재 원본(2026-12-24)의 디딘 발 실측은 약 3.0이다.
        /// <summary>달리기 재생 배속(Step 16-1, 사용자 최종 선택: 원본 Run_F x1.0). 6m/s에서 발이 미끄러지는 것을 알고 자세의 자연스러움을 택했다. 수치만을 이유로 바꾸지 않는다.</summary>
        public const float RunPlayback = 1f;
        /// <summary>게임 걷기 클립을 1배속으로 재생할 이동 속도 m/s(디딘 발 실측은 1.52).</summary>
        const float GracefulWalkUnitSpeed = 1.6f;
        /// <summary>스틱을 조금만 기울였을 때를 위한 느린 걷기 지점 m/s. 이보다 느리면 Idle과 섞는다.</summary>
        const float SlowWalkSpeed = 1.2f;
        /// <summary>달리기 클립의 발 순서를 걷기와 맞추는 시작 위치(주기 비율). Step 17 원본에서도 자세가 가장 잘 맞는 위치가 거의 같아(0.24→0.23) 승인된 값을 유지한다.</summary>
        public const float RunCycleOffset = 0.28f;
        // Step 15까지의 이동 표시(비교용): 걷기 3.5m/s에 Run_F, 달리기 배속 상한 1.6.
        const float PreviousWalkSpeed = 3.5f, PreviousRunPlaybackCap = 1.6f;
        /// <summary>도약 순간 수평 속력이 이 값 이상이면 달리며 점프(Jump_Run), 아니면 제자리 점프(Jump). 도약 뒤 입력 변화로 바뀌지 않는다.</summary>
        public const float JumpRunMinSpeed = 1.0f;
        // 점프 클립 프레임(적용 명세 5장, 60fps): 발이 떨어짐 → 꼭대기 → 착지. 공중 구간을 물리 체공 시간에 맞춰 재생한다.
        const float JumpTakeoffFrame = 41f, JumpLandFrame = 71f, JumpFrames = 106f, JumpToFallFrame = 64f;
        // 달리며 점프는 Step 17 원본에서 발이 떨어지는 프레임이 8에서 10으로 바뀌었다(실측과 적용 명세 일치). 착지 46은 그대로다.
        const float JumpRunTakeoffFrame = 10f, JumpRunLandFrame = 46f, JumpRunFrames = 73f, JumpRunToFallFrame = 40f;
        /// <summary>착지 표현 시간 초(요청서 11.6 권장 0.3~0.45초): 이 시간 뒤 0.15초 동안 Locomotion으로 섞는다. 이동 입력이 있으면 바로 넘어간다.</summary>
        public const float LandHoldSeconds = 0.3f;
        /// <summary>걸어서 떨어질 때 떨어지기 자세로 바꾸는 수직 속도 m/s(지상은 0). 자유 낙하 약 0.09초 뒤. 순간 이동·작은 단차의 짧은 공중을 무시한다.</summary>
        public const float FallPoseVerticalSpeed = -1.5f;

        static PlayerMovementTuning DefaultTuning(out bool temporary)
        {
            var asset = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(DefaultMovementTuningPath);
            temporary = asset == null;
            return asset != null ? asset : ScriptableObject.CreateInstance<PlayerMovementTuning>();
        }

        /// <summary>
        /// 점프 상태 재생 배속: 클립 공중 구간(도약→착지 프레임)을 물리 체공 시간에 맞춘다(제자리 약 0.71, 달리며 약 0.91).
        /// 게임 기본 튜닝(<see cref="DefaultMovementTuningPath"/>, Player.prefab이 참조)의 jumpAirTime으로 굽는다. 조작감 튜닝(DD-019)으로
        /// jumpAirTime을 바꾸면 Apply Alice Model을 다시 실행해야 한다(테스트가 프리팹 튜닝과 배속 일치를 확인). 개발용 프리셋 전환기는 배속을 바꾸지 않는다.
        /// </summary>
        public static (float stand, float run) JumpPlaybackSpeeds()
        {
            var t = DefaultTuning(out bool temp);
            try
            {
                return ((JumpLandFrame - JumpTakeoffFrame) / 60f / t.jumpAirTime,
                        (JumpRunLandFrame - JumpRunTakeoffFrame) / 60f / t.jumpAirTime);
            }
            finally { if (temp) Object.DestroyImmediate(t); }
        }

        static string Populate(AnimatorController ac, BlendKind kind)
        {
            bool previous = kind == BlendKind.Previous;
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ac.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ac.AddParameter(CombatStates.CombatParameter, AnimatorControllerParameterType.Bool);
            ac.AddParameter(new AnimatorControllerParameter { name = "CombatSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            var sm = ac.layers[0].stateMachine;
            float scale = VisualScale;

            var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(tree, ac);
            var blend = LocomotionBlend(scale, previous);
            ChildMotion[] Children((AnimationClip clip, float threshold, float timeScale, float cycleOffset)[] b) => System.Array.ConvertAll(b,
                c => new ChildMotion { motion = c.clip, threshold = c.threshold, timeScale = c.timeScale, cycleOffset = c.cycleOffset });
            if (kind == BlendKind.RunCompare)
            {
                // 걷기 후보 → 속력 → (달리기 자리에서) 달리기 후보. 후보 값은 정수로만 바꾼다.
                BlendTree Sub(string name, string parameter)
                {
                    var sub = new BlendTree { name = name, blendParameter = parameter, blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
                    AssetDatabase.AddObjectToAsset(sub, ac);
                    return sub;
                }
                ac.AddParameter(DevLocomotionCompare.RunCandidateParameter, AnimatorControllerParameterType.Float);
                ac.AddParameter(DevLocomotionCompare.WalkCandidateParameter, AnimatorControllerParameterType.Float);
                tree.blendParameter = DevLocomotionCompare.WalkCandidateParameter;
                var walks = DevLocomotionCompare.WalkCandidates;
                var options = new ChildMotion[walks.Length];
                for (int w = 0; w < walks.Length; w++)
                {
                    var runs = Sub("Run" + w, DevLocomotionCompare.RunCandidateParameter);
                    var runChildren = new ChildMotion[RunCandidates.Length];
                    for (int r = 0; r < runChildren.Length; r++)
                        runChildren[r] = new ChildMotion { motion = RunClip(RunCandidates[r].stride), threshold = r, timeScale = RunCandidates[r].rate, cycleOffset = RunCycleOffset };
                    runs.children = runChildren;
                    var speeds = Children(GameBlend(walks[w].clip, walks[w].speed, walks[w].rate, blend[^1].threshold));
                    speeds[^1] = new ChildMotion { motion = runs, threshold = speeds[^1].threshold, timeScale = 1f };
                    var walk = Sub("Walk" + w, "Speed");
                    walk.children = speeds;
                    options[w] = new ChildMotion { motion = walk, threshold = w, timeScale = 1f };
                }
                tree.children = options;
            }
            else tree.children = Children(blend);

            var (standSpeed, runSpeed) = JumpPlaybackSpeeds();
            var locomotion = sm.AddState("Locomotion", new Vector3(300, 100));
            locomotion.motion = tree;
            var jumpStart = sm.AddState("JumpStart", new Vector3(300, -80));
            jumpStart.motion = AliceCharacterImport.LoadInPlaceJump("ALC_Jump");
            jumpStart.speed = standSpeed;
            var jumpRun = sm.AddState("JumpRun", new Vector3(300, -170));
            jumpRun.motion = AliceCharacterImport.LoadInPlaceJump("ALC_Jump_Run");
            jumpRun.speed = runSpeed;
            var airborne = sm.AddState("Airborne", new Vector3(600, 0));
            airborne.motion = AliceCharacterImport.LoadClip("ALC_Fall");
            var land = sm.AddState("Land", new Vector3(600, 150));
            land.motion = AliceCharacterImport.LoadClip("ALC_Land");
            sm.defaultState = locomotion;

            // 점프 입력 즉시 도약 프레임부터 재생한다(준비 동작을 기다리지 않음). 도약 순간 속력으로 한 번만 고른다.
            var anyJump = sm.AddAnyStateTransition(jumpStart);
            anyJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            anyJump.AddCondition(AnimatorConditionMode.Less, JumpRunMinSpeed, "Speed");
            anyJump.AddCondition(AnimatorConditionMode.IfNot, 0, CombatStates.CombatParameter); // 전투 상태 우선권(Step 9)
            Setup(anyJump, 0.05f, false);
            anyJump.offset = JumpTakeoffFrame / JumpFrames;
            anyJump.canTransitionToSelf = false;
            var anyJumpRun = sm.AddAnyStateTransition(jumpRun);
            anyJumpRun.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            anyJumpRun.AddCondition(AnimatorConditionMode.Greater, JumpRunMinSpeed - 0.0001f, "Speed");
            anyJumpRun.AddCondition(AnimatorConditionMode.IfNot, 0, CombatStates.CombatParameter);
            Setup(anyJumpRun, 0.08f, false);
            anyJumpRun.offset = JumpRunTakeoffFrame / JumpRunFrames;
            anyJumpRun.canTransitionToSelf = false;

            // 꼭대기를 지나 내려오는 중에도 공중이면 떨어지기 반복으로 넘어간다(물리 낙하가 체공 시간보다 길 때).
            Setup(jumpStart.AddTransition(airborne), 0.2f, true, JumpToFallFrame / JumpFrames);
            Setup(jumpRun.AddTransition(airborne), 0.2f, true, JumpRunToFallFrame / JumpRunFrames);

            // 걸어서 떨어질 때: 받침이 없고 실제로 떨어지는 중일 때만(순간 이동 직후·작은 단차에서 짧게 공중 자세가 튀지 않게).
            var locoToAir = locomotion.AddTransition(airborne);
            locoToAir.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            locoToAir.AddCondition(AnimatorConditionMode.Less, FallPoseVerticalSpeed, "VerticalSpeed");
            Setup(locoToAir, 0.15f, false);

            foreach (var from in new[] { airborne, jumpStart, jumpRun })
            {
                var toLand = from.AddTransition(land);
                toLand.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                toLand.AddCondition(AnimatorConditionMode.Less, 0.5f, "Speed");
                Setup(toLand, 0.05f, false);
                var toMove = from.AddTransition(locomotion);
                toMove.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                toMove.AddCondition(AnimatorConditionMode.Greater, 0.4999f, "Speed");
                Setup(toMove, 0.15f, false);
            }

            float landLength = land.motion != null ? ((AnimationClip)land.motion).length : 1.2f;
            var landDone = land.AddTransition(locomotion);
            Setup(landDone, 0.15f, true, LandHoldSeconds / landLength);
            var landMove = land.AddTransition(locomotion);
            landMove.AddCondition(AnimatorConditionMode.Greater, 0.4999f, "Speed");
            Setup(landMove, 0.1f, false);
            var landFall = land.AddTransition(airborne);
            landFall.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            landFall.AddCondition(AnimatorConditionMode.Less, FallPoseVerticalSpeed, "VerticalSpeed");
            Setup(landFall, 0.1f, false);

            int combatStates = AddCombatStates(sm);

            var sb = new System.Text.StringBuilder(previous ? "previous walk: " : "walk: ");
            foreach (var b in blend) sb.Append($"{b.clip.name}@{b.threshold:F2}m/s x{b.timeScale:F2} ");
            sb.Append($"| jump x{standSpeed:F2} from f{JumpTakeoffFrame}, jump run x{runSpeed:F2} from f{JumpRunTakeoffFrame}, visual scale {scale:F4}");
            sb.Append($" | combat states {combatStates}");
            return sb.ToString();
        }

        /// <summary>
        /// Step 9 전투 상태(A/B 컨트롤러 공통). 나가는 전이가 없다: 들어가기·나가기·재생 위치는 PlayerAnimatorBridge가 PlayerCombat의 논리 상태를 보고 CrossFade로 정한다
        /// (애니메이션이 판정·무적·이동·행동 종료를 정하지 않음). 재생 배속은 CombatSpeed 파라미터(조정 데이터 PlayerCombatTuning의 구간·논리 시간에서 계산)다.
        /// 공격 3종·Dodge_F/B는 hips 수평 이동을 뺀 제자리 파생 클립(Q-106 B안), 피격·사망·회복은 원본 클립이다(제자리·쓰러짐 자세 보존).
        /// </summary>
        static int AddCombatStates(AnimatorStateMachine sm)
        {
            var entries = new (string state, AnimationClip clip)[]
            {
                (CombatStates.Attack1, AliceCharacterImport.LoadInPlaceCombat("ALC_Attack_01")),
                (CombatStates.Attack2, AliceCharacterImport.LoadInPlaceCombat("ALC_Attack_02")),
                (CombatStates.Attack3, AliceCharacterImport.LoadInPlaceCombat("ALC_Attack_03")),
                (CombatStates.ComboRecovery, AliceCharacterImport.LoadInPlaceCombat("ALC_Attack_03")),
                (CombatStates.DodgeF, AliceCharacterImport.LoadInPlaceCombat("ALC_Dodge_F")),
                (CombatStates.DodgeB, AliceCharacterImport.LoadInPlaceCombat("ALC_Dodge_B")),
                (CombatStates.DodgeGetUpF, AliceCharacterImport.LoadInPlaceCombat("ALC_Dodge_F")),
                (CombatStates.DodgeGetUpB, AliceCharacterImport.LoadInPlaceCombat("ALC_Dodge_B")),
                (CombatStates.Hit, AliceCharacterImport.LoadClip("ALC_Hit_F")),
                (CombatStates.Death, AliceCharacterImport.LoadClip("ALC_Death")),
                (CombatStates.Heal, AliceCharacterImport.LoadClip("ALC_Item_Heal")),
            };
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].clip == null) Debug.LogError($"[PlayerPrototypeBuilder] Combat clip for state '{entries[i].state}' is missing (in-place clips not built?). The state will have no motion.");
                var s = sm.AddState(entries[i].state, new Vector3(900, -170 + i * 60));
                s.motion = entries[i].clip;
                s.speedParameter = "CombatSpeed";
                s.speedParameterActive = true;
                s.tag = "Combat";
            }
            return entries.Length;
        }

        /// <summary>
        /// Locomotion Blend Tree(실제 수평 속력 Speed 기준). 배속은 이동 조정 데이터의 걷기·달리기 속도와 클립 원래 속도에서 계산한다.
        /// 기본(Step 16): 0 Idle / 1.2 보폭을 조금 넓힌 걷기 x0.75 / 1.6 같은 걷기 x1.0 / 6 원본 Run_F x1.0. 걷기 속도까지는 달리기 클립을 쓰지 않는다.
        /// 비교(Step 15까지): 0 Idle / 1.2 Walk_F x1 / 3.5 Run_F x1.25 / 6 Run_F x1.6.
        /// </summary>
        static (AnimationClip clip, float threshold, float timeScale, float cycleOffset)[] LocomotionBlend(float scale, bool previous)
        {
            var t = DefaultTuning(out bool temp);
            try
            {
                float runNative = RunClipSpeed * scale;
                AnimationClip idle = AliceCharacterImport.LoadClip("ALC_Idle"), run = RunClip(false);
                if (previous)
                    return new[]
                    {
                        (idle, 0f, 1f, 0f),
                        (AliceCharacterImport.LoadClip("ALC_Walk_F"), WalkClipSpeed * scale, 1f, 0f),
                        (run, PreviousWalkSpeed, PreviousWalkSpeed / runNative, 0f),
                        (run, t.runSpeed, Mathf.Min(PreviousRunPlaybackCap, t.runSpeed / runNative), 0f),
                    };
                return GameBlend(DevLocomotionCompare.WalkClip.Graceful, t.walkSpeed, WalkPlayback(t.walkSpeed), t.runSpeed);
            }
            finally { if (temp) Object.DestroyImmediate(t); }
        }

        static AnimationClip RunClip(bool stride) => stride ? AliceCharacterImport.LoadStrideRun() : AliceCharacterImport.LoadClip("ALC_Run_F");

        static (AnimationClip clip, float threshold, float timeScale, float cycleOffset)[] GameBlend(DevLocomotionCompare.WalkClip walkClip, float walkSpeed, float walkRate, float runSpeed)
        {
            var walk = WalkClipOf(walkClip);
            return new[]
            {
                (AliceCharacterImport.LoadClip("ALC_Idle"), 0f, 1f, 0f),
                (walk, SlowWalkSpeed, walkRate * SlowWalkSpeed / walkSpeed, 0f),
                (walk, walkSpeed, walkRate, 0f),
                (RunClip(false), runSpeed, RunPlayback, RunCycleOffset),
            };
        }

        /// <summary>컨트롤러 구성 요약(비교용). 클립은 에셋 경로와 이름, 상태·전이·조건·시간 값을 모두 포함한다.</summary>
        public static string ControllerSignature(AnimatorController ac)
        {
            var sb = new System.Text.StringBuilder();
            string M(Motion m) => m == null ? "null" : m is BlendTree bt ? "tree:" + bt.blendType + ":" + bt.useAutomaticThresholds + ":" + bt.blendParameter + "[" + string.Join(";", System.Array.ConvertAll(bt.children, c => $"{M(c.motion)},{c.threshold:F4},{c.timeScale:F4},{c.cycleOffset:F4}")) + "]" : AssetDatabase.GetAssetPath(m) + ":" + m.name;
            string T(AnimatorStateTransition t) => $"{t.destinationState?.name}|{string.Join(",", System.Array.ConvertAll(t.conditions, c => $"{c.mode}:{c.parameter}:{c.threshold:F4}"))}|{t.duration:F4}|{t.hasFixedDuration}|{t.hasExitTime}|{t.exitTime:F4}|{t.offset:F4}|{t.interruptionSource}|{t.orderedInterruption}|{t.canTransitionToSelf}";
            foreach (var p in ac.parameters) sb.Append($"P {p.name} {p.type} {p.defaultBool} {p.defaultFloat}\n");
            foreach (var layer in ac.layers)
            {
                var sm = layer.stateMachine;
                sb.Append($"L {layer.name} {layer.blendingMode} {layer.defaultWeight:F4} {layer.iKPass} {layer.syncedLayerIndex} default {sm.defaultState?.name}\n");
                foreach (var t in sm.anyStateTransitions) sb.Append("A " + T(t) + "\n");
                foreach (var cs in sm.states)
                {
                    var s = cs.state;
                    sb.Append($"S {s.name} {M(s.motion)} {s.speed:F4} {s.cycleOffset:F4} {s.writeDefaultValues} {s.tag} {s.iKOnFeet} {s.mirror} {s.speedParameterActive}:{s.speedParameter} {s.cycleOffsetParameterActive}:{s.cycleOffsetParameter} {s.mirrorParameterActive}:{s.mirrorParameter} {s.timeParameterActive}:{s.timeParameter}\n");
                    foreach (var t in s.transitions) sb.Append("  T " + T(t) + "\n");
                }
            }
            return sb.ToString();
        }

        [MenuItem("AlicesLastHope/Dev/Player Prototype/Apply Visual Height")]
        static void ApplyVisualHeightMenu() => Debug.Log("[PlayerPrototypeBuilder] " + ApplyVisualHeight());

        /// <summary>
        /// 신장 기준(DD-028, DD-029)을 기존 Player.prefab에 반영한다: 캡슐(이동 튜닝 데이터), CameraPivot(카메라 튜닝 데이터),
        /// Visual 스케일(<see cref="VisualHeight"/>). 프리팹·씬을 다시 만들지 않으며, 이미 맞으면 아무것도 바꾸지 않는다.
        /// Blend Tree 재생 속도는 <see cref="ApplyAliceModel"/>의 컨트롤러 갱신(구성 비교)이 맞춘다.
        /// </summary>
        public static string ApplyVisualHeight()
        {
            var log = new System.Text.StringBuilder();
            float scale = VisualScale;
            var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                bool dirty = false;
                var pc = contents.GetComponent<PlayerController>();
                var cc = contents.GetComponent<CharacterController>();
                if (pc != null && cc != null)
                {
                    float oldHeight = cc.height, oldCenter = cc.center.y;
                    pc.ApplyTuningToController();
                    if (Mathf.Abs(oldHeight - cc.height) > 1e-5f || Mathf.Abs(oldCenter - cc.center.y) > 1e-5f)
                    {
                        log.AppendLine($"Capsule height {oldHeight:F3} -> {cc.height:F3}, center y {oldCenter:F3} -> {cc.center.y:F3}");
                        dirty = true;
                    }
                }
                var cameraTuning = AssetDatabase.LoadAssetAtPath<PlayerCameraTuning>(CameraTuningPath);
                var pivot = contents.transform.Find("CameraPivot");
                if (cameraTuning != null && pivot != null && Mathf.Abs(pivot.localPosition.y - cameraTuning.pivotHeight) > 1e-5f)
                {
                    log.AppendLine($"CameraPivot y {pivot.localPosition.y:F3} -> {cameraTuning.pivotHeight:F3}");
                    pivot.localPosition = new Vector3(0f, cameraTuning.pivotHeight, 0f);
                    dirty = true;
                }
                var visual = contents.transform.Find("Visual");
                if (visual == null) log.AppendLine("Visual not found in " + PlayerPrefabPath);
                else if (Mathf.Abs(visual.localScale.x - scale) > 1e-5f || Mathf.Abs(visual.localScale.y - scale) > 1e-5f || Mathf.Abs(visual.localScale.z - scale) > 1e-5f)
                {
                    log.AppendLine($"Visual scale {visual.localScale.x:F5} -> {scale:F5} ({VisualHeight:F2} m)");
                    visual.localScale = Vector3.one * scale;
                    dirty = true;
                }
                else log.AppendLine($"Visual scale already {scale:F5}");
                if (dirty) PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static void Setup(AnimatorStateTransition t, float duration, bool hasExitTime, float exitTime = 0f)
        {
            t.duration = duration;
            t.hasFixedDuration = true;
            t.hasExitTime = hasExitTime;
            t.exitTime = exitTime;
            t.interruptionSource = TransitionInterruptionSource.Destination;
        }

        /// <summary>원본 모델 키 m(바인드 포즈 렌더러 상단). 무기 렌더러는 손에 들려 키와 무관하므로 뺀다.</summary>
        static float SourceModelHeight()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) return 1f;
            float top = 0f;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                if (r.name != AliceCharacterImport.WeaponRendererName) top = Mathf.Max(top, r.bounds.max.y);
            return top > 0.01f ? top : 1f;
        }

        /// <summary>바인드 포즈에서 발→발끝 방향으로 모델이 바라보는 방향을 구해 90도 단위로 맞춘다(앨리스는 +Z, 보정 0).</summary>
        static float SourceFacingYaw(GameObject modelInstance)
        {
            var foot = FindDeep(modelInstance.transform, "foot.L");
            var toe = FindDeep(modelInstance.transform, "toe.L_end");
            if (foot == null || toe == null) return 0f;
            Vector3 forward = toe.position - foot.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) return 0f;
            return Mathf.Round(LocomotionMath.YawOf(forward) / 90f) * 90f;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
        }

        // ---------------------------------------------------------------- Prefabs

        public const string ModelInstanceName = "Model_Alice";

        [MenuItem("AlicesLastHope/Dev/Player Prototype/Apply Alice Model + Combat (Step 8-9)")]
        static void ApplyAliceModelMenu() => Debug.Log("[PlayerPrototypeBuilder] " + ApplyAliceModel());

        public static void ApplyAliceModelFromCommandLine()
        {
            var log = ApplyAliceModel();
            Debug.Log("[PlayerPrototypeBuilder]\n" + log);
        }

        /// <summary>
        /// 기존 Player.prefab(GUID·씬 참조 유지)의 Visual 아래 임시 모델을 정식 앨리스로 바꾸고 컨트롤러를 갱신한다(Step 8).
        /// 물리 루트·CharacterController·CameraPivot·튜닝·락온 등 다른 구성은 건드리지 않는다. 이미 맞으면 아무것도 바꾸지 않는다(반복 실행 안전).
        /// </summary>
        public static string ApplyAliceModel()
        {
            var log = new System.Text.StringBuilder();
            log.Append(AliceCharacterImport.Configure());
            var controller = BuildAnimatorController(true, log);
            var compare = BuildWalkCompareController(true, log);
            BuildRunCompareController(true, log);
            var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var visual = contents.transform.Find("Visual");
                if (visual == null) { log.AppendLine("Visual not found in " + PlayerPrefabPath); return log.ToString(); }
                bool dirty = InstallModel(visual, contents.GetComponent<PlayerController>(), controller, compare, log);
                dirty |= EnsureCombatComponents(contents, log);
                if (dirty) { PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath); log.AppendLine("Saved " + PlayerPrefabPath); }
                else log.AppendLine("Player prefab already uses the Alice model");
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            log.Append(ApplyVisualHeight());
            EnsureCameraHitShake(log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        /// <summary>기존 카메라 리그 프리팹에 타격 흔들림(Step 16)이 없으면 추가한다. 다른 구성은 바꾸지 않는다.</summary>
        static void EnsureCameraHitShake(System.Text.StringBuilder log)
        {
            var rig = PrefabUtility.LoadPrefabContents(CameraRigPrefabPath);
            try
            {
                var cam = rig.GetComponentInChildren<PlayerCameraController>(true);
                if (cam == null || cam.GetComponent<CameraHitShake>() != null) return;
                cam.gameObject.AddComponent<CameraHitShake>();
                PrefabUtility.SaveAsPrefabAsset(rig, CameraRigPrefabPath);
                log.AppendLine("Added CameraHitShake to " + CameraRigPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(rig); }
        }

        /// <summary>
        /// Visual 아래 시각 모델을 앨리스로 맞춘다: 다른 모델(Animator가 있는 자식)은 지우고, 앨리스 인스턴스 하나만 둔다.
        /// Animator(컨트롤러·아바타·루트 모션 끔·AlwaysAnimate), 브리지 참조, 무기 표시(항상 숨김), 걷기 비교 개발 도구를 연결한다. 바뀐 것이 있으면 true.
        /// </summary>
        static bool InstallModel(Transform visual, PlayerController pc, AnimatorController controller, AnimatorController compare, System.Text.StringBuilder log)
        {
            bool dirty = false;
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            GameObject model = null;
            for (int i = visual.childCount - 1; i >= 0; i--)
            {
                var child = visual.GetChild(i).gameObject;
                bool isAlice = PrefabUtility.GetCorrespondingObjectFromSource(child) == modelAsset;
                if (isAlice && model == null) { model = child; continue; }
                if (child.GetComponent<Animator>() != null || isAlice)
                {
                    log.AppendLine($"Removed old visual model {child.name}");
                    Object.DestroyImmediate(child);
                    dirty = true;
                }
            }
            if (model == null)
            {
                model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visual);
                log.AppendLine("Installed " + ModelPath);
                dirty = true;
            }
            if (model.name != ModelInstanceName) { model.name = ModelInstanceName; dirty = true; }
            var rot = Quaternion.Euler(0f, -SourceFacingYaw(model), 0f);
            if (model.transform.localPosition != Vector3.zero || Quaternion.Angle(model.transform.localRotation, rot) > 0.01f || model.transform.localScale != Vector3.one)
            {
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = rot;
                model.transform.localScale = Vector3.one;
                dirty = true;
            }
            float scale = VisualScale;
            if ((visual.localScale - Vector3.one * scale).sqrMagnitude > 1e-10f) { visual.localScale = Vector3.one * scale; dirty = true; }

            var animator = model.GetComponent<Animator>();
            if (animator == null) { animator = model.AddComponent<Animator>(); dirty = true; }
            var avatar = AliceCharacterImport.LoadAvatar();
            if (animator.runtimeAnimatorController != controller || animator.avatar != avatar || animator.applyRootMotion || animator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
            {
                animator.runtimeAnimatorController = controller;
                animator.avatar = avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                dirty = true;
            }

            int missing = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(model);
            if (missing > 0) { dirty = true; log.AppendLine($"Removed {missing} missing script(s) from the model"); }

            dirty |= EnsureComponentRef<PlayerAnimatorBridge>(visual.gameObject, "controller", pc);
            dirty |= EnsureComponentRef<PlayerAnimatorBridge>(visual.gameObject, "animator", animator);

            Renderer weapon = null;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                if (r.name == AliceCharacterImport.WeaponRendererName) weapon = r;
            var weaponVisual = visual.GetComponent<PlayerWeaponVisual>();
            if (weaponVisual == null) { weaponVisual = visual.gameObject.AddComponent<PlayerWeaponVisual>(); dirty = true; log.AppendLine("Added PlayerWeaponVisual"); }
            var so = new SerializedObject(weaponVisual);
            var list = so.FindProperty("weaponRenderers");
            if (list.arraySize != 1 || list.GetArrayElementAtIndex(0).objectReferenceValue != weapon || so.FindProperty("visible").boolValue)
            {
                list.arraySize = 1;
                list.GetArrayElementAtIndex(0).objectReferenceValue = weapon;
                so.FindProperty("visible").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                dirty = true;
            }

            if (visual.GetComponent<DevLocomotionCompare>() == null) { visual.gameObject.AddComponent<DevLocomotionCompare>(); dirty = true; }
            dirty |= EnsureComponentRef<DevLocomotionCompare>(visual.gameObject, "bridge", visual.GetComponent<PlayerAnimatorBridge>());
            dirty |= EnsureComponentRef<DevLocomotionCompare>(visual.gameObject, "variantB", compare);
            dirty |= EnsureComponentRef<DevLocomotionCompare>(visual.gameObject, "runCompare", BuildRunCompareController(false, log));
            return dirty;
        }

        /// <summary>
        /// Step 9: Player 루트에 PlayerHealth·PlayerCombat을 두고 전투 조정 데이터(없으면 승인 초기안으로 만든다)를 연결한다.
        /// 전투는 씬의 CombatScenePolicy가 있어야 켜지므로 초원·거인의 방 등 기존 씬은 바꿀 필요가 없다. 이미 맞으면 아무것도 바꾸지 않는다.
        /// 사람이 고친 조정 데이터는 덮어쓰지 않는다(없을 때만 만든다).
        /// </summary>
        public static bool EnsureCombatComponents(GameObject root, System.Text.StringBuilder log)
        {
            bool dirty = false;
            var tuning = EnsureAsset<PlayerCombatTuning>(CombatTuningPath, log);
            var health = root.GetComponent<PlayerHealth>();
            if (health == null) { health = root.AddComponent<PlayerHealth>(); dirty = true; log.AppendLine("Added PlayerHealth"); }
            var combat = root.GetComponent<PlayerCombat>();
            if (combat == null) { combat = root.AddComponent<PlayerCombat>(); dirty = true; log.AppendLine("Added PlayerCombat"); }
            dirty |= EnsureComponentRef<PlayerHealth>(root, "tuning", tuning);
            dirty |= EnsureComponentRef<PlayerCombat>(root, "tuning", tuning);
            dirty |= EnsureComponentRef<PlayerCombat>(root, "health", health);
            return dirty | HitImpactBuilder.Ensure(root, combat, log);
        }

        static bool EnsureComponentRef<T>(GameObject go, string field, Object value) where T : Component
        {
            var c = go.GetComponent<T>();
            if (c == null) return false;
            var so = new SerializedObject(c);
            var p = so.FindProperty(field);
            if (p.objectReferenceValue == value) return false;
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static GameObject BuildPlayerPrefab(bool overwrite, PlayerMovementTuning movement, PlayerCameraTuning cameraTuning,
            AnimatorController controller, System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (existing != null && !overwrite) { log.AppendLine("Kept " + PlayerPrefabPath); return existing; }
            EnsureFolder(Path.GetDirectoryName(PlayerPrefabPath));

            var root = new GameObject("Player") { tag = "Player" };
            root.AddComponent<CharacterController>();
            var pc = root.AddComponent<PlayerController>();
            SetRef(pc, "tuning", movement);
            pc.SetTuning(movement);
            var reader = root.AddComponent<PlayerInputReader>();
            SetRef(reader, "controller", pc);

            var pivot = new GameObject("CameraPivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, cameraTuning.pivotHeight, 0f);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.gameObject.AddComponent<PlayerAnimatorBridge>();
            var compare = BuildWalkCompareController(overwrite, log);
            InstallModel(visual, pc, controller, compare, log);
            var fade = visual.gameObject.AddComponent<CameraProximityFade>();
            SetRef(fade, "tuning", cameraTuning);
            SetRef(fade, "pivot", pivot);
            AddStepSmoother(root);
            LockOnTestBuilder.EnsurePlayerLockOn(root, log);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            log.AppendLine($"Built {PlayerPrefabPath} (visual scale {VisualScale:F4})");
            return prefab;
        }

        public static GameObject BuildCameraRigPrefab(bool overwrite, PlayerCameraTuning cameraTuning, System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefabPath);
            if (existing != null && !overwrite) { log.AppendLine("Kept " + CameraRigPrefabPath); return existing; }
            EnsureFolder(Path.GetDirectoryName(CameraRigPrefabPath));

            var root = new GameObject("PlayerCameraRig");
            var mainCam = new GameObject("Main Camera") { tag = "MainCamera" };
            mainCam.transform.SetParent(root.transform, false);
            var cam = mainCam.AddComponent<Camera>();
            cam.nearClipPlane = cameraTuning.nearClipPlane;
            cam.fieldOfView = cameraTuning.fieldOfView;
            mainCam.AddComponent<AudioListener>();
            mainCam.AddComponent<CinemachineBrain>();

            var vcamGo = new GameObject("PlayerCamera");
            vcamGo.transform.SetParent(root.transform, false);
            vcamGo.AddComponent<CinemachineCamera>();
            vcamGo.AddComponent<CinemachineOrbitalFollow>();
            vcamGo.AddComponent<CinemachineHardLookAt>();
            vcamGo.AddComponent<CinemachineDeoccluder>();
            vcamGo.AddComponent<CameraHitShake>();
            var controller = vcamGo.AddComponent<PlayerCameraController>();
            SetRef(controller, "tuning", cameraTuning);
            LockOnTestBuilder.EnsureMarker(root, log);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, CameraRigPrefabPath);
            Object.DestroyImmediate(root);
            log.AppendLine("Built " + CameraRigPrefabPath);
            return prefab;
        }

        // ---------------------------------------------------------------- Test scene

        static Material groundMat, blockMat, wallMat, accentMat;
        static Transform levelRoot;

        public static void BuildTestScene(bool overwrite, GameObject playerPrefab, GameObject rigPrefab, System.Text.StringBuilder log)
        {
            if (File.Exists(ScenePath) && !overwrite) { log.AppendLine("Kept " + ScenePath); return; }
            EnsureFolder(Path.GetDirectoryName(ScenePath));
            EnsureFolder(SceneMaterialFolder);
            groundMat = EnsureMaterial("Ground", new Color(0.42f, 0.45f, 0.42f));
            blockMat = EnsureMaterial("Block", new Color(0.78f, 0.76f, 0.70f));
            wallMat = EnsureMaterial("Wall", new Color(0.45f, 0.52f, 0.62f));
            accentMat = EnsureMaterial("Accent", new Color(0.95f, 0.55f, 0.15f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var spawn = new GameObject("SpawnPoint").transform;
            spawn.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            SetRef(camController, "target", player.GetComponent<PlayerController>());

            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var respawn = dev.AddComponent<DevFallRespawn>();
            SetRef(respawn, "player", player.GetComponent<PlayerController>());
            SetRef(respawn, "playerCamera", camController);
            SetRef(respawn, "spawnPoint", spawn);
            AddPresetSwitcher(dev, player.GetComponent<PlayerController>(), camController);

            levelRoot = new GameObject("Level").transform;
            BuildLevel();

            EditorSceneManager.SaveScene(scene, ScenePath);
            log.AppendLine("Built " + ScenePath);
        }

        static void BuildLevel()
        {
            Box("Ground", new Vector3(0, -0.5f, 0), new Vector3(140, 1, 140), groundMat);
            Label("SPAWN  (1) FLAT GROUND", new Vector3(0, 0.02f, 2.5f), flat: true);

            // 2. 계단: 단 높이 0.2 / 0.3 / 0.4m, 단 깊이 0.6m, 5단
            float[] rises = { 0.2f, 0.3f, 0.4f };
            for (int k = 0; k < rises.Length; k++)
            {
                float x = 12f + k * 3f;
                var lane = Group($"Stairs_{rises[k]:0.0}m");
                for (int i = 0; i < 5; i++)
                {
                    float h = (i + 1) * rises[k];
                    Box($"Step{i + 1}", new Vector3(x, h / 2f, -20f + i * 0.6f + 0.3f), new Vector3(2f, h, 0.6f), i % 2 == 0 ? blockMat : accentMat, lane);
                }
                float topH = 5 * rises[k];
                Box("Top", new Vector3(x, topH / 2f, -17f + 1f), new Vector3(2f, topH, 2f), blockMat, lane);
                Label($"(2) STEP {rises[k]:0.0}m", new Vector3(x, 0.02f, -21.2f), flat: true);
            }

            // 3. 경사면 30 / 45 / 50도, 경사 길이 6m
            float[] slopes = { 30f, 45f, 50f };
            for (int k = 0; k < slopes.Length; k++)
                Ramp($"Slope_{slopes[k]:0}deg", new Vector3(24f + k * 4f, 0f, -22f), slopes[k], 6f, 3f, true, $"(3) SLOPE {slopes[k]:0}");

            // 4. 점프 발판 0.5 / 0.9 / 1.1m
            float[] heights = { 0.5f, 0.9f, 1.1f };
            for (int k = 0; k < heights.Length; k++)
            {
                float x = -4f + k * 4f;
                Box($"JumpBlock_{heights[k]:0.0}m", new Vector3(x, heights[k] / 2f, 13f), new Vector3(2.5f, heights[k], 2.5f), k % 2 == 0 ? blockMat : accentMat);
                Label($"(4) {heights[k]:0.0}m", new Vector3(x, 0.02f, 11.2f), flat: true);
            }

            // 5. 점프 거리: 높이 1m 발판 사이 간격 1.5 / 2.5 / 3.5 / 4m. 도움닫기 8m
            float[] gaps = { 1.5f, 2.5f, 3.5f, 4f };
            for (int k = 0; k < gaps.Length; k++)
            {
                float x = -9f + k * 4.5f;
                var lane = Group($"Gap_{gaps[k]:0.0}m");
                Box("Takeoff", new Vector3(x, 0.5f, 24f), new Vector3(3f, 1f, 8f), blockMat, lane);
                Box("EdgeMark", new Vector3(x, 1.005f, 27.9f), new Vector3(3f, 0.01f, 0.2f), accentMat, lane, collider: false);
                Box("Landing", new Vector3(x, 0.5f, 28f + gaps[k] + 2f), new Vector3(3f, 1f, 4f), blockMat, lane);
                Label($"(5) GAP {gaps[k]:0.0}m", new Vector3(x, 1.02f, 21f), flat: true);
            }

            // 6. 코요테 타임: 높이 1.5m 발판, 끝 표시. 20도 경사로 올라간다.
            var coyote = Group("CoyoteLedge");
            Box("Platform", new Vector3(12f, 0.75f, 14f), new Vector3(4f, 1.5f, 8f), blockMat, coyote);
            Box("EdgeMark", new Vector3(12f, 1.505f, 17.9f), new Vector3(4f, 0.01f, 0.2f), accentMat, coyote, collider: false);
            Ramp("CoyoteRamp", new Vector3(12f, 0f, 10f - 1.5f / Mathf.Tan(20f * Mathf.Deg2Rad)), 20f, 1.5f / Mathf.Sin(20f * Mathf.Deg2Rad), 3f, false, null, coyote);
            Label("(6) COYOTE EDGE", new Vector3(12f, 1.52f, 16.5f), flat: true);

            // 7. 긴 벽과 모서리 (L자, 높이 3m)
            var wall = Group("LongWallCorner");
            Box("WallLong", new Vector3(-12f, 1.5f, 0f), new Vector3(0.5f, 3f, 20f), wallMat, wall);
            Box("WallCorner", new Vector3(-7f, 1.5f, 10.25f), new Vector3(10.5f, 3f, 0.5f), wallMat, wall);
            Label("(7) WALL + CORNER", new Vector3(-10f, 0.02f, -2f), flat: true);

            // 8. 좁은 통로 폭 1.0 / 1.2m, 길이 8m
            float[] widths = { 1f, 1.2f };
            for (int k = 0; k < widths.Length; k++)
            {
                float x = -20f - k * 6f;
                var lane = Group($"Corridor_{widths[k]:0.0}m");
                Box("WallL", new Vector3(x - widths[k] / 2f - 0.25f, 1.5f, 4f), new Vector3(0.5f, 3f, 8f), wallMat, lane);
                Box("WallR", new Vector3(x + widths[k] / 2f + 0.25f, 1.5f, 4f), new Vector3(0.5f, 3f, 8f), wallMat, lane);
                Label($"(8) CORRIDOR {widths[k]:0.0}m", new Vector3(x, 0.02f, -0.8f), flat: true);
            }

            // 9. 낮은 천장 1.6m, 폭 3m, 길이 8m
            var tunnel = Group("LowCeiling_1.6m");
            Box("WallL", new Vector3(-35.75f, 0.95f, 4f), new Vector3(0.5f, 1.9f, 8f), wallMat, tunnel);
            Box("WallR", new Vector3(-32.25f, 0.95f, 4f), new Vector3(0.5f, 1.9f, 8f), wallMat, tunnel);
            Box("Ceiling", new Vector3(-34f, 1.75f, 4f), new Vector3(4f, 0.3f, 8f), accentMat, tunnel);
            Label("(9) CEILING 1.6m", new Vector3(-34f, 0.02f, -0.8f), flat: true);

            // 10. 카메라 충돌 확인용 기둥 (지름 0.6m, 높이 4m)
            var pillars = Group("Pillars");
            for (int i = 0; i < 6; i++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                p.name = $"Pillar{i + 1}";
                p.transform.SetParent(pillars, false);
                p.transform.localPosition = new Vector3(-22f - (i % 3) * 3f, 2f, -10f - (i / 3) * 3f);
                p.transform.localScale = new Vector3(0.6f, 2f, 0.6f);
                p.GetComponent<Renderer>().sharedMaterial = wallMat;
                GameObjectUtility.SetStaticEditorFlags(p, StaticEditorFlags.BatchingStatic);
            }
            Label("(10) PILLARS", new Vector3(-25f, 0.02f, -7.5f), flat: true);

            // 11. 바닥 충돌 확인용 큰 계단(0.25m × 10단)과 15도 언덕
            var floorTest = Group("FloorCollision");
            for (int i = 0; i < 10; i++)
            {
                float h = (i + 1) * 0.25f;
                Box($"BigStep{i + 1}", new Vector3(-8f, h / 2f, -26f - i * 0.8f), new Vector3(6f, h, 0.8f), i % 2 == 0 ? blockMat : accentMat, floorTest);
            }
            Ramp("HillUp", new Vector3(2f, 0f, -24f), 15f, 8f, 6f, true, null, floorTest, alongNegativeZ: true);
            Label("(11) FLOOR: STAIRS + HILL", new Vector3(-3f, 0.02f, -22.5f), flat: true);

            // 12. 근접 반투명 확인용 좁은 방 (내부 2.5 × 2.5m, 천장 2.6m, 문 폭 1.2m)
            var room = Group("SmallRoom");
            Vector3 c = new Vector3(-42f, 0f, 12f);
            Box("WallBack", c + new Vector3(0, 1.3f, 1.5f), new Vector3(3.5f, 2.6f, 0.5f), wallMat, room);
            Box("WallLeft", c + new Vector3(-1.5f, 1.3f, 0f), new Vector3(0.5f, 2.6f, 3.5f), wallMat, room);
            Box("WallRight", c + new Vector3(1.5f, 1.3f, 0f), new Vector3(0.5f, 2.6f, 3.5f), wallMat, room);
            Box("WallFrontL", c + new Vector3(-1.1f, 1.3f, -1.5f), new Vector3(1.3f, 2.6f, 0.5f), wallMat, room);
            Box("WallFrontR", c + new Vector3(1.1f, 1.3f, -1.5f), new Vector3(1.3f, 2.6f, 0.5f), wallMat, room);
            Box("Roof", c + new Vector3(0, 2.7f, 0f), new Vector3(3.5f, 0.2f, 3.5f), accentMat, room);
            Label("(12) SMALL ROOM", c + new Vector3(0, 0.02f, -2.6f), flat: true);

            // 13. 높이 2.25m 식탁 모형과 0.75 / 1.5m 발판
            var table = Group("Table_2.25m");
            Vector3 t = new Vector3(26f, 0f, 14f);
            Box("Top", t + new Vector3(0, 2.2f, 0), new Vector3(3f, 0.1f, 2f), accentMat, table);
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1.35f : 1.35f, sz = i < 2 ? -0.85f : 0.85f;
                Box($"Leg{i + 1}", t + new Vector3(sx, 1.075f, sz), new Vector3(0.15f, 2.15f, 0.15f), wallMat, table);
            }
            Box("Step_0.75m", t + new Vector3(-4.5f, 0.375f, 0), new Vector3(1.2f, 0.75f, 1.2f), blockMat, table);
            Box("Step_1.5m", t + new Vector3(-2.9f, 0.75f, 0), new Vector3(1.2f, 1.5f, 1.2f), blockMat, table);
            Label("(13) TABLE 2.25m", t + new Vector3(-3f, 0.02f, -2f), flat: true);
        }

        static Transform Group(string name)
        {
            var g = new GameObject(name).transform;
            g.SetParent(levelRoot, false);
            return g;
        }

        static GameObject Box(string name, Vector3 center, Vector3 size, Material mat, Transform parent = null, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent != null ? parent : levelRoot, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        /// <summary>시작점에서 +Z(또는 -Z) 방향으로 angle만큼 오르는 경사판. withTopPlatform이면 꼭대기에 발판을 붙인다.</summary>
        static void Ramp(string name, Vector3 start, float angle, float length, float width, bool withTopPlatform, string label,
            Transform parent = null, bool alongNegativeZ = false)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent != null ? parent : levelRoot, false);
            float a = Mathf.Abs(angle) * Mathf.Deg2Rad;
            float dir = alongNegativeZ ? -1f : 1f;
            const float thickness = 0.4f;
            float rise = length * Mathf.Sin(a), run = length * Mathf.Cos(a);
            var rotation = Quaternion.Euler(-Mathf.Abs(angle) * dir, 0f, 0f);
            Vector3 topCenter = start + new Vector3(0f, rise / 2f, dir * run / 2f);
            Vector3 center = topCenter - rotation * Vector3.up * (thickness / 2f);
            var ramp = Box("Ramp", center, new Vector3(width, thickness, length), accentMat, group);
            ramp.transform.localRotation = rotation;
            if (withTopPlatform)
                Box("Top", start + new Vector3(0f, rise / 2f, dir * (run + 1.5f)), new Vector3(width, rise, 3f), blockMat, group);
            if (label != null) Label(label, start + new Vector3(0f, 0.02f, -dir * 1.2f), flat: true);
        }

        static void Label(string text, Vector3 position, bool flat)
        {
            var go = new GameObject("Label " + text);
            go.transform.SetParent(levelRoot, false);
            go.transform.localPosition = position;
            go.transform.localRotation = flat ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = 0.06f;
            tm.fontSize = 48;
            tm.color = new Color(1f, 1f, 1f, 0.9f);
        }

        static Material EnsureMaterial(string name, Color color)
        {
            string path = $"{SceneMaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------------- Utilities

        internal static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) { Debug.LogError($"Field '{field}' not found on {target.GetType().Name}"); return; }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void EnsureFolder(string folder)
        {
            folder = folder.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
