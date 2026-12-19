using System.IO;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 4단계 목표 안내·이동 튜토리얼 HUD를 만든다. <see cref="DialogueUiBuilder.BuildHudPrefab"/>가 ScreenFader 앞 형제로 호출한다.
    /// 배치는 UI 디자이너의 1920×1080 적용 가이드·레이아웃 시안 좌표(왼쪽 위 기준)를 캔버스 기준 해상도에 그대로 옮겼다.
    /// 이미지는 원본 PNG를 그대로 쓰고(픽셀 수정 없음) 가져오기 설정만 맞춘다. 글꼴은 기존 UiFontSet(Noto Sans KR)이며 새 글꼴을 만들지 않는다.
    /// 최종 글꼴(Maru Buri·Cinzel)과 최종 크기 조정은 후속 작업이다(Docs/OPEN_QUESTIONS.md).
    /// </summary>
    public static class HudObjectiveUiBuilder
    {
        public const string SpriteRoot = "Assets/_Game/UI/Sprites";
        public const string ParchmentPath = SpriteRoot + "/Objective/UI_QuestParchment_01.png";
        public const string KeyWPath = SpriteRoot + "/Controls/UI_MoveKey_01.png";
        public const string KeyAPath = SpriteRoot + "/Controls/UI_MoveKey_02.png";
        public const string KeySPath = SpriteRoot + "/Controls/UI_MoveKey_03.png";
        public const string KeyDPath = SpriteRoot + "/Controls/UI_MoveKey_04.png";
        public const string KeyShiftPath = SpriteRoot + "/Controls/UI_ActionKey_01.png";
        public const string KeySpacePath = SpriteRoot + "/Controls/UI_ActionKey_02.png";
        public const string MouseLookPath = SpriteRoot + "/Controls/UI_Mouse_02.png";
        public const string MouseWheelClickPath = SpriteRoot + "/Controls/UI_Mouse_04.png";
        /// <summary>F 상호작용 키캡(5단계, 64×64).</summary>
        public const string InteractKeyPath = SpriteRoot + "/Controls/UI_ActionKey_03.png";
        public static readonly string[] SpritePaths =
        {
            ParchmentPath, KeyWPath, KeyAPath, KeySPath, KeyDPath, KeyShiftPath, KeySpacePath, MouseLookPath, MouseWheelClickPath, InteractKeyPath,
        };
        public const string TuningPath = "Assets/_Game/Data/UI/ObjectiveHudTuning.asset";

        /// <summary>튜토리얼 문구(기획 확정 항목, 문구는 UI 시안 기준). 달리기는 이동 중에만 동작함을 문구로 밝힌다.</summary>
        public const string LabelRecenter = "카메라 정면 복귀";
        public const string LabelLook = "카메라 회전";
        public const string LabelMove = "이동";
        public const string LabelRun = "이동 중 달리기";
        public const string LabelJump = "점프";

        /// <summary>양피지 위 글자색(가이드: 진갈색, 정확한 값은 임시).</summary>
        public static readonly Color ParchmentTitleColor = new(0.23f, 0.14f, 0.08f, 1f);
        public static readonly Color ParchmentHintColor = new(0.33f, 0.22f, 0.13f, 1f);
        /// <summary>튜토리얼 글자색(가이드의 본문색 #FFF4D9).</summary>
        public static readonly Color TutorialTextColor = new(1f, 0.957f, 0.851f, 1f);

        const float RefHeight = 1080f;

        /// <summary>
        /// 양피지 글자 세로 중심(1920×1080 화면 위쪽 기준 y). 제목과 다시 확인 안내를 한 묶음으로 보고, 묶음의 실제 글자 영역이
        /// 양피지 안쪽 테두리선(화면 y ≈ 57, 180) 사이 가운데(≈ 118.5)에 오도록 정했다. 렌더링 실측: 제목 글자 86~117, 안내 130~150,
        /// 위·아래 여백 약 29/30px. 이전 값(120, 159)은 제목만 가운데라 묶음이 약 20px 아래로 치우쳤다(사용자 직접 플레이 피드백).
        /// </summary>
        public const float ObjectiveTitleCenterY = 100f;
        public const float ObjectiveHintCenterY = 139f;

        /// <summary>
        /// 4단계 HUD만 다시 만든다: 스프라이트 설정 → 튜닝 에셋 → GameHud 프리팹(기존 UiFontSet 사용, 폰트 에셋은 다시 만들지 않음).
        /// 프리팹을 다시 만들면 씬의 프리팹 인스턴스 참조가 바뀔 수 있으므로 이어서 초원 게임 씬도 다시 만든다.
        /// </summary>
        [MenuItem("Tools/AlicesLastHope/Build Objective HUD + Chapter 0-1 Scene")]
        public static void BuildHudAndScene()
        {
            var fontSet = AssetDatabase.LoadAssetAtPath<UiFontSet>(DialogueUiBuilder.FontSetPath);
            if (fontSet == null || !fontSet.IsValid) throw new FileNotFoundException("UiFontSet missing; run Build Dialogue UI Assets first", DialogueUiBuilder.FontSetPath);
            ConfigureSprites();
            EnsureTuning();
            DialogueUiBuilder.BuildHudPrefab(fontSet);
            AssetDatabase.SaveAssets();
            var log = new System.Text.StringBuilder();
            Chapter01SceneBuilder.Build(true, log);
            AssetDatabase.SaveAssets();
            Debug.Log("[HudObjectiveUiBuilder]\n" + log);
        }

        public static void BuildHudAndSceneFromCommandLine()
        {
            try
            {
                BuildHudAndScene();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>스프라이트 가져오기 설정: Sprite(2D and UI)·Single·알파 투명·NPOT 없음·밉맵 없음·축소 없음·고품질 압축. 이미 같으면 다시 가져오지 않는다.</summary>
        public static void ConfigureSprites()
        {
            foreach (var path in SpritePaths)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("HUD sprite missing", path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) throw new IOException("Not a texture: " + path);
                bool changed = false;
                void Set<T>(T current, T wanted, System.Action<T> apply)
                {
                    if (Equals(current, wanted)) return;
                    apply(wanted);
                    changed = true;
                }
                Set(importer.textureType, TextureImporterType.Sprite, v => importer.textureType = v);
                Set(importer.spriteImportMode, SpriteImportMode.Single, v => importer.spriteImportMode = v);
                Set(importer.alphaIsTransparency, true, v => importer.alphaIsTransparency = v);
                Set(importer.alphaSource, TextureImporterAlphaSource.FromInput, v => importer.alphaSource = v);
                Set(importer.npotScale, TextureImporterNPOTScale.None, v => importer.npotScale = v);
                Set(importer.mipmapEnabled, false, v => importer.mipmapEnabled = v);
                Set(importer.sRGBTexture, true, v => importer.sRGBTexture = v);
                Set(importer.wrapMode, TextureWrapMode.Clamp, v => importer.wrapMode = v);
                Set(importer.filterMode, FilterMode.Bilinear, v => importer.filterMode = v);
                Set(importer.maxTextureSize, 2048, v => importer.maxTextureSize = v); // 가장 큰 원본 1280 px: 축소 없음
                Set(importer.textureCompression, TextureImporterCompression.CompressedHQ, v => importer.textureCompression = v);
                Set(importer.spritePixelsPerUnit, 100f, v => importer.spritePixelsPerUnit = v);
                // 양피지 9-slice 경계(가이드: 원본 기준 좌우 216, 위아래 122). 현재는 원본 비율 그대로 반 크기로 그려 경계는 쓰지 않지만 폭 조정에 대비해 둔다.
                var border = path == ParchmentPath ? new Vector4(216f, 122f, 216f, 122f) : Vector4.zero;
                Set(importer.spriteBorder, border, v => importer.spriteBorder = v);
                if (changed) importer.SaveAndReimport();
            }
        }

        public static ObjectiveHudTuning EnsureTuning()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ObjectiveHudTuning>(TuningPath);
            if (existing != null) return existing;
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(TuningPath).Replace('\\', '/'));
            var created = ScriptableObject.CreateInstance<ObjectiveHudTuning>();
            AssetDatabase.CreateAsset(created, TuningPath);
            return created;
        }

        internal static Sprite LoadSprite(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new FileNotFoundException("Sprite not imported", path);
            return sprite;
        }

        /// <summary>목표 안내: 상단 중앙 양피지(가이드 (640, 36) 640×168), 제목 중심 (976, 120), 안내 중심 (976, 159).</summary>
        public static ObjectiveView BuildObjectiveView(Transform hudRoot, UiFontSet fontSet)
        {
            var root = CreateUi("ObjectiveView", hudRoot);
            Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var parchment = CreateUi("Parchment", root);
            parchment.anchorMin = parchment.anchorMax = new Vector2(0.5f, 1f);
            parchment.pivot = new Vector2(0.5f, 1f);
            parchment.sizeDelta = new Vector2(640f, 168f);
            parchment.anchoredPosition = new Vector2(640f + 320f - 960f, -36f);
            var image = parchment.gameObject.AddComponent<Image>();
            image.sprite = LoadSprite(ParchmentPath);
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.raycastTarget = false;

            var title = CreateText("Title", parchment, fontSet, UiTextRole.Role.Title, 36f, ParchmentTitleColor);
            PlaceCentered(title.rectTransform, new Vector2(976f - 960f, -(ObjectiveTitleCenterY - 36f)), new Vector2(520f, 48f));
            title.alignment = TextAlignmentOptions.Center;

            var hint = CreateText("RecallHint", parchment, fontSet, UiTextRole.Role.Body, 24f, ParchmentHintColor);
            PlaceCentered(hint.rectTransform, new Vector2(976f - 960f, -(ObjectiveHintCenterY - 36f)), new Vector2(520f, 34f));
            hint.alignment = TextAlignmentOptions.Center;
            // 문구(Chapter0ObjectiveTexts.RecallHint)는 실행 중 Chapter0HudPresenter가 넣는다. 에셋에는 비워 둔다(Editor 글리프 생성 방지).

            var view = root.gameObject.AddComponent<ObjectiveView>();
            PlayerPrototypeBuilder.SetRef(view, "group", group);
            PlayerPrototypeBuilder.SetRef(view, "titleText", title);
            PlayerPrototypeBuilder.SetRef(view, "hintText", hint);
            return view;
        }

        /// <summary>
        /// F키 상호작용 안내(5단계, UI 가이드 1920×1080): 키캡 왼쪽 위 (1020, 582) 54×54, 문구 23px Bold #FFF4D9 왼쪽 정렬(키캡 오른쪽, 중심 y 607, 가이드의 문구 중심 x 1174 부근),
        /// 최초 상호작용 튜토리얼 18px(바로 아래, 키캡 왼쪽 끝에 맞춤), 반투명 검정 받침(임시 0.55, Q-075, 폭은 실행 중 문구 길이에 맞춤).
        /// 화면 중앙 기준으로 배치해 화면 비율이 바뀌어도 중앙 약간 오른쪽·아래에 남는다. 문구는 실행 중에 채운다.
        /// </summary>
        public static InteractPromptView BuildInteractPromptView(Transform hudRoot, UiFontSet fontSet)
        {
            var root = CreateUi("InteractPromptView", hudRoot);
            Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var backing = CreateUi("PromptBacking", root); // 이동 튜토리얼의 "Backing"과 이름이 겹치면 프리팹 재생성 때 fileID가 바뀐다
            backing.anchorMin = backing.anchorMax = new Vector2(0.5f, 0.5f);
            backing.pivot = new Vector2(0f, 1f);
            backing.anchoredPosition = FromCenter(new Vector2(InteractBackingLeft, InteractBackingTop));
            backing.sizeDelta = new Vector2(360f, 70f);
            var backingImage = backing.gameObject.AddComponent<Image>();
            backingImage.color = new Color(0f, 0f, 0f, InteractBackingAlpha);
            backingImage.raycastTarget = false;

            var key = CreateUi("Key_F", root);
            key.anchorMin = key.anchorMax = new Vector2(0.5f, 0.5f);
            key.pivot = new Vector2(0.5f, 0.5f);
            key.sizeDelta = new Vector2(54f, 54f);
            key.anchoredPosition = FromCenter(new Vector2(InteractKeyLeft + 27f, InteractKeyTop + 27f));
            var keyImage = key.gameObject.AddComponent<Image>();
            keyImage.sprite = LoadSprite(InteractKeyPath);
            keyImage.preserveAspect = true;
            keyImage.raycastTarget = false;

            var prompt = CreateText("Prompt", root, fontSet, UiTextRole.Role.Title, 23f, TutorialTextColor);
            var promptRect = prompt.rectTransform;
            promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0.5f);
            promptRect.pivot = new Vector2(0f, 0.5f);
            promptRect.sizeDelta = new Vector2(600f, 34f);
            promptRect.anchoredPosition = FromCenter(new Vector2(InteractPromptLeft, 607f));
            prompt.alignment = TextAlignmentOptions.MidlineLeft;

            var tutorial = CreateText("Tutorial", root, fontSet, UiTextRole.Role.Body, 18f, TutorialTextColor);
            var tutorialRect = tutorial.rectTransform;
            tutorialRect.anchorMin = tutorialRect.anchorMax = new Vector2(0.5f, 0.5f);
            tutorialRect.pivot = new Vector2(0f, 0.5f);
            tutorialRect.sizeDelta = new Vector2(600f, 26f);
            tutorialRect.anchoredPosition = FromCenter(new Vector2(InteractKeyLeft, 655f));
            tutorial.alignment = TextAlignmentOptions.MidlineLeft;
            tutorial.gameObject.SetActive(false);

            var view = root.gameObject.AddComponent<InteractPromptView>();
            PlayerPrototypeBuilder.SetRef(view, "group", group);
            PlayerPrototypeBuilder.SetRef(view, "keyIcon", keyImage);
            PlayerPrototypeBuilder.SetRef(view, "promptText", prompt);
            PlayerPrototypeBuilder.SetRef(view, "tutorialText", tutorial);
            PlayerPrototypeBuilder.SetRef(view, "backing", backing);
            return view;
        }

        /// <summary>
        /// 안내 그룹(받침·키캡·문구·튜토리얼) 전체의 가로 이동 px. 처음 가이드 위치(키캡 왼쪽 위 1020, 582)는 캐릭터 오른쪽과 자주 겹쳐
        /// 사용자 검수(2026-12-19) 승인으로 초기 후보 160px 오른쪽으로 옮겼다가, 실제 플레이에서 캐릭터와 너무 떨어져 보여 사용자 지시로 90px로 줄였다
        /// (키캡 왼쪽 위 x 1110, 임시, 최종 좌표는 UI 최종 검수로 확정, Q-081).
        /// 상대 간격·크기·색은 그대로다.
        /// </summary>
        public const float InteractGroupOffsetX = 90f;
        /// <summary>키캡 왼쪽 위 x, y(1920×1080 왼쪽 위 기준). 튜토리얼 줄도 같은 x에서 시작한다.</summary>
        public const float InteractKeyLeft = 1020f + InteractGroupOffsetX;
        public const float InteractKeyTop = 582f;
        /// <summary>상호작용 문구 왼쪽 끝 x(키캡 오른쪽 끝 + 26px 간격).</summary>
        public const float InteractPromptLeft = 1100f + InteractGroupOffsetX;
        public const float InteractBackingLeft = 1008f + InteractGroupOffsetX;
        public const float InteractBackingTop = 574f;
        /// <summary>받침 불투명도. 0.55는 밝은 배경에서 글자가 잘 안 읽혀 사용자 승인(2026-12-19)으로 0.80(임시 디자인 Q-075).</summary>
        public const float InteractBackingAlpha = 0.80f;

        /// <summary>1920×1080 왼쪽 위 기준 좌표를 화면 중앙 앵커 기준 anchoredPosition으로.</summary>
        static Vector2 FromCenter(Vector2 topLeft) => new(topLeft.x - 960f, 540f - topLeft.y);

        /// <summary>
        /// 이동 튜토리얼: 왼쪽 아래 480×440 영역(시안 TutorialRoot). 위에서부터 휠 클릭(카메라 정면 복귀) · 마우스 이동(카메라 회전) · WASD(이동) · Shift(이동 중 달리기) · Space(점프).
        /// 좌표는 가이드(키캡·글자 중심)와 시안(마우스 아이콘·글자 왼쪽 정렬 x 245)을 따른다.
        /// </summary>
        public static MovementTutorialView BuildTutorialView(Transform hudRoot, UiFontSet fontSet)
        {
            var root = CreateUi("MovementTutorialView", hudRoot);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = Vector2.zero;
            root.sizeDelta = new Vector2(480f, 440f);
            root.anchoredPosition = Vector2.zero;
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            // 밝은 초원에서도 글자가 읽히도록 옅은 어두운 받침(임시, 최종 디자인 검토 대상).
            var backing = CreateUi("Backing", root);
            backing.anchorMin = backing.anchorMax = Vector2.zero;
            backing.pivot = Vector2.zero;
            backing.anchoredPosition = new Vector2(40f, 56f);
            backing.sizeDelta = new Vector2(420f, 392f);
            var backingImage = backing.gameObject.AddComponent<Image>();
            backingImage.color = new Color(0f, 0f, 0f, 0.55f);
            backingImage.raycastTarget = false;

            Icon(root, "Key_Recenter_MouseWheelClick", MouseWheelClickPath, new Vector2(141f, 672f), new Vector2(64f, 64f));
            var labels = new System.Collections.Generic.List<TMP_Text>();
            var texts = new System.Collections.Generic.List<string>();
            void AddLabel(string name, string text, float centerY)
            {
                labels.Add(Label(root, fontSet, name, centerY));
                texts.Add(text);
            }
            AddLabel("Label_Recenter", LabelRecenter, 672f);
            Icon(root, "Key_Look_Mouse", MouseLookPath, new Vector2(141f, 745f), new Vector2(64f, 64f));
            AddLabel("Label_Look", LabelLook, 745f);
            Icon(root, "Key_W", KeyWPath, new Vector2(116f + 25f, 790f + 25f), new Vector2(50f, 50f));
            Icon(root, "Key_A", KeyAPath, new Vector2(61f + 25f, 845f + 25f), new Vector2(50f, 50f));
            Icon(root, "Key_S", KeySPath, new Vector2(116f + 25f, 845f + 25f), new Vector2(50f, 50f));
            Icon(root, "Key_D", KeyDPath, new Vector2(171f + 25f, 845f + 25f), new Vector2(50f, 50f));
            AddLabel("Label_Move", LabelMove, 868f);
            Icon(root, "Key_Shift", KeyShiftPath, new Vector2(124f + 48.5f, 909f + 21.5f), new Vector2(97f, 43f));
            AddLabel("Label_Run", LabelRun, 929f);
            Icon(root, "Key_Space", KeySpacePath, new Vector2(89f + 66f, 965f + 21.5f), new Vector2(132f, 43f));
            AddLabel("Label_Jump", LabelJump, 985f);

            var view = root.gameObject.AddComponent<MovementTutorialView>();
            PlayerPrototypeBuilder.SetRef(view, "group", group);
            // 문구는 데이터로 두고 TMP 글자는 비워 둔다. 실행 중 Awake에서 채운다(Editor에서 씬을 열 때 글리프 생성 방지).
            var so = new SerializedObject(view);
            var labelsProp = so.FindProperty("labels");
            var textsProp = so.FindProperty("labelTexts");
            labelsProp.arraySize = labels.Count;
            textsProp.arraySize = texts.Count;
            for (int i = 0; i < labels.Count; i++)
            {
                labelsProp.GetArrayElementAtIndex(i).objectReferenceValue = labels[i];
                textsProp.GetArrayElementAtIndex(i).stringValue = texts[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        /// <summary>왼쪽 위 기준 1920×1080 화면 좌표(중심)를 왼쪽 아래 기준 튜토리얼 영역 좌표로.</summary>
        static Vector2 ToTutorialLocal(Vector2 screenTopLeft) => new(screenTopLeft.x, RefHeight - screenTopLeft.y);

        static void Icon(RectTransform parent, string name, string spritePath, Vector2 centerTopLeft, Vector2 size)
        {
            var rect = CreateUi(name, parent);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = ToTutorialLocal(centerTopLeft);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = LoadSprite(spritePath);
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        static TMP_Text Label(RectTransform parent, UiFontSet fontSet, string name, float centerY)
        {
            var label = CreateText(name, parent, fontSet, UiTextRole.Role.Body, 28f, TutorialTextColor);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(215f, 40f);
            rect.anchoredPosition = ToTutorialLocal(new Vector2(245f, centerY));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.text = string.Empty;
            return label;
        }

        internal static void PlaceCentered(RectTransform rect, Vector2 offsetFromTopCenter, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = offsetFromTopCenter;
        }

        internal static RectTransform CreateUi(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        internal static TextMeshProUGUI CreateText(string name, Transform parent, UiFontSet fontSet, UiTextRole.Role role, float size, Color color)
        {
            var go = CreateUi(name, parent).gameObject;
            var text = go.AddComponent<TextMeshProUGUI>();
            go.AddComponent<UiTextRole>().role = role;
            if (fontSet != null) text.font = fontSet.Get(role);
            text.fontSize = size;
            text.color = color;
            text.richText = false;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.text = string.Empty;
            return text;
        }
    }
}
