namespace AlicesLastHope.Dialogue
{
    /// <summary>
    /// Typewriter 글자 수 계산. TextMeshPro의 maxVisibleCharacters와 같은 단위(유니코드 코드 포인트)로 센다.
    /// 서로게이트 쌍은 한 글자, 공백·문장부호·줄바꿈은 각각 한 글자다. Rich Text는 쓰지 않는다(뷰가 richText를 끈다).
    /// 결합 문자 열(분해형 한글, 이모지 ZWJ 열 등)은 화면에서 한 글자처럼 보여도 코드 포인트마다 센다(TMP와 같은 방식, 지원 범위 제한).
    /// </summary>
    public static class DialogueText
    {
        public static int CountCharacters(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
                count++;
            }
            return count;
        }
    }
}
