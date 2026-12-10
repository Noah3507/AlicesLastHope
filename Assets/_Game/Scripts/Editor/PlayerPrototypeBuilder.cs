using System.Collections.Generic;
using System.IO;
using AlicesLastHope.Dev;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using Unity.Cinemachine;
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
        public const string ModelPath = "Assets/ThirdParty/Quaternius/UniversalAnimationLibrary/UAL1_Standard.fbx";
        public const string MovementTuningPath = "Assets/_Game/Data/Player/PlayerMovementTuning.asset";
        public const string CameraTuningPath = "Assets/_Game/Data/Player/PlayerCameraTuning.asset";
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

        // 원본 클립을 Root Motion 버전 GLB에서 측정한 원본 스케일(키 약 1.83m)의 루트 이동 속도 m/s.
        // Walk_Loop 1.3m/1.333s, Jog_Fwd_Loop 5.0m/0.933s, Sprint_Loop 5.5m/0.667s.
        const float WalkClipSpeedAtSourceScale = 0.975f;
        const float JogClipSpeedAtSourceScale = 5.357f;
        const float SprintClipSpeedAtSourceScale = 8.25f;

        static readonly (string name, bool loop)[] Clips =
        {
            ("Idle_Loop", true), ("Walk_Loop", true), ("Jog_Fwd_Loop", true), ("Sprint_Loop", true),
            ("Jump_Start", false), ("Jump_Loop", true), ("Jump_Land", false),
        };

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
            var player = BuildPlayerPrefab(overwrite, defaultMovement, cameraTuning, controller, log);
            var rig = BuildCameraRigPrefab(overwrite, cameraTuning, log);
            BuildTestScene(overwrite, player, rig, log);
            LockOnTestBuilder.BuildScene(overwrite, player, rig, log);
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayerPrototypeBuilder]\n" + log);
            return log.ToString();
        }

        // ---------------------------------------------------------------- Model import

        /// <summary>Humanoid 아바타와 사용할 클립만 가져오도록 FBX 임포트 설정을 맞춘다. 클립은 제자리(in-place)로 굽는다.</summary>
        public static void ConfigureModelImport(System.Text.StringBuilder log)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) { log.AppendLine("Model not found: " + ModelPath); return; }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;

            var defaults = importer.defaultClipAnimations;
            var clips = new List<ModelImporterClipAnimation>();
            foreach (var (name, loop) in Clips)
            {
                var source = System.Array.Find(defaults, c => c.takeName.EndsWith("|" + name) || c.takeName == name);
                if (source == null) { log.AppendLine("Clip missing in FBX: " + name); continue; }
                source.name = name;
                source.loopTime = loop;
                source.loopPose = false;
                source.lockRootRotation = true;
                source.keepOriginalOrientation = true;
                source.lockRootHeightY = true;
                source.keepOriginalPositionY = false;
                source.heightFromFeet = true;
                source.lockRootPositionXZ = true;
                source.keepOriginalPositionXZ = true;
                clips.Add(source);
            }
            importer.clipAnimations = clips.ToArray();
            importer.SaveAndReimport();
            log.AppendLine($"Model import: Humanoid, {clips.Count} clips");
        }

        static AnimationClip LoadClip(string name)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is AnimationClip c && c.name == name) return c;
            return null;
        }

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
        /// 확정 기획값이 아니다(Q-020, Q-023). 이미 있으면 보존한다.
        /// </summary>
        static void EnsureCandidatePreset(System.Text.StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(CandidatePresetPath) != null) { log.AppendLine("Kept " + CandidatePresetPath); return; }
            EnsureFolder(Path.GetDirectoryName(CandidatePresetPath));
            var t = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            t.walkAccelTime = 0.10f;
            t.walkDecelTime = 0.12f;
            t.turn180Time = 0.18f;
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
        /// 시각 모델 스케일에서 클립 원래 이동 속도. Blend Tree가 실제 이동 속도에 맞춰 재생 속도를 조정하는 데 쓴다.
        /// </summary>
        public static float VisualScale => VisualHeight / SourceModelHeight();

        public static AnimatorController BuildAnimatorController(bool overwrite, System.Text.StringBuilder log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (existing != null && !overwrite) { log.AppendLine("Kept " + ControllerPath); return existing; }
            EnsureFolder(Path.GetDirectoryName(ControllerPath));
            if (existing != null) AssetDatabase.DeleteAsset(ControllerPath);

            var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ac.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);

            var sm = ac.layers[0].stateMachine;
            float scale = VisualScale;

            var tree = new BlendTree { name = "Locomotion", blendParameter = "Speed", blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(tree, ac);
            var blend = LocomotionBlend(scale);
            string[] clips = { "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop" };
            var children = new ChildMotion[clips.Length];
            for (int i = 0; i < clips.Length; i++)
                children[i] = new ChildMotion { motion = LoadClip(clips[i]), threshold = blend[i].threshold, timeScale = blend[i].timeScale };
            tree.children = children;
            float walkNative = WalkClipSpeedAtSourceScale * scale, jogNative = JogClipSpeedAtSourceScale * scale, sprintNative = SprintClipSpeedAtSourceScale * scale;

            var locomotion = sm.AddState("Locomotion", new Vector3(300, 100));
            locomotion.motion = tree;
            var jumpStart = sm.AddState("JumpStart", new Vector3(300, -50));
            jumpStart.motion = LoadClip("Jump_Start");
            var airborne = sm.AddState("Airborne", new Vector3(600, 0));
            airborne.motion = LoadClip("Jump_Loop");
            var land = sm.AddState("Land", new Vector3(600, 150));
            land.motion = LoadClip("Jump_Land");
            sm.defaultState = locomotion;

            var anyJump = sm.AddAnyStateTransition(jumpStart);
            anyJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            Setup(anyJump, 0.05f, false);
            anyJump.canTransitionToSelf = false;

            var startToAir = jumpStart.AddTransition(airborne);
            Setup(startToAir, 0.15f, true, 0.3f);

            var locoToAir = locomotion.AddTransition(airborne);
            locoToAir.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            Setup(locoToAir, 0.15f, false);

            foreach (var from in new[] { airborne, jumpStart })
            {
                var toLand = from.AddTransition(land);
                toLand.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                toLand.AddCondition(AnimatorConditionMode.Less, 0.5f, "Speed");
                Setup(toLand, 0.05f, false);
                var toMove = from.AddTransition(locomotion);
                toMove.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                toMove.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed");
                Setup(toMove, 0.15f, false);
            }

            var landDone = land.AddTransition(locomotion);
            Setup(landDone, 0.2f, true, 0.45f);
            var landMove = land.AddTransition(locomotion);
            landMove.AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed");
            Setup(landMove, 0.1f, false);
            var landFall = land.AddTransition(airborne);
            landFall.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            Setup(landFall, 0.1f, false);

            EditorUtility.SetDirty(ac);
            log.AppendLine($"Built {ControllerPath} (visual scale {scale:F3}, walk/jog/sprint native {walkNative:F2}/{jogNative:F2}/{sprintNative:F2} m/s)");
            return ac;
        }

        /// <summary>
        /// Locomotion Blend Tree의 Idle/Walk/Jog/Sprint 임계값과 재생 속도. 시각 모델 스케일이 바뀌면 클립 보폭이 바뀌므로 발이 미끄러지지 않게 다시 계산한다.
        /// 게임의 걷기(3.5m/s)는 원본 Jog 클립을 재생 속도로 맞춰 쓴다. Walk_Loop는 원래 속도가 0.75m/s 수준이라 너무 느리다.
        /// </summary>
        static (float threshold, float timeScale)[] LocomotionBlend(float scale)
        {
            var movement = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            try
            {
                return new[]
                {
                    (0f, 1f),
                    (WalkClipSpeedAtSourceScale * scale, 1f),
                    (movement.walkSpeed, movement.walkSpeed / (JogClipSpeedAtSourceScale * scale)),
                    (movement.runSpeed, movement.runSpeed / (SprintClipSpeedAtSourceScale * scale)),
                };
            }
            finally { Object.DestroyImmediate(movement); }
        }

        [MenuItem("AlicesLastHope/Dev/Player Prototype/Apply Visual Height")]
        static void ApplyVisualHeightMenu() => Debug.Log("[PlayerPrototypeBuilder] " + ApplyVisualHeight());

        /// <summary>
        /// 신장 기준(DD-028, DD-029)을 기존 Player.prefab에 반영한다: 캡슐(이동 튜닝 데이터), CameraPivot(카메라 튜닝 데이터),
        /// Visual 스케일(<see cref="VisualHeight"/>), Animator Blend Tree 재생 속도. 프리팹·컨트롤러·씬을 다시 만들지 않으며, 이미 맞으면 아무것도 바꾸지 않는다.
        /// </summary>
        public static string ApplyVisualHeight()
        {
            var log = new System.Text.StringBuilder();
            float scale = VisualScale;
            var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                bool dirty = false;
                // 프리팹에 저장된 캡슐 값도 튜닝 데이터에 맞춘다(실행 중에는 PlayerController가 매번 튜닝 값을 적용한다).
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
                // 카메라 회전 중심도 카메라 튜닝 데이터에 맞춘다(DD-029). 실행 중에는 PlayerCameraController가 튜닝 값을 다시 적용한다.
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

            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var state = ac == null ? null : System.Array.Find(ac.layers[0].stateMachine.states, s => s.state.name == "Locomotion").state;
            if (state?.motion is BlendTree tree && tree.children.Length == 4)
            {
                var blend = LocomotionBlend(scale);
                var children = tree.children;
                bool changed = false;
                for (int i = 0; i < children.Length; i++)
                {
                    if (Mathf.Abs(children[i].threshold - blend[i].threshold) < 1e-5f && Mathf.Abs(children[i].timeScale - blend[i].timeScale) < 1e-5f) continue;
                    log.AppendLine($"Blend {children[i].motion?.name}: threshold {children[i].threshold:F3} -> {blend[i].threshold:F3}, speed {children[i].timeScale:F3} -> {blend[i].timeScale:F3}");
                    children[i].threshold = blend[i].threshold;
                    children[i].timeScale = blend[i].timeScale;
                    changed = true;
                }
                if (changed) { tree.children = children; EditorUtility.SetDirty(tree); EditorUtility.SetDirty(ac); }
                else log.AppendLine("Blend tree already matches visual scale");
            }
            else log.AppendLine("Locomotion blend tree not found in " + ControllerPath);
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

        static float SourceModelHeight()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            float top = 0f;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) top = Mathf.Max(top, r.bounds.max.y);
            return top > 0.01f ? top : 1f;
        }

        /// <summary>바인드 포즈에서 발→발가락 방향으로 모델이 바라보는 방향을 구한다.</summary>
        static float SourceFacingYaw(GameObject modelInstance)
        {
            var animator = modelInstance.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return 0f;
            var foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var toes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            if (foot == null || toes == null) return 0f;
            Vector3 forward = toes.position - foot.position;
            forward.y = 0f;
            return forward.sqrMagnitude < 1e-6f ? 0f : LocomotionMath.YawOf(forward);
        }

        // ---------------------------------------------------------------- Prefabs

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
            float scale = VisualScale;
            visual.localScale = Vector3.one * scale;

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visual);
            model.name = "Model_QuaterniusMannequin";
            float facing = SourceFacingYaw(model);
            model.transform.localRotation = Quaternion.Euler(0f, -facing, 0f);
            var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var bridge = visual.gameObject.AddComponent<PlayerAnimatorBridge>();
            SetRef(bridge, "controller", pc);
            SetRef(bridge, "animator", animator);
            var fade = visual.gameObject.AddComponent<CameraProximityFade>();
            SetRef(fade, "tuning", cameraTuning);
            SetRef(fade, "pivot", pivot);
            AddStepSmoother(root);
            LockOnTestBuilder.EnsurePlayerLockOn(root, log);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            log.AppendLine($"Built {PlayerPrefabPath} (visual scale {scale:F3}, model facing correction {-facing:F1} deg)");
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
