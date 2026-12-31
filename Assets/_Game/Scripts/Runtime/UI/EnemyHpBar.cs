using AlicesLastHope.Combat;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 잡몹 머리 위 체력바. <see cref="EnemyHealth"/>가 있는 적 프리팹의 루트에 붙인다. 처음 맞을 때 나타난다.
    /// 화면에 그리기만 하고 HP나 판정은 바꾸지 않는다. 위치는 <see cref="LockOn.LockOnMarker"/>처럼 카메라가 갱신된 직후에 계산한다.
    /// 장식 없는 직사각형이며 색은 앨리스 체력바(<see cref="AlicesLastHope.Forest.ForestHpHud"/>)와 같다.
    /// 막대는 적의 발 위치를 기준으로 떠 있어, 비틀거리거나 쓰러져도 흔들리지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1100)]
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class EnemyHpBar : MonoBehaviour
    {
        const int MaxDigits = 5;
        const int DigitCells = 10;
        /// <summary>기존 HUD 캔버스보다 뒤에 그린다.</summary>
        const int SortingOrder = -10;

        [SerializeField] EnemyHpBarStyle style;

        readonly EnemyHpBarTimeline timeline = new();
        readonly RawImage[] digits = new RawImage[MaxDigits];
        EnemyHealth health;
        GameObject view;
        RectTransform bar;
        Image healthFill, trailFill;
        float topHeight;
        int layoutHeight;

        public bool Shown => view != null && view.activeSelf;
        public EnemyHpBarTimeline Timeline => timeline;

        public void Configure(EnemyHpBarStyle value) => style = value;

        void Awake()
        {
            health = GetComponent<EnemyHealth>();
            topHeight = MeasureTop();
        }

        void OnEnable()
        {
            health.Damaged += OnDamaged;
            health.Restored += OnRestored;
            CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
        }

        void OnDisable()
        {
            health.Damaged -= OnDamaged;
            health.Restored -= OnRestored;
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);
            Hide();
        }

        void OnDestroy()
        {
            if (view != null) Destroy(view);
        }

        void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (style == null) return;
            timeline.Hit((float)health.Current / Mathf.Max(1, health.Max), info.amount, result == DamageResult.Killed, Time.time, style);
        }

        void OnRestored()
        {
            timeline.Reset();
            Hide();
        }

        void OnCameraUpdated(CinemachineBrain brain)
        {
            if (brain != null && brain.OutputCamera == Camera.main) Refresh(brain.OutputCamera);
        }

        // Cinemachine Brain이 없는 씬의 대비. 있으면 위 이벤트가 카메라 갱신 뒤 다시 계산한다.
        void LateUpdate() => Refresh(Camera.main);

        void Refresh(Camera cam)
        {
            float now = Time.time;
            if (style == null || cam == null || !timeline.Visible(now, style)) { Hide(); return; }
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * (topHeight + style.headGap));
            if (screen.z <= cam.nearClipPlane) { Hide(); return; }
            if (view == null) Build();
            if (!view.activeSelf) view.SetActive(true);
            if (layoutHeight != Screen.height) Layout();
            // 얇은 줄이 번지지 않게 화면 픽셀에 맞춘다.
            Vector2 size = bar.sizeDelta;
            bar.anchoredPosition = new Vector2(Mathf.Round(screen.x - size.x * 0.5f), Mathf.Round(screen.y + size.y));
            Draw(now);
        }

        void Hide()
        {
            if (view != null && view.activeSelf) view.SetActive(false);
        }

        void Draw(float now)
        {
            float full = Px(style.fillWidth);
            float hp = Mathf.Round(full * timeline.Health);
            float trail = Mathf.Round(full * timeline.Trail(now, style));
            if (timeline.Health > 0f) hp = Mathf.Max(1f, hp); // 살아 있으면 조금이라도 보인다
            Fill(healthFill, 0f, hp);
            Fill(trailFill, hp, trail);

            bool number = timeline.NumberVisible(now, style);
            string text = number ? timeline.Damage.ToString() : string.Empty;
            for (int i = 0; i < MaxDigits; i++)
            {
                bool on = i < text.Length;
                digits[i].enabled = on;
                if (on) digits[i].uvRect = new Rect((text[i] - '0') / (float)DigitCells, 0f, 1f / DigitCells, 1f);
            }
        }

        void Fill(Image image, float from, float to)
        {
            image.enabled = to > from;
            image.rectTransform.anchoredPosition = new Vector2(Edge + from, -Edge);
            image.rectTransform.sizeDelta = new Vector2(to - from, image.rectTransform.sizeDelta.y);
        }

        /// <summary>몸 높이와 머리 장식(찻잔 모자, 태엽 등 뼈에 붙인 모델) 중 높은 쪽. 발밑 기준 m.</summary>
        float MeasureTop()
        {
            var body = GetComponent<CharacterController>();
            float top = body != null ? (body.center.y + body.height * 0.5f) * Mathf.Abs(transform.lossyScale.y) : health.AimPoint.y - transform.position.y;
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
                if (r.enabled) top = Mathf.Max(top, r.bounds.max.y - transform.position.y);
            return top;
        }

        // ------------------------------------------------------------------ 화면 만들기

        /// <summary>1080p 기준 px을 지금 화면의 정수 px로 바꾼다. 0이 아니면 최소 1px.</summary>
        static float Px(float value) => value <= 0f ? 0f : Mathf.Max(1f, Mathf.Round(value * Screen.height / 1080f));

        /// <summary>막대 바깥에서 색 막대까지의 두께(금색 줄 + 틈).</summary>
        float Edge => Px(style.borderWidth) + Px(style.gap);

        void Build()
        {
            view = new GameObject("EnemyHpBar (" + name + ")", typeof(Canvas));
            var canvas = view.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            bar = Attach(new GameObject("Bar", typeof(RectTransform)), view.transform);
            bar.anchorMin = bar.anchorMax = Vector2.zero; // 화면 왼쪽 아래 기준 = 화면 px 좌표
            Add<Image>("Border", style.borderColor);
            Add<Image>("Back", style.backColor);
            healthFill = Add<Image>("Health", style.healthColor);
            trailFill = Add<Image>("Trail", style.trailColor);
            for (int i = 0; i < MaxDigits; i++)
            {
                digits[i] = Add<RawImage>("Digit" + i, style.digitColor);
                digits[i].texture = style.digitsTexture;
            }
            Layout();
        }

        void Layout()
        {
            layoutHeight = Screen.height;
            float edge = Edge, line = Px(style.borderWidth), fill = Px(style.fillHeight);
            float w = Px(style.fillWidth) + edge * 2f, h = fill + edge * 2f;
            bar.sizeDelta = new Vector2(w, h);
            Place("Border", 0f, 0f, w, h);
            Place("Back", line, line, w - line * 2f, h - line * 2f);
            Place("Health", edge, edge, 0f, fill);
            Place("Trail", edge, edge, 0f, fill);
            float scale = Screen.height / 1080f;
            float digitHeight = Px(style.digitHeight);
            float digitWidth = style.digitsTexture != null ? Mathf.Round(digitHeight * style.digitsTexture.width / DigitCells / style.digitsTexture.height) : digitHeight * 0.5f;
            for (int i = 0; i < MaxDigits; i++)
                Place("Digit" + i, Mathf.Round((style.digitOffset.x + style.digitAdvance * i) * scale), Mathf.Round(style.digitOffset.y * scale), digitWidth, digitHeight);
        }

        T Add<T>(string partName, Color color) where T : Graphic
        {
            var go = new GameObject(partName, typeof(RectTransform));
            Attach(go, bar);
            var graphic = go.AddComponent<T>();
            graphic.color = color;
            graphic.raycastTarget = false;
            return graphic;
        }

        static RectTransform Attach(GameObject go, Transform parent)
        {
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            return rect;
        }

        void Place(string partName, float x, float y, float w, float h)
        {
            var rect = (RectTransform)bar.Find(partName);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }
    }
}
