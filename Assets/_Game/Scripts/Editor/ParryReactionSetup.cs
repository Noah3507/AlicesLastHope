using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 패링 시험 씬에 인형 휘청임, 패링 성공 화면 흔들림, 슬로우모션 중 일렁임과 줌인을 붙인다. 원본 프리팹과 다른 씬은 바꾸지 않는다.
    /// "Update Parry Test Scene" 메뉴에서 함께 실행된다. 이미 만든 조정 데이터는 덮어쓰지 않는다.
    /// </summary>
    public static class ParryReactionSetup
    {
        public const string TuningPath = "Assets/_Game/Data/Combat/ParryReactionTuning.asset";
        const string LensShaderPath = "Assets/_Game/Scripts/ScreenEffects/SlowLens.shader";

        public static string Apply()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ParryTestBuilder.ScenePath) == null) return "Stopped: missing " + ParryTestBuilder.ScenePath;
            if (!ParryTestBuilder.AddToTestDoll<BabyDollGuardBreakMotion>()) return "Stopped: missing " + ParryTestBuilder.DollPrefabPath;
            var tuning = AssetDatabase.LoadAssetAtPath<ParryReactionTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<ParryReactionTuning>();
                PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/Combat");
                AssetDatabase.CreateAsset(tuning, TuningPath);
            }
            if (tuning.lensShader == null)
            {
                tuning.lensShader = AssetDatabase.LoadAssetAtPath<Shader>(LensShaderPath);
                if (tuning.lensShader == null) Debug.LogError("[ParryReactionSetup] missing " + LensShaderPath);
                EditorUtility.SetDirty(tuning);
            }
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(ParryTestBuilder.ScenePath);
            var roots = scene.GetRootGameObjects();
            var parry = roots.Select(r => r.GetComponentInChildren<PlayerParry>(true)).FirstOrDefault(p => p != null);
            var tools = roots.Select(r => r.GetComponentInChildren<DevParryTools>(true)).FirstOrDefault(t => t != null);
            if (parry == null || tools == null) return "Stopped: the test scene does not have the parry player or DevParryTools.";
            var feedback = parry.GetComponent<ParryReactionFeedback>();
            if (feedback == null) feedback = parry.gameObject.AddComponent<ParryReactionFeedback>();
            feedback.Configure(tuning);
            EditorUtility.SetDirty(feedback);
            var lens = parry.GetComponent<ParrySlowLens>();
            if (lens == null) lens = parry.gameObject.AddComponent<ParrySlowLens>();
            lens.Configure(tuning);
            EditorUtility.SetDirty(lens);
            var devTools = tools.GetComponent<DevParryReactionTools>();
            if (devTools == null) devTools = tools.gameObject.AddComponent<DevParryReactionTools>();
            devTools.Configure(feedback, lens);
            EditorUtility.SetDirty(devTools);
            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene)
                ? "Ready. Parry the doll; quote changes its stagger, slash changes the camera, equals changes the slow-motion lens."
                : "Stopped: could not save the scene.";
        }
    }
}
