#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 실제 TextMeshPro 렌더링으로 한국어 대사 25줄을 확인한다(DD-039): 동적 글리프 생성, 누락 글리프 경고 없음, Typewriter 글자 수 == TMP 글자 수,
    /// 그리고 GameHud 대화창이 여러 화면 비율에서 넘치지 않는지. 저장된 폰트 에셋을 바꾸지 않도록 같은 원본 폰트로 만든 임시(메모리 전용) 폰트 에셋을 쓴다.
    /// </summary>
    public sealed class DialogueTextRenderTests
    {
        const string SpecPath = "Docs/Story/Chapter0_Spec.md";
        readonly List<Object> temp = new();
        TMP_FontAsset body, title;

        [SetUp]
        public void SetUp()
        {
            body = RuntimeFont("Assets/ThirdParty/Fonts/NotoSansKR/NotoSansKR-Regular.otf");
            title = RuntimeFont("Assets/ThirdParty/Fonts/NotoSansKR/NotoSansKR-Bold.otf");
        }

        TMP_FontAsset RuntimeFont(string path)
        {
            var font = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>(path);
            Assert.That(font, Is.Not.Null, path);
            var asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            Assert.That(asset, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.Contains(asset), Is.False, "temporary font asset is memory-only");
            temp.Add(asset);
            temp.Add(asset.material);
            foreach (var t in asset.atlasTextures) temp.Add(t);
            return asset;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in temp) if (o != null) Object.DestroyImmediate(o);
            temp.Clear();
        }

        /// <summary>기획 원문 25줄과 임시 표시 문장(화자 접두·지문·진행 표기 제거, Q-063).</summary>
        static List<(string id, string speaker, string display)> SpecLines()
        {
            var rows = new List<(string, string, string)>();
            foreach (var line in File.ReadAllLines(SpecPath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\| (C0-[A-Z]{2}-\d{2}) \| ([^|]+) \| (.+) \| [^|]+ \|$");
                if (!m.Success) continue;
                string s = m.Groups[3].Value.Trim();
                s = Regex.Replace(s, @"\s*\((SPACE|자동)\)\s*$", "");
                s = Regex.Replace(s, @"^\([^)]*\)\s*", "");
                s = Regex.Replace(s, @"^(\?\?\?|앨리스|흰 토끼)\s*:+\s*", "");
                s = Regex.Replace(s, @"^\([^)]*\)\s*", "");
                rows.Add((m.Groups[1].Value, m.Groups[2].Value.Trim(), s));
            }
            Assert.That(rows.Count, Is.EqualTo(25));
            Assert.That(rows.All(r => r.Item3.Length > 0), Is.True);
            return rows;
        }

        /// <summary>
        /// 4단계 목표·튜토리얼 HUD 문구(실제 데이터: 목표 문구 표, 다시 확인 안내, 프리팹의 튜토리얼 문구 데이터)를
        /// 각 TMP의 실제 역할 글꼴(UiTextRole: 제목=Bold, 본문=Regular)과 같은 원본으로 렌더링해 누락 글리프가 없는지 확인한다(교차 검수 N-1).
        /// </summary>
        [UnityTest]
        public IEnumerator ObjectiveHudTexts_RenderWithoutMissingGlyphs()
        {
            var hud = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab");
            Assert.That(hud, Is.Not.Null);
            var objective = hud.GetComponentInChildren<ObjectiveView>(true);
            var tutorial = hud.GetComponentInChildren<MovementTutorialView>(true);
            Assert.That(objective, Is.Not.Null);
            Assert.That(tutorial, Is.Not.Null);

            var cases = new List<(string what, UiTextRole.Role role, string text)>
            {
                ("objective title", objective.TitleLabel.GetComponent<UiTextRole>().role, AlicesLastHope.GameFlow.Chapter0ObjectiveTexts.Get(AlicesLastHope.GameFlow.Chapter0ObjectiveIds.ChaseRabbit)),
                ("recall hint", objective.HintLabel.GetComponent<UiTextRole>().role, AlicesLastHope.GameFlow.Chapter0ObjectiveTexts.RecallHint),
            };
            var tutorialRoles = tutorial.GetComponentsInChildren<UiTextRole>(true).Select(r => r.role).Distinct().ToArray();
            Assert.That(tutorialRoles.Length, Is.EqualTo(1), "tutorial labels share one text role");
            Assert.That(tutorial.LabelTexts.Count, Is.EqualTo(5));
            foreach (var label in tutorial.LabelTexts) cases.Add(("tutorial label", tutorialRoles[0], label));

            var canvasGo = new GameObject("HudRenderCanvas", typeof(Canvas));
            temp.Add(canvasGo);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var textGo = new GameObject("HudText", typeof(RectTransform));
            textGo.transform.SetParent(canvasGo.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.richText = false;
            ((RectTransform)textGo.transform).sizeDelta = new Vector2(1300f, 200f);
            foreach (var (what, role, s) in cases)
            {
                Assert.That(s, Is.Not.Empty, what);
                var font = role == UiTextRole.Role.Title ? title : body;
                text.font = font;
                text.text = s;
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.characterCount, Is.EqualTo(DialogueText.CountCharacters(s)), what + " TMP character count");
                Assert.That(font.HasCharacters(s, out uint[] missing, false, true), Is.True,
                    what + " '" + s + "' missing: " + string.Join(",", (missing ?? new uint[0]).Select(u => "U+" + u.ToString("X4"))));
                yield return null;
            }
            LogAssert.NoUnexpectedReceived(); // TMP 누락 글리프 경고 없음
        }

        /// <summary>
        /// 5단계 상호작용 안내 문구(대상 문구 = Bold, 최초 상호작용 튜토리얼 = Regular)를 실제 역할 글꼴로 렌더링해 누락 글리프가 없는지 확인한다.
        /// 예시·개발 검수 대상 문구와 토끼굴 추천 문구(확정 전)도 포함한다.
        /// </summary>
        [UnityTest]
        public IEnumerator InteractPromptTexts_RenderWithoutMissingGlyphs()
        {
            var hud = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab");
            Assert.That(hud, Is.Not.Null);
            var view = hud.GetComponentInChildren<InteractPromptView>(true);
            Assert.That(view, Is.Not.Null);
            var promptRole = view.PromptLabel.GetComponent<UiTextRole>().role;
            var tutorialRole = view.TutorialLabel.GetComponent<UiTextRole>().role;
            var cases = new List<(string what, UiTextRole.Role role, string text)>
            {
                ("first-use tutorial", tutorialRole, AlicesLastHope.Interaction.InteractionTexts.FirstUseTutorial),
            };
            foreach (var s in new[] { "물체 조사하기", "문 조사하기", "아이템 획득하기", "토끼굴 들어가기", "왼쪽 상자 조사하기", "오른쪽 상자 조사하기", "벽 뒤 상자 조사하기", "방향 무관 대상 조사하기" })
                cases.Add(("prompt", promptRole, s));

            var canvasGo = new GameObject("PromptRenderCanvas", typeof(Canvas));
            temp.Add(canvasGo);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var textGo = new GameObject("PromptText", typeof(RectTransform));
            textGo.transform.SetParent(canvasGo.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.richText = false;
            ((RectTransform)textGo.transform).sizeDelta = new Vector2(1300f, 200f);
            foreach (var (what, role, s) in cases)
            {
                var font = role == UiTextRole.Role.Title ? title : body;
                text.font = font;
                text.text = s;
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.characterCount, Is.EqualTo(DialogueText.CountCharacters(s)), what + " TMP character count");
                Assert.That(font.HasCharacters(s, out uint[] missing, false, true), Is.True,
                    what + " '" + s + "' missing: " + string.Join(",", (missing ?? new uint[0]).Select(u => "U+" + u.ToString("X4"))));
                yield return null;
            }
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// 6단계: 사용자 승인 교정을 반영한 오프닝 표시 문장 19줄, 숲·토끼굴 표시 문장 3줄(실제 데이터)과 토끼굴 안내 문구를
        /// 실제 글꼴(본문 Regular, 화자·안내 Bold)로 렌더링해 누락 글리프가 없는지 확인한다.
        /// </summary>
        [UnityTest]
        public IEnumerator Step6ApprovedDisplayTexts_RenderWithoutMissingGlyphs()
        {
            var cases = new List<(string what, TMP_FontAsset font, string text)>();
            foreach (var path in new[]
            {
                "Assets/_Game/Data/Dialogue/Chapter0_Opening.asset",
                "Assets/_Game/Data/Dialogue/Chapter0_Forest.asset",
                "Assets/_Game/Data/Dialogue/Chapter0_RabbitHole.asset",
            })
            {
                var seq = UnityEditor.AssetDatabase.LoadAssetAtPath<DialogueSequence>(path);
                Assert.That(seq, Is.Not.Null, path);
                foreach (var line in seq.lines)
                {
                    cases.Add((line.id + " display", body, line.displayText));
                    cases.Add((line.id + " speaker", title, line.speakerDisplayName));
                }
            }
            Assert.That(cases.Count, Is.EqualTo(2 * 22), "19 opening + 1 forest + 2 rabbit hole lines");
            cases.Add(("rabbit hole prompt", title, "토끼굴 들어가기"));

            var canvasGo = new GameObject("Step6RenderCanvas", typeof(Canvas));
            temp.Add(canvasGo);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var textGo = new GameObject("Step6Text", typeof(RectTransform));
            textGo.transform.SetParent(canvasGo.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.richText = false;
            ((RectTransform)textGo.transform).sizeDelta = new Vector2(1300f, 300f);
            foreach (var (what, font, s) in cases)
            {
                text.font = font;
                text.text = s;
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.characterCount, Is.EqualTo(DialogueText.CountCharacters(s)), what + " TMP character count");
                Assert.That(font.HasCharacters(s, out uint[] missing, false, true), Is.True,
                    what + " '" + s + "' missing: " + string.Join(",", (missing ?? new uint[0]).Select(u => "U+" + u.ToString("X4"))));
                yield return null;
            }
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator AllSpecLines_RenderWithoutMissingGlyphs_AndCountsMatch()
        {
            var canvasGo = new GameObject("RenderCanvas", typeof(Canvas));
            temp.Add(canvasGo);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var textGo = new GameObject("Body", typeof(RectTransform));
            textGo.transform.SetParent(canvasGo.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.richText = false;
            text.font = body;
            ((RectTransform)textGo.transform).sizeDelta = new Vector2(1300f, 300f);
            foreach (var (id, speaker, display) in SpecLines())
            {
                text.text = display;
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.characterCount, Is.EqualTo(DialogueText.CountCharacters(display)), id + " TMP character count == typewriter count");
                Assert.That(body.HasCharacters(display, out uint[] missing, false, true), Is.True,
                    id + " missing: " + string.Join(",", (missing ?? new uint[0]).Select(u => "U+" + u.ToString("X4"))));
                Assert.That(title.HasCharacters(speaker, out missing, false, true), Is.True, id + " speaker glyphs");
                yield return null;
            }
            Assert.That(body.characterTable.Count, Is.GreaterThan(100), "dynamic glyphs were generated at runtime");
            LogAssert.NoUnexpectedReceived(); // TMP의 누락 글리프 경고("character ... was not found")가 없어야 한다
        }

        static Vector2 CanvasSize(int w, int h)
        {
            // CanvasScaler ScaleWithScreenSize 1920x1080, MatchWidthOrHeight 0.5 (로그 보간)
            float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w / 1920f, 2f), Mathf.Log(h / 1080f, 2f), 0.5f));
            return new Vector2(w / scale, h / scale);
        }

        [UnityTest]
        public IEnumerator HudDialoguePanel_FitsLongestLines_AtSeveralAspectRatios(
            [Values("1920x1080", "1280x720", "1024x768", "2560x1080")] string resolution)
        {
            var parts = resolution.Split('x');
            Vector2 size = CanvasSize(int.Parse(parts[0]), int.Parse(parts[1]));
            var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
            temp.Add(hudGo);
            var canvas = hudGo.GetComponent<Canvas>();
            hudGo.GetComponent<CanvasScaler>().enabled = false;
            canvas.renderMode = RenderMode.WorldSpace; // 화면 크기와 무관하게 캔버스 크기를 정해 배치를 계산한다
            ((RectTransform)hudGo.transform).sizeDelta = size;
            var view = hudGo.GetComponent<GameHud>().DialogueView;
            foreach (var t in hudGo.GetComponentsInChildren<TMP_Text>(true))
                t.font = t.GetComponent<UiTextRole>() != null && t.GetComponent<UiTextRole>().role == UiTextRole.Role.Title ? title : body;
            yield return null;

            var lines = SpecLines();
            int maxLines = 0;
            foreach (var (id, speaker, display) in lines)
            {
                view.ShowLine(speaker, display, true, true);
                view.SetVisibleCharacters(int.MaxValue);
                view.SetLineComplete(true);
                Canvas.ForceUpdateCanvases();
                view.BodyText.ForceMeshUpdate();
                view.SpeakerText.ForceMeshUpdate();
                Assert.That(view.BodyText.isTextOverflowing, Is.False, $"{resolution} {id} body overflows: \"{display}\"");
                Assert.That(view.SpeakerText.isTextTruncated, Is.False, $"{resolution} {id} speaker name clipped");
                maxLines = Mathf.Max(maxLines, view.BodyText.textInfo.lineCount);
            }
            var panel = (RectTransform)view.BodyText.transform.parent;
            var hint = view.transform.Find("Panel/AdvanceHint") as RectTransform;
            var corners = new Vector3[4];
            hint.GetWorldCorners(corners);
            var canvasRect = (RectTransform)hudGo.transform;
            var canvasCorners = new Vector3[4];
            canvasRect.GetWorldCorners(canvasCorners);
            Assert.That(corners[0].x, Is.GreaterThanOrEqualTo(canvasCorners[0].x - 0.5f), "hint stays on screen (left)");
            Assert.That(corners[2].x, Is.LessThanOrEqualTo(canvasCorners[2].x + 0.5f), "hint stays on screen (right)");
            TestContext.WriteLine($"{resolution}: canvas {size.x:F0}x{size.y:F0}, panel {panel.rect.width:F0}x{panel.rect.height:F0}, max body lines {maxLines}");
            view.Hide();
        }

        static Rect WorldRect(RectTransform rect)
        {
            var c = new Vector3[4];
            rect.GetWorldCorners(c);
            return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y);
        }

        /// <summary>보이는 그래픽 전체를 감싸는 사각형(캔버스 월드 좌표).</summary>
        static Rect GraphicsBounds(Component root)
        {
            bool any = false;
            var r = new Rect();
            foreach (var g in root.GetComponentsInChildren<Graphic>(false))
            {
                var w = WorldRect(g.rectTransform);
                r = any ? Rect.MinMaxRect(Mathf.Min(r.xMin, w.xMin), Mathf.Min(r.yMin, w.yMin), Mathf.Max(r.xMax, w.xMax), Mathf.Max(r.yMax, w.yMax)) : w;
                any = true;
            }
            Assert.That(any, Is.True, root.name + " has graphics");
            return r;
        }

        /// <summary>
        /// F 안내(사용자 검수 반영 2026-12-19): 화면 비율마다 가장 긴 예정 문구 + 튜토리얼 줄이 화면 안·안전 여백 안에 있고 목표·이동 튜토리얼과 겹치지 않으며
        /// 보정 없이 빌더 배치 그대로다. 예정보다 훨씬 긴 문구는 그룹 전체가 넘친 만큼만 왼쪽으로 옮겨져 여백 안에 들어온다(상대 간격 유지).
        /// </summary>
        [UnityTest]
        public IEnumerator InteractPrompt_StaysOnScreen_NoHudOverlap_SafeShiftOnlyWhenNeeded(
            [Values("1920x1080", "1728x1080", "1440x1080", "2520x1080", "1280x720")] string resolution)
        {
            var parts = resolution.Split('x');
            Vector2 size = CanvasSize(int.Parse(parts[0]), int.Parse(parts[1]));
            var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
            temp.Add(hudGo);
            hudGo.GetComponent<CanvasScaler>().enabled = false;
            hudGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var canvasRect = (RectTransform)hudGo.transform;
            canvasRect.sizeDelta = size;
            var hud = hudGo.GetComponent<GameHud>();
            var view = hud.InteractPromptView;
            foreach (var t in hudGo.GetComponentsInChildren<TMP_Text>(true))
                t.font = t.GetComponent<UiTextRole>() != null && t.GetComponent<UiTextRole>().role == UiTextRole.Role.Title ? title : body;
            hud.ObjectiveView.SetText("목표: 토끼를 쫓아가자");
            hud.ObjectiveView.SetAlpha(1f);
            hud.TutorialView.SetAlpha(1f);
            yield return null;

            Rect canvas = WorldRect(canvasRect);
            float scale = canvasRect.lossyScale.x;
            Vector2 keyBase = view.KeyIcon.rectTransform.anchoredPosition;
            Vector2 promptBase = view.PromptLabel.rectTransform.anchoredPosition;

            view.Show("방향 무관 대상 조사하기", AlicesLastHope.Interaction.InteractionTexts.FirstUseTutorial);
            Canvas.ForceUpdateCanvases();
            Rect backing = WorldRect(view.Backing);
            Assert.That(view.SafeShift, Is.Zero, $"{resolution}: expected texts need no correction");
            Assert.That(view.KeyIcon.rectTransform.anchoredPosition, Is.EqualTo(keyBase));
            Assert.That(backing.xMax, Is.LessThanOrEqualTo(canvas.xMax - 40f * scale + 0.5f), $"{resolution}: inside the right safe margin");
            Assert.That(backing.yMin, Is.GreaterThan(canvas.yMin), "on screen (bottom)");
            Assert.That(backing.xMin, Is.GreaterThan(canvas.center.x), "right of the screen centre");
            Assert.That(backing.Overlaps(GraphicsBounds(hud.ObjectiveView)), Is.False, $"{resolution}: no overlap with the objective");
            Assert.That(backing.Overlaps(GraphicsBounds(hud.TutorialView)), Is.False, $"{resolution}: no overlap with the movement tutorial");
            Assert.That(WorldRect(view.TutorialLabel.rectTransform).xMin, Is.GreaterThan(backing.xMin), "tutorial line inside the backing");
            TestContext.WriteLine($"{resolution}: canvas {size.x:F0}x{size.y:F0}, backing x {(backing.xMin - canvas.xMin) / scale:F0}..{(backing.xMax - canvas.xMin) / scale:F0}, right margin {(canvas.xMax - backing.xMax) / scale:F0}");

            // 예정보다 긴 문구: 넘치면 넘친 만큼만(중앙 앵커 기준 캔버스 단위) 그룹 전체를 왼쪽으로. 4:3에서는 실제로 넘친다.
            const string longer = "긴 문구가 화면 안에 끝까지 머무는지 확인하는 대상 조사하기";
            view.Show(longer, null);
            Canvas.ForceUpdateCanvases();
            const float baseBackingLeft = 1098f - 960f; // 빌더 배치(중앙 기준)
            float limit = size.x * 0.5f - 40f;
            float expected = Mathf.Clamp(baseBackingLeft + view.Backing.sizeDelta.x - limit, 0f, baseBackingLeft);
            Assert.That(view.SafeShift, Is.EqualTo(expected).Within(0.01f), $"{resolution}: shift only by the overflow");
            if (resolution == "1440x1080") Assert.That(view.SafeShift, Is.GreaterThan(0f), "4:3 exercises the correction");
            if (resolution == "1920x1080") Assert.That(view.SafeShift, Is.Zero, "16:9 has room");
            backing = WorldRect(view.Backing);
            Assert.That(backing.xMax, Is.LessThanOrEqualTo(canvas.xMax - 40f * scale + 0.5f), $"{resolution}: long text inside the margin");
            Assert.That(view.KeyIcon.rectTransform.anchoredPosition.x, Is.EqualTo(keyBase.x - view.SafeShift).Within(0.01f), "keycap moved with the group");
            Assert.That(view.PromptLabel.rectTransform.anchoredPosition.x - view.KeyIcon.rectTransform.anchoredPosition.x,
                Is.EqualTo(promptBase.x - keyBase.x).Within(0.01f), "relative spacing kept");
            Assert.That(view.Backing.anchoredPosition.x - view.KeyIcon.rectTransform.anchoredPosition.x,
                Is.EqualTo(baseBackingLeft - keyBase.x).Within(0.01f), "backing moved with the group");
            TestContext.WriteLine($"{resolution}: long text width {view.Backing.sizeDelta.x:F0}, shift {view.SafeShift:F0}");

            view.Show("물체 조사하기", null);
            Canvas.ForceUpdateCanvases();
            Assert.That(view.SafeShift, Is.Zero, "back to the builder layout for short text");
            Assert.That(view.KeyIcon.rectTransform.anchoredPosition, Is.EqualTo(keyBase));
            view.Hide();
        }
    }
}
#endif
