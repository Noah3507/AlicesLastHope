using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>돌진 시험 씬과 인형에 패링을 붙이는 부분. 패링 기능이 있는 프로젝트에만 넣는다.</summary>
    public static partial class WindupChargeTestBuilder
    {
        static partial void AddParryToDoll(GameObject doll) => doll.AddComponent<BabyDollParryFlash>();

        static partial void AddParryToScene(GameObject player, GameObject tools, PlayerHealth health)
        {
            // 돌진 뒤 공격이 패링 신호와 맞는지 보려고 패링 시험 설정을 읽어 쓴다. 없으면 패링 없이 만든다.
            var parryTuning = AssetDatabase.LoadAssetAtPath<ParryTuning>(ParryTestBuilder.ParryTuningPath);
            if (parryTuning != null)
            {
                var parry = player.AddComponent<PlayerParry>();
                parry.Configure(parryTuning);
                EditorUtility.SetDirty(parry);
                player.AddComponent<ParrySuccessFeedback>();
                var parryTools = tools.AddComponent<DevParryTools>();
                parryTools.Configure(parry, health);
                EditorUtility.SetDirty(parryTools);
            }
            else Debug.LogWarning("[WindupChargeTestBuilder] ParryTuning not found; this scene is created without parry.");
        }
    }
}
