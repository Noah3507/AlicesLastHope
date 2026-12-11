using UnityEngine;

namespace AlicesLastHope.Dialogue
{
    /// <summary>
    /// 대사 재생 수치. "음성 종료 후 1초 뒤 진행"(voiceTailSeconds)은 기획 확정 규칙(DD-035, A-20)이고,
    /// 나머지(Typewriter 속도와 음성 없는 자동 대사 시간)는 임시 개발값이다(T-03, Q-040). 직접 플레이로 조정한다(DD-019).
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Dialogue/Dialogue Tuning", fileName = "DialogueTuning")]
    public sealed class DialogueTuning : ScriptableObject
    {
        [Header("Typewriter [임시 T-03, Q-040]")]
        [Tooltip("초당 표시 글자 수(공백·문장부호 포함).")]
        public float charactersPerSecond = 30f;

        [Header("음성 없는 자동 대사 [임시 T-03, Q-040]")]
        [Tooltip("문장 완성 후 대기 = clamp(base + 글자 수 × perCharacter, min, max)")]
        public float autoBaseSeconds = 1f;
        public float autoPerCharacterSeconds = 0.05f;
        public float autoMinSeconds = 1.5f;
        public float autoMaxSeconds = 4f;

        [Header("음성 있는 자동 대사 [확정 규칙 DD-035]")]
        [Tooltip("음성 종료(와 문장 완성) 뒤 다음 줄까지 시간 s. 기획 확정값 1초.")]
        public float voiceTailSeconds = 1f;

        public bool Validate(out string error)
        {
            if (!(charactersPerSecond > 0f) || float.IsInfinity(charactersPerSecond)) { error = "charactersPerSecond must be > 0"; return false; }
            if (autoBaseSeconds < 0f || autoPerCharacterSeconds < 0f || autoMinSeconds < 0f || autoMaxSeconds < 0f || voiceTailSeconds < 0f) { error = "times must be >= 0"; return false; }
            if (float.IsNaN(autoBaseSeconds + autoPerCharacterSeconds + autoMinSeconds + autoMaxSeconds + voiceTailSeconds)) { error = "times must be numbers"; return false; }
            if (autoMinSeconds > autoMaxSeconds) { error = "autoMinSeconds must be <= autoMaxSeconds"; return false; }
            error = null;
            return true;
        }

        /// <summary>음성 없는 자동 대사의 문장 완성 후 대기 시간.</summary>
        public float AutoWaitSeconds(int visibleCharacterCount) =>
            Mathf.Clamp(autoBaseSeconds + visibleCharacterCount * autoPerCharacterSeconds, autoMinSeconds, autoMaxSeconds);

        public static DialogueTuning CreateDefault()
        {
            var t = CreateInstance<DialogueTuning>();
            t.name = "DialogueTuning (runtime default)";
            t.hideFlags = HideFlags.DontSave;
            return t;
        }
    }
}
