using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>
    /// 시간 정지 능력 UI (회중시계 + 태엽 막대 + 멈춘 동안의 금빛 화면). 해금 전에는 아무것도 보이지 않음.
    ///   Unlock()          2장 시작에서 능력을 얻었을 때 한 번
    ///   Begin(3f)         ALT 를 눌러 시간이 멈춘 순간 (멈춰 있는 시간)
    ///   End()             시간이 다시 흐를 때 (Begin 의 시간이 다 되면 저절로 불림)
    ///   StartCooldown(12f) 다시 쓸 수 있을 때까지
    /// </summary>
    public class AliceTimeStopUI : MonoBehaviour
    {
        public AliceUIText texts; public AliceFade dial, overlay; public RectTransform hand; public Image fill; public CanvasGroup emblem; public TMP_Text seconds; public Image glow;
        [Tooltip("처음부터 해금된 상태로 시작 (2장 이후 씬에서 켜기)")] public bool unlockedAtStart;
        public bool Unlocked { get; private set; }
        public bool Active { get; private set; }
        public bool Ready { get { return Unlocked && !Active && cool <= 0f; } }
        public event Action<bool> UnlockChanged;
        float cool, coolMax = 1f, left, total = 1f, startedAt;

        void Start() { if (unlockedAtStart) Unlock(false); }
        public void Unlock(bool showGuide = true)
        {
            if (!Unlocked) { Unlocked = true; if (UnlockChanged != null) UnlockChanged(true); }
            dial.Show(); Draw(1f); if (showGuide && texts) { var ui = GetComponentInParent<AliceUI>(); if (ui) ui.ShowGuide(texts.guideTimeStop, 6f); }
        }
        public void Lock() { Unlocked = false; End(); cool = 0f; dial.Hide(); if (UnlockChanged != null) UnlockChanged(false); }
        public void Begin(float sec) { if (!Unlocked) return; Active = true; left = total = Mathf.Max(.1f, sec); startedAt = Time.unscaledTime; overlay.Show(); }
        public void End() { if (!Active) { overlay.Hide(true); return; } Active = false; overlay.Hide(); }
        public void StartCooldown(float sec) { cool = coolMax = Mathf.Max(.01f, sec); }

        void Update()
        {
            float dt = Time.deltaTime; if (cool > 0f) cool = Mathf.Max(0f, cool - dt);
            if (Active)
            {
                left -= dt; seconds.text = Mathf.Max(0f, left).ToString("0.0"); float t = Time.unscaledTime - startedAt;
                emblem.alpha = Mathf.Lerp(.55f, .10f, Mathf.Clamp01((t - .35f) / .5f));      // 처음에만 크게 보이고 곧 옅어짐 (시야를 가리지 않게)
                emblem.transform.localScale = Vector3.one * Mathf.Lerp(.86f, 1f, 1f - Mathf.Exp(-6f * t)); Draw(Mathf.Clamp01(left / total)); if (left <= 0f) End();
            }
            else Draw(cool > 0f ? 1f - cool / coolMax : 1f);
        }
        void Draw(float v) { if (fill) { fill.fillAmount = v; fill.color = v >= 1f ? Color.white : new Color(1, 1, 1, .7f); } if (hand) hand.localEulerAngles = new Vector3(0, 0, -360f * v); }
    }
}
