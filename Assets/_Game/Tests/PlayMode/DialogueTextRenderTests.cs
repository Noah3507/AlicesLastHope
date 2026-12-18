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
    }
}
#endif
