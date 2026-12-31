using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>패링에 필요한 것만 시험 씬에 한 번에 붙인다: 섬광과 두 층위 불꽃, 숟가락 막기 모션, 휘청임·화면 흔들림·일렁임. 시험 씬이 없으면 만든다.</summary>
    static class ParryTestMenu
    {
        [MenuItem("AlicesLastHope/Dev/Combat/Update Parry Test Scene (Parry Only)")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[ParryTestMenu] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[ParryTestMenu] Flash: " + ParryTestBuilder.Build() + "\nGuard: " + ParryGuardMotionSetup.Apply() + "\nReaction: " + ParryReactionSetup.Apply());
        }
    }
}
