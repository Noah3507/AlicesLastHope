using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 태엽 인형 돌진 시험용 복사본(Animator Controller, 조정 데이터, 프리팹, 씬)을 만든다.
    /// 원본 BabyDoll 프리팹, BabyDollTuning, CombatTest 씬과 패링 시험 파일은 바꾸지 않는다. 이미 있는 복사본은 덮어쓰지 않는다. Build Settings에도 넣지 않는다.
    /// </summary>
    public static partial class WindupChargeTestBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest_WindupCharge.unity";
        public const string PrefabPath = "Assets/_Game/Prefabs/Enemies/WindupDoll_ChargeTest.prefab";
        public const string ChargeTuningPath = "Assets/_Game/Data/Enemies/WindupChargeTuning.asset";
        public const string DollTuningPath = "Assets/_Game/Data/Enemies/BabyDollTuning_ChargeTest.asset";
        const string Art = "Assets/_Game/Art/Characters/WindupDoll";
        const string ControllerPath = Art + "/WindupDoll.controller";
        const string TestDollName = "Baby Flat";
        /// <summary>시험용 인형 HP [초안]. 돌진을 여러 번 볼 수 있게 높인다.</summary>
        const int TestDollHealth = 200;
        /// <summary>돌진이 길어지도록 넓힌 감지, 놓침 거리 m [초안]. 이 시험용 복사본에만 쓴다(원본 6 / 10).</summary>
        const float DetectRange = 10f, LoseRange = 14f;
        /// <summary>시작 위치: 인형에서 7.2m 앞. Play를 누르면 바로 감지된다.</summary>
        static readonly Vector3 Start = new Vector3(-8f, 0f, 8.8f);
        static readonly (string state, bool loop)[] Clips =
        {
            (WindupChargeMover.WindState, false), (WindupChargeMover.RushState, true), (WindupChargeMover.HopState, true),
            (WindupChargeMover.WobbleState, true), (WindupChargeMover.BrakeState, false), (WindupChargeMover.DizzyState, true),
        };

        [MenuItem("AlicesLastHope/Dev/Enemies/Create Or Open Windup Charge Test Scene")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[WindupChargeTestBuilder] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string result = Build();
            if (result.StartsWith("Stopped")) Debug.LogError("[WindupChargeTestBuilder] " + result);
            else Debug.Log("[WindupChargeTestBuilder] " + result);
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                return "Opened existing " + ScenePath;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CombatTestBuilder.ScenePath) == null) return "Stopped: missing " + CombatTestBuilder.ScenePath;
            var prefab = EnsurePrefab();
            if (prefab == null) return "Stopped: test assets could not be created (see the messages above).";
            AssetDatabase.SaveAssets();
            if (!AssetDatabase.CopyAsset(CombatTestBuilder.ScenePath, ScenePath)) return "Stopped: could not copy the CombatTest scene.";
            var scene = EditorSceneManager.OpenScene(ScenePath);
            string error = SetUpScene(scene, prefab);
            if (error != null)
            {
                // 반쯤 만든 복사본을 남기면 다음에 '이미 있음'으로 열리므로 지운다.
                EditorSceneManager.OpenScene(CombatTestBuilder.ScenePath);
                AssetDatabase.DeleteAsset(ScenePath);
                return "Stopped: " + error;
            }
            EditorSceneManager.SaveScene(scene);
            return "Created " + ScenePath + ". Press Play to test.";
        }

        static string SetUpScene(Scene scene, GameObject prefab)
        {
            var roots = scene.GetRootGameObjects();
            var player = roots.Select(r => r.GetComponentInChildren<PlayerController>()).FirstOrDefault(p => p != null);
            var dollTools = roots.Select(r => r.GetComponentInChildren<DevBabyDollTools>()).FirstOrDefault(t => t != null);
            var combatTools = roots.Select(r => r.GetComponentInChildren<DevCombatTestTools>()).FirstOrDefault(t => t != null);
            var dolls = roots.FirstOrDefault(r => r.name == "BabyDolls");
            var original = dolls != null ? dolls.transform.Find(TestDollName) : null;
            if (player == null || dollTools == null || combatTools == null || original == null) return "CombatTest does not have the expected player, DevTools or '" + TestDollName + "'.";

            // 인형 1마리만 남긴다: 같은 자리에 태엽 인형을 놓고 나머지 인형과 오뚝이는 뺀다.
            var doll = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            doll.name = TestDollName;
            doll.transform.SetPositionAndRotation(original.position, original.rotation);
            foreach (Transform child in dolls.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            doll.transform.SetParent(dolls.transform, true);
            var tumblers = roots.FirstOrDefault(r => r.name == "Tumblers");
            if (tumblers != null) tumblers.SetActive(false);
            var tumblerTools = combatTools.GetComponent<DevTumblerTools>();
            if (tumblerTools != null) tumblerTools.enabled = false;

            var health = player.GetComponent<PlayerHealth>();
            dollTools.Configure(prefab, health, combatTools);
            EditorUtility.SetDirty(dollTools);
            combatTools.gameObject.AddComponent<DevWindupChargeTools>();

            AddParryToScene(player.gameObject, combatTools.gameObject, health);

            Vector3 move = Start - player.transform.position;
            player.transform.position = Start;
            PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
            var spawn = roots.FirstOrDefault(r => r.name == "Spawn");
            if (spawn != null) spawn.transform.SetPositionAndRotation(Start, Quaternion.identity);
            var camera = roots.FirstOrDefault(r => r != player.gameObject && r.GetComponentInChildren<PlayerCamera.PlayerCameraController>() != null);
            if (camera != null) { camera.transform.position += move; PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform); }
            EditorSceneManager.MarkSceneDirty(scene);
            return null;
        }

        // 패링 연결(WindupChargeTestBuilder.Parry.cs). 그 파일이 없으면 패링 없이 만든다.
        static partial void AddParryToScene(GameObject player, GameObject tools, PlayerHealth health);
        static partial void AddParryToDoll(GameObject doll);

        static GameObject EnsurePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            var animatorController = EnsureController();
            if (animatorController == null) return null;
            var charge = AssetDatabase.LoadAssetAtPath<WindupChargeTuning>(ChargeTuningPath);
            if (charge == null)
            {
                charge = ScriptableObject.CreateInstance<WindupChargeTuning>();
                AssetDatabase.CreateAsset(charge, ChargeTuningPath);
            }
            var tuning = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(DollTuningPath);
            if (tuning == null)
            {
                if (!AssetDatabase.CopyAsset(BabyDollBuilder.TuningPath, DollTuningPath)) { Debug.LogError("[WindupChargeTestBuilder] could not copy " + BabyDollBuilder.TuningPath); return null; }
                tuning = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(DollTuningPath);
                tuning.maxHealth = TestDollHealth;
                tuning.detectRange = DetectRange;
                tuning.loseRange = LoseRange;
                EditorUtility.SetDirty(tuning);
            }
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.PrefabPath, PrefabPath)) { Debug.LogError("[WindupChargeTestBuilder] could not copy " + BabyDollBuilder.PrefabPath); return null; }
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            bool ok = false;
            try
            {
                var animator = root.GetComponentInChildren<Animator>();
                var spine = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spine2");
                if (animator == null || spine == null) Debug.LogError("[WindupChargeTestBuilder] Animator or 'Spine2' not found in " + PrefabPath);
                else
                {
                    animator.runtimeAnimatorController = animatorController;
                    root.GetComponent<BabyDollController>().Configure(tuning);
                    AddParryToDoll(root);
                    root.AddComponent<WindupChargeMover>().Configure(charge);
                    if (!WindupKeyBuilder.TryAttach(root.transform, spine)) AddTemporaryKey(root.transform, spine);
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    ok = true;
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            if (ok) return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            AssetDatabase.DeleteAsset(PrefabPath);
            return null;
        }

        /// <summary>임시 태엽(기본 도형). 3D 태엽 파일이 없을 때만 쓴다(<see cref="WindupKeyBuilder"/>). 로컬 +Z가 회전축이다.</summary>
        static void AddTemporaryKey(Transform root, Transform spine)
        {
            var key = new GameObject(WindupChargeMover.KeyName).transform;
            key.SetParent(root, false);
            key.localPosition = new Vector3(0f, 0.6f, -0.1f); // 발밑 원점, 정면 +Z인 인형의 등 가운데
            key.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Part(key, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.06f), new Vector3(90f, 0f, 0f), new Vector3(0.03f, 0.07f, 0.03f));
            Part(key, PrimitiveType.Sphere, new Vector3(0.07f, 0f, 0.15f), Vector3.zero, new Vector3(0.14f, 0.1f, 0.025f));
            Part(key, PrimitiveType.Sphere, new Vector3(-0.07f, 0f, 0.15f), Vector3.zero, new Vector3(0.14f, 0.1f, 0.025f));
            foreach (var t in key.GetComponentsInChildren<Transform>()) t.gameObject.layer = root.gameObject.layer;
            key.SetParent(spine, true);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 euler, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
        }

        /// <summary>원본 Animator Controller 복사본에 돌진 상태 6개를 더한다. 원래 상태 7개는 그대로 쓴다.</summary>
        static AnimatorController EnsureController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (existing != null) return existing;
            var clips = Clips.Select(c => ImportClip(c.state, c.loop)).ToArray();
            if (clips.Any(c => c == null)) return null;
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.ControllerPath, ControllerPath)) { Debug.LogError("[WindupChargeTestBuilder] could not copy " + BabyDollBuilder.ControllerPath); return null; }
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var machine = controller.layers[0].stateMachine;
            for (int i = 0; i < Clips.Length; i++)
            {
                var state = machine.AddState(Clips[i].state, new Vector3(820f, i * 80f, 0f));
                state.motion = clips[i];
                state.speedParameterActive = true;
                state.speedParameter = BabyDollAnimatorDriver.SpeedParam;
                state.writeDefaultValues = true;
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        /// <summary>기존 아기 인형 클립과 같은 설정(Humanoid, 위치와 회전을 자세에 굽기)으로 가져온다.</summary>
        static AnimationClip ImportClip(string state, bool loop)
        {
            string name = "MOB_Windup_" + state, path = $"{Art}/Animations/{name}.fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) { Debug.LogError("[WindupChargeTestBuilder] missing " + path); return null; }
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = true;
            importer.SaveAndReimport();
            var defaults = importer.defaultClipAnimations;
            if (defaults.Length == 0) { Debug.LogError("[WindupChargeTestBuilder] no animation in " + path); return null; }
            var clip = defaults[0];
            clip.name = name;
            clip.loopTime = loop;
            clip.loopPose = false;
            clip.lockRootRotation = clip.keepOriginalOrientation = true;
            clip.lockRootHeightY = clip.keepOriginalPositionY = true;
            clip.lockRootPositionXZ = clip.keepOriginalPositionXZ = true;
            importer.clipAnimations = new[] { clip };
            importer.SaveAndReimport();
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            var avatar = assets.OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) { Debug.LogError("[WindupChargeTestBuilder] Humanoid avatar is not valid: " + path); return null; }
            var result = assets.OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
            if (result == null) Debug.LogError("[WindupChargeTestBuilder] clip not found: " + path);
            return result;
        }
    }
}
