using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 잡몹 체력바 시험용 복사본을 만든다. 원본 CombatTest 씬과 BabyDoll 프리팹, 패링 시험 씬은 바꾸지 않는다. Build Settings에도 넣지 않는다.
    /// 이미 있는 복사본과 스타일 데이터는 덮어쓰지 않으므로, Unity에서 손본 값은 다시 눌러도 남는다.
    /// </summary>
    public static class EnemyHpBarTestBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest_EnemyHpBar.unity";
        public const string DollPrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll_HpBarTest.prefab";
        public const string StylePath = "Assets/_Game/Data/UI/EnemyHpBarStyle.asset";
        const string DigitsPath = "Assets/_Game/UI/Sprites/EnemyHp/T_EnemyHp_Digits.png";
        const string TestDollName = "Baby Flat";
        /// <summary>시작 위치: 인형 감지 거리(6m) 바로 밖에서 인형을 마주 본다.</summary>
        static readonly Vector3 Start = new(-8f, 0f, 8.8f);

        [MenuItem("AlicesLastHope/Dev/UI/Create Or Open Enemy HP Bar Test Scene")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[EnemyHpBarTestBuilder] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[EnemyHpBarTestBuilder] " + Build());
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                return "Opened existing " + ScenePath;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CombatTestBuilder.ScenePath) == null) return "Stopped: missing " + CombatTestBuilder.ScenePath;
            var style = EnsureStyle();
            var doll = style != null ? EnsureDoll(style) : null;
            if (doll == null) return "Stopped: test assets could not be created (see the messages above).";
            AssetDatabase.SaveAssets();
            if (!AssetDatabase.CopyAsset(CombatTestBuilder.ScenePath, ScenePath)) return "Stopped: could not copy the CombatTest scene.";
            var scene = EditorSceneManager.OpenScene(ScenePath);
            string error = SetUpScene(scene, doll);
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

        static string SetUpScene(Scene scene, GameObject dollPrefab)
        {
            var roots = scene.GetRootGameObjects();
            var player = roots.Select(r => r.GetComponentInChildren<PlayerController>()).FirstOrDefault(p => p != null);
            var dollTools = roots.Select(r => r.GetComponentInChildren<DevBabyDollTools>()).FirstOrDefault(t => t != null);
            var combatTools = roots.Select(r => r.GetComponentInChildren<DevCombatTestTools>()).FirstOrDefault(t => t != null);
            var dolls = roots.FirstOrDefault(r => r.name == "BabyDolls");
            var original = dolls != null ? dolls.transform.Find(TestDollName) : null;
            if (player == null || dollTools == null || combatTools == null || original == null) return "CombatTest does not have the expected player, DevTools or '" + TestDollName + "'.";

            // 인형 1마리만 남긴다.
            var doll = (GameObject)PrefabUtility.InstantiatePrefab(dollPrefab, scene);
            doll.name = TestDollName;
            doll.transform.SetPositionAndRotation(original.position, original.rotation);
            foreach (Transform child in dolls.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            doll.transform.SetParent(dolls.transform, true);
            var tumblers = roots.FirstOrDefault(r => r.name == "Tumblers");
            if (tumblers != null) tumblers.SetActive(false);
            var tumblerTools = combatTools.GetComponent<DevTumblerTools>();
            if (tumblerTools != null) tumblerTools.enabled = false;
            dollTools.Configure(dollPrefab, player.GetComponent<PlayerHealth>(), combatTools);
            EditorUtility.SetDirty(dollTools);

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

        static GameObject EnsureDoll(EnemyHpBarStyle style)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(DollPrefabPath);
            if (existing != null) return existing;
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.PrefabPath, DollPrefabPath)) { Debug.LogError("[EnemyHpBarTestBuilder] could not copy " + BabyDollBuilder.PrefabPath); return null; }
            var root = PrefabUtility.LoadPrefabContents(DollPrefabPath);
            try
            {
                root.AddComponent<EnemyHpBar>().Configure(style);
                PrefabUtility.SaveAsPrefabAsset(root, DollPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(DollPrefabPath);
        }

        static EnemyHpBarStyle EnsureStyle()
        {
            var existing = AssetDatabase.LoadAssetAtPath<EnemyHpBarStyle>(StylePath);
            if (existing != null) return existing;
            var digits = AssetDatabase.LoadAssetAtPath<Texture2D>(DigitsPath);
            if (digits == null) { Debug.LogError("[EnemyHpBarTestBuilder] missing or not imported as a 2D texture: " + DigitsPath); return null; }
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/UI");
            var style = ScriptableObject.CreateInstance<EnemyHpBarStyle>();
            style.digitsTexture = digits;
            AssetDatabase.CreateAsset(style, StylePath);
            return style;
        }
    }
}
