using System.Reflection;
using TMPro;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>이 글자가 "AliceUI 문구" 에셋의 어느 칸을 보여 주는지. 에셋을 고치면 에디터에서도 바로 바뀜</summary>
    [ExecuteAlways, RequireComponent(typeof(TMP_Text))]
    public class AliceTextLink : MonoBehaviour
    {
        public AliceUIText texts; [Tooltip("AliceUIText 의 칸 이름")] public string key;
        void OnEnable() { AliceUIText.Changed += Apply; Apply(); }
        void OnDisable() { AliceUIText.Changed -= Apply; }
        public void Apply()
        {
            if (this == null || texts == null || string.IsNullOrEmpty(key)) return;
            FieldInfo f = typeof(AliceUIText).GetField(key); if (f == null || f.FieldType != typeof(string)) return;
            var t = GetComponent<TMP_Text>(); var v = (string)f.GetValue(texts); if (t.text != v) t.text = v;
        }
    }
}
