using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>TextMeshPro 텍스트가 <see cref="UiFontSet"/>의 어느 폰트를 쓸지 표시한다. 없으면 본문 폰트를 쓴다.</summary>
    [DisallowMultipleComponent]
    public sealed class UiTextRole : MonoBehaviour
    {
        public enum Role
        {
            Body = 0,
            Title = 1,
        }

        public Role role = Role.Body;
    }
}
