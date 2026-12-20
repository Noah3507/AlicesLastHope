using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 튜토리얼 안내 상자(<see cref="StageNoticeView"/>의 Hint)에 키캡 그림을 얹는다(Step 12, DD-122).
    /// 안내 문구가 <see cref="matchText"/>와 같을 때만 키캡 줄을 켜고 기본 문구 표시를 끈다. 표시 시점·시간·숨김(컷씬·암전)은 안내 상자 규칙을 그대로 따른다
    /// (이 오브젝트는 안내 상자 CanvasGroup의 자식이다). 안내 문구 데이터(<see cref="StageNoticeView.HintText"/>)는 바꾸지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HintKeycaps : MonoBehaviour
    {
        [SerializeField] StageNoticeView notices;
        [SerializeField] GameObject rows;
        [SerializeField] TMP_Text defaultText;
        [SerializeField, TextArea] string matchText;

        bool active;

        public bool RowsVisible => rows != null && rows.activeSelf;
        public string MatchText => matchText;

        internal void Configure(StageNoticeView view, GameObject keyRows, TMP_Text hintText, string text)
        {
            notices = view;
            rows = keyRows;
            defaultText = hintText;
            matchText = text;
        }

        void OnEnable() => Apply(Matches(), true);

        void OnDisable() => Apply(false, true);

        void LateUpdate() => Apply(Matches(), false);

        bool Matches() => notices != null && notices.HintActive && !string.IsNullOrEmpty(matchText) && notices.HintText == matchText;

        void Apply(bool on, bool force)
        {
            if (!force && on == active) return;
            active = on;
            if (rows != null && rows.activeSelf != on) rows.SetActive(on);
            if (defaultText != null) defaultText.enabled = !on;
        }
    }
}
