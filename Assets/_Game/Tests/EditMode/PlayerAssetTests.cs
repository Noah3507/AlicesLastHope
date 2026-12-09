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
            Assert.That(t.height, Is.EqualTo(1.4f));
        }

        [Test]
        public void CameraTuningAsset_MatchesApprovedValues()
        {
            var t = AssetDatabase.LoadAssetAtPath<PlayerCameraTuning>(CameraTuningPath);
            Assert.That(t, Is.Not.Null);
            Assert.That(t.pivotHeight, Is.EqualTo(1f));
            Assert.That(t.distance, Is.EqualTo(4f));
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
            Assert.That(pivot.localPosition, Is.EqualTo(new Vector3(0f, 1f, 0f)));

            var visual = prefab.transform.Find("Visual");
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.GetComponent<PlayerAnimatorBridge>(), Is.Not.Null);
            Assert.That(visual.GetComponent<CameraProximityFade>(), Is.Not.Null);
            var animator = visual.GetComponentInChildren<Animator>();
            Assert.That(animator, Is.Not.Null);
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
            Assert.That(animator.avatar != null && animator.avatar.isHuman && animator.avatar.isValid);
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
                Assert.That(bounds.max.y, Is.EqualTo(1.4f).Within(0.05f));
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
