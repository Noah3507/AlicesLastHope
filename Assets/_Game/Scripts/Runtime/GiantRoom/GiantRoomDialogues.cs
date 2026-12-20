using System;
using AlicesLastHope.Dialogue;

namespace AlicesLastHope.GiantRoom
{
    /// <summary>거인의 방 대사 묶음(7-2, C0-GR-*). 빌더가 데이터 에셋을 만들어 연결한다.</summary>
    [Serializable]
    public sealed class GiantRoomDialogues
    {
        /// <summary>모든 대사 묶음(비어 있는 칸 제외). 글자 미리 만들기·검증용.</summary>
        public System.Collections.Generic.IEnumerable<DialogueSequence> All()
        {
            foreach (var f in typeof(GiantRoomDialogues).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
                if (f.FieldType == typeof(DialogueSequence) && f.GetValue(this) is DialogueSequence seq && seq != null) yield return seq;
        }

        public DialogueSequence doorBig;
        public DialogueSequence doorSmall;
        /// <summary>두 문 뒤 게임플레이 대사 3줄.</summary>
        public DialogueSequence afterDoors;
        /// <summary>책상 도착(분기 1: 탁자를 먼저 봄).</summary>
        public DialogueSequence desk;
        /// <summary>책상 도착(분기 2·3: 탁자 전).</summary>
        public DialogueSequence deskKey;
        /// <summary>자 근처(분기 1).</summary>
        public DialogueSequence rulerNear;
        /// <summary>자 근처(분기 2·3).</summary>
        public DialogueSequence rulerNearUseful;
        /// <summary>자 없이 탁자(분기 1).</summary>
        public DialogueSequence tableNoRuler;
        /// <summary>자 없이 탁자, 자를 이미 봄(분기 3).</summary>
        public DialogueSequence tableNoRulerSeen;
        /// <summary>자를 들고 탁자(분기 1: 합류 대사만).</summary>
        public DialogueSequence tableRuler;
        /// <summary>자를 들고 탁자, 처음 도착(분기 2).</summary>
        public DialogueSequence tableRulerFirst;
        /// <summary>자를 들고 탁자, 분기 3("휴, 미리 챙겨 놓을걸!").</summary>
        public DialogueSequence tableRulerLate;
        public DialogueSequence bridge;
        public DialogueSequence bridgeAfter;
        public DialogueSequence despairA;
        public DialogueSequence despairCry;
        public DialogueSequence despairB;
        public DialogueSequence cookie;
        public DialogueSequence potion;
        public DialogueSequence floodA;
        public DialogueSequence floodB;
        public DialogueSequence floodC;
        public DialogueSequence teaspoon;
        public DialogueSequence teacup;
        public DialogueSequence escape;
    }
}
