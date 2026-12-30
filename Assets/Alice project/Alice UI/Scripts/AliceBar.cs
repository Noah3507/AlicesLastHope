using UnityEngine;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>체력 막대: 줄어든 만큼 노란 막대가 잠깐 남았다가 따라 내려옴</summary>
    public class AliceBar : MonoBehaviour
    {
        public Image fill, lag; [Tooltip("노란 막대가 기다리는 시간 (초)")] public float lagDelay = 0.45f; public float lagSpeed = 0.45f, fillSpeed = 6f;
        float target = 1f, lagV = 1f, cur = 1f, wait;
        public float Value { get { return target; } }
        public void Set(float v, bool instant = false)
        {
            v = Mathf.Clamp01(v); if (v < target) wait = lagDelay; target = v; if (instant) { cur = lagV = v; wait = 0f; } Draw();
        }
        void Update()
        {
            float dt = Time.unscaledDeltaTime; if (cur == target && lagV == target) return;
            cur = Mathf.MoveTowards(cur, target, dt * fillSpeed * Mathf.Max(0.05f, Mathf.Abs(cur - target)) + dt * 0.02f);
            if (lagV < cur) lagV = cur; else if (wait > 0f) wait -= dt; else lagV = Mathf.MoveTowards(lagV, target, dt * lagSpeed);
            Draw();
        }
        void Draw() { if (fill) fill.fillAmount = cur; if (lag) lag.fillAmount = lagV; }
    }
}
