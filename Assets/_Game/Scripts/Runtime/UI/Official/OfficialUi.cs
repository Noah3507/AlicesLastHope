using System;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AliceUISystem;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 기획 담당자가 만든 정식 UI(<see cref="AliceUI"/>)와 게임을 잇는 창구(Step 18-1, DD-168). 씬마다 하나, 프리팹 Variant의 루트에 둔다.
    /// 무엇을 언제 보일지는 기존 표시 클래스(<see cref="ObjectiveView"/>·<see cref="StageNoticeView"/>·<see cref="InteractPromptView"/>·<see cref="MovementTutorialView"/>)가
    /// 정하고, 여기서는 정식 UI의 해당 부품에 그대로 그린다. 게임 상태를 저장하거나 바꾸지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-190)] // AliceUI(-200) 바로 뒤
    [DisallowMultipleComponent]
    public sealed class OfficialUi : MonoBehaviour
    {
        /// <summary>안내 창 하나를 나눠 쓰는 순서. 뒤가 먼저 보인다.</summary>
        public enum GuideChannel { Movement = 0, Hint = 1, Interact = 2 }

        /// <summary>문구 에셋(<see cref="AliceUIText"/>)에서 보일 안내.</summary>
        public enum GuideKind { Move, Interact, Inventory, Combat, Hotkey, InventoryTip1, InventoryTip2 }

        /// <summary>기존 안내 문구(코드 상수) → 정식 UI 안내.</summary>
        [Serializable]
        public struct HintRoute
        {
            public string text;
            public GuideKind guide;
            [Tooltip("작게 오른쪽 위에(전투 중 시야를 가리지 않게).")]
            public bool compact;
        }

        public const string ChronoIconId = "chrono";
        const string ObjectivePrefix = "목표: ";
        static readonly Vector2 Reference = new(1920f, 1080f);

        [SerializeField] AliceUI ui;
        [SerializeField] OfficialInventoryMirror items;
        [Tooltip("1920×1080 좌표로 만든 창 내용. 논리 화면이 더 좁거나 낮으면 줄인다.")]
        [SerializeField] RectTransform[] scaledContents = Array.Empty<RectTransform>();
        [SerializeField] HintRoute[] hintRoutes = Array.Empty<HintRoute>();

        readonly AliceGuide[] guides = new AliceGuide[3];
        readonly bool[] compact = new bool[3];
        readonly Dictionary<string, AliceGuide> plainGuides = new();
        AliceGuide shownGuide;
        string promptText, noticeText, tipText;
        bool objectiveShown;
        float lastObjectiveAlpha;
        RectTransform root;
        Vector2 fittedSize;

        public AliceUI Ui => ui;
        public OfficialInventoryMirror Items => items;
        public float ContentScale { get; private set; } = 1f;
        public string ObjectiveText => ui.objectiveText.text;
        public bool ObjectiveShown => objectiveShown;
        /// <summary>보이는 안내 창(없으면 null).</summary>
        public AliceGuide ShownGuide => shownGuide;
        public string PromptText => promptText;
        public string NoticeText => noticeText;
        public string TipText => tipText;

        void Awake()
        {
            root = (RectTransform)ui.transform;
            GameSettings.ApplyVolume(); // AliceUI가 저장 값을 검사 없이 적용한 뒤
            FitContents();
        }

        void Start() => Prewarm();

        void LateUpdate() => FitContents();

        void FitContents()
        {
            Vector2 size = root.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            float scale = Mathf.Min(1f, Mathf.Min(size.x / Reference.x, size.y / Reference.y));
            if (size == fittedSize) return;
            fittedSize = size;
            ContentScale = scale;
            foreach (var c in scaledContents) if (c != null) c.localScale = new Vector3(scale, scale, 1f);
            // 체력 막대(왼쪽 위)와 목표(위 가운데)는 나란히 있어 좁은 화면에서 겹친다. 왼쪽 여백은 그대로라 남은 반 폭의 비율로 줄인다.
            float margin = ui.hpGroup.anchoredPosition.x;
            float row = Mathf.Min(1f, (size.x * 0.5f - margin) / (Reference.x * 0.5f - margin));
            ui.hpGroup.localScale = ui.objective.transform.localScale = new Vector3(row, row, 1f);
        }

        // ------------------------------------------------------------------ 목표

        /// <summary>정식 UI는 "목표" 제목을 따로 보이므로 문구 앞의 "목표: "를 뺀다.</summary>
        public void SetObjective(string text)
        {
            text ??= string.Empty;
            ui.objectiveText.text = text.StartsWith(ObjectivePrefix, StringComparison.Ordinal) ? text.Substring(ObjectivePrefix.Length) : text;
        }

        /// <summary>표시 시간은 기존 목표 타임라인이 정한다. 밝아지거나 다 보이면 켜고, 어두워지기 시작하면 정식 UI의 사라지는 연출로 끈다.</summary>
        public void SetObjectiveAlpha(float alpha)
        {
            bool show = alpha > 0f && (alpha >= 1f || alpha > lastObjectiveAlpha || objectiveShown && alpha == lastObjectiveAlpha);
            lastObjectiveAlpha = alpha;
            if (show == objectiveShown) return;
            objectiveShown = show;
            if (show) ui.objective.Show();
            else ui.objective.Hide();
        }

        // ------------------------------------------------------------------ 대사(Step 18-2, DD-179)
        // 줄 순서·글자 속도·자동 진행·입력은 DialogueRunner가 정한다. 정식 대사창의 타자 효과와 자동 대사(AliceDialogueBox.ShowLine·Say)는 쓰지 않는다.

        public bool DialogueShown => ui.dialogue.fade.Shown;
        /// <summary>대사창에 실제로 그린 글(줄바꿈 포함).</summary>
        public string DialogueText => ui.dialogue.line.text;

        /// <param name="instantHide">숨길 때 사라지는 연출 없이 바로 끈다.</param>
        public void SetDialogueVisible(bool visible, bool instantHide)
        {
            var d = ui.dialogue;
            if (visible) d.fade.Show();
            else d.fade.Hide(instantHide);
        }

        /// <summary>한 줄을 새로 그린다. 대사창이 켜진 뒤에 불러야 글자 폭을 잴 수 있다. 줄바꿈은 띄어쓰기를 바꿔 넣으므로 글자 수는 원문과 같다.</summary>
        public void ShowDialogue(string speaker, string text, bool showHint)
        {
            var d = ui.dialogue;
            d.speaker.richText = d.line.richText = false;
            d.speaker.text = speaker;
            d.line.maxVisibleCharacters = 0;
            d.line.text = WordWrap.Balanced(d.line, text, d.line.rectTransform.rect.width);
            d.ShowHint(showHint);
        }

        public void SetDialogueCharacters(int count) => ui.dialogue.line.maxVisibleCharacters = Mathf.Max(0, count);

        public void SetDialogueNext(bool show) => ui.dialogue.ShowNext(show);

        // ------------------------------------------------------------------ 보스 체력바(Step 21)

        public bool BossShown { get; private set; }
        public string BossNameText => ui.bossName.text;

        /// <summary>정식 보스 체력바를 가득 찬 상태로 보인다. 보이는 동안 대사창은 정식 UI가 위로 올린다.</summary>
        public void ShowBoss(string bossName)
        {
            BossShown = true;
            ui.ShowBoss(bossName);
        }

        /// <summary>실제 보스 HP를 그대로 그린다. 짧은 시간의 피해 합계 표시는 정식 UI가 한다.</summary>
        public void SetBossHp(int hp, int max)
        {
            if (BossShown) ui.SetBossHp(hp, max);
        }

        public void HideBoss()
        {
            if (!BossShown) return;
            BossShown = false;
            ui.HideBoss();
        }

        // ------------------------------------------------------------------ 승리 화면(Step 21-2)

        public bool VictoryShown { get; private set; }

        /// <summary>
        /// 정식 승리 화면을 보인다. chrono는 이미 받은 양이고 표시만 한다(0이면 줄을 숨긴다).
        /// 제공된 <see cref="AliceUI.ShowVictory"/>는 크로노를 직접 더하고 시간도 스스로 재므로 쓰지 않는다.
        /// </summary>
        public void ShowVictory(int chrono)
        {
            VictoryShown = true;
            ui.victoryRewardRoot.SetActive(chrono > 0);
            if (chrono > 0) ui.victoryReward.text = AliceUIText.Fill(ui.texts.noticeChrono, chrono.ToString("N0"));
            ui.SetHudVisible(false);
            ui.victory.Show();
        }

        public void HideVictory()
        {
            if (!VictoryShown) return;
            VictoryShown = false;
            ui.victory.Hide();
            ui.SetHudVisible(true);
        }

        // ------------------------------------------------------------------ 상호작용·획득 알림

        /// <summary>F 안내. null이면 숨긴다.</summary>
        public void SetPrompt(string text)
        {
            if (promptText == text && (text == null || ui.prompt.Shown)) return;
            promptText = text;
            if (text != null) ui.ShowPrompt(text);
            else ui.HidePrompt();
        }

        /// <summary>획득 알림. null이면 숨긴다. iconId는 아이템 식별자 또는 <see cref="ChronoIconId"/>.</summary>
        public void SetNotice(string text, string iconId)
        {
            if (noticeText == text) return;
            noticeText = text;
            if (text != null) ui.ShowNotice(text, iconId == ChronoIconId ? ui.chronoIcon : items.Icon(iconId), -1f);
            else ui.notice.Hide();
        }

        // ------------------------------------------------------------------ 안내 창

        public void SetMovementGuide(bool show) => SetGuide(GuideChannel.Movement, show ? ui.texts.guideMove : null, false);

        public void SetInteractGuide(bool show) => SetGuide(GuideChannel.Interact, show ? ui.texts.guideInteract : null, false);

        /// <summary>기존 안내 문구를 정식 안내 창(또는 인벤토리 안의 안내 줄)에 보인다. null이면 숨긴다.</summary>
        public void SetHint(string text)
        {
            var route = text == null ? default : Array.Find(hintRoutes, r => r.text == text);
            bool isTip = text != null && route.text != null && route.guide is GuideKind.InventoryTip1 or GuideKind.InventoryTip2;
            SetTip(isTip ? route.guide == GuideKind.InventoryTip1 ? ui.texts.inventoryTip1 : ui.texts.inventoryTip2 : null);
            SetGuide(GuideChannel.Hint, text == null || isTip ? null : route.text != null ? Guide(route.guide) : Plain(text), route.compact);
        }

        AliceGuide Guide(GuideKind kind) => kind switch
        {
            GuideKind.Move => ui.texts.guideMove,
            GuideKind.Interact => ui.texts.guideInteract,
            GuideKind.Combat => ui.texts.guideCombat,
            GuideKind.Hotkey => ui.texts.guideHotkey,
            _ => ui.texts.guideInventory,
        };

        AliceGuide Plain(string text)
        {
            if (!plainGuides.TryGetValue(text, out var g)) plainGuides[text] = g = new AliceGuide("안내", new AliceGuide.Row(string.Empty, text));
            return g;
        }

        void SetGuide(GuideChannel channel, AliceGuide guide, bool small)
        {
            guides[(int)channel] = guide;
            compact[(int)channel] = small;
            AliceGuide want = null;
            bool wantCompact = false;
            for (int i = guides.Length - 1; i >= 0 && want == null; i--) { want = guides[i]; wantCompact = compact[i]; }
            if (ReferenceEquals(want, shownGuide)) return;
            shownGuide = want;
            if (want != null) ui.ShowGuide(want, -1f, wantCompact);
            else ui.HideGuide();
        }

        // ------------------------------------------------------------------ 인벤토리 안의 안내 줄

        float failureUntil;

        /// <summary>인벤토리 안내 줄에 이유를 잠깐 보인다. 튜토리얼 안내보다 먼저 보인다.</summary>
        public void ShowFailure(string text, float seconds)
        {
            var s = ui.inventoryScreen;
            s.tipText.text = text;
            s.tip.Show(seconds);
            failureUntil = Time.unscaledTime + seconds;
            tipText = null;
        }

        public void ClearFailure()
        {
            if (failureUntil <= 0f) return;
            failureUntil = 0f;
            ui.inventoryScreen.tip.Hide();
        }

        void SetTip(string text)
        {
            if (failureUntil > 0f)
            {
                if (Time.unscaledTime < failureUntil) return;
                failureUntil = 0f;
            }
            if (tipText == text) return;
            tipText = text;
            var s = ui.inventoryScreen;
            if (text == null) { s.tip.Hide(); return; }
            s.tipText.text = text;
            s.tip.Show();
        }

        // ------------------------------------------------------------------ 글자 미리 만들기(DD-084 ⑤와 같은 방식)

        void Prewarm()
        {
            var texts = GetComponentsInChildren<TMP_Text>(true).Select(t => t.text).ToList();
            var t = ui.texts;
            foreach (var g in new[] { t.guideMove, t.guideInteract, t.guideInventory, t.guideCombat, t.guideHotkey })
            {
                texts.Add(g.title);
                foreach (var r in g.rows) { texts.Add(r.keys); texts.Add(r.text); }
            }
            texts.AddRange(new[] { t.inventoryTip1, t.inventoryTip2, t.interact, "0123456789,", string.Concat(ItemUseTexts.All) });
            texts.AddRange(hintRoutes.Select(r => r.text));
            texts.AddRange(Chapter0ObjectiveTexts.All.Select(kv => kv.Value));
            texts.AddRange(items.AllTexts());
            texts.AddRange(new[]
            {
                t.titleContinue, t.titleNew, t.titleSettings, t.titleQuit, t.pauseResume, t.pauseTitleScreen, t.settingVolume, t.settingLook, t.settingBack, "‹›", t.pauseTitle, t.deathTitle, t.deathInfo, t.victoryTitle, t.noticeChrono,
                OfficialPauseMenu.ConfirmText, OfficialPauseMenu.ConfirmYes, OfficialPauseMenu.ConfirmNo, OfficialPauseMenu.LeavingText,
                StageCompletionView.TitleText, StageCompletionView.BodyText, StageCompletionView.PromptText, StageCompletionView.LoadingText,
            });
            // 이 씬이 쓰는 대사(씬이 참조해 이미 불러온 것)
            var lines = Resources.FindObjectsOfTypeAll<DialogueSequence>().Where(s => s.lines != null).SelectMany(s => s.lines).ToList();
            texts.AddRange(lines.Select(l => l.speakerDisplayName));
            GlyphPrewarm.Prewarm(new[] { ui.dialogue.line.font }, lines.Select(l => l.displayText));
            GlyphPrewarm.Prewarm(new[] { t.FontFor(0), t.FontFor(1) }, texts);
        }
    }
}
