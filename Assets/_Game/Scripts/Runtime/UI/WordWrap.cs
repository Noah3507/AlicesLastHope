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

        /// <summary><see cref="ByWords"/>와 같은 줄 수를 유지하면서 폭을 좁혀 줄 길이를 고르게 한다(가운데 정렬 대사용).</summary>
        public static string Balanced(TMP_Text label, string text, float width)
        {
            string best = ByWords(label, text, width);
            int breaks = Breaks(best);
            if (breaks == Breaks(text)) return best;
            for (float narrow = width - width * 0.08f; narrow > width * 0.4f; narrow -= width * 0.08f)
            {
                string tried = ByWords(label, text, narrow);
                if (Breaks(tried) != breaks) break;
                best = tried;
            }
            return best;
        }

        static int Breaks(string s)
        {
            int n = 0;
            foreach (char c in s ?? string.Empty) if (c == '\n') n++;
            return n;
        }
    }
}
