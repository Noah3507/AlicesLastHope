using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>2단계 대사 에셋 검증: 입력 액션 범위(C-1 A안), 폰트·글리프(DD-039), HUD 프리팹 구조, 개발 샘플 원문 보존.</summary>
    public sealed class DialogueAssetTests
    {
        const string ActionsPath = "Assets/InputSystem_Actions.inputactions";
        const string SpecPath = "Docs/Story/Chapter0_Spec.md";

        static InputActionAsset LoadActions() => AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);

        [Test]
        public void DialogueAdvance_IsAButton_BoundToSpaceAndGamepadSouth()
        {
            var asset = LoadActions();
            var map = asset.FindActionMap("Dialogue", true);
            Assert.That(map.actions.Count, Is.EqualTo(1), "only Dialogue/Advance is added in step 2 (C-1 A)");
            var advance = map.FindAction("Advance", true);
            Assert.That(advance.type, Is.EqualTo(InputActionType.Button));
            Assert.That(advance.interactions, Is.Empty);
            Assert.That(advance.processors, Is.Empty);
            var paths = advance.bindings.Select(b => b.path).ToArray();
            CollectionAssert.AreEquivalent(new[] { "<Keyboard>/space", "<Gamepad>/buttonSouth" }, paths);
            Assert.That(advance.bindings.First(b => b.path == "<Keyboard>/space").groups, Is.EqualTo("Keyboard&Mouse"));
            Assert.That(advance.bindings.First(b => b.path == "<Gamepad>/buttonSouth").groups, Is.EqualTo("Gamepad"));
        }

        [Test]
        public void ExistingPlayerAndUiMaps_AreUnchanged()
        {
            var asset = LoadActions();
            CollectionAssert.AreEqual(new[] { "Player", "UI", "Dialogue" }, asset.actionMaps.Select(m => m.name).ToArray());
            var player = asset.FindActionMap("Player", true);
            Assert.That(player.id.ToString(), Is.EqualTo("df70fa95-8a34-4494-b137-73ab6b9c7d37"));
            Assert.That(asset.FindActionMap("UI", true).id.ToString(), Is.EqualTo("272f6d14-89ba-496f-b7ff-215263d3219f"));
            CollectionAssert.AreEqual(
                new[] { "Move", "Look", "Attack", "Interact", "Crouch", "Jump", "Previous", "Next", "Sprint", "RecenterCamera", "SwitchTarget", "ShowObjective", "Inventory", "Dodge",
                    "QuickSlot1", "QuickSlot2", "QuickSlot3", "QuickSlot4" },
                player.actions.Select(a => a.name).ToArray(),
                "only Player/ShowObjective (T) is added in step 4; step 5 reuses Player/Interact for F (no new action); step 7-2 appends Player/Inventory (I); step 9 appends Player/Dodge (R); step 15 appends QuickSlot1-4 (1-4)");
            for (int i = 1; i <= 4; i++)
            {
                var slot = player.FindAction("QuickSlot" + i, true);
                Assert.That(slot.type, Is.EqualTo(InputActionType.Button));
                Assert.That(slot.bindings.Select(b => b.path).ToArray(), Is.EqualTo(new[] { "<Keyboard>/" + i }));
                Assert.That(slot.bindings[0].groups, Is.EqualTo("Keyboard&Mouse"));
            }
            // Step 9(D-2): 회피 R(새 액션 ID). R은 다른 Player 액션에 묶여 있지 않다. 공격은 Enter 바인딩만 지우고 ID·나머지 바인딩을 유지한다.
            var dodge = player.FindAction("Dodge", true);
            Assert.That(dodge.id.ToString(), Is.EqualTo("9e3f6a1c-2b7d-4c58-8f04-6d1a3b5c7e92"));
            Assert.That(dodge.type, Is.EqualTo(InputActionType.Button));
            Assert.That(dodge.bindings.Select(b => b.path).ToArray(), Is.EqualTo(new[] { "<Keyboard>/r" }));
            Assert.That(dodge.bindings[0].groups, Is.EqualTo("Keyboard&Mouse"));
            Assert.That(asset.actionMaps.Where(m => m.name != "UI").SelectMany(m => m.actions).Where(a => a != dodge).SelectMany(a => a.bindings).Select(b => b.path), Has.None.EqualTo("<Keyboard>/r"));
            var attack = player.FindAction("Attack", true);
            Assert.That(attack.id.ToString(), Is.EqualTo("6c2ab1b8-8984-453a-af3d-a3c78ae1679a"));
            Assert.That(attack.bindings.Select(b => b.path), Does.Contain("<Mouse>/leftButton"));
            Assert.That(attack.bindings.Select(b => b.path), Has.None.EqualTo("<Keyboard>/enter"), "Enter no longer attacks (it confirms dialogue/completion)");
            Assert.That(attack.bindings.Select(b => b.id.ToString()), Has.None.EqualTo("b3c1c7f0-bd20-4ee7-a0f1-899b24bca6d7"));
            Assert.That(attack.bindings.Count, Is.EqualTo(5), "the other attack bindings (gamepad, touch, joystick, XR) stay");
            // 7-2: 인벤토리(새 액션 ID). Step 15: I → Tab(DD-139). Tab은 다른 Player 액션에 묶여 있지 않다.
            var inventory = player.FindAction("Inventory", true);
            Assert.That(inventory.id.ToString(), Is.EqualTo("4d2a9c71-6b3e-4f58-9a1d-c7e05b8f2a63"));
            Assert.That(inventory.type, Is.EqualTo(InputActionType.Button));
            Assert.That(inventory.bindings.Select(b => b.path).ToArray(), Is.EqualTo(new[] { "<Keyboard>/i" }));
            Assert.That(inventory.bindings[0].groups, Is.EqualTo("Keyboard&Mouse"));
            Assert.That(player.actions.Where(a => a != inventory).SelectMany(a => a.bindings).Select(b => b.path), Has.None.EqualTo("<Keyboard>/i"));
            Assert.That(player.actions.SelectMany(a => a.bindings).Select(b => b.path), Has.None.EqualTo("<Keyboard>/tab"), "Tab no longer opens the inventory (Step 18-1)");
            var jump = player.FindAction("Jump", true);
            Assert.That(jump.id.ToString(), Is.EqualTo("f1ba0d36-48eb-4cd5-b651-1c94a6531f70"));
            Assert.That(jump.bindings.Select(b => b.path), Does.Contain("<Keyboard>/space"));
            // 5단계(DD-060): 기존 Player/Interact를 F 한 번 누름으로 바꿨다. E→F(같은 바인딩 ID), Hold 제거, Button·게임패드 north·ID 유지.
            var interact = player.FindAction("Interact", true);
            Assert.That(interact.id.ToString(), Is.EqualTo("852140f2-7766-474d-8707-702459ba45f3"));
            Assert.That(interact.type, Is.EqualTo(InputActionType.Button));
            Assert.That(interact.expectedControlType, Is.EqualTo("Button"));
            Assert.That(interact.interactions, Is.Empty, "no Hold: a single press interacts");
            Assert.That(interact.bindings.Select(b => b.path), Does.Contain("<Keyboard>/f"));
            Assert.That(interact.bindings.Select(b => b.path), Has.None.EqualTo("<Keyboard>/e"));
            Assert.That(interact.bindings.All(b => string.IsNullOrEmpty(b.interactions)), Is.True, "no binding-level interactions");
            var keyF = interact.bindings.Single(b => b.path == "<Keyboard>/f");
            Assert.That(keyF.id.ToString(), Is.EqualTo("1c04ea5f-b012-41d1-a6f7-02e963b52893"), "keyboard binding keeps its ID");
            Assert.That(keyF.groups, Is.EqualTo("Keyboard&Mouse"));
            var north = interact.bindings.Single(b => b.path == "<Gamepad>/buttonNorth");
            Assert.That(north.id.ToString(), Is.EqualTo("b3f66d0b-7751-423f-908b-a11c5bd95930"));
            Assert.That(north.groups, Is.EqualTo("Gamepad"));
            Assert.That(interact.bindings.Count, Is.EqualTo(2));
            // F는 다른 Player 액션에 묶여 있지 않다(F 중복 없음).
            Assert.That(player.actions.Where(a => a != interact).SelectMany(a => a.bindings).Select(b => b.path), Has.None.EqualTo("<Keyboard>/f"));
            CollectionAssert.AreEqual(new[] { "Keyboard&Mouse", "Gamepad", "Touch", "Joystick", "XR" }, asset.controlSchemes.Select(s => s.name).ToArray());
        }

        [Test]
        public void InputActionsFile_AppendsDialogueMapAfterUi()
        {
            // 새 맵은 UI 맵 뒤에만 추가한다(기존 맵의 ID·바인딩 보존은 위 테스트와 PR의 JSON 비교로 확인).
            string text = File.ReadAllText(ActionsPath).Replace("\r\n", "\n");
            int dialogue = text.IndexOf("\"name\": \"Dialogue\"");
            int ui = text.IndexOf("\"name\": \"UI\"");
            Assert.That(dialogue, Is.GreaterThan(ui), "Dialogue map is appended after UI");
            Assert.That(Regex.Matches(text, "\"name\": \"Advance\"").Count, Is.EqualTo(1));
        }

        // ---- 원문 추출과 글리프 ----

        /// <summary>기획 원문 표(3.1)의 대사 원문 칸. ID 순서대로.</summary>
        static List<(string id, string original)> ExtractSpecLines()
        {
            Assert.That(File.Exists(SpecPath), Is.True, SpecPath);
            var rows = new List<(string, string)>();
            foreach (var line in File.ReadAllLines(SpecPath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\| (C0-[A-Z]{2}-\d{2}) \| [^|]+ \| (.+) \| [^|]+ \|$");
                if (m.Success) rows.Add((m.Groups[1].Value, m.Groups[2].Value));
            }
            return rows;
        }

        static readonly string[] UiStrings =
        {
            // 기획 원문 UI 문구(3.3, Q-049 원문 그대로) — 이후 단계에서 쓰지만 폰트 범위는 지금 확인한다.
            "목표: 토끼를 쫒아가자",
            "F키 상호작용하기",
            "F키를 눌러 물체와 상호작용할 수 있습니다.",
            // 이번 단계 임시 UI 문구
            DialogueUiBuilder.AdvanceHintText,
            DialogueUiBuilder.AdvanceMarkerText,
            "앨리스", "흰 토끼", "???",
        };

        [Test]
        public void SpecExtraction_Finds25LinesWithExpectedIds()
        {
            var rows = ExtractSpecLines();
            Assert.That(rows.Count, Is.EqualTo(25), "spec says 25 lines (16 manual, 9 auto)");
            var ids = rows.Select(r => r.id).ToList();
            Assert.That(ids.Distinct().Count(), Is.EqualTo(25));
            for (int i = 1; i <= 19; i++) Assert.That(ids, Does.Contain($"C0-OP-{i:00}"));
            CollectionAssert.IsSubsetOf(new[] { "C0-FR-01", "C0-RH-01", "C0-RH-02", "C0-GR-01", "C0-GR-02", "C0-GR-03" }, ids);
            Assert.That(rows.All(r => r.original.Trim().Length > 0), Is.True, "no empty extraction");
            Assert.That(rows.Count(r => r.original.Contains("(SPACE)")), Is.EqualTo(16));
            Assert.That(rows.Count(r => r.original.Contains("(자동)")), Is.EqualTo(9));
        }

        static SortedSet<int> Codepoints(IEnumerable<string> texts)
        {
            var codepoints = new SortedSet<int>();
            foreach (var text in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                for (int i = 0; i < text.Length; i++)
                {
                    int cp = char.ConvertToUtf32(text, i);
                    if (char.IsSurrogatePair(text, i)) i++;
                    if (cp < 0x20 || (cp <= 0xFFFF && char.IsWhiteSpace((char)cp))) continue;
                    codepoints.Add(cp);
                }
            }
            return codepoints;
        }

        static List<string> MissingGlyphs(string fontPath, IEnumerable<int> codepoints)
        {
            Assert.That(File.Exists(fontPath), Is.True, fontPath);
            FontEngine.InitializeFontEngine();
            Assert.That(FontEngine.LoadFontFace(Path.GetFullPath(fontPath)), Is.EqualTo(FontEngineError.Success));
            return codepoints.Where(cp => !FontEngine.TryGetGlyphIndex((uint)cp, out uint glyph) || glyph == 0)
                .Select(cp => $"U+{cp:X4} '{char.ConvertFromUtf32(cp)}'").ToList();
        }

        [TestCase(DialogueUiBuilder.RegularFontPath)]
        [TestCase(DialogueUiBuilder.BoldFontPath)]
        public void NotoSansKr_HasEveryGlyph_InSpecLinesAndUiStrings(string fontPath)
        {
            var codepoints = Codepoints(ExtractSpecLines().Select(r => r.original).Concat(UiStrings));
            Assert.That(codepoints.Count, Is.GreaterThan(150), "extraction sanity check");
            foreach (int special in new[] { 0x2026, 0x201C, 0x201D, 0x7E, 0x314F, 0xAEA0 }) // … “ ” ~ ㅏ 꺠
                Assert.That(codepoints, Does.Contain(special), $"U+{special:X4} expected in the source text");
            var missing = MissingGlyphs(fontPath, codepoints);
            Assert.That(missing, Is.Empty, "missing glyphs: " + string.Join(", ", missing));
        }

        /// <summary>실제로 화면에 나가는 문자열(모든 DialogueSequence 에셋의 표시 문장과 화자, 실제 오프닝 포함)을 두 폰트로 확인한다.</summary>
        [TestCase(DialogueUiBuilder.RegularFontPath)]
        [TestCase(DialogueUiBuilder.BoldFontPath)]
        public void NotoSansKr_HasEveryGlyph_InAllSequenceDisplayTextAndSpeakers(string fontPath)
        {
            var sequences = AssetDatabase.FindAssets("t:DialogueSequence", new[] { "Assets/_Game" })
                .Select(g => AssetDatabase.LoadAssetAtPath<DialogueSequence>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s => s != null).ToList();
            Assert.That(sequences.Select(s => s.sequenceId), Does.Contain("C0-OPENING"), "the real opening asset is included");
            Assert.That(sequences.Count, Is.GreaterThanOrEqualTo(3), "opening and both dev samples");
            var texts = sequences.SelectMany(s => s.lines).SelectMany(l => new[] { l.displayText, l.speakerDisplayName }).ToList();
            var codepoints = Codepoints(texts);
            foreach (int special in new[] { 0x2026, 0x201C, 0x201D, 0x3134, 0x315C, 0xAE68 }) // … “ ” ㄴ ㅜ 깨
                Assert.That(codepoints, Does.Contain(special), $"U+{special:X4} expected in the display text");
            var missing = MissingGlyphs(fontPath, codepoints);
            Assert.That(missing, Is.Empty, "missing glyphs: " + string.Join(", ", missing));
        }

        // ---- 폰트 에셋·HUD·샘플 ----

        [TestCase(DialogueUiBuilder.BodyFontAssetPath)]
        [TestCase(DialogueUiBuilder.TitleFontAssetPath)]
        public void FontAssets_AreDynamicMultiAtlas_ClearedOnBuild(string path)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            Assert.That(font, Is.Not.Null, path);
            Assert.That(font.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Dynamic));
            Assert.That(font.isMultiAtlasTexturesEnabled, Is.True);
            Assert.That(font.atlasWidth, Is.EqualTo(2048));
            Assert.That(font.atlasHeight, Is.EqualTo(2048));
            Assert.That(new SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild").boolValue, Is.True);
            Assert.That(font.sourceFontFile, Is.Not.Null, "dynamic font keeps its source font for runtime glyphs");
            // 커밋되는 파일(디스크)을 본다. 메모리의 글꼴 에셋은 같은 실행에서 먼저 돈 테스트가 한글을 그리면 동적 글자가 채워져
            // (빌드·에디터 종료 때 비워지는 정상 동작) 실행 순서에 따라 결과가 달라졌다(7-3 조사). 단언 내용은 같다.
            string yaml = File.ReadAllText(path);
            var textures = Regex.Matches(yaml, @"--- !u!28 &-?\d+[\s\S]*?m_Width: (\d+)\s+m_Height: (\d+)");
            Assert.That(textures.Count, Is.GreaterThanOrEqualTo(1), "committed asset keeps its atlas texture sub-asset");
            foreach (Match m in textures)
            {
                Assert.That(int.Parse(m.Groups[1].Value), Is.LessThanOrEqualTo(1), "committed asset holds no generated glyph atlas (dynamic data cleared)");
                Assert.That(int.Parse(m.Groups[2].Value), Is.LessThanOrEqualTo(1), "committed asset holds no generated glyph atlas (dynamic data cleared)");
            }
            Assert.That(Regex.IsMatch(yaml, @"(?m)^  m_CharacterTable: \[\]\s*$"), Is.True, "committed asset holds no generated characters");
            Assert.That(Regex.IsMatch(yaml, @"(?m)^  m_GlyphTable: \[\]\s*$"), Is.True, "committed asset holds no generated glyphs");
        }

        /// <summary>
        /// 실행 순서 무관성 확인: 같은 실행에서 글꼴에 글자가 생겨도(다른 테스트가 한글을 그린 상황) 위 검사는 디스크 기준이라 결과가 같다.
        /// 메모리 쪽은 실제로 글자가 생기는지 확인하고, 테스트가 만든 글자는 지워 이후 테스트에 남기지 않는다.
        /// </summary>
        [TestCase(DialogueUiBuilder.BodyFontAssetPath)]
        public void FontAssets_CommittedCheck_IndependentOfRuntimeGlyphs(string path)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            Assert.That(font, Is.Not.Null);
            bool hadGlyph = font.HasCharacter('가');
            Assert.That(font.TryAddCharacters("가나다", out _), Is.True, "dynamic font generates runtime glyphs");
            try
            {
                Assert.That(font.HasCharacter('가'), Is.True);
                FontAssets_AreDynamicMultiAtlas_ClearedOnBuild(path);
            }
            finally
            {
                if (!hadGlyph)
                {
                    // 테스트가 만든 글자를 지우고, 지운 메모리 상태가 저장되지 않게 더러움 표시를 지운 뒤 내려 다음 로드가 디스크에서 오게 한다.
                    font.ClearFontAssetData(true);
                    EditorUtility.ClearDirty(font);
                    Resources.UnloadAsset(font);
                }
            }
        }

        [Test]
        public void UiFontSet_UsesNotoForBodyAndTitle()
        {
            var set = AssetDatabase.LoadAssetAtPath<UiFontSet>(DialogueUiBuilder.FontSetPath);
            Assert.That(set, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(set.bodyFont), Is.EqualTo(DialogueUiBuilder.BodyFontAssetPath));
            Assert.That(AssetDatabase.GetAssetPath(set.titleFont), Is.EqualTo(DialogueUiBuilder.TitleFontAssetPath));
            Assert.That(TMP_Settings.defaultFontAsset == set.bodyFont || TMP_Settings.defaultFontAsset == set.titleFont, Is.False,
                "TMP Settings global default font stays as imported (fonts come from UiFontSet)");
        }

        [Test]
        public void GameHudPrefab_HasOrderedLayers_AndNoInputReceivers()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DialogueUiBuilder.HudPrefabPath);
            Assert.That(prefab, Is.Not.Null);
            var canvas = prefab.GetComponent<Canvas>();
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(canvas.sortingOrder, Is.GreaterThan(10), "above the lock-on marker canvas (10)");
            var scaler = prefab.GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(prefab.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
            Assert.That(prefab.GetComponentsInChildren<Selectable>(true), Is.Empty);
            Assert.That(prefab.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty);
            Assert.That(prefab.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), Is.True);
            var hud = prefab.GetComponent<GameHud>();
            Assert.That(hud.DialogueView, Is.Not.Null);
            Assert.That(hud.ScreenFader, Is.Not.Null);
            Assert.That(hud.FontSet, Is.Not.Null);
            Assert.That(hud.ScreenFader.transform.GetSiblingIndex(), Is.LessThan(hud.DialogueView.transform.GetSiblingIndex()),
                "dialogue draws above the fader (visible over black)");
            foreach (var text in prefab.GetComponentsInChildren<TMP_Text>(true))
            {
                Assert.That(text.richText, Is.False, text.name + " does not parse original text as rich text");
                Assert.That(text.font, Is.EqualTo(hud.FontSet.Get(text.GetComponent<UiTextRole>()?.role ?? UiTextRole.Role.Body)), text.name);
            }
        }

        [Test]
        public void DevSamples_KeepSpecTextVerbatim_AndUseExpectedModes()
        {
            var spec = ExtractSpecLines().ToDictionary(r => r.id, r => r.original);
            var cutscene = AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath);
            var gameplay = AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.GameplaySamplePath);
            Assert.That(cutscene.developmentOnly && gameplay.developmentOnly, Is.True);
            CollectionAssert.AreEqual(new[] { "C0-OP-01", "C0-OP-02", "C0-OP-03", "C0-OP-04" }, cutscene.lines.Select(l => l.id).ToArray());
            CollectionAssert.AreEqual(new[] { DialogueAdvanceMode.Manual, DialogueAdvanceMode.Manual, DialogueAdvanceMode.Auto, DialogueAdvanceMode.Manual },
                cutscene.lines.Select(l => l.mode).ToArray());
            Assert.That(cutscene.defaultMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(gameplay.lines.Single().id, Is.EqualTo("C0-FR-01"));
            Assert.That(gameplay.lines.Single().mode, Is.EqualTo(DialogueAdvanceMode.Auto));
            Assert.That(gameplay.defaultMode, Is.EqualTo(DialoguePlayMode.Gameplay));
            foreach (var line in cutscene.lines.Concat(gameplay.lines))
            {
                Assert.That(line.originalText, Is.EqualTo(spec[line.id]), line.id + " original text is the spec text verbatim");
                Assert.That(line.originalText, Does.Contain(line.displayText), line.id + " display text is cut from the original (no rewording)");
                Assert.That(line.displayText, Does.Not.Contain("(SPACE)").And.Not.Contain("(자동)"), line.id);
            }
            Assert.That(cutscene.lines[0].speakerDisplayName, Is.EqualTo("???"), "??? is shown as written (Q-049)");
            Assert.That(cutscene.Validate(DialoguePlayMode.Cutscene, out string e), Is.True, e);
            Assert.That(gameplay.Validate(DialoguePlayMode.Gameplay, out e), Is.True, e);
        }

        [Test]
        public void TuningAssets_HoldTemporaryDefaults()
        {
            var dialogue = AssetDatabase.LoadAssetAtPath<DialogueTuning>(DialogueUiBuilder.DialogueTuningPath);
            Assert.That(dialogue.Validate(out string e), Is.True, e);
            Assert.That(dialogue.charactersPerSecond, Is.EqualTo(30f));
            Assert.That(dialogue.voiceTailSeconds, Is.EqualTo(1f));
            var fade = AssetDatabase.LoadAssetAtPath<FadeTuning>(DialogueUiBuilder.FadeTuningPath);
            Assert.That(fade.fadeOutSeconds, Is.EqualTo(0.25f));
            Assert.That(fade.fadeInSeconds, Is.EqualTo(0.25f));
        }
    }
}
