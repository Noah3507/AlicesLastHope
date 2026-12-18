using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 목표 안내·이동 튜토리얼 표시 시간(4단계, 임시값). 시간은 unscaled 초다.
    /// 목표 총 3초(기획 확정)는 FadeIn + Hold + FadeOut 합으로 만든다. 세부 배분과 튜토리얼 종료 페이드 시간은 임시값이며 사용자 플레이 확인으로 조정한다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/UI/Objective HUD Tuning", fileName = "ObjectiveHudTuning")]
    public sealed class ObjectiveHudTuning : ScriptableObject
    {
        [Tooltip("목표 표시 페이드 인 s [임시].")]
        [Min(0f)] public float objectiveFadeInSeconds = 0.25f;
        [Tooltip("목표 표시 유지 s [임시]. 총 표시 시간 = 페이드 인 + 유지 + 페이드 아웃(3초).")]
        [Min(0f)] public float objectiveHoldSeconds = 2.5f;
        [Tooltip("목표 표시 페이드 아웃 s [임시].")]
        [Min(0f)] public float objectiveFadeOutSeconds = 0.25f;
        [Tooltip("이동 튜토리얼 종료 페이드 아웃 s [임시].")]
        [Min(0f)] public float tutorialFadeOutSeconds = 0.3f;

        public float ObjectiveTotalSeconds => objectiveFadeInSeconds + objectiveHoldSeconds + objectiveFadeOutSeconds;

        public static ObjectiveHudTuning CreateDefault()
        {
            var t = CreateInstance<ObjectiveHudTuning>();
            t.name = "ObjectiveHudTuning (runtime default)";
            t.hideFlags = HideFlags.DontSave;
            return t;
        }
    }
}
