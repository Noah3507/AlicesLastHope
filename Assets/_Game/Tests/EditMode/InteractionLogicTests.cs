using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>
    /// 5단계 공통 상호작용의 순수 계산(접근 원기둥, 시선, 화면, 플레이어 뒤쪽, 우선순위·선택 유지), 진행 상태(최초 상호작용 튜토리얼),
    /// GameHud의 상호작용 안내 뷰 구성(그리기 순서·참조·빈 글자·UI 가이드 배치·스프라이트 가져오기 설정).
    /// 대상·입력·프레임 계약은 PlayMode(InteractionPlayModeTests, Chapter0InteractionSceneTests)에서 본다.
    /// </summary>
    public sealed class InteractionLogicTests
    {
        const float Eps = 1e-4f;

        // ------------------------------------------------------------------ 접근 원기둥(TD-06)

        [Test]
        public void Cylinder_RadiusAndHeightBoundaries_Inclusive()
        {
            var c = new Vector3(10f, 2f, -5f);
            Assert.That(InteractionMath.InCylinder(c, c, 2.5f, 1f, 1.5f), Is.True, "center");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(2.5f, 0f, 0f), c, 2.5f, 1f, 1.5f), Is.True, "radius edge inclusive");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(2.5f + 1e-3f, 0f, 0f), c, 2.5f, 1f, 1.5f), Is.False, "just outside radius");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(1.5f, 0f, 2f), c, 2.5f, 1f, 1.5f), Is.True, "diagonal 2.5");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(0f, -1f, 0f), c, 2.5f, 1f, 1.5f), Is.True, "below edge");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(0f, -1.001f, 0f), c, 2.5f, 1f, 1.5f), Is.False, "below outside");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(0f, 1.5f, 0f), c, 2.5f, 1f, 1.5f), Is.True, "above edge (jump)");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(0f, 1.501f, 0f), c, 2.5f, 1f, 1.5f), Is.False, "above outside");
            Assert.That(InteractionMath.InCylinder(c + new Vector3(0f, 1.4f, 2.4f), c, 2.5f, 1f, 1.5f), Is.True, "height does not shrink radius (cylinder, not sphere)");
            Assert.That(InteractionMath.HorizontalDistance(new Vector3(0, 5, 0), new Vector3(3, -9, 4)), Is.EqualTo(5f).Within(Eps));
        }

        // ------------------------------------------------------------------ 시선·화면·뒤쪽

        [Test]
        public void AimAngle_Boundary_AndDegenerate()
        {
            Vector3 cam = Vector3.zero, fwd = Vector3.forward;
            Assert.That(InteractionMath.AimAngle(cam, fwd, new Vector3(0f, 0f, 5f)), Is.EqualTo(0f).Within(Eps));
            var at20 = Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 7f;
            Assert.That(InteractionMath.AimAngle(cam, fwd, at20), Is.EqualTo(20f).Within(1e-3f));
            var up20 = Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward * 7f;
            Assert.That(InteractionMath.AimAngle(cam, fwd, up20), Is.EqualTo(20f).Within(1e-3f), "vertical angle counts too");
            Assert.That(InteractionMath.AimAngle(cam, fwd, new Vector3(0f, 0f, -3f)), Is.EqualTo(180f).Within(Eps), "behind camera");
            Assert.That(InteractionMath.AimAngle(cam, fwd, cam), Is.EqualTo(180f), "same position is invalid");
        }

        [Test]
        public void InView_RejectsBehindCamera_NearClip_AndOffScreen()
        {
            Assert.That(InteractionMath.InView(new Vector3(0.5f, 0.5f, 5f), 0.1f), Is.True);
            Assert.That(InteractionMath.InView(new Vector3(0.5f, 0.5f, -5f), 0.1f), Is.False, "behind camera");
            Assert.That(InteractionMath.InView(new Vector3(0.5f, 0.5f, 0.05f), 0.1f), Is.False, "in front of near clip");
            Assert.That(InteractionMath.InView(new Vector3(1.01f, 0.5f, 5f), 0.1f), Is.False, "right of screen");
            Assert.That(InteractionMath.InView(new Vector3(0.5f, -0.01f, 5f), 0.1f), Is.False, "below screen");
            Assert.That(InteractionMath.InView(new Vector3(0f, 1f, 5f), 0.1f), Is.True, "edges inclusive");
        }

        [Test]
        public void NotBehindPlayer_UsesHorizontalCameraDepth_WithTolerance()
        {
            var cam = new Vector3(0f, 3f, -4f);
            var fwd = (new Vector3(0f, 1.2f, 0f) - cam).normalized; // 플레이어 눈을 보며 내려다봄
            var eye = new Vector3(0f, 1.2f, 0f);
            Assert.That(InteractionMath.NotBehindPlayer(cam, fwd, eye, new Vector3(0f, 1f, 3f), 0.5f), Is.True, "in front");
            Assert.That(InteractionMath.NotBehindPlayer(cam, fwd, eye, new Vector3(0.8f, 1f, -2f), 0.5f), Is.False, "between camera and player");
            Assert.That(InteractionMath.NotBehindPlayer(cam, fwd, eye, new Vector3(0f, 1f, -0.4f), 0.5f), Is.True, "within tolerance");
            Assert.That(InteractionMath.NotBehindPlayer(cam, fwd, eye, new Vector3(0f, 1f, -0.6f), 0.5f), Is.False, "beyond tolerance");
            // 상하 회전·높이 차가 결과를 바꾸지 않는다: 앞쪽의 낮은 대상과 높은 대상 모두 앞
            var steep = (new Vector3(0f, 0f, 1f) - new Vector3(0f, 8f, -1f)).normalized;
            Assert.That(InteractionMath.NotBehindPlayer(new Vector3(0f, 8f, -1f), steep, eye, new Vector3(0f, -0.5f, 1.5f), 0.5f), Is.True, "low target ahead with steep pitch");
            Assert.That(InteractionMath.NotBehindPlayer(cam, fwd, eye, new Vector3(0f, 4f, 2f), 0.5f), Is.True, "high target ahead");
            Assert.That(InteractionMath.NotBehindPlayer(new Vector3(0f, 10f, 0f), Vector3.down, eye, new Vector3(0f, 0f, -5f), 0.5f), Is.True, "straight-down camera: check skipped");
        }

        // ------------------------------------------------------------------ 우선순위·선택 유지

        static InteractionCandidate C(int id, float angle, float dist) => new() { id = id, aimAngle = angle, horizontalDistance = dist };

        [Test]
        public void Select_Priority_Angle_ThenDistance_ThenId_OrderIndependent()
        {
            var list = new List<InteractionCandidate> { C(5, 8f, 1f), C(3, 4f, 2f), C(9, 4f, 1.5f), C(2, 4f, 1.5f) };
            int i = InteractionMath.Select(list, 0, false, 4f);
            Assert.That(list[i].id, Is.EqualTo(2), "smallest angle, then nearest, then lowest id");
            for (int rot = 0; rot < list.Count; rot++)
            {
                var shuffled = list.Skip(rot).Concat(list.Take(rot)).ToList();
                Assert.That(shuffled[InteractionMath.Select(shuffled, 0, false, 4f)].id, Is.EqualTo(2), "order independent");
            }
            Assert.That(InteractionMath.Select(new List<InteractionCandidate>(), 0, false, 4f), Is.EqualTo(-1));
        }

        [Test]
        public void Select_KeepsCurrentWithinMargin_SwitchesBeyond_ReleasesWhenInvalid()
        {
            var list = new List<InteractionCandidate> { C(1, 10f, 2f), C(2, 6.5f, 2f) };
            Assert.That(list[InteractionMath.Select(list, 1, true, 4f)].id, Is.EqualTo(1), "current 10 <= 6.5 + 4 keeps");
            list[1] = C(2, 5.9f, 2f);
            Assert.That(list[InteractionMath.Select(list, 1, true, 4f)].id, Is.EqualTo(2), "current 10 > 5.9 + 4 switches");
            list[1] = C(2, 6f, 2f);
            Assert.That(list[InteractionMath.Select(list, 1, true, 4f)].id, Is.EqualTo(1), "exact margin keeps");
            Assert.That(list[InteractionMath.Select(list, 1, true, 0f)].id, Is.EqualTo(2), "zero margin: best wins");
            var onlyOther = new List<InteractionCandidate> { C(2, 15f, 2f) };
            Assert.That(onlyOther[InteractionMath.Select(onlyOther, 1, true, 4f)].id, Is.EqualTo(2), "invalid current (not a candidate) is not kept");
            var none = new List<InteractionCandidate>();
            Assert.That(InteractionMath.Select(none, 1, true, 4f), Is.EqualTo(-1), "invalid current with no candidates releases");
            // 시선 판정을 생략한 대상(각도 큼)도 같은 규칙으로 결정적이다
            var special = new List<InteractionCandidate> { C(7, 120f, 1f), C(4, 120f, 1f) };
            Assert.That(special[InteractionMath.Select(special, 0, false, 4f)].id, Is.EqualTo(4));
        }

        // ------------------------------------------------------------------ 대상(Interactable)

        static Interactable NewTarget(bool singleUse)
        {
            var go = new GameObject("EditModeInteractable");
            var t = go.AddComponent<Interactable>();
            t.SingleUse = singleUse;
            t.PromptText = "물체 조사하기";
            return t;
        }

        [Test]
        public void Target_Defaults_MatchTemporaryValues()
        {
            var t = NewTarget(false);
            try
            {
                Assert.That(t.ApproachRadius, Is.EqualTo(2.5f));
                Assert.That(t.HeightBelow, Is.EqualTo(1f));
                Assert.That(t.HeightAbove, Is.EqualTo(1.5f));
                Assert.That(t.RequireCameraAim, Is.True);
                Assert.That(t.RequireLineOfSight, Is.True);
                Assert.That(t.ApproachCenter, Is.EqualTo(t.transform.position), "no center transform: own position");
                Assert.That(t.LookPoint, Is.EqualTo(t.ApproachCenter));
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        [Test]
        public void Target_SingleUse_UsedBeforeEvent_SecondRequestFails()
        {
            var t = NewTarget(true);
            try
            {
                int events = 0; bool usedInEvent = false; bool nested = true;
                t.Interacted += x => { events++; usedInEvent = x.IsUsed; nested = x.TryInteract(); };
                Assert.That(t.TryInteract(), Is.True);
                Assert.That(events, Is.EqualTo(1));
                Assert.That(usedInEvent, Is.True, "single-use state set before the success event");
                Assert.That(nested, Is.False, "re-entrant request from the event is refused");
                Assert.That(t.IsAvailable, Is.False);
                Assert.That(t.TryInteract(), Is.False, "used single-use target");
                Assert.That(events, Is.EqualTo(1));
                Assert.That(t.SuccessCount, Is.EqualTo(1));
                t.ResetUsed();
                Assert.That(t.TryInteract(), Is.True, "dev reset");
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        [Test]
        public void Target_Reusable_SucceedsEveryTime()
        {
            var t = NewTarget(false);
            try
            {
                int events = 0;
                t.Interacted += _ => events++;
                for (int i = 0; i < 3; i++) Assert.That(t.TryInteract(), Is.True);
                Assert.That(events, Is.EqualTo(3));
                Assert.That(t.IsUsed, Is.False);
                Assert.That(t.IsExecuting, Is.False);
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        [Test]
        public void Target_Reject_AndHandlerException_KeepState_NoEvent()
        {
            var t = NewTarget(true);
            try
            {
                int events = 0;
                t.Interacted += _ => events++;
                t.RequestHandler = _ => false;
                Assert.That(t.TryInteract(), Is.False);
                Assert.That(t.IsUsed, Is.False, "rejection does not consume single-use");
                Assert.That(t.RejectCount, Is.EqualTo(1));
                t.RequestHandler = _ => throw new System.InvalidOperationException("test handler failure");
                UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("test handler failure"));
                Assert.That(t.TryInteract(), Is.False, "handler exception is a rejection");
                Assert.That(t.IsUsed, Is.False);
                Assert.That(t.IsExecuting, Is.False, "cleaned up in finally");
                Assert.That(events, Is.Zero);
                t.RequestHandler = _ => true;
                Assert.That(t.TryInteract(), Is.True);
                Assert.That(events, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        [Test]
        public void Target_SubscriberException_IsIsolated_OthersStillRun()
        {
            var t = NewTarget(false);
            try
            {
                int after = 0;
                t.Interacted += _ => throw new System.InvalidOperationException("subscriber failure");
                t.Interacted += _ => after++;
                UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("subscriber failure"));
                Assert.That(t.TryInteract(), Is.True);
                Assert.That(after, Is.EqualTo(1));
                Assert.That(t.IsExecuting, Is.False);
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        [Test]
        public void Target_DisabledOrNotInteractable_IsUnavailable()
        {
            var t = NewTarget(false);
            try
            {
                t.SetInteractable(false);
                Assert.That(t.IsAvailable, Is.False);
                Assert.That(t.TryInteract(), Is.False);
                Assert.That(t.RejectCount, Is.Zero, "unavailable is not a rejection");
                t.SetInteractable(true);
                t.enabled = false;
                Assert.That(t.IsAvailable, Is.False);
                t.enabled = true;
                t.gameObject.SetActive(false);
                Assert.That(t.IsAvailable, Is.False);
            }
            finally { Object.DestroyImmediate(t.gameObject); }
        }

        // ------------------------------------------------------------------ 진행 상태

        [Test]
        public void Progress_InteractTutorial_StartsFalse_MarkIdempotent_IndependentOfMoveTutorial_NewStageResets()
        {
            var p = new Chapter0MeadowProgress();
            Assert.That(p.InteractTutorialDone, Is.False);
            p.MarkMoveTutorialDone();
            Assert.That(p.InteractTutorialDone, Is.False, "move tutorial does not complete it");
            p.MarkInteractTutorialDone();
            p.MarkInteractTutorialDone();
            Assert.That(p.InteractTutorialDone, Is.True);
            Assert.That(p.RabbitHoleEntered, Is.False, "interaction tutorial does not enter the rabbit hole");
            Assert.That(p.ToString(), Does.Contain("interactTutorial=True"));
            var q = new Chapter0MeadowProgress();
            Assert.That(q.InteractTutorialDone, Is.False, "stage restart (new progress) resets");
            var r = new Chapter0MeadowProgress();
            r.MarkInteractTutorialDone();
            Assert.That(r.MoveTutorialDone, Is.False, "independent");
        }

        [Test]
        public void Texts_FirstUseTutorial_MatchesSpecOriginal()
        {
            Assert.That(InteractionTexts.FirstUseTutorial, Is.EqualTo("F키를 눌러 물체와 상호작용할 수 있습니다."));
        }

        // ------------------------------------------------------------------ HUD 구성

        [Test]
        public void HudPrefab_InteractPromptView_DrawOrder_Refs_EmptyText_Layout()
        {
            var hudGo = AssetDatabase.LoadAssetAtPath<GameObject>(AlicesLastHope.Editor.DialogueUiBuilder.HudPrefabPath);
            Assert.That(hudGo, Is.Not.Null);
            var hud = hudGo.GetComponent<GameHud>();
            var views = hudGo.GetComponentsInChildren<InteractPromptView>(true);
            Assert.That(views.Length, Is.EqualTo(1), "exactly one prompt view (builder idempotent)");
            var view = views[0];
            Assert.That(hud.InteractPromptView, Is.SameAs(view));
            Transform root = hudGo.transform;
            int Index(Component c) => c.transform.GetSiblingIndex();
            Assert.That(view.transform.parent, Is.SameAs(root));
            Assert.That(Index(hud.ObjectiveView), Is.LessThan(Index(hud.TutorialView)));
            Assert.That(Index(hud.TutorialView), Is.LessThan(Index(view)), "prompt after existing HUD views");
            Assert.That(Index(view), Is.LessThan(Index(hud.ScreenFader)), "drawn under the screen fader");
            Assert.That(Index(hud.ScreenFader), Is.LessThan(Index(hud.DialogueView)), "dialogue order unchanged");
            Assert.That(hudGo.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "no new canvas");
            Assert.That(hudGo.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
            foreach (var g in view.GetComponentsInChildren<Graphic>(true)) Assert.That(g.raycastTarget, Is.False, g.name);
            var group = view.GetComponent<CanvasGroup>();
            Assert.That(group.alpha, Is.EqualTo(0f));
            Assert.That(group.blocksRaycasts, Is.False);
            foreach (var t in view.GetComponentsInChildren<TMP_Text>(true)) Assert.That(t.text, Is.Empty, t.name + " text must be filled at runtime only");
            Assert.That(view.TutorialLabel.gameObject.activeSelf, Is.False, "tutorial line hidden until shown");

            // UI 가이드(1920×1080 왼쪽 위 기준): 키캡 (1020, 582) 54×54, 문구 23px Bold #FFF4D9 왼쪽 정렬, 키캡 오른쪽.
            // 사용자 검수(2026-12-19): 그룹 전체를 오른쪽으로 90px(160px에서 사용자 지시로 조정, 임시 Q-081) 옮겨 키캡 왼쪽 위 (1110, 582). 크기·간격·색은 그대로.
            Assert.That(AlicesLastHope.Editor.HudObjectiveUiBuilder.InteractGroupOffsetX, Is.EqualTo(90f), "user-specified temporary shift");
            var key = view.KeyIcon;
            Assert.That(key.sprite, Is.Not.Null);
            Assert.That(key.sprite.name, Is.EqualTo("UI_ActionKey_03"));
            Assert.That(key.preserveAspect, Is.True);
            var keyRect = key.rectTransform;
            Assert.That(keyRect.anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(keyRect.sizeDelta, Is.EqualTo(new Vector2(54f, 54f)));
            Assert.That(keyRect.anchoredPosition.x + 960f - 27f, Is.EqualTo(1110f).Within(Eps));
            Assert.That(540f - keyRect.anchoredPosition.y - 27f, Is.EqualTo(582f).Within(Eps));
            var prompt = view.PromptLabel;
            Assert.That(prompt.fontSize, Is.EqualTo(23f));
            Assert.That(prompt.GetComponent<UiTextRole>().role, Is.EqualTo(UiTextRole.Role.Title), "Bold");
            Assert.That(prompt.color, Is.EqualTo(new Color(1f, 0.957f, 0.851f, 1f)));
            Assert.That(prompt.alignment, Is.EqualTo(TextAlignmentOptions.MidlineLeft));
            Assert.That(prompt.rectTransform.pivot.x, Is.EqualTo(0f));
            Assert.That(prompt.rectTransform.anchoredPosition.x + 960f, Is.EqualTo(1190f).Within(Eps), "text starts right of the keycap (same 26px gap)");
            Assert.That(540f - prompt.rectTransform.anchoredPosition.y, Is.EqualTo(607f).Within(Eps));
            var tutorial = view.TutorialLabel;
            Assert.That(tutorial.GetComponent<UiTextRole>().role, Is.EqualTo(UiTextRole.Role.Body));
            Assert.That(tutorial.fontSize, Is.GreaterThanOrEqualTo(18f));
            Assert.That(tutorial.fontSize, Is.LessThan(prompt.fontSize), "smaller than the prompt");
            Assert.That(540f - tutorial.rectTransform.anchoredPosition.y, Is.GreaterThan(607f + 23f), "below the prompt");
            Assert.That(tutorial.rectTransform.anchoredPosition.x + 960f, Is.EqualTo(1110f).Within(Eps), "tutorial starts under the keycap");
            Assert.That(view.Backing.anchoredPosition.x + 960f, Is.EqualTo(1098f).Within(Eps), "backing moved with the group (12px left of the keycap)");
            Assert.That(540f - view.Backing.anchoredPosition.y, Is.EqualTo(574f).Within(Eps));
            var backing = view.Backing.GetComponent<Image>();
            Assert.That(backing.color.a, Is.EqualTo(0.80f).Within(Eps), "user-approved opacity (was 0.55)");
            Assert.That(new Vector3(backing.color.r, backing.color.g, backing.color.b), Is.EqualTo(Vector3.zero), "black");
            Assert.That(view.Backing.GetSiblingIndex(), Is.LessThan(key.transform.GetSiblingIndex()), "backing drawn under keycap and text");
            Assert.That(prompt.richText, Is.False);
        }

        [Test]
        public void InteractKeySprite_ImportSettings_MatchOtherHudSprites()
        {
            var a = (TextureImporter)AssetImporter.GetAtPath(AlicesLastHope.Editor.HudObjectiveUiBuilder.InteractKeyPath);
            var b = (TextureImporter)AssetImporter.GetAtPath(AlicesLastHope.Editor.HudObjectiveUiBuilder.KeyShiftPath);
            Assert.That(a, Is.Not.Null);
            Assert.That(a.textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(a.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
            Assert.That(a.alphaIsTransparency, Is.True);
            Assert.That(a.mipmapEnabled, Is.False);
            Assert.That(a.npotScale, Is.EqualTo(TextureImporterNPOTScale.None));
            Assert.That(a.textureCompression, Is.EqualTo(b.textureCompression));
            Assert.That(a.maxTextureSize, Is.EqualTo(b.maxTextureSize));
            Assert.That(a.spritePixelsPerUnit, Is.EqualTo(b.spritePixelsPerUnit));
            Assert.That(a.spriteBorder, Is.EqualTo(Vector4.zero));
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AlicesLastHope.Editor.HudObjectiveUiBuilder.InteractKeyPath);
            Assert.That(tex.width, Is.EqualTo(64));
            Assert.That(tex.height, Is.EqualTo(64));
            CollectionAssert.Contains(AlicesLastHope.Editor.HudObjectiveUiBuilder.SpritePaths, AlicesLastHope.Editor.HudObjectiveUiBuilder.InteractKeyPath);
        }
    }
}
