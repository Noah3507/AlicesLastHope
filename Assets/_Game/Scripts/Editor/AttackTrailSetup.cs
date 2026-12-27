using System;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 패링 시험 씬의 앨리스와 시험용 인형 복사본에 공격 잔상을 붙인다. 원본 프리팹과 다른 씬은 바꾸지 않는다.
    /// "Update Parry Test Scene (All Effects)" 메뉴에서 함께 실행된다. 이미 만든 조정 데이터는 덮어쓰지 않는다.
    /// </summary>
    public static class AttackTrailSetup
    {
        public const string TuningPath = "Assets/_Game/Data/Combat/AttackTrailTuning.asset";
        const string SparklePath = "Assets/_Game/Prefabs/Combat/FX_AttackTrail_Sparkle.prefab";

        public static string Apply()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ParryTestBuilder.ScenePath) == null) return "Stopped: missing " + ParryTestBuilder.ScenePath;
            var tuning = EnsureTuning();
            if (tuning == null) return "Stopped: could not create the trail assets (see the messages above).";
            if (!ParryTestBuilder.AddToTestDoll<BabyDollAttackTrail>()) return "Stopped: missing " + ParryTestBuilder.DollPrefabPath;

            var scene = EditorSceneManager.OpenScene(ParryTestBuilder.ScenePath);
            var roots = scene.GetRootGameObjects();
            var parry = roots.Select(r => r.GetComponentInChildren<PlayerParry>(true)).FirstOrDefault(p => p != null);
            var tools = roots.Select(r => r.GetComponentInChildren<DevParryTools>(true)).FirstOrDefault(t => t != null);
            if (parry == null || tools == null) return "Stopped: the test scene does not have the parry player or DevParryTools.";
            if (!FindSpoon(parry.gameObject, out var weapon, out var tip)) return "Stopped: could not find the spoon bone or its mesh.";

            var feedback = parry.GetComponent<AttackTrailFeedback>();
            if (feedback == null) feedback = parry.gameObject.AddComponent<AttackTrailFeedback>();
            feedback.Configure(tuning, weapon, tip);
            EditorUtility.SetDirty(feedback);
            var devTools = tools.GetComponent<DevAttackTrailTools>();
            if (devTools == null) devTools = tools.gameObject.AddComponent<DevAttackTrailTools>();
            devTools.Configure(feedback);
            EditorUtility.SetDirty(devTools);
            EditorSceneManager.MarkSceneDirty(scene);
            float length = Vector3.Distance(weapon.position, weapon.TransformPoint(tip));
            return EditorSceneManager.SaveScene(scene)
                ? $"Ready (spoon tip {length:F2} m from the grip). Comma changes Alice's trail, period changes the doll's trail."
                : "Stopped: could not save the scene.";
        }

        /// <summary>숟가락 뼈와, 그 뼈에서 가장 먼 꼭짓점(숟가락 끝)을 찾는다. 지금 자세나 뼈 크기에는 영향받지 않는다.</summary>
        static bool FindSpoon(GameObject player, out Transform weapon, out Vector3 tip)
        {
            weapon = null;
            tip = Vector3.zero;
            var visual = player.GetComponentInChildren<PlayerWeaponVisual>(true);
            var spoon = visual != null && visual.Renderers != null ? visual.Renderers.OfType<SkinnedMeshRenderer>().FirstOrDefault() : null;
            if (spoon == null || spoon.sharedMesh == null) return false;
            int index = Array.FindIndex(spoon.bones, b => b != null && b.name == "weapon");
            var bindposes = spoon.sharedMesh.bindposes;
            if (index < 0 || index >= bindposes.Length) return false;
            weapon = spoon.bones[index];
            foreach (var v in spoon.sharedMesh.vertices)
            {
                Vector3 p = bindposes[index].MultiplyPoint3x4(v);
                if (p.sqrMagnitude > tip.sqrMagnitude) tip = p;
            }
            return tip != Vector3.zero;
        }

        static AttackTrailTuning EnsureTuning()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AttackTrailTuning>(TuningPath);
            if (existing != null) return existing;
            Material line = ParryFxBuilder.EnsureTrailMaterial("TrailLine"), silk = ParryFxBuilder.EnsureTrailMaterial("TrailSilk"),
                smoke = ParryFxBuilder.EnsureTrailMaterial("TrailSmoke");
            var sparkle = EnsureSparkle();
            if (line == null || silk == null || smoke == null || sparkle == null) return null;
            var tuning = ScriptableObject.CreateInstance<AttackTrailTuning>();
            tuning.presets[0].material = line;
            tuning.presets[1].material = silk;
            tuning.presets[2].material = silk;
            tuning.sparkleEffect = sparkle;
            tuning.enemyPresets[0].material = smoke;
            tuning.enemyPresets[1].material = smoke;
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/Combat");
            AssetDatabase.CreateAsset(tuning, TuningPath);
            AssetDatabase.SaveAssets();
            return tuning;
        }

        /// <summary>코드가 하나씩 뿌리는 반짝임. 뿌린 자리에 남도록 월드 공간을 쓰고 스스로는 뿜지 않는다.</summary>
        static ParticleSystem EnsureSparkle()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ParticleSystem>(SparklePath);
            if (existing != null) return existing;
            if (ParryFxBuilder.Ensure("FX_AttackTrail_Sparkle", ParryFxBuilder.TrailSparkle(), 1f, false) == null) return null;
            var root = PrefabUtility.LoadPrefabContents(SparklePath);
            try
            {
                var ps = root.GetComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
                PrefabUtility.SaveAsPrefabAsset(root, SparklePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<ParticleSystem>(SparklePath);
        }
    }
}
