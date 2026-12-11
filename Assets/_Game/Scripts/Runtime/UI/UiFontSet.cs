using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 임시 UI 폰트를 한 곳에서 관리한다(DD-039). GameHud의 모든 TextMeshPro 텍스트는 <see cref="UiTextRole"/>에 따라 여기서 폰트를 받는다.
    /// 최종 UI 폰트로 바꿀 때는 이 에셋의 참조만 바꾼다. TMP Settings의 전역 기본 폰트는 바꾸지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/UI/UI Font Set", fileName = "UiFontSet")]
    public sealed class UiFontSet : ScriptableObject
    {
        [Tooltip("본문(대사 문장, 안내 문구).")]
        public TMP_FontAsset bodyFont;
        [Tooltip("제목(화자 이름 등).")]
        public TMP_FontAsset titleFont;

        public TMP_FontAsset Get(UiTextRole.Role role) => role == UiTextRole.Role.Title && titleFont != null ? titleFont : bodyFont;

        public bool IsValid => bodyFont != null && titleFont != null;
    }
}
