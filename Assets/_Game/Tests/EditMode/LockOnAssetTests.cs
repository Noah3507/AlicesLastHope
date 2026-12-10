using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>락온 데이터·프리팹 구성·입력 액션·개발 씬 검증.</summary>
    public sealed class LockOnAssetTests
    {
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player/Player.prefab";
        const string RigPrefabPath = "Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab";
        const string TuningPath = "Assets/_Game/Data/LockOn/LockOnTuning.asset";
        const string NormalPath = "Assets/_Game/Data/LockOn/LockOnProfile_NormalEnemy.asset";
        const string BossPath = "Assets/_Game/Data/LockOn/LockOnProfile_UnicornBoss_Temp.asset";
        const string ScenePath = "Assets/_Game/Scenes/Dev/LockOnTest.unity";

        [Test]
        public void Profiles_MatchPlannerAnswerAndTempPolicy()
        {
            var normal = AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>(NormalPath);
            var boss = AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>(BossPath);
            Assert.That(normal, Is.Not.Null);
            Assert.That(boss, Is.Not.Null);
            Assert.That(normal.useInitialDistanceLimit && normal.initialLockDistance == 10f, Is.True);
            Assert.That(normal.useDistanceRelease && normal.releaseDistance == 15f && normal.releaseTime == 3f, Is.True);
            Assert.That(normal.occlusionReleaseTime, Is.EqualTo(2f));
            Assert.That(normal.requireOnScreenForInitialLock, Is.True);
            Assert.That(normal.Validate(), Is.Empty);
            // [기획자 답변 2026-12-10] 유니콘: 거리 제한 없음, 카메라 6m(임시). 화면 밖 허용은 임시(Q-026).
            Assert.That(boss.useInitialDistanceLimit, Is.False);
            Assert.That(boss.useDistanceRelease, Is.False);
            Assert.That(boss.cameraRadius, Is.EqualTo(6f));
            Assert.That(boss.occlusionReleaseTime, Is.EqualTo(2f));
            Assert.That(boss.Validate(), Is.Empty);
            var tuning = AssetDatabase.LoadAssetAtPath<LockOnTuning>(TuningPath);
            Assert.That(tuning, Is.Not.Null);
            Assert.That(tuning.enterTime, Is.EqualTo(0.2f));
        }

        [Test]
        public void PlayerPrefab_HasLockOnLinkedToInput_AndStillOneCollider()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var lockOn = prefab.GetComponent<PlayerLockOn>();
            Assert.That(lockOn, Is.Not.Null);
            Assert.That(new SerializedObject(lockOn).FindProperty("tuning").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<LockOnTuning>(TuningPath)));
            var reader = prefab.GetComponent<PlayerInputReader>();
            Assert.That(new SerializedObject(reader).FindProperty("lockOn").objectReferenceValue, Is.SameAs(lockOn));
            Assert.That(prefab.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(1));
        }

        [Test]
        public void CameraRig_HasOneOverlayMarker_WithoutRaycasterOrEventSystem()
        {
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            var markers = rig.GetComponentsInChildren<LockOnMarker>(true);
            Assert.That(markers.Length, Is.EqualTo(1));
            var canvas = markers[0].GetComponent<Canvas>();
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            var scaler = markers[0].GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution.y, Is.EqualTo(1080f));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(1f));
            Assert.That(rig.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1));
            Assert.That(rig.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
            Assert.That(rig.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty);
            foreach (var g in rig.GetComponentsInChildren<Graphic>(true)) Assert.That(g.raycastTarget, Is.False);
            var so = new SerializedObject(markers[0]);
            Assert.That(so.FindProperty("cameraController").objectReferenceValue, Is.SameAs(rig.GetComponentInChildren<PlayerCameraController>(true)));
            Assert.That(so.FindProperty("image").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void InputActions_SwitchTargetOnScrollY_RecenterKeptOnMiddle()
        {
            var actions = InputSystem.actions;
            var sw = actions.FindAction("Player/SwitchTarget");
            Assert.That(sw, Is.Not.Null);
            Assert.That(sw.bindings.Count, Is.EqualTo(1));
            Assert.That(sw.bindings[0].path, Is.EqualTo("<Mouse>/scroll/y"));
            Assert.That(actions.FindAction("Player/RecenterCamera").bindings[0].path, Is.EqualTo("<Mouse>/middleButton"));
        }

        [Test]
        public void LockOnTestScene_HasEighteenZonesAndIsNotInBuildSettings()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath), Is.Not.Null);
            foreach (var s in EditorBuildSettings.scenes) Assert.That(s.path, Is.Not.EqualTo(ScenePath));
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                AlicesLastHope.Dev.DevLockOnTestControls controls = null;
                int targets = 0;
                foreach (var root in scene.GetRootGameObjects())
                {
                    controls ??= root.GetComponentInChildren<AlicesLastHope.Dev.DevLockOnTestControls>(true);
                    targets += root.GetComponentsInChildren<LockOnTarget>(true).Length;
                }
                Assert.That(controls, Is.Not.Null);
                Assert.That(controls.Zones.Count, Is.EqualTo(18));
                foreach (var z in controls.Zones) Assert.That(z.spawn, Is.Not.Null, z.name);
                Assert.That(targets, Is.GreaterThanOrEqualTo(18));
            }
            finally
            {
                if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
