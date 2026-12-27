using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 패링 시험용 복사본을 만든다. 원본 CombatTest 씬, BabyDoll 프리팹, BabyDollTuning, Player 프리팹은 바꾸지 않는다. Build Settings에도 넣지 않는다.
    /// 이미 있는 복사본과 연출 프리팹은 덮어쓰지 않으므로, Unity에서 손본 값은 다시 눌러도 남는다.
    /// </summary>
    public static class ParryTestBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest_Parry.unity";
        public const string ParryTuningPath = "Assets/_Game/Data/Combat/ParryTuning.asset";
        public const string DollTuningPath = "Assets/_Game/Data/Enemies/BabyDollTuning_ParryTest.asset";
        public const string DollPrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll_ParryTest.prefab";
        const string TestDollName = "Baby Flat";
        /// <summary>시험용 인형 HP [초안]. 때리면서도 패링을 여러 번 해 볼 수 있게 높인다.</summary>
        const int TestDollHealth = 200;
        /// <summary>시험 시작 위치: 인형 감지 거리(6m) 바로 밖에서 인형을 마주 본다.</summary>
        static readonly Vector3 Start = new(-8f, 0f, 8.8f);

        [MenuItem("AlicesLastHope/Dev/Combat/Create Or Open Parry Test Scene")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[ParryTestBuilder] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[ParryTestBuilder] " + Build());
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                // 조정 데이터는 시험 씬이 참조하므로, 새 섬광 후보는 씬을 바꾸지 않고 데이터에만 더한다.
                var tuning = AssetDatabase.LoadAssetAtPath<ParryTuning>(ParryTuningPath);
                bool added = tuning != null && ParryFxBuilder.AddTo(tuning);
                AssetDatabase.SaveAssets();
                EditorSceneManager.OpenScene(ScenePath);
                return "Opened existing " + ScenePath + (added ? " and added the new parry flash candidates" : "");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CombatTestBuilder.ScenePath) == null) return "Stopped: missing " + CombatTestBuilder.ScenePath;
            var parryTuning = EnsureParryTuning();
            var doll = EnsureDoll();
            if (parryTuning == null || doll == null) return "Stopped: test assets could not be created (see the messages above).";
            AssetDatabase.SaveAssets();
            if (!AssetDatabase.CopyAsset(CombatTestBuilder.ScenePath, ScenePath)) return "Stopped: could not copy the CombatTest scene.";
            var scene = EditorSceneManager.OpenScene(ScenePath);
            string error = SetUpScene(scene, parryTuning, doll);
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

        static string SetUpScene(Scene scene, ParryTuning tuning, GameObject dollPrefab)
        {
            var roots = scene.GetRootGameObjects();
            var player = roots.Select(r => r.GetComponentInChildren<PlayerController>()).FirstOrDefault(p => p != null);
            var dollTools = roots.Select(r => r.GetComponentInChildren<DevBabyDollTools>()).FirstOrDefault(t => t != null);
            var combatTools = roots.Select(r => r.GetComponentInChildren<DevCombatTestTools>()).FirstOrDefault(t => t != null);
            var dolls = roots.FirstOrDefault(r => r.name == "BabyDolls");
            var original = dolls != null ? dolls.transform.Find(TestDollName) : null;
            if (player == null || dollTools == null || combatTools == null || original == null) return "CombatTest does not have the expected player, DevTools or '" + TestDollName + "'.";

            // 인형 1마리만 남긴다: 같은 자리에 시험용 복사본을 놓고 나머지 인형과 오뚝이는 뺀다.
            var doll = (GameObject)PrefabUtility.InstantiatePrefab(dollPrefab, scene);
            doll.name = TestDollName;
            doll.transform.SetPositionAndRotation(original.position, original.rotation);
            foreach (Transform child in dolls.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            doll.transform.SetParent(dolls.transform, true);
            var tumblers = roots.FirstOrDefault(r => r.name == "Tumblers");
            if (tumblers != null) tumblers.SetActive(false);
            var tumblerTools = combatTools.GetComponent<DevTumblerTools>();
            if (tumblerTools != null) tumblerTools.enabled = false;

            var health = player.GetComponent<PlayerHealth>();
            dollTools.Configure(dollPrefab, health, combatTools);
            EditorUtility.SetDirty(dollTools);

            var parry = player.gameObject.AddComponent<PlayerParry>();
            parry.Configure(tuning);
            EditorUtility.SetDirty(parry);
            player.gameObject.AddComponent<ParrySuccessFeedback>();
            var parryTools = combatTools.gameObject.AddComponent<DevParryTools>();
            parryTools.Configure(parry, health);
            EditorUtility.SetDirty(parryTools);

            // 시작 위치를 인형 앞으로 옮긴다(재시작 위치와 카메라도 함께).
            Vector3 move = Start - player.transform.position;
            player.transform.position = Start;
            var spawn = roots.FirstOrDefault(r => r.name == "Spawn");
            if (spawn != null) spawn.transform.SetPositionAndRotation(Start, Quaternion.identity);
            var camera = roots.FirstOrDefault(r => r != player.gameObject && r.GetComponentInChildren<PlayerCamera.PlayerCameraController>() != null);
            if (camera != null) camera.transform.position += move;
            EditorSceneManager.MarkSceneDirty(scene);
            return null;
        }

        /// <summary>시험용 인형 복사본에 연출 컴포넌트를 한 번만 붙인다. 복사본이 없으면 false.</summary>
        internal static bool AddToTestDoll<T>() where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DollPrefabPath);
            if (prefab == null) return false;
            if (prefab.GetComponent<T>() != null) return true;
            var root = PrefabUtility.LoadPrefabContents(DollPrefabPath);
            try
            {
                root.AddComponent<T>();
                PrefabUtility.SaveAsPrefabAsset(root, DollPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return true;
        }

        static GameObject EnsureDoll()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(DollPrefabPath);
            if (existing != null) return existing;
            var tuning = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(DollTuningPath);
            if (tuning == null)
            {
                if (!AssetDatabase.CopyAsset(BabyDollBuilder.TuningPath, DollTuningPath)) return null;
                tuning = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(DollTuningPath);
                tuning.maxHealth = TestDollHealth;
                EditorUtility.SetDirty(tuning);
            }
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.PrefabPath, DollPrefabPath)) return null;
            var root = PrefabUtility.LoadPrefabContents(DollPrefabPath);
            try
            {
                root.GetComponent<BabyDollController>().Configure(tuning);
                root.AddComponent<BabyDollParryFlash>();
                PrefabUtility.SaveAsPrefabAsset(root, DollPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(DollPrefabPath);
        }

        static ParryTuning EnsureParryTuning()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ParryTuning>(ParryTuningPath);
            if (existing != null) return existing;
            foreach (var folder in new[] { "Assets/_Game/Data/Combat", "Assets/_Game/Prefabs/Combat" }) PlayerPrototypeBuilder.EnsureFolder(folder);
            var tuning = ScriptableObject.CreateInstance<ParryTuning>();
            AssetDatabase.CreateAsset(tuning, ParryTuningPath);
            ParryFxBuilder.AddTo(tuning);
            return tuning;
        }
    }
}
