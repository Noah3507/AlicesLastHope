using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 패링 시험 씬에 지금까지 만든 시험 연출을 모두 넣는다: 새 섬광, 숟가락 막기, 공격 무게감, 공격 잔상, 패링 성공 반응. 씬이 없으면 먼저 만든다.
    /// 다른 씬과 Player 프리팹은 바꾸지 않는다. 여러 번 눌러도 한 번만 붙고, 손본 값은 덮어쓰지 않는다.
    /// </summary>
    public static class AttackWeightSetup
    {
        public const string TuningPath = "Assets/_Game/Data/Combat/AttackWeightTuning.asset";

        [MenuItem("AlicesLastHope/Dev/Combat/Update Parry Test Scene (All Effects)")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[AttackWeightSetup] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[AttackWeightSetup] Flash: " + ParryTestBuilder.Build() + "\nGuard: " + ParryGuardMotionSetup.Apply() + "\nWeight: " + Apply() + "\nTrail: " + AttackTrailSetup.Apply() + "\nReaction: " + ParryReactionSetup.Apply());
        }

        public static string Apply()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ParryTestBuilder.ScenePath) == null) return "Stopped: missing " + ParryTestBuilder.ScenePath;
            var tuning = EnsureTuning();
            if (tuning == null) return "Stopped: could not create the effects (see the messages above).";
            var scene = EditorSceneManager.OpenScene(ParryTestBuilder.ScenePath);
            var roots = scene.GetRootGameObjects();
            var parry = roots.Select(r => r.GetComponentInChildren<PlayerParry>(true)).FirstOrDefault(p => p != null);
            var tools = roots.Select(r => r.GetComponentInChildren<DevParryTools>(true)).FirstOrDefault(t => t != null);
            if (parry == null || tools == null) return "Stopped: the test scene does not have the parry player or DevParryTools.";

            var feedback = parry.GetComponent<AttackWeightFeedback>();
            if (feedback == null) feedback = parry.gameObject.AddComponent<AttackWeightFeedback>();
            feedback.Configure(tuning);
            EditorUtility.SetDirty(feedback);
            var devTools = tools.GetComponent<DevAttackWeightTools>();
            if (devTools == null) devTools = tools.gameObject.AddComponent<DevAttackWeightTools>();
            devTools.Configure(feedback);
            EditorUtility.SetDirty(devTools);
            EditorSceneManager.MarkSceneDirty(scene);
            return EditorSceneManager.SaveScene(scene) ? "Ready. Press Play, attack the doll, O to change the feel." : "Stopped: could not save the scene.";
        }

        static AttackWeightTuning EnsureTuning()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AttackWeightTuning>(TuningPath);
            if (existing != null) return existing;
            var effects = new[]
            {
                ParryFxBuilder.Ensure("FX_AttackWeight_Sharp", ParryFxBuilder.SharpHit(), 1f, true),
                ParryFxBuilder.Ensure("FX_AttackWeight_Heavy", ParryFxBuilder.HeavyHit(), 1f, true),
                ParryFxBuilder.Ensure("FX_AttackWeight_Bouncy", ParryFxBuilder.BouncyHit(), 1f, true),
            };
            if (effects.Any(e => e == null)) return null;
            var tuning = ScriptableObject.CreateInstance<AttackWeightTuning>();
            for (int i = 0; i < effects.Length; i++) tuning.presets[i].effect = effects[i];
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/Combat");
            AssetDatabase.CreateAsset(tuning, TuningPath);
            AssetDatabase.SaveAssets();
            return tuning;
        }
    }
}
