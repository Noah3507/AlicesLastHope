using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 공통 HUD(TD-05, 임시 디자인). 이번 단계에는 DialogueView와 ScreenFader만 있다. 이후 목표·튜토리얼·상호작용 안내 뷰는
    /// 같은 캔버스에서 ScreenFader보다 앞(아래) 형제로 추가한다. 그리기 순서(아래→위): 월드 → 락온 마커(정렬 10) → 일반 HUD → ScreenFader → DialogueView.
    /// 입력을 가로채지 않도록 GraphicRaycaster·EventSystem을 두지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameHud : MonoBehaviour
    {
        public const int CanvasSortingOrder = 100;

        [SerializeField] UiFontSet fontSet;
        [SerializeField] DialogueView dialogueView;
        [SerializeField] ScreenFader screenFader;

        public UiFontSet FontSet => fontSet;
        public DialogueView DialogueView => dialogueView;
        public ScreenFader ScreenFader => screenFader;

        void Awake() => ApplyFonts();

        /// <summary>자식의 모든 TextMeshPro 텍스트에 UiFontSet의 폰트를 적용한다.</summary>
        public void ApplyFonts()
        {
            if (fontSet == null) return;
            foreach (var text in GetComponentsInChildren<TMP_Text>(true))
                ApplyFont(fontSet, text);
        }

        public static void ApplyFont(UiFontSet set, TMP_Text text)
        {
            var role = text.TryGetComponent(out UiTextRole r) ? r.role : UiTextRole.Role.Body;
            var font = set.Get(role);
            if (font != null && text.font != font) text.font = font;
        }
    }
}
