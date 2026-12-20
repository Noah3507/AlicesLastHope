using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 플레이어 체력 HUD. Step 11(D8)의 임시 막대를 Step 12(DD-119~DD-121)에서 기본 UI 체력바 아트(장미 팔각 프레임 + 가로 바)로 바꿨다. 클래스 이름은 그대로 둔다.
    /// 값은 <see cref="PlayerHealth"/>의 HealthChanged·Restored 이벤트로 받고, 화면 연출(피해 잔상·회복 채움·위험 깜빡임)은 <see cref="HpBarAnimator"/>가 계산한다.
    /// 실제 HP·판정은 PlayerHealth가 즉시 정하며 이 표시를 읽는 게임 로직은 없다.
    /// 보이는 조건: 지금 씬에서 전투가 허용될 때(<see cref="CombatScenePolicy.CombatAllowedNow"/>: 마력숲은 세션 해금, CombatTest는 로컬 해금) 그리고
    /// 컷씬 모드 대사가 재생 중이 아니고 화면 암전(<see cref="ScreenFader"/> 알파 &gt; 0)이 아닐 때(DD-066, <see cref="StageNoticeView"/>와 같은 규칙). 게임플레이 대사 중에는 보인다.
    /// 다시 보일 때는 현재 HP로 바로 맞춘다(숨긴 동안의 잔상·회복 진행을 남기지 않음).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestHpHud : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [Tooltip("현재 체력(빨강). anchorMax.x가 표시 비율이다.")]
        [SerializeField] RectTransform fill;
        [Tooltip("피해 잔상(금색). anchorMax.x가 잔상 끝 비율이다.")]
        [SerializeField] RectTransform trail;
        [SerializeField] TMP_Text label;
        [SerializeField] PlayerHealth health;
        [SerializeField] Image frame;
        [SerializeField] Image bar;
        [SerializeField] Sprite frameNormal;
        [SerializeField] Sprite frameDanger;
        [SerializeField] Sprite barNormal;
        [SerializeField] Sprite barDanger;
        [Tooltip("컷씬 모드 대사 중 숨김(DD-066). 없으면 검사하지 않는다(CombatTest).")]
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("암전·페이드 중 숨김. 없으면 검사하지 않는다(CombatTest).")]
        [SerializeField] ScreenFader fader;
        [Tooltip("좁은 화면(4:3 등)에서 가운데 위 목표 양피지(폭 640)와 겹치지 않게 HUD를 줄인다. 양피지 절반 폭 + 간격(기준 px).")]
        [SerializeField, Min(0f)] float topCenterClearHalfWidth = 332f;
        [Tooltip("HUD 오른쪽 끝(가로 바 끝, 기준 px).")]
        [SerializeField, Min(1f)] float hudRightEdge = 588f;

        readonly HpBarAnimator animator = new();
        PlayerHealth subscribed;
        bool shown;
        RectTransform canvasRoot;

        public bool Visible => group != null && group.alpha > 0f;
        public string Text => label != null ? label.text : string.Empty;
        /// <summary>화면에 그린 현재 체력(빨강) 비율. 피해는 즉시, 회복은 0.5초 동안 실제 비율로 간다.</summary>
        public float FillRatio => fill != null ? fill.anchorMax.x : 0f;
        /// <summary>화면에 그린 피해 잔상 끝 비율(잔상이 없으면 FillRatio와 같다).</summary>
        public float TrailRatio => trail != null ? trail.anchorMax.x : FillRatio;
        /// <summary>실제 HP 비율(PlayerHealth 기준).</summary>
        public float TargetRatio => animator.Target;
        public bool IsDanger => animator.IsDanger(Now);
        public float FrameAlpha => frame != null ? frame.color.a : 1f;
        public bool ShowsDangerArt => frame != null && frameDanger != null && frame.sprite == frameDanger;
        /// <summary>컷씬 대사·암전으로 숨겨야 하는 상태인지(전투 허용 여부와 별개).</summary>
        public bool Suppressed => IsSuppressed();
        public PlayerHealth Health => health;
        /// <summary>좁은 화면 맞춤 배율(1 = 원래 크기).</summary>
        public float FitScale => transform.localScale.x;

        static float Now => Time.unscaledTime;

        internal void Configure(CanvasGroup canvasGroup, RectTransform fillRect, TMP_Text text, PlayerHealth playerHealth)
        {
            group = canvasGroup;
            fill = fillRect;
            label = text;
            health = playerHealth;
        }

        void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        void OnDisable() => Unsubscribe();

        void Subscribe()
        {
            if (health == null || subscribed == health) return;
            Unsubscribe();
            subscribed = health;
            subscribed.HealthChanged += OnHealthChanged;
            subscribed.Restored += Refresh;
        }

        void Unsubscribe()
        {
            if (subscribed == null) return;
            subscribed.HealthChanged -= OnHealthChanged;
            subscribed.Restored -= Refresh;
            subscribed = null;
        }

        void OnHealthChanged(int _)
        {
            if (health == null) return;
            UpdateLabel();
            if (shown) animator.SetTarget(CurrentRatio(), Now);
            else animator.SetImmediate(CurrentRatio());
            ApplyVisuals();
        }

        void LateUpdate()
        {
            // 전투 허용·컷씬·암전은 이벤트가 없어 표시 여부만 매 프레임 맞춘다(값은 이벤트로 갱신).
            bool show = health != null && CombatScenePolicy.CombatAllowedNow && !IsSuppressed();
            if (show != shown)
            {
                shown = show;
                if (group != null) group.alpha = show ? 1f : 0f;
                if (show) Refresh();
            }
            if (shown) { FitWidth(); ApplyVisuals(); }
        }

        /// <summary>캔버스 논리 폭이 좁아 가운데 위 양피지 왼쪽 끝이 HUD 오른쪽 끝보다 앞에 오면 HUD를 왼쪽 위 기준으로 줄인다(16:9·21:9는 1).</summary>
        void FitWidth()
        {
            if (canvasRoot == null)
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas == null) return;
                canvasRoot = canvas.rootCanvas.transform as RectTransform;
                if (canvasRoot == null) return;
            }
            var root = canvasRoot;
            float available = root.rect.width * 0.5f - topCenterClearHalfWidth;
            float scale = Mathf.Clamp(available / hudRightEdge, 0.5f, 1f);
            if (!Mathf.Approximately(transform.localScale.x, scale)) transform.localScale = new Vector3(scale, scale, 1f);
        }

        bool IsSuppressed()
        {
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return true;
            return fader != null && fader.Alpha > 0.001f;
        }

        /// <summary>현재 HP로 바로 맞춘다(잔상·회복 진행·위험 깜빡임 상태를 지움). 재시작·새 게임·다시 보일 때.</summary>
        public void Refresh()
        {
            if (health == null) return;
            UpdateLabel();
            animator.SetImmediate(CurrentRatio());
            ApplyVisuals();
        }

        float CurrentRatio()
        {
            int max = Mathf.Max(1, health.Max);
            return (float)Mathf.Clamp(health.Current, 0, max) / max;
        }

        void UpdateLabel()
        {
            if (label == null || health == null) return;
            int max = Mathf.Max(1, health.Max);
            int cur = Mathf.Clamp(health.Current, 0, max);
            string text = $"HP {cur}/{max}";
            if (label.text != text) label.text = text;
        }

        void ApplyVisuals()
        {
            float now = Now;
            SetRight(fill, animator.Displayed(now));
            SetRight(trail, animator.Trail(now));
            bool danger = animator.IsDanger(now);
            float alpha = animator.FrameAlpha(now);
            Apply(frame, danger ? frameDanger : frameNormal, alpha);
            Apply(bar, danger ? barDanger : barNormal, alpha);
        }

        static void SetRight(RectTransform rect, float ratio)
        {
            if (rect == null) return;
            var a = rect.anchorMax;
            if (Mathf.Approximately(a.x, ratio)) return;
            a.x = ratio;
            rect.anchorMax = a;
        }

        static void Apply(Image image, Sprite sprite, float alpha)
        {
            if (image == null) return;
            if (sprite != null && image.sprite != sprite) image.sprite = sprite;
            var c = image.color;
            if (!Mathf.Approximately(c.a, alpha)) { c.a = alpha; image.color = c; }
        }
    }
}
