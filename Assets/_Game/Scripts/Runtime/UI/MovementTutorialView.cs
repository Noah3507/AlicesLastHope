using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 기본 조작 안내(4단계). 표시만 맡는다. <see cref="official"/>이 연결되면 정식 UI의 안내 창에 그리고(Step 18-1, DD-168) 이전 그림은 숨긴다.
    /// 문구는 실행 중 Awake에서 넣는다. 프리팹·씬의 TMP 글자를 비워 두어 Editor에서 씬을 열기만 해도
    /// 동적 폰트 에셋에 글리프가 생성되어 폰트 에셋이 변경되는 일을 막는다(기존 대화 UI와 같은 방식).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MovementTutorialView : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text[] labels = new TMP_Text[0];
        [SerializeField] string[] labelTexts = new string[0];
        [Tooltip("정식 UI(씬에서 연결).")]
        [SerializeField] OfficialUi official;
        float officialAlpha;
        bool officialShown;

        public OfficialUi Official => official;
        public float Alpha => official != null ? officialAlpha : group != null ? group.alpha : 0f;
        /// <summary>안내 문구(데이터). 화면 글자는 실행 중에만 채운다.</summary>
        public System.Collections.Generic.IReadOnlyList<string> LabelTexts => labelTexts;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            int count = Mathf.Min(labels.Length, labelTexts.Length);
            for (int i = 0; i < count; i++)
                if (labels[i] != null) labels[i].text = labelTexts[i] ?? string.Empty;
        }

        public void SetAlpha(float alpha)
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            alpha = Mathf.Clamp01(alpha);
            if (official != null)
            {
                officialShown = alpha > 0f && (alpha >= 1f || alpha > officialAlpha || officialShown && alpha == officialAlpha);
                official.SetMovementGuide(officialShown); // 어두워지기 시작하면 정식 UI의 사라지는 연출로 끈다
                officialAlpha = alpha;
                alpha = 0f;
            }
            if (group != null) group.alpha = alpha;
        }
    }
}
