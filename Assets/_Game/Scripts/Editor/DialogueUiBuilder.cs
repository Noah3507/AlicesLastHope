using System.IO;
using AlicesLastHope.Dialogue;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 0 2단계 공통 대사 UI 에셋 생성기. 다시 실행해도 같은 경로의 에셋을 GUID를 유지한 채 갱신한다.
    /// 1. TMP Essential Resources(공식, ugui 패키지 동봉) 가져오기 — Examples &amp; Extras는 가져오지 않는다.
    /// 2. Noto Sans KR(Regular·Bold) 동적 SDF 폰트 에셋(2048 아틀라스, 다중 아틀라스, 빌드 전 동적 데이터 정리)과 UiFontSet.
    /// 3. DialogueTuning·FadeTuning 기본값 에셋(임시 값, Q-040·Q-066).
    /// 4. GameHud 프리팹(ObjectiveView + MovementTutorialView(4단계) + ScreenFader + DialogueView, 대사창은 임시 디자인).
    /// 5. 개발 검수용 대사 샘플(컷신 OP-01~04, 게임플레이 FR-01).
    /// 명령줄: -executeMethod AlicesLastHope.Editor.DialogueUiBuilder.BuildFromCommandLine
    /// </summary>
    public static class DialogueUiBuilder
    {
        public const string FontSourceFolder = "Assets/ThirdParty/Fonts/NotoSansKR";
        public const string RegularFontPath = FontSourceFolder + "/NotoSansKR-Regular.otf";
        public const string BoldFontPath = FontSourceFolder + "/NotoSansKR-Bold.otf";
        public const string FontAssetFolder = "Assets/_Game/UI/Fonts";
        public const string BodyFontAssetPath = FontAssetFolder + "/NotoSansKR-Regular SDF.asset";
        public const string TitleFontAssetPath = FontAssetFolder + "/NotoSansKR-Bold SDF.asset";
        public const string FontSetPath = FontAssetFolder + "/UiFontSet.asset";
        public const string DialogueDataFolder = "Assets/_Game/Data/Dialogue";
        public const string DialogueTuningPath = DialogueDataFolder + "/DialogueTuning.asset";
        public const string DevSampleFolder = DialogueDataFolder + "/Dev";
        public const string CutsceneSamplePath = DevSampleFolder + "/DevDialogue_CutsceneSample.asset";
        public const string GameplaySamplePath = DevSampleFolder + "/DevDialogue_GameplaySample.asset";
        public const string FadeTuningPath = "Assets/_Game/Data/UI/FadeTuning.asset";
        public const string HudPrefabPath = "Assets/_Game/Prefabs/UI/GameHud.prefab";
        public const int AtlasSize = 2048;
        public const int SamplingPointSize = 90;
        public const int AtlasPadding = 9;

        /// <summary>SPACE 진행 안내 문구. 원문에 정확한 문구가 없어 임시로 정했다(T-02, Q-039).</summary>
        public const string AdvanceHintText = "SPACE 키를 눌러 대화를 넘기세요";
        public const string AdvanceMarkerText = "(SPACE)";

        [MenuItem("Tools/AlicesLastHope/Build Dialogue UI Assets")]
        public static void BuildAll()
        {
            ImportTmpEssentialResources();
            var fontSet = BuildFonts();
            BuildTuningAssets();
            HudObjectiveUiBuilder.ConfigureSprites();
            BuildHudPrefab(fontSet);
            BuildDevSamples();
            AssetDatabase.SaveAssets();
            Debug.Log("[DialogueUiBuilder] Done.");
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                BuildAll();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>TMP 셰이더·설정 파일. 이미 있으면 건너뛴다.</summary>
        public static void ImportTmpEssentialResources()
        {
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) return;
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Settings).Assembly);
            string package = info != null ? Path.Combine(info.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage") : null;
            if (package == null || !File.Exists(package)) throw new FileNotFoundException("TMP Essential Resources.unitypackage not found", package);
            AssetDatabase.ImportPackage(package, false);
            AssetDatabase.Refresh();
            if (!File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset")) throw new IOException("TMP Essential Resources import did not finish");
        }

        public static UiFontSet BuildFonts()
        {
            PlayerPrototypeBuilder.EnsureFolder(FontAssetFolder);
            ConfigureFontImporter(RegularFontPath);
            ConfigureFontImporter(BoldFontPath);
            var body = BuildFontAsset(RegularFontPath, BodyFontAssetPath);
            var title = BuildFontAsset(BoldFontPath, TitleFontAssetPath);
            var set = LoadOrCreate<UiFontSet>(FontSetPath);
            set.bodyFont = body;
            set.titleFont = title;
            EditorUtility.SetDirty(set);
            return set;
        }

        internal static void ConfigureFontImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TrueTypeFontImporter;
            if (importer == null) throw new FileNotFoundException("Font not imported", path);
            // 원본 파일은 바꾸지 않는다. 동적 폰트 에셋이 실행 중 글리프를 만들 수 있도록 폰트 데이터를 빌드에 포함하는지만 확인한다.
            if (!importer.includeFontData)
            {
                importer.includeFontData = true;
                importer.SaveAndReimport();
            }
        }

        internal static TMP_FontAsset BuildFontAsset(string sourcePath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                ApplyFontAssetSettings(existing);
                return existing;
            }
            var font = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
            if (font == null) throw new FileNotFoundException("Font not found", sourcePath);
            var asset = TMP_FontAsset.CreateFontAsset(font, SamplingPointSize, AtlasPadding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
            if (asset == null) throw new IOException("TMP font asset creation failed for " + sourcePath);
            asset.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(asset, assetPath);
            var texture = asset.atlasTextures[0];
            texture.name = asset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(texture, asset);
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            ApplyFontAssetSettings(asset);
            return asset;
        }

        static void ApplyFontAssetSettings(TMP_FontAsset asset)
        {
            asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            asset.isMultiAtlasTexturesEnabled = true;
            var so = new SerializedObject(asset);
            var clear = so.FindProperty("m_ClearDynamicDataOnBuild");
            if (clear == null) throw new System.MissingMemberException("TMP_FontAsset.m_ClearDynamicDataOnBuild");
            clear.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        public static void BuildTuningAssets()
        {
            PlayerPrototypeBuilder.EnsureFolder(DialogueDataFolder);
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/UI");
            LoadOrCreate<DialogueTuning>(DialogueTuningPath);
            LoadOrCreate<FadeTuning>(FadeTuningPath);
            HudObjectiveUiBuilder.EnsureTuning();
        }

        public static GameObject BuildHudPrefab(UiFontSet fontSet)
        {
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Prefabs/UI");
            var root = new GameObject("GameHud", typeof(RectTransform));
            try
            {
                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = GameHud.CanvasSortingOrder; // 락온 마커 캔버스(10)보다 위
                var scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
                // GraphicRaycaster·EventSystem 없음: HUD는 입력을 받지 않는다.

                // 목표·튜토리얼(4단계)과 이후 상호작용 뷰는 여기(ScreenFader 앞 형제)에 추가한다: 암전 위로 보이지 않는다.
                var objectiveView = HudObjectiveUiBuilder.BuildObjectiveView(root.transform, fontSet);
                var tutorialView = HudObjectiveUiBuilder.BuildTutorialView(root.transform, fontSet);
                var interactPromptView = HudObjectiveUiBuilder.BuildInteractPromptView(root.transform, fontSet); // 5단계

                var faderGo = CreateUiObject("ScreenFader", root.transform);
                Stretch(faderGo.GetComponent<RectTransform>());
                var black = faderGo.AddComponent<Image>();
                black.color = Color.black;
                black.raycastTarget = false;
                var faderGroup = faderGo.AddComponent<CanvasGroup>();
                faderGroup.alpha = 0f;
                faderGroup.interactable = false;
                faderGroup.blocksRaycasts = false;
                var fader = faderGo.AddComponent<ScreenFader>();
                PlayerPrototypeBuilder.SetRef(fader, "group", faderGroup);

                var viewGo = CreateUiObject("DialogueView", root.transform);
                Stretch(viewGo.GetComponent<RectTransform>());
                var viewGroup = viewGo.AddComponent<CanvasGroup>();
                viewGroup.alpha = 0f;
                viewGroup.interactable = false;
                viewGroup.blocksRaycasts = false;
                var view = viewGo.AddComponent<DialogueView>();

                // 화면 하단 중앙 대화창(임시 디자인). 좌우는 화면 비율에 맞춰 늘어난다.
                var panel = CreateUiObject("Panel", viewGo.transform);
                var panelRect = panel.GetComponent<RectTransform>();
                panelRect.anchorMin = new Vector2(0.14f, 0f);
                panelRect.anchorMax = new Vector2(0.86f, 0f);
                panelRect.pivot = new Vector2(0.5f, 0f);
                panelRect.sizeDelta = new Vector2(0f, 270f);
                panelRect.anchoredPosition = new Vector2(0f, 56f);
                var panelImage = panel.AddComponent<Image>();
                panelImage.color = new Color(0f, 0f, 0f, 0.72f);
                panelImage.raycastTarget = false;

                var speaker = CreateText("Speaker", panel.transform, fontSet, UiTextRole.Role.Title, 34f, new Color(1f, 0.86f, 0.55f));
                var speakerRect = speaker.rectTransform;
                speakerRect.anchorMin = new Vector2(0f, 1f);
                speakerRect.anchorMax = new Vector2(1f, 1f);
                speakerRect.pivot = new Vector2(0f, 1f);
                speakerRect.offsetMin = new Vector2(40f, -76f);
                speakerRect.offsetMax = new Vector2(-40f, -16f);
                speaker.textWrappingMode = TextWrappingModes.NoWrap;
                speaker.overflowMode = TextOverflowModes.Ellipsis;

                var body = CreateText("Body", panel.transform, fontSet, UiTextRole.Role.Body, 34f, Color.white);
                var bodyRect = body.rectTransform;
                bodyRect.anchorMin = new Vector2(0f, 0f);
                bodyRect.anchorMax = new Vector2(1f, 1f);
                bodyRect.offsetMin = new Vector2(40f, 44f);
                bodyRect.offsetMax = new Vector2(-40f, -80f); // 본문 3줄(34pt) 높이
                body.alignment = TextAlignmentOptions.TopLeft;
                body.textWrappingMode = TextWrappingModes.Normal;
                body.overflowMode = TextOverflowModes.Ellipsis;
                body.enableAutoSizing = false;

                var marker = CreateText("AdvanceMarker", panel.transform, fontSet, UiTextRole.Role.Body, 26f, new Color(1f, 1f, 1f, 0.85f));
                marker.text = AdvanceMarkerText;
                var markerRect = marker.rectTransform;
                markerRect.anchorMin = new Vector2(1f, 0f);
                markerRect.anchorMax = new Vector2(1f, 0f);
                markerRect.pivot = new Vector2(1f, 0f);
                markerRect.sizeDelta = new Vector2(200f, 40f);
                markerRect.anchoredPosition = new Vector2(-32f, 10f);
                marker.alignment = TextAlignmentOptions.BottomRight;
                marker.textWrappingMode = TextWrappingModes.NoWrap;
                marker.gameObject.SetActive(false);

                var hint = CreateText("AdvanceHint", panel.transform, fontSet, UiTextRole.Role.Body, 24f, new Color(1f, 1f, 1f, 0.9f));
                hint.text = AdvanceHintText;
                var hintRect = hint.rectTransform;
                hintRect.anchorMin = new Vector2(1f, 1f);
                hintRect.anchorMax = new Vector2(1f, 1f);
                hintRect.pivot = new Vector2(1f, 0f);
                hintRect.sizeDelta = new Vector2(520f, 36f);
                hintRect.anchoredPosition = new Vector2(0f, 8f);
                hint.alignment = TextAlignmentOptions.BottomRight;
                hint.textWrappingMode = TextWrappingModes.NoWrap;
                hint.gameObject.SetActive(false);

                PlayerPrototypeBuilder.SetRef(view, "panel", viewGroup);
                PlayerPrototypeBuilder.SetRef(view, "speakerText", speaker);
                PlayerPrototypeBuilder.SetRef(view, "speakerRoot", speaker.gameObject);
                PlayerPrototypeBuilder.SetRef(view, "bodyText", body);
                PlayerPrototypeBuilder.SetRef(view, "advanceMarker", marker.gameObject);
                PlayerPrototypeBuilder.SetRef(view, "advanceHint", hint.gameObject);

                var hud = root.AddComponent<GameHud>();
                PlayerPrototypeBuilder.SetRef(hud, "fontSet", fontSet);
                PlayerPrototypeBuilder.SetRef(hud, "dialogueView", view);
                PlayerPrototypeBuilder.SetRef(hud, "screenFader", fader);
                PlayerPrototypeBuilder.SetRef(hud, "objectiveView", objectiveView);
                PlayerPrototypeBuilder.SetRef(hud, "tutorialView", tutorialView);
                PlayerPrototypeBuilder.SetRef(hud, "interactPromptView", interactPromptView);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath, out bool ok);
                if (!ok || prefab == null) throw new IOException("Failed to save " + HudPrefabPath);
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return go;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static TextMeshProUGUI CreateText(string name, Transform parent, UiFontSet fontSet, UiTextRole.Role role, float size, Color color)
        {
            var go = CreateUiObject(name, parent);
            var text = go.AddComponent<TextMeshProUGUI>();
            go.AddComponent<UiTextRole>().role = role;
            if (fontSet != null) text.font = fontSet.Get(role);
            text.fontSize = size;
            text.color = color;
            text.richText = false;
            text.raycastTarget = false;
            text.text = string.Empty;
            return text;
        }

        /// <summary>
        /// 개발 검수용 샘플. 원문(originalText)은 Docs/Story/Chapter0_Spec.md 3.1 표의 원문 칸을 그대로 옮겼다(EditMode 테스트가 대조).
        /// 표시 문장은 임시 분리 규칙(화자 접두·지문 괄호·(SPACE)/(자동) 표기 제거, 오타·???·문장부호 유지, Q-063)으로 만들었다.
        /// </summary>
        public static void BuildDevSamples()
        {
            PlayerPrototypeBuilder.EnsureFolder(DevSampleFolder);
            var cutscene = LoadOrCreate<DialogueSequence>(CutsceneSamplePath);
            cutscene.sequenceId = "DEV-C0-OP-SAMPLE";
            cutscene.defaultMode = DialoguePlayMode.Cutscene;
            cutscene.developmentOnly = true;
            cutscene.lines = new System.Collections.Generic.List<DialogueLine>
            {
                Line("C0-OP-01", "???", "(메아리 효과 넣은 목소리) ???:: “ㄴ..ㅜ…ㄴ…., 눈ㅇ…ㅡ…ㄹ……, 눈을 떠” (SPACE)",
                    "“ㄴ..ㅜ…ㄴ…., 눈ㅇ…ㅡ…ㄹ……, 눈을 떠”", DialogueAdvanceMode.Manual, true, "메아리 효과 넣은 목소리"),
                Line("C0-OP-02", "앨리스", "앨리스: (눈을 비비며) 으음 뭐지? 무슨 소리를 들은 것 같은데.. (SPACE)",
                    "으음 뭐지? 무슨 소리를 들은 것 같은데..", DialogueAdvanceMode.Manual, true, "눈을 비비며"),
                Line("C0-OP-03", "앨리스", "앨리스: 하아아암. 세상은 참 지루한 곳이야…. (자동)",
                    "하아아암. 세상은 참 지루한 곳이야….", DialogueAdvanceMode.Auto, true, null),
                Line("C0-OP-04", "앨리스", "앨리스: 말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니~ (SPACE)",
                    "말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니~", DialogueAdvanceMode.Manual, true, null),
            };
            EditorUtility.SetDirty(cutscene);

            var gameplay = LoadOrCreate<DialogueSequence>(GameplaySamplePath);
            gameplay.sequenceId = "DEV-C0-FR-SAMPLE";
            gameplay.defaultMode = DialoguePlayMode.Gameplay;
            gameplay.developmentOnly = true;
            gameplay.lines = new System.Collections.Generic.List<DialogueLine>
            {
                Line("C0-FR-01", "앨리스", "앨리스: 어디로 도망간거야…(자동)", "어디로 도망간거야…", DialogueAdvanceMode.Auto, false, null),
            };
            EditorUtility.SetDirty(gameplay);
        }

        static DialogueLine Line(string id, string speaker, string original, string display, DialogueAdvanceMode mode, bool hint, string direction) => new()
        {
            id = id,
            speakerDisplayName = speaker,
            originalText = original,
            displayText = display,
            mode = mode,
            showAdvanceHint = hint,
            directionNote = direction,
        };

        internal static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
