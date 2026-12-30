using TMPro;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>이 글자가 "AliceUI 문구" 에셋의 어느 글꼴 칸을 따르는지. 글꼴을 따로 주고 싶은 글자는 이 부품만 지우면 됨</summary>
    [ExecuteAlways, RequireComponent(typeof(TMP_Text))]
    public class AliceFontLink : MonoBehaviour
    {
        public enum Role { [InspectorName("본문")] Body, [InspectorName("제목")] Title, [InspectorName("게임 이름")] Logo }
        public AliceUIText texts; public Role role;
        void OnEnable() { AliceUIText.Changed += Apply; Apply(); }
        void OnDisable() { AliceUIText.Changed -= Apply; }
        public void Apply() { if (this == null || !texts) return; var f = texts.FontFor((int)role); var t = GetComponent<TMP_Text>(); if (f && t.font != f) t.font = f; }
    }
}
