using AlicesLastHope.Dialogue;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 짧은 안내 문구 채널(7-2): 화면 중앙 상단 알림("접이식 자를 획득하였습니다." 등, 목표 양피지와 같은 형식)과
    /// 화면 중앙 우측 튜토리얼 안내(인벤토리 튜토리얼). 요청한 소유자만 바꾸거나 숨길 수 있다.
    /// 컷신 대사 중이나 암전 중에는 보이지 않는다(시간은 계속 흐른다). 문구는 실행 중에 채운다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageNoticeView : MonoBehaviour
    {
        [SerializeField] CanvasGroup noticeGroup;
        [SerializeField] TMP_Text noticeText;
        [SerializeField] CanvasGroup hintGroup;
        [SerializeField] TMP_Text hintText;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;

        sealed class Slot
        {
            public object owner;
            public string text;
            public float remaining; // < 0: 숨길 때까지
            public bool Active => owner != null;
        }

        readonly Slot notice = new(), hint = new();

        public string NoticeText => notice.Active ? notice.text : string.Empty;
        public string HintText => hint.Active ? hint.text : string.Empty;
        public bool NoticeActive => notice.Active;
        public bool HintActive => hint.Active;
        public float NoticeAlpha => noticeGroup != null ? noticeGroup.alpha : 0f;
        public float HintAlpha => hintGroup != null ? hintGroup.alpha : 0f;
        public object NoticeOwner => notice.owner;
        public bool Suppressed => IsSuppressed();
        public TMP_Text NoticeLabel => noticeText;
        public TMP_Text HintLabel => hintText;

        internal void Configure(CanvasGroup noticeCanvas, TMP_Text noticeLabel, CanvasGroup hintCanvas, TMP_Text hintLabel, DialogueRunner runner, ScreenFader screenFader)
        {
            noticeGroup = noticeCanvas;
            noticeText = noticeLabel;
            hintGroup = hintCanvas;
            hintText = hintLabel;
            dialogueRunner = runner;
            fader = screenFader;
        }

        void Awake() => Apply();

        /// <summary>중앙 상단 알림을 seconds초 동안 보인다(seconds ≤ 0이면 숨길 때까지). 다른 소유자의 알림은 대체한다.</summary>
        public void ShowNotice(object owner, string text, float seconds) => Set(notice, owner, text, seconds);
        public void HideNotice(object owner) => Clear(notice, owner);
        /// <summary>중앙 우측 튜토리얼 안내.</summary>
        public void ShowHint(object owner, string text, float seconds) => Set(hint, owner, text, seconds);
        public void HideHint(object owner) => Clear(hint, owner);

        public void HideAll(object owner)
        {
            Clear(notice, owner);
            Clear(hint, owner);
        }

        void Set(Slot slot, object owner, string text, float seconds)
        {
            if (owner == null) return;
            slot.owner = owner;
            slot.text = text ?? string.Empty;
            slot.remaining = seconds > 0f ? seconds : -1f;
            Apply();
        }

        void Clear(Slot slot, object owner)
        {
            if (!slot.Active || !ReferenceEquals(slot.owner, owner)) return;
            slot.owner = null;
            slot.text = null;
            Apply();
        }

        bool IsSuppressed()
        {
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return true;
            return fader != null && fader.Alpha > 0.001f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Tick(notice, dt);
            Tick(hint, dt);
            Apply();
        }

        static void Tick(Slot slot, float dt)
        {
            if (!slot.Active || slot.remaining < 0f) return;
            slot.remaining -= dt;
            if (slot.remaining <= 0f)
            {
                slot.owner = null;
                slot.text = null;
            }
        }

        void Apply()
        {
            bool hide = IsSuppressed();
            ApplySlot(notice, noticeGroup, noticeText, hide);
            ApplySlot(hint, hintGroup, hintText, hide);
        }

        static void ApplySlot(Slot slot, CanvasGroup group, TMP_Text label, bool suppressed)
        {
            if (label != null)
            {
                string want = slot.Active ? slot.text : string.Empty;
                if (label.text != want) label.text = want;
            }
            if (group != null) group.alpha = slot.Active && !suppressed ? 1f : 0f;
        }
    }
}
