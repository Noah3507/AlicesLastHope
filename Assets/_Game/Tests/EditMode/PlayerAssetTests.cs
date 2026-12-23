using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>실제 프로젝트 에셋(튜닝, 입력, Animator, 프리팹)이 기획 기준과 연결 상태를 유지하는지 검증한다.</summary>
    public sealed class PlayerAssetTests
    {
        const string MovementTuningPath = "Assets/_Game/Data/Player/PlayerMovementTuning.asset";
        const string CameraTuningPath = "Assets/_Game/Data/Player/PlayerCameraTuning.asset";
        const string ControllerPath = "Assets/_Game/Animation/Player/PlayerLocomotion.controller";
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player/Player.prefab";
        const string RigPrefabPath = "Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab";
        const string ScenePath = "Assets/_Game/Scenes/Dev/PlayerMovementTest.unity";

        [Test]
        public void MovementTuningAsset_MatchesApprovedValuesAndIsValid()
        {
            var t = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(MovementTuningPath);
            Assert.That(t, Is.Not.Null);
            Assert.That(t.Validate(), Is.Empty);
            Assert.That(t.walkSpeed, Is.EqualTo(3.5f));
            Assert.That(t.runSpeed, Is.EqualTo(6f));
            Assert.That(t.walkAccelTime, Is.EqualTo(0.05f));
            Assert.That(t.turn180Time, Is.EqualTo(0.1f));
            Assert.That(t.jumpHeight, Is.EqualTo(1f));
            Assert.That(t.jumpAirTime, Is.EqualTo(0.6f));
            Assert.That(t.coyoteTime, Is.EqualTo(0.1f));
            Assert.That(t.airAccelRatio, Is.EqualTo(0.5f));
            Assert.That(t.airStandingMaxSpeed, Is.EqualTo(3.5f));
            Assert.That(t.height, Is.EqualTo(AliceHeight), "DD-028: 165cm replaces the 1127 spec's temporary 1.4");
        }

        /// <summary>최종 앨리스 신장 m (DD-028, 아트 담당자 답변). 기존 1127 명세 1.4칸은 초기 임시값.</summary>
        const float AliceHeight = 1.65f;

        static readonly string[] MovementTuningAssets =
        {
            "Assets/_Game/Data/Player/PlayerMovementTuning.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Balanced.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_Smooth.asset",
            "Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset",
        };

        [Test]
        public void AllMovementPresets_ShareTheSameCapsule()
        {
            // 조작감 프리셋을 바꿔도 몸 크기는 바뀌지 않아야 한다(F-키 프리셋 전환 시 캡슐이 바뀌면 시각 모델과 어긋난다).
            foreach (var path in MovementTuningAssets)
            {
                var t = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>(path);
                Assert.That(t, Is.Not.Null, path);
                Assert.That(t.height, Is.EqualTo(AliceHeight), path);
                Assert.That(t.radius, Is.EqualTo(0.25f), path);
                Assert.That(t.skinWidth, Is.EqualTo(0.025f), path);
                Assert.That(t.stepOffset, Is.EqualTo(0.3f), path);
                Assert.That(t.Validate(), Is.Empty, path);
            }
        }

        [Test]
        public void PlayerPrefab_CapsuleMatchesTuning_FeetAtOrigin()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var cc = prefab.GetComponent<CharacterController>();
            Assert.That(cc.height, Is.EqualTo(AliceHeight).Within(1e-4f));
            Assert.That(cc.radius, Is.EqualTo(0.25f).Within(1e-4f));
            // 캡슐 바닥(중심 - 높이/2)이 발(원점)보다 skin width만큼 위: CharacterController가 skin만큼 띄워 서므로 시각 모델 발이 지면에 닿는다.
            Assert.That(cc.center.y - cc.height * 0.5f, Is.EqualTo(cc.skinWidth).Within(1e-4f));
        }

        [Test]
        public void PlayerPrefab_UsesDevelopmentBaselinePresetD()
        {
            // DD-018: 사용자 직접 플레이 후 D를 개발 기준값으로 채택. 기획 원본(A)은 MovementTuningPath에 보존한다.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var d = AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>("Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset");
            Assert.That(d, Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerController>().Tuning, Is.SameAs(d));
            Assert.That(d.Validate(), Is.Empty);
            Assert.That(d.walkSpeed, Is.EqualTo(1.6f), "Step 16-1 final choice A");
            Assert.That(d.airStandingMaxSpeed, Is.EqualTo(3.5f), "air control unchanged");
            Assert.That(d.runSpeed, Is.EqualTo(6f));
            Assert.That(d.walkAccelTime, Is.EqualTo(0.14f).Within(1e-5f));
            Assert.That(d.walkDecelTime, Is.EqualTo(0.16f).Within(1e-5f));
            Assert.That(d.turn180Time, Is.EqualTo(0.22f).Within(1e-5f));
            Assert.That(d.moveDirectionFollowsFacing, Is.False);
            Assert.That(d.jumpHeight, Is.EqualTo(1f));
            Assert.That(d.jumpAirTime, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(d.useIndependentAirAcceleration, Is.True);
            Assert.That(d.AirAcceleration, Is.EqualTo(35f).Within(1e-3f));
            Assert.That(d.coyoteTime, Is.EqualTo(0.1f));
            Assert.That(d.groundSnapDistance, Is.EqualTo(0.35f).Within(1e-5f));
        }

        [Test]
        public void TestScene_StartsWithPresetDAtNormalSensitivity()
        {
            // 이미 열려 있으면 그대로 읽고 닫지 않는다(작업 중인 씬 보존).
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            bool openedHere = !scene.isLoaded;
            if (openedHere) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                PlayerController player = null;
                AlicesLastHope.PlayerCamera.PlayerCameraController cam = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    player ??= root.GetComponentInChildren<PlayerController>(true);
                    cam ??= root.GetComponentInChildren<AlicesLastHope.PlayerCamera.PlayerCameraController>(true);
                }
                Assert.That(player, Is.Not.Null);
                Assert.That(player.Tuning.name, Is.EqualTo("PlayerMovementTuning_CandidateD"));
                Assert.That(cam, Is.Not.Null);
                Assert.That(cam.SensitivityScale, Is.EqualTo(1f));
                Assert.That(cam.Tuning.collisionPullInTime, Is.EqualTo(0f));
            }
            finally { if (openedHere) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void CameraTuningAsset_MatchesApprovedValues()
        {
            var t = AssetDatabase.LoadAssetAtPath<PlayerCameraTuning>(CameraTuningPath);
            Assert.That(t, Is.Not.Null);
            Assert.That(t.pivotHeight, Is.EqualTo(1.2f)); // DD-029
            Assert.That(t.distance, Is.EqualTo(3.2f)); // Step 16 2차 검수(이전 4)
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            Assert.That(rig.GetComponentsInChildren<CameraHitShake>(true).Length, Is.EqualTo(1), "one hit shake on the camera rig");
            Assert.That(t.minPitch, Is.EqualTo(-10f));
            Assert.That(t.maxPitch, Is.EqualTo(60f));
            Assert.That(t.defaultPitch, Is.EqualTo(15f));
            Assert.That(t.recenterTime, Is.EqualTo(0.2f));
            Assert.That(t.fadeStartDistance, Is.EqualTo(1f));
            Assert.That(t.fadeFullDistance, Is.LessThan(t.fadeStartDistance));
            Assert.That(t.collisionRadius, Is.GreaterThan(0f));
        }

        [Test]
        public void InputActions_ContainPlayerActionsAndRecenterOnMiddleButton()
        {
            var actions = InputSystem.actions;
            Assert.That(actions, Is.Not.Null, "Project-wide input actions are not assigned.");
            foreach (var name in new[] { "Player/Move", "Player/Look", "Player/Sprint", "Player/Jump", "Player/RecenterCamera" })
                Assert.That(actions.FindAction(name), Is.Not.Null, name);
            var recenter = actions.FindAction("Player/RecenterCamera");
            Assert.That(recenter.bindings.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(recenter.bindings[0].path, Is.EqualTo("<Mouse>/middleButton"));
            Assert.That(actions.FindAction("Player/Jump").bindings[0].path, Is.EqualTo("<Keyboard>/space"));
        }

        [Test]
        public void AnimatorController_HasDocumentedParametersAndStates()
        {
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.That(ac, Is.Not.Null);
            void Param(string n, AnimatorControllerParameterType type) =>
                Assert.That(System.Array.Exists(ac.parameters, p => p.name == n && p.type == type), n);
            Param("Speed", AnimatorControllerParameterType.Float);
            Param("Grounded", AnimatorControllerParameterType.Bool);
            Param("VerticalSpeed", AnimatorControllerParameterType.Float);
            Param("Jump", AnimatorControllerParameterType.Trigger);
            var states = ac.layers[0].stateMachine.states;
            foreach (var n in new[] { "Locomotion", "JumpStart", "Airborne", "Land" })
                Assert.That(System.Array.Exists(states, s => s.state.name == n), n);
            foreach (var s in states)
                Assert.That(s.state.motion, Is.Not.Null, s.state.name + " has no motion");
        }

        [Test]
        public void PlayerPrefab_HasSeparatedPhysicsCameraPivotAndVisual()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.CompareTag("Player"));
            Assert.That(prefab.GetComponent<CharacterController>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerController>().Tuning, Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerInputReader>(), Is.Not.Null);

            var pivot = prefab.transform.Find("CameraPivot");
            Assert.That(pivot, Is.Not.Null);
            Assert.That(pivot.localPosition, Is.EqualTo(new Vector3(0f, 1.2f, 0f))); // DD-029 회전 중심 1.2m

            var visual = prefab.transform.Find("Visual");
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.GetComponent<PlayerAnimatorBridge>(), Is.Not.Null);
            Assert.That(visual.GetComponent<CameraProximityFade>(), Is.Not.Null);
            var animator = visual.GetComponentInChildren<Animator>();
            Assert.That(animator, Is.Not.Null);
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
            // Step 8: 정식 앨리스는 Generic 리그(적용 명세 7장, Q-003 해결). 임시 Quaternius 모델은 Humanoid였다.
            Assert.That(animator.avatar != null && animator.avatar.isValid && !animator.avatar.isHuman);
            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate));
            Assert.That(visual.GetComponentsInChildren<Animator>(true).Length, Is.EqualTo(1), "one visual model only");
            Assert.That(prefab.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(1), "Only the CharacterController collider is expected.");
        }

        [Test]
        public void PlayerPrefab_VisualHeightMatchesCapsule()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var instance = Object.Instantiate(prefab);
            try
            {
                var bounds = new Bounds();
                bool first = true;
                foreach (var r in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (r.name == "Teaspoon") continue; // 손에 든 무기는 키 계산에서 뺀다(Step 8, 숨김 상태)
                    // 바인드 포즈 메시 기준 높이
                    var mesh = new Mesh();
                    r.BakeMesh(mesh, true);
                    foreach (var v in mesh.vertices)
                    {
                        var w = r.transform.TransformPoint(v);
                        if (first) { bounds = new Bounds(w, Vector3.zero); first = false; } else bounds.Encapsulate(w);
                    }
                    Object.DestroyImmediate(mesh);
                }
                var cc = instance.GetComponent<CharacterController>();
                TestContext.WriteLine($"visual min y {bounds.min.y:F3}, max y {bounds.max.y:F3}, capsule height {cc.height:F3}");
                Assert.That(bounds.max.y, Is.EqualTo(AliceHeight).Within(0.05f));
                Assert.That(bounds.max.y, Is.EqualTo(cc.height).Within(0.05f));
                Assert.That(bounds.min.y, Is.EqualTo(0f).Within(0.03f));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void CameraRigPrefab_HasCinemachineSetup()
        {
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.GetComponentInChildren<Camera>(), Is.Not.Null);
            Assert.That(rig.GetComponentInChildren<Unity.Cinemachine.CinemachineBrain>(), Is.Not.Null);
            Assert.That(rig.GetComponentInChildren<Unity.Cinemachine.CinemachineOrbitalFollow>(), Is.Not.Null);
            Assert.That(rig.GetComponentInChildren<Unity.Cinemachine.CinemachineDeoccluder>(), Is.Not.Null);
            Assert.That(rig.GetComponentInChildren<PlayerCameraController>().Tuning, Is.Not.Null);
        }

        [Test]
        public void TestScene_ExistsAndIsNotInBuildSettings()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath), Is.Not.Null);
            foreach (var s in EditorBuildSettings.scenes)
                Assert.That(s.path, Is.Not.EqualTo(ScenePath));
        }
    }
}
