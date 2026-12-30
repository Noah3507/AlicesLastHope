using UnityEngine;

namespace AliceUISystem
{
    /// <summary>인스펙터에 한글 이름으로 보이게 하는 표시. lines 가 2 이상이면 여러 줄 입력 칸</summary>
    public class AliceLabelAttribute : PropertyAttribute
    {
        public readonly string label; public readonly int lines;
        public AliceLabelAttribute(string label, int lines = 1) { this.label = label; this.lines = lines; }
    }
}
