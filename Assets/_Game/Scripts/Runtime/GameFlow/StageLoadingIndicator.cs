using AlicesLastHope.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 씬 로드가 오래 걸릴 때 화면 오른쪽 아래에 작은 "불러오는 중…"을 보인다(7-2). 씬 전환을 넘어 살아 있다가 로드가 끝나면 스스로 사라진다.
    /// 글꼴은 현재 씬 정식 UI(없으면 HUD)의 본문 글꼴을 쓴다. 모든 HUD·암전 위에 그린다.
    /// </summary>
    public sealed class StageLoadingIndicator : MonoBehaviour
    {
        public const string Text = "불러오는 중…";
        public const int SortingOrder = 32000;

        AsyncOperation op;
        float delay;
        float started;
        CanvasGroup group;

        public static StageLoadingIndicator Current { get; private set; }
        public bool IsShowing => group != null && group.alpha > 0f;
        public float ShownAt { get; private set; } = -1f;

        public static StageLoadingIndicator Track(AsyncOperation operation, float delaySeconds)
        {
            if (operation == null) return null;
            if (Current != null) Destroy(Current.gameObject);
            var go = new GameObject("StageLoadingIndicator");
            DontDestroyOnLoad(go);
            var indicator = go.AddComponent<StageLoadingIndicator>();
            indicator.op = operation;
            indicator.delay = Mathf.Max(0f, delaySeconds);
            indicator.started = Time.realtimeSinceStartup;
            indicator.Build();
            Current = indicator;
            return indicator;
        }

        void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(transform, false);
            var rt = (RectTransform)textGo.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-48f, 40f);
            rt.sizeDelta = new Vector2(420f, 48f);
            var label = textGo.AddComponent<TextMeshProUGUI>();
            var official = FindAnyObjectByType<OfficialUi>();
            var hud = FindAnyObjectByType<GameHud>();
            if (official != null) label.font = official.Ui.texts.FontFor(0);
            else if (hud != null && hud.FontSet != null && hud.FontSet.bodyFont != null) label.font = hud.FontSet.bodyFont;
            label.fontSize = 30f;
            label.alignment = TextAlignmentOptions.BottomRight;
            label.color = new Color(1f, 1f, 1f, 0.85f);
            label.raycastTarget = false;
            label.text = Text;
        }

        void Update()
        {
            if (op == null || op.isDone)
            {
                Destroy(gameObject);
                return;
            }
            if (group.alpha <= 0f && Time.realtimeSinceStartup - started >= delay)
            {
                group.alpha = 1f;
                ShownAt = Time.realtimeSinceStartup - started;
            }
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }
    }
}
