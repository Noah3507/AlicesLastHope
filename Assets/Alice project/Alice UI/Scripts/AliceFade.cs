using UnityEngine;

namespace AliceUISystem
{
    /// <summary>부드럽게 나타나고 사라짐. 다 사라지면 오브젝트를 꺼 둠</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class AliceFade : MonoBehaviour
    {
        public float fadeIn = 0.25f, fadeOut = 0.35f; [Tooltip("나타날 때 아래에서 올라오는 거리")] public float rise = 0f;
        CanvasGroup g; float target; bool init; Vector2 home; RectTransform rt; float hideAt = -1f;
        public bool Shown { get { return init && target > 0f; } }
        void Init() { if (init) return; init = true; g = GetComponent<CanvasGroup>(); rt = (RectTransform)transform; home = rt.anchoredPosition; g.alpha = 0f; }
        /// <summary>자리를 옮길 때 씀</summary>
        public void MoveHome(Vector2 p) { Init(); home = p; Place(); }
        public Vector2 Home { get { Init(); return home; } }
        /// <summary>seconds 가 0보다 크면 그만큼 보이고 저절로 사라짐</summary>
        public void Show(float seconds = -1f) { Init(); target = 1f; hideAt = seconds > 0f ? Time.unscaledTime + fadeIn + seconds : -1f; gameObject.SetActive(true); g.blocksRaycasts = true; Place(); }
        public void Hide(bool instant = false) { Init(); target = 0f; hideAt = -1f; g.blocksRaycasts = false; if (instant || !gameObject.activeInHierarchy) { g.alpha = 0f; gameObject.SetActive(false); } }
        void Update()
        {
            if (!init) { Init(); if (target == 0f) { gameObject.SetActive(false); return; } }
            if (hideAt > 0f && Time.unscaledTime >= hideAt) Hide();
            if (g.alpha != target) { g.alpha = Mathf.MoveTowards(g.alpha, target, Mathf.Min(Time.unscaledDeltaTime, .05f) / Mathf.Max(.01f, target > 0f ? fadeIn : fadeOut)); Place(); }
            if (g.alpha <= 0f && target <= 0f) gameObject.SetActive(false);
        }
        void Place() { if (rt) rt.anchoredPosition = home + Vector2.down * rise * (1f - g.alpha) * (1f - g.alpha); }
    }
}
