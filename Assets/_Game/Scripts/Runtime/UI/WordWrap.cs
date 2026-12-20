using System.Text;
using TMPro;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 띄어쓰기 단위 줄바꿈(7-2 사용자 검수). 프로젝트 글꼴 설정(한글 현대식 줄바꿈 규칙 꺼짐)에서는 TMP가 한글 단어 중간에서 줄을 나누므로,
    /// 긴 설명처럼 여러 줄이 되는 문구만 폭을 재서 띄어쓰기 자리에 줄바꿈을 넣는다. 전역 글꼴 설정과 대사 표시는 바꾸지 않는다.
    /// </summary>
    public static class WordWrap
    {
        /// <summary>label의 현재 글꼴·크기로 width 안에 들어가게 띄어쓰기 자리에서 줄을 나눈 문구. 한 단어가 폭보다 길면 그 단어는 TMP 자동 줄바꿈에 맡긴다.</summary>
        public static string ByWords(TMP_Text label, string text, float width)
        {
            if (label == null || string.IsNullOrEmpty(text) || width <= 0f) return text ?? string.Empty;
            var words = text.Split(' ');
            var result = new StringBuilder(text.Length + 4);
            var line = new StringBuilder();
            foreach (var word in words)
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && label.GetPreferredValues(candidate, float.PositiveInfinity, float.PositiveInfinity).x > width)
                {
                    result.Append(line).Append('\n');
                    line.Clear().Append(word);
                }
                else
                {
                    line.Clear().Append(candidate);
                }
            }
            result.Append(line);
            return result.ToString();
        }
    }
}
