using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>패링 시험 씬의 앨리스에만 막는 동작을 붙인다. Player 프리팹과 다른 씬은 바꾸지 않는다. 여러 번 눌러도 한 번만 붙는다.</summary>
    public static class ParryGuardMotionSetup
    {
        public const string DataPath = "Assets/_Game/Data/Combat/ParryGuardMotion.asset";

        [MenuItem("AlicesLastHope/Dev/Combat/Add Spoon Guard Motion To Parry Test Scene")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[ParryGuardMotionSetup] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[ParryGuardMotionSetup] " + Apply());
        }

        public static string Apply()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ParryTestBuilder.ScenePath) == null)
                return "Stopped: run 'Create Or Open Parry Test Scene' first.";
            var data = AssetDatabase.LoadAssetAtPath<ParryGuardMotionData>(DataPath);
            if (data == null) return "Stopped: missing " + DataPath;
            var scene = EditorSceneManager.OpenScene(ParryTestBuilder.ScenePath);
            var roots = scene.GetRootGameObjects();
            var parry = roots.Select(r => r.GetComponentInChildren<PlayerParry>(true)).FirstOrDefault(p => p != null);
            var tools = roots.Select(r => r.GetComponentInChildren<DevParryTools>(true)).FirstOrDefault(t => t != null);
            if (parry == null || tools == null) return "Stopped: the test scene does not have the parry player or DevParryTools.";

            var motion = parry.GetComponent<ParryGuardMotion>();
            if (motion == null) motion = parry.gameObject.AddComponent<ParryGuardMotion>();
            motion.Configure(data);
            EditorUtility.SetDirty(motion);
            var guardTools = tools.GetComponent<DevParryGuardTools>();
            if (guardTools == null) guardTools = tools.gameObject.AddComponent<DevParryGuardTools>();
            guardTools.Configure(motion);
            EditorUtility.SetDirty(guardTools);
            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene) ? "Ready. Press Play, right-click to guard, ; to change the pose." : "Stopped: could not save the scene.";
        }
    }
}
