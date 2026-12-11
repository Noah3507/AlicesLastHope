using System;
using UnityEngine;

namespace AlicesLastHope.Dialogue
{
    /// <summary>대사 한 줄의 진행 방식(DD-035). 수동은 SPACE로 완성→다음, 자동은 SPACE로 넘기거나 완성할 수 없다.</summary>
    public enum DialogueAdvanceMode
    {
        Manual = 0,
        Auto = 1,
    }

    /// <summary>
    /// 대사 한 줄(TD-04). <see cref="originalText"/>는 기획 원문을 그대로 보존하고(오타·문장부호·화자 접두·지문 포함, Q-049),
    /// 화면에는 <see cref="displayText"/>만 표시한다. 원문과 표시 문장의 분리 규칙은 미확정이다(Q-063).
    /// </summary>
    [Serializable]
    public sealed class DialogueLine
    {
        [Tooltip("개발 참조용 줄 ID(예: C0-OP-01). 시퀀스 안에서 중복되면 안 된다.")]
        public string id;
        [Tooltip("화면에 표시할 화자 이름. 원문 표기 그대로(예: ???). 비우면 화자 칸을 숨긴다.")]
        public string speakerDisplayName;
        [Tooltip("기획 원문 그대로(화자 접두·지문·진행 표기 포함). 화면에는 쓰지 않는다.")]
        [TextArea(2, 4)] public string originalText;
        [Tooltip("화면에 표시할 문장. Rich Text 태그로 해석하지 않는다.")]
        [TextArea(2, 4)] public string displayText;
        public DialogueAdvanceMode mode = DialogueAdvanceMode.Manual;
        [Tooltip("음성 클립(없으면 비움). 줄 시작 때 한 번 재생한다.")]
        public AudioClip voiceClip;
        [Tooltip("SPACE 진행 안내를 이 줄에서 표시할지(T-02, Q-039). 자동 줄에서는 (SPACE) 표시는 숨긴다.")]
        public bool showAdvanceHint;
        [Tooltip("연출 메모(원문 지문 등). 표시하지 않는다.")]
        [TextArea(1, 3)] public string directionNote;

        public DialogueLine() { }

        public DialogueLine(string id, string speaker, string displayText, DialogueAdvanceMode mode)
        {
            this.id = id;
            speakerDisplayName = speaker;
            this.displayText = displayText;
            originalText = displayText;
            this.mode = mode;
        }
    }
}
