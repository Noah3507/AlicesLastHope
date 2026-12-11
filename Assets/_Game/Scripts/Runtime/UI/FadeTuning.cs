using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 화면 페이드 시간(임시, Q-066). 대사 수치(DialogueTuning)와 분리했다: 페이드는 대사가 아니라 낙하 복구·오프닝·스테이지 전환이 함께 쓰는 화면 전환이다.
    /// 시간은 unscaled 초다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/UI/Fade Tuning", fileName = "FadeTuning")]
    public sealed class FadeTuning : ScriptableObject
    {
        [Tooltip("암전(알파 0→1) 시간 s [임시 Q-066].")]
        [Min(0f)] public float fadeOutSeconds = 0.25f;
        [Tooltip("복원(알파 1→0) 시간 s [임시 Q-066].")]
        [Min(0f)] public float fadeInSeconds = 0.25f;

        public static FadeTuning CreateDefault()
        {
            var t = CreateInstance<FadeTuning>();
            t.name = "FadeTuning (runtime default)";
            t.hideFlags = HideFlags.DontSave;
            return t;
        }
    }
}
