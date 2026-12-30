using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 짧은 안내 문구 채널(7-2): 화면 중앙 상단 알림("접이식 자를 획득하였습니다." 등, 목표 양피지와 같은 형식)과
    /// 화면 중앙 우측 튜토리얼 안내(인벤토리 튜토리얼). 요청한 소유자만 바꾸거나 숨길 수 있다.
    /// 알림은 차례로 보인다(Step 15): 앞 알림이 시간제이고 아직 남아 있으면 뒤에 온 시간제 알림은 줄을 선다. 기다리는 알림이 있으면 앞 알림은 최소 시간만 보이고 넘어간다.
    /// 컷신 대사 중이나 암전 중에는 보이지 않는다(시간은 계속 흐른다). 문구는 실행 중에 채운다.
    /// <see cref="official"/>이 연결되면 정식 UI의 획득 문구와 안내 창에 그린다(Step 18-1, DD-168).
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
        [Tooltip("정식 UI(씬에서 연결).")]
        [SerializeField] OfficialUi official;

        sealed class Slot
        {
            public object owner;
            public string text;
            public string icon;     // 아이템 식별자 등(정식 UI의 그림)
            public float remaining; // < 0: 숨길 때까지
            public float shown;     // 이 문구를 보인 시간
            public bool held;       // 인벤토리 보류: 숨기고 시간도 멈춘다
            public bool Active => owner != null;
        }

        /// <summary>기다리는 알림이 있을 때 앞 알림을 보이는 최소 시간 s(임시).</summary>
        public const float MinNoticeSeconds = 1.5f;
        const int MaxQueued = 8;

        readonly Slot notice = new(), hint = new();
        readonly List<(object owner, string text, float seconds, string icon)> queue = new();
        bool holding;

        public string NoticeText => notice.Active ? notice.text : string.Empty;
        public string HintText => hint.Active ? hint.text : string.Empty;
        public bool NoticeActive => notice.Active;
        public bool HintActive => hint.Active;
        public OfficialUi Official => official;
        public float NoticeAlpha => AlphaOf(notice, noticeGroup);
        public float HintAlpha => AlphaOf(hint, hintGroup);
        public object NoticeOwner => notice.owner;
        public int QueuedNoticeCount => queue.Count;
        public bool IsInventoryHeld => holding;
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

        float AlphaOf(Slot slot, CanvasGroup group) => official != null ? Visible(slot) ? 1f : 0f : group != null ? group.alpha : 0f;
        bool Visible(Slot slot) => slot.Active && !slot.held && !IsSuppressed();

        void Awake() => Apply();

        /// <summary>
        /// 중앙 상단 알림을 seconds초 동안 보인다(seconds ≤ 0이면 숨길 때까지).
        /// 시간제 알림이 이미 보이는 중이면 뒤에 줄을 선다. 어느 한쪽이라도 "숨길 때까지"면 기존처럼 바로 대체한다.
        /// </summary>
        /// <param name="icon">정식 UI에서 문구 옆에 보일 그림(아이템 식별자 또는 <see cref="OfficialUi.ChronoIconId"/>). 없으면 null.</param>
        public void ShowNotice(object owner, string text, float seconds, string icon = null)
        {
            if (owner == null) return;
            if (notice.Active && notice.remaining > 0f && seconds > 0f)
            {
                if (queue.Count < MaxQueued) queue.Add((owner, text, seconds, icon));
                return;
            }
            if (holding && seconds > 0f) { queue.Add((owner, text, seconds, icon)); return; }
            Set(notice, owner, text, seconds, icon);
        }

        public void HideNotice(object owner)
        {
            queue.RemoveAll(q => ReferenceEquals(q.owner, owner));
            Clear(notice, owner);
        }

        /// <summary>
        /// 인벤토리를 여는 동안 이미 보이던 알림·안내를 숨기고 남은 시간을 멈춘다(DD-140). 보류 중 새로 온 튜토리얼 안내는 보이고, 새 알림은 닫은 뒤에 보인다.
        /// </summary>
        public void BeginInventoryHold()
        {
            if (holding) return;
            holding = true;
            notice.held = notice.Active;
            hint.held = hint.Active;
            Apply();
        }

        public void EndInventoryHold()
        {
            if (!holding) return;
            holding = notice.held = hint.held = false;
            Apply();
        }
        /// <summary>중앙 우측 튜토리얼 안내.</summary>
        public void ShowHint(object owner, string text, float seconds) => Set(hint, owner, text, seconds);
        public void HideHint(object owner) => Clear(hint, owner);

        public void HideAll(object owner)
        {
            HideNotice(owner);
            Clear(hint, owner);
        }

        void OnDisable() => EndInventoryHold();

        void Set(Slot slot, object owner, string text, float seconds, string icon = null)
        {
            if (owner == null) return;
            slot.icon = icon;
            slot.owner = owner;
            slot.text = text ?? string.Empty;
            slot.remaining = seconds > 0f ? seconds : -1f;
            slot.shown = 0f;
            slot.held = false;
            Apply();
        }

        void Clear(Slot slot, object owner)
        {
            if (!slot.Active || !ReferenceEquals(slot.owner, owner)) return;
            slot.owner = null;
            slot.text = null;
            slot.held = false;
            Apply();
        }

        bool IsSuppressed()
        {
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) return true;
            return fader != null && fader.Alpha > 0.001f;
        }

        void Update()
        {
            float dt = GamePause.UnscaledDeltaTime; // 메뉴로 게임이 멈춘 동안 알림 시간은 흐르지 않는다
            if (notice.Active && !notice.held && notice.remaining > 0f && queue.Count > 0 && notice.shown + dt >= MinNoticeSeconds) notice.remaining = 0f;
            Tick(notice, dt);
            Tick(hint, hint.held ? 0f : Time.unscaledDeltaTime); // 안내는 인벤토리 튜토리얼이 창 안에서도 쓴다. 보류한 안내는 멈춘다
            if (!notice.Active && !holding && queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                Set(notice, next.owner, next.text, next.seconds, next.icon);
            }
            Apply();
        }

        static void Tick(Slot slot, float dt)
        {
            if (!slot.Active || slot.held || slot.remaining < 0f) return;
            slot.shown += dt;
            slot.remaining -= dt;
            if (slot.remaining <= 0f)
            {
                slot.owner = null;
                slot.text = null;
            }
        }

        void Apply()
        {
            if (official != null)
            {
                official.SetNotice(Visible(notice) ? notice.text : null, notice.icon);
                official.SetHint(Visible(hint) ? hint.text : null);
            }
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
            if (group != null) group.alpha = slot.Active && !slot.held && !suppressed ? 1f : 0f;
        }
    }
}
