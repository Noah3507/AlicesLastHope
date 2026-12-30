using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>[키][키] 설명 한 줄. 키 칸은 keyTemplate 을 복사해서 씀</summary>
    public class AliceKeyRow : MonoBehaviour
    {
        public RectTransform keyTemplate; public TMP_Text label;
        readonly List<RectTransform> made = new List<RectTransform>(); string last;
        public void Set(string keys, string text)
        {
            if (label) { label.text = text ?? ""; label.gameObject.SetActive(!string.IsNullOrEmpty(text)); }
            if (keys == last) return; last = keys; keyTemplate.gameObject.SetActive(false);
            var ks = string.IsNullOrEmpty(keys) ? new string[0] : keys.Split(',');
            for (int i = 0; i < Mathf.Max(ks.Length, made.Count); i++)
            {
                if (i >= made.Count) { var k = Instantiate(keyTemplate, keyTemplate.parent); k.name = "Key" + (i + 1); k.SetSiblingIndex(keyTemplate.GetSiblingIndex() + 1 + i); made.Add(k); }
                made[i].gameObject.SetActive(i < ks.Length); if (i < ks.Length) made[i].GetComponentInChildren<TMP_Text>(true).text = ks[i].Trim();
            }
        }
    }
}
