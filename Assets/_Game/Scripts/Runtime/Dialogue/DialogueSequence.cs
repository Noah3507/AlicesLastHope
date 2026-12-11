using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Dialogue
{
    /// <summary>
    /// 대사 재생 방식. 컷신은 게임플레이 입력을 제한하고(GameplayInputGate), 게임플레이는 제한하지 않는다(DD-035).
    /// </summary>
    public enum DialoguePlayMode
    {
        Cutscene = 0,
        Gameplay = 1,
    }

    /// <summary>대사 시퀀스(TD-04). 원문은 Docs/Story/Chapter0_Spec.md에서 그대로 옮긴다.</summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Dialogue/Dialogue Sequence", fileName = "DialogueSequence")]
    public sealed class DialogueSequence : ScriptableObject
    {
        [Tooltip("식별용 ID(로그·진단).")]
        public string sequenceId;
        [Tooltip("Play에서 방식을 지정하지 않을 때의 기본 재생 방식.")]
        public DialoguePlayMode defaultMode = DialoguePlayMode.Cutscene;
        [Tooltip("개발 검수 전용 샘플이면 true. 실제 콘텐츠 트리거에 연결하지 않는다.")]
        public bool developmentOnly;
        public List<DialogueLine> lines = new();

        public int Count => lines != null ? lines.Count : 0;

        /// <summary>
        /// 이 방식으로 재생할 수 있는지 검사한다. 입력 제한이나 음성 재생을 시작하기 전에 부른다.
        /// 게임플레이 방식의 수동 줄은 같은 Space가 점프와 대사 진행을 함께 일으키므로 거부한다(임시 기술 규칙, Q-065).
        /// </summary>
        public bool Validate(DialoguePlayMode mode, out string error) => Validate(lines, mode, out error);

        public static bool Validate(IReadOnlyList<DialogueLine> lines, DialoguePlayMode mode, out string error)
        {
            if (lines == null || lines.Count == 0) { error = "sequence has no lines"; return false; }
            if (mode != DialoguePlayMode.Cutscene && mode != DialoguePlayMode.Gameplay) { error = "unsupported play mode " + (int)mode; return false; }
            var ids = new HashSet<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line == null) { error = $"line {i} is null"; return false; }
                if (string.IsNullOrEmpty(line.displayText)) { error = $"line {i} ({line.id}) has empty display text"; return false; }
                if (line.mode != DialogueAdvanceMode.Manual && line.mode != DialogueAdvanceMode.Auto) { error = $"line {i} ({line.id}) has unsupported advance mode {(int)line.mode}"; return false; }
                if (mode == DialoguePlayMode.Gameplay && line.mode == DialogueAdvanceMode.Manual) { error = $"line {i} ({line.id}) is manual; gameplay dialogue supports auto lines only"; return false; }
                if (!string.IsNullOrEmpty(line.id) && !ids.Add(line.id)) { error = $"duplicate line id {line.id}"; return false; }
            }
            error = null;
            return true;
        }
    }
}
