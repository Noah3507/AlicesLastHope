using System;
using System.Collections.Generic;
using AlicesLastHope.Dialogue;

namespace AlicesLastHope.Forest
{
    /// <summary>마력숲 대사 묶음(Step 11, C1-MF-*). 빌더(<c>ForestDataBuilder</c>)가 데이터 에셋을 만들어 연결한다.</summary>
    [Serializable]
    public sealed class ForestDialogues
    {
        /// <summary>모든 대사 묶음(비어 있는 칸 제외). 글자 미리 만들기·검증용.</summary>
        public IEnumerable<DialogueSequence> All()
        {
            foreach (var f in typeof(ForestDialogues).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
            {
                if (f.FieldType == typeof(DialogueSequence) && f.GetValue(this) is DialogueSequence seq && seq != null) yield return seq;
                if (f.FieldType == typeof(List<DialogueSequence>) && f.GetValue(this) is List<DialogueSequence> list)
                    foreach (var s in list) if (s != null) yield return s;
            }
        }

        /// <summary>도착 뒤 발견 대사(게임플레이, 자동): "저기 있네. 드디어 잡았다!"</summary>
        public DialogueSequence arrival;
        /// <summary>흰 토끼·흔들말 대화(연출 암전 대사, F).</summary>
        public DialogueSequence npcMeet;
        /// <summary>추격 시작 대사(게임플레이): "겨우 다 따라잡았는데, 다시 도망을 가?! 두고 보자!!"</summary>
        public DialogueSequence chase;
        /// <summary>조우 1~5 진입 대사(게임플레이, 비차단). 조우 순서와 같은 순서.</summary>
        public List<DialogueSequence> encounters = new();
        /// <summary>경기장 입구 연출(연출 대사, D12).</summary>
        public DialogueSequence finale;

        public DialogueSequence EncounterLine(int index) => index >= 0 && index < encounters.Count ? encounters[index] : null;
    }
}
