using System;
using System.Linq;
using System.Text.RegularExpressions;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>챕터 0 4단계 순수 로직: 목표 식별자·문구 표, 진행 상태 알림, 목표 표시 상태 기계, 튜토리얼 종료선 평면 판정, T 입력 액션.</summary>
    public sealed class ObjectiveHudLogicTests
    {
        const float FadeIn = 0.25f, Hold = 2.5f, FadeOut = 0.25f, Total = 3f;
        const float Eps = 1e-4f;

        // ------------------------------------------------------------------ HUD 에셋 글자

        /// <summary>
        /// 프리팹(=씬 인스턴스)의 목표·튜토리얼 TMP 글자는 비어 있어야 한다. 글자가 에셋에 있으면 Editor에서 씬을 열기만 해도
        /// 동적 폰트 에셋에 글리프가 생겨 폰트 에셋이 바뀐다(FontAssets_AreDynamicMultiAtlas_ClearedOnBuild). 문구는 데이터로 두고 실행 중에 넣는다.
        /// </summary>
        [Test]
        public void HudPrefab_ObjectiveAndTutorialText_AreEmptyInAsset_LabelsAreData()
        {
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>(AlicesLastHope.Editor.DialogueUiBuilder.HudPrefabPath);
            Assert.That(hud, Is.Not.Null);
            var objective = hud.GetComponentInChildren<ObjectiveView>(true);
            var tutorial = hud.GetComponentInChildren<MovementTutorialView>(true);
            Assert.That(objective, Is.Not.Null);
            Assert.That(tutorial, Is.Not.Null);
            foreach (var text in objective.GetComponentsInChildren<TMPro.TMP_Text>(true).Concat(tutorial.GetComponentsInChildren<TMPro.TMP_Text>(true)))
                Assert.That(text.text, Is.Empty, text.name + " text must be filled at runtime only");
            Assert.That(tutorial.LabelTexts, Is.EqualTo(new[] { "카메라 정면 복귀", "카메라 회전", "이동", "이동 중 달리기", "점프" }));
            Assert.That(tutorial.GetComponentsInChildren<TMPro.TMP_Text>(true).Length, Is.EqualTo(5));
        }

        // ------------------------------------------------------------------ 목표 식별자·문구

        [Test]
        public void ObjectiveTexts_MapIdsToDisplayText_SpellingApproved()
        {
            Assert.That(Chapter0ObjectiveIds.ChaseRabbit, Is.EqualTo("c0.chase_rabbit"), "id is not display text");
            Assert.That(Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ChaseRabbit), Is.EqualTo("목표: 토끼를 쫓아가자"), "DD-047 spelling (ㅉㅗㅊ)");
            Assert.That(Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ChaseRabbit), Does.Not.Contain("쫒"));
            Assert.That(Chapter0ObjectiveTexts.IsKnown(Chapter0ObjectiveIds.ChaseRabbit), Is.True);
            Assert.That(Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.None), Is.EqualTo(string.Empty));
            Assert.That(Chapter0ObjectiveTexts.Get(null), Is.EqualTo(string.Empty));
            Assert.That(Chapter0ObjectiveTexts.IsKnown(Chapter0ObjectiveIds.None), Is.False);
            Assert.That(Chapter0ObjectiveTexts.Get("dev.test_objective"), Is.EqualTo("dev.test_objective"), "unknown ids show as-is (dev tools)");
            Assert.That(Chapter0ObjectiveTexts.IsKnown("dev.test_objective"), Is.False);
            Assert.That(Chapter0ObjectiveTexts.RecallHint, Is.EqualTo("T키로 목표 다시 확인"));
        }

        // ------------------------------------------------------------------ 진행 상태 알림

        [Test]
        public void Progress_ObjectiveChanged_OnlyOnRealChange_NullIsNone()
        {
            var p = new Chapter0MeadowProgress();
            int count = 0; string last = "x";
            p.ObjectiveChanged += id => { count++; last = id; };
            p.SetObjective(null);
            Assert.That(count, Is.Zero, "None -> None is not a change");
            p.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(last, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));
            p.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            Assert.That(count, Is.EqualTo(1), "same objective again: no duplicate notification");
            p.SetObjective("dev.other");
            Assert.That(count, Is.EqualTo(2));
            p.SetObjective(null);
            Assert.That(count, Is.EqualTo(3));
            Assert.That(last, Is.EqualTo(Chapter0ObjectiveIds.None));
            Assert.That(p.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
        }

        [Test]
        public void Progress_MoveTutorialCompleted_RaisedOnce()
        {
            var p = new Chapter0MeadowProgress();
            int count = 0;
            p.MoveTutorialCompleted += () => count++;
            p.MarkMoveTutorialDone();
            p.MarkMoveTutorialDone();
            Assert.That(p.MoveTutorialDone, Is.True);
            Assert.That(count, Is.EqualTo(1));
        }

        [Test]
        public void Progress_SubscriberException_DoesNotBreakStateOrOthers()
        {
            var p = new Chapter0MeadowProgress();
            int other = 0;
            p.ObjectiveChanged += _ => throw new InvalidOperationException("boom");
            p.ObjectiveChanged += _ => other++;
            p.MoveTutorialCompleted += () => throw new InvalidOperationException("boom2");
            p.MoveTutorialCompleted += () => other++;
            LogAssert.Expect(LogType.Exception, new Regex("boom"));
            p.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            LogAssert.Expect(LogType.Exception, new Regex("boom2"));
            p.MarkMoveTutorialDone();
            Assert.That(p.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));
            Assert.That(p.MoveTutorialDone, Is.True);
            Assert.That(other, Is.EqualTo(2));
        }

        // ------------------------------------------------------------------ 목표 표시 상태 기계

        static ObjectiveDisplayTimeline NewTimeline() => new(FadeIn, Hold, FadeOut);

        static void Run(ObjectiveDisplayTimeline t, float seconds, float step = 1f / 60f)
        {
            for (float s = 0f; s < seconds - 1e-6f; s += step) t.Tick(Mathf.Min(step, seconds - s));
        }

        [Test]
        public void Timeline_FullCycle_FadeIn_Hold_FadeOut_ThreeSecondsTotal()
        {
            var t = NewTimeline();
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Hidden));
            Assert.That(t.TotalSeconds, Is.EqualTo(Total).Within(Eps));
            t.Show();
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeIn));
            t.Tick(0.125f);
            Assert.That(t.Alpha, Is.EqualTo(0.5f).Within(Eps));
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeIn));
            t.Tick(0.125f);
            Assert.That(t.Alpha, Is.EqualTo(1f).Within(Eps));
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Visible));
            t.Tick(2.5f); // 2.75 s
            Assert.That(t.Alpha, Is.EqualTo(1f).Within(Eps), "fade-out starts after hold");
            t.Tick(0.125f); // 2.875 s
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeOut));
            Assert.That(t.Alpha, Is.EqualTo(0.5f).Within(Eps));
            t.Tick(0.1249f);
            Assert.That(t.IsShowing, Is.True, "still showing just before 3 s");
            t.Tick(0.0002f);
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Hidden));
            Assert.That(t.Alpha, Is.Zero);
        }

        [Test]
        public void Timeline_ReshowDuringFadeIn_KeepsCurrentAlpha_RestartsTotal()
        {
            var t = NewTimeline();
            t.Show();
            t.Tick(0.1f);
            float alpha = t.Alpha;
            Assert.That(alpha, Is.EqualTo(0.4f).Within(Eps));
            t.Show();
            Assert.That(t.Alpha, Is.EqualTo(alpha).Within(Eps), "no reset to 0");
            Assert.That(t.Remaining, Is.EqualTo(Total).Within(Eps));
            t.Tick(0.15f);
            Assert.That(t.Alpha, Is.EqualTo(1f).Within(Eps), "continues rising from current alpha");
            Run(t, Total - 0.15f - 0.001f);
            Assert.That(t.IsShowing, Is.True);
            t.Tick(0.002f);
            Assert.That(t.IsShowing, Is.False, "ends 3 s after the last valid input");
        }

        [Test]
        public void Timeline_ReshowWhileVisible_NoFlicker_EndsThreeSecondsAfterLastInput()
        {
            var t = NewTimeline();
            t.Show();
            Run(t, 1.5f);
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Visible));
            t.Show();
            Assert.That(t.Alpha, Is.EqualTo(1f));
            float min = 1f;
            for (int i = 0; i < 60; i++) { t.Tick(1f / 60f); min = Mathf.Min(min, t.Alpha); }
            Assert.That(min, Is.EqualTo(1f), "alpha never drops while held visible");
            Run(t, Total - 1f - 0.01f);
            Assert.That(t.IsShowing, Is.True);
            Run(t, 0.02f);
            Assert.That(t.IsShowing, Is.False);
        }

        [Test]
        public void Timeline_ReshowDuringFadeOut_RisesFromCurrentAlpha_WithinTotal()
        {
            var t = NewTimeline();
            t.Show();
            Run(t, 2.875f);
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeOut));
            float alpha = t.Alpha;
            Assert.That(alpha, Is.EqualTo(0.5f).Within(0.01f));
            t.Show();
            Assert.That(t.Alpha, Is.EqualTo(alpha).Within(Eps), "starts from the current alpha");
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeIn));
            t.Tick(0.0625f);
            Assert.That(t.Alpha, Is.EqualTo(alpha + 0.25f).Within(0.01f));
            t.Tick(0.0625f);
            Assert.That(t.Alpha, Is.EqualTo(1f).Within(0.01f), "restore takes (1 - alpha) * fadeIn");
            Run(t, Total - 0.125f - 0.001f);
            Assert.That(t.IsShowing, Is.True);
            t.Tick(0.002f);
            Assert.That(t.IsShowing, Is.False, "restore time is inside the 3 s, not added to it");
        }

        [Test]
        public void Timeline_LargeDelta_JumpsToCorrectState()
        {
            var t = NewTimeline();
            t.Show();
            t.Tick(1f);
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Visible), "1 s frame: past fade-in");
            t.Tick(1.875f); // 2.875 s, inside fade-out
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.FadeOut));
            Assert.That(t.Alpha, Is.EqualTo(0.5f).Within(Eps));

            t.Show();
            t.Tick(2.9f); // fade-in → straight into fade-out in one frame
            Assert.That(t.Alpha, Is.EqualTo(0.4f).Within(Eps), "capped by the remaining fade-out ratio");

            t.Show();
            t.Tick(10f);
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Hidden));
            Assert.That(t.Alpha, Is.Zero);

            t.Show();
            t.Tick(float.NaN);
            t.Tick(-1f);
            Assert.That(t.Remaining, Is.EqualTo(Total).Within(Eps), "NaN / negative dt count as 0");
        }

        [Test]
        public void Timeline_HideIsImmediate_AndIdempotent()
        {
            var t = NewTimeline();
            t.Show();
            Run(t, 1f);
            t.Hide();
            Assert.That(t.State, Is.EqualTo(ObjectiveDisplayState.Hidden));
            Assert.That(t.Alpha, Is.Zero);
            t.Hide();
            t.Tick(1f);
            Assert.That(t.Alpha, Is.Zero, "no hidden timer keeps running");
        }

        [Test]
        public void Timeline_ZeroFades_ShowAtFullAlpha()
        {
            var t = new ObjectiveDisplayTimeline(0f, 1f, 0f);
            t.Show();
            Assert.That(t.Alpha, Is.EqualTo(1f));
            t.Tick(0.99f);
            Assert.That(t.Alpha, Is.EqualTo(1f));
            t.Tick(0.02f);
            Assert.That(t.IsShowing, Is.False);
            var none = new ObjectiveDisplayTimeline(0f, 0f, 0f);
            none.Show();
            Assert.That(none.IsShowing, Is.False);
        }

        [Test]
        public void Tuning_Defaults_TotalThreeSeconds()
        {
            var tuning = ObjectiveHudTuning.CreateDefault();
            try
            {
                Assert.That(tuning.objectiveFadeInSeconds, Is.EqualTo(0.25f));
                Assert.That(tuning.objectiveHoldSeconds, Is.EqualTo(2.5f));
                Assert.That(tuning.objectiveFadeOutSeconds, Is.EqualTo(0.25f));
                Assert.That(tuning.ObjectiveTotalSeconds, Is.EqualTo(3f).Within(Eps));
                Assert.That(tuning.tutorialFadeOutSeconds, Is.EqualTo(0.3f));
            }
            finally { UnityEngine.Object.DestroyImmediate(tuning); }
        }

        // ------------------------------------------------------------------ 튜토리얼 종료선

        // 측정한 초원 값과 같은 구성: 진행 방향 -x(약간 -z), 오른쪽(+z) 8 m, 왼쪽 6.5 m, 아래 3 m, 위 3.5 m.
        static readonly Vector3 Origin = new(2.10f, 2.89f, -3.29f);
        static readonly Vector3 Forward = Quaternion.Euler(0f, 266f, 0f) * Vector3.forward;
        static Vector3 Right => new(Forward.z, 0f, -Forward.x);

        static bool Cross(Vector3 a, Vector3 b) =>
            Chapter0TutorialEndLine.SegmentCrosses(a, b, Origin, Forward, 6.5f, 8f, 3f, 3.5f);

        static Vector3 At(float along, float lateral, float dy) => Origin + Forward * along + Right * lateral + Vector3.up * dy;

        [Test]
        public void EndLine_CenterWalkAndRun_Cross()
        {
            float ground = 1.86f - Origin.y;
            Assert.That(Cross(At(-0.05f, 0f, ground), At(0.05f, 0f, ground)), Is.True, "walk 3.5 m/s at 30 fps");
            Assert.That(Cross(At(-0.1f, 0f, ground), At(0.1f, 0f, ground)), Is.True, "run 6 m/s at 30 fps");
            Assert.That(Cross(At(-0.1f, 0f, ground), At(0f, 0f, ground)), Is.True, "landing exactly on the plane counts");
        }

        [Test]
        public void EndLine_Edges_AsymmetricHalfWidths()
        {
            Assert.That(Cross(At(-0.1f, 7.9f, -1f), At(0.1f, 7.9f, -1f)), Is.True, "right edge (+z wall side)");
            Assert.That(Cross(At(-0.1f, 8.1f, -1f), At(0.1f, 8.1f, -1f)), Is.False);
            Assert.That(Cross(At(-0.1f, -6.4f, -1f), At(0.1f, -6.4f, -1f)), Is.True, "left edge (-z wall side)");
            Assert.That(Cross(At(-0.1f, -6.6f, -1f), At(0.1f, -6.6f, -1f)), Is.False);
            Assert.That(Cross(At(-0.5f, 9f, 0f), At(0.5f, 6.8f, 0f)), Is.True, "diagonal: lateral is taken at the crossing point (7.9 m)");
            Assert.That(Cross(At(-0.5f, 9.2f, 0f), At(0.5f, 7f, 0f)), Is.False, "diagonal crossing at 8.1 m");
        }

        [Test]
        public void EndLine_Height_JumpCountsOutsideRangeDoesNot()
        {
            Assert.That(Cross(At(-0.1f, 0f, -1f + 1f), At(0.1f, 0f, -1f + 1f)), Is.True, "mid-jump (+1 m)");
            Assert.That(Cross(At(-0.1f, 0f, 3.4f), At(0.1f, 0f, 3.4f)), Is.True);
            Assert.That(Cross(At(-0.1f, 0f, 3.6f), At(0.1f, 0f, 3.6f)), Is.False);
            Assert.That(Cross(At(-0.1f, 0f, -2.9f), At(0.1f, 0f, -2.9f)), Is.True);
            Assert.That(Cross(At(-0.1f, 0f, -3.1f), At(0.1f, 0f, -3.1f)), Is.False);
            Assert.That(Cross(At(-0.5f, 0f, 4f), At(0.5f, 0f, 2f)), Is.True, "height is taken at the crossing point (3 m)");
        }

        [Test]
        public void EndLine_StopBefore_Backward_Parallel_DoNotCross()
        {
            Assert.That(Cross(At(-1f, 0f, -1f), At(-0.01f, 0f, -1f)), Is.False, "stop just before");
            Assert.That(Cross(At(0.1f, 0f, -1f), At(-0.1f, 0f, -1f)), Is.False, "going back");
            Assert.That(Cross(At(0.1f, 0f, -1f), At(0.3f, 0f, -1f)), Is.False, "already past");
            Assert.That(Cross(At(-0.1f, -3f, -1f), At(-0.1f, 3f, -1f)), Is.False, "parallel to the line");
            Assert.That(Cross(At(-0.1f, 0f, -1f), At(-0.1f, 0f, -1f)), Is.False, "no movement");
            Assert.That(Chapter0TutorialEndLine.SegmentCrosses(At(-0.1f, 0f, 0f), At(0.1f, 0f, 0f), Origin, Vector3.up, 6.5f, 8f, 3f, 3.5f), Is.False, "degenerate forward");
        }

        [Test]
        public void EndLine_LowFps_LargeStep_StillCrosses()
        {
            Assert.That(Cross(At(-1.5f, 0f, -1f), At(1.5f, 0f, -1f)), Is.True, "6 m/s at 2 fps (3 m step)");
            Assert.That(Cross(At(-20f, 2f, -1f), At(20f, 2f, -1f)), Is.True, "even a very large non-teleport step is a crossing");
        }

        [Test]
        public void EndLine_BackAndReCross_CountsOnEachForwardCrossingOnly()
        {
            Assert.That(Cross(At(-0.1f, 0f, -1f), At(0.1f, 0f, -1f)), Is.True);
            Assert.That(Cross(At(0.1f, 0f, -1f), At(-0.2f, 0f, -1f)), Is.False);
            Assert.That(Cross(At(-0.2f, 0f, -1f), At(0.2f, 0f, -1f)), Is.True);
        }

        // ------------------------------------------------------------------ T 입력 액션

        [Test]
        public void InputActions_ShowObjective_KeyboardTOnly()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            Assert.That(asset, Is.Not.Null);
            var action = asset.FindAction(Chapter0HudPresenter.ShowObjectiveActionPath, false);
            Assert.That(action, Is.Not.Null, "Player/ShowObjective");
            Assert.That(action.type, Is.EqualTo(InputActionType.Button));
            Assert.That(action.interactions, Is.Empty, "press, no hold / repeat");
            CollectionAssert.AreEqual(new[] { "<Keyboard>/t" }, action.bindings.Select(b => b.path).ToArray(), "no gamepad binding yet");
            Assert.That(action.bindings[0].groups, Is.EqualTo("Keyboard&Mouse"));
            var player = asset.FindActionMap("Player", true);
            var others = player.bindings.Where(b => b.action != "ShowObjective" && b.path == "<Keyboard>/t").ToArray();
            Assert.That(others, Is.Empty, "T is not bound to any other Player action");
        }
    }
}
