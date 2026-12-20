using System.IO;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 12 전투 HUD 공용 생성 코드(DD-119~DD-122). 마력숲(<see cref="MagicForestSceneBuilder"/>)과 CombatTest(<see cref="CombatTestBuilder"/>)가 같은 체력바를 만든다.
    /// 좌표는 기본 UI 적용가이드의 1920×1080 화면 왼쪽 위 기준 픽셀이며, 캔버스(1920×1080 기준, match 0.5)의 왼쪽 위 앵커로 그대로 옮긴다.
    /// </summary>
    public static class CombatHudBuilder
    {
        public const string HpSpriteFolder = "Assets/_Game/UI/Sprites/Hp";
        public const string ControlsSpriteFolder = "Assets/_Game/UI/Sprites/Controls";
        public const string RoseNormalPath = HpSpriteFolder + "/UI_HPRose_01.png";
        public const string RoseDangerPath = HpSpriteFolder + "/UI_HPRose_02.png";
        public const string BarNormalPath = HpSpriteFolder + "/UI_HPBar_01.png";
        public const string BarDangerPath = HpSpriteFolder + "/UI_HPBar_02.png";
        public const string MouseAttackPath = ControlsSpriteFolder + "/UI_Mouse_03.png";
        public const string DodgeKeyPath = ControlsSpriteFolder + "/UI_ActionKey_04.png";
        public static readonly string[] Sprites = { RoseNormalPath, RoseDangerPath, BarNormalPath, BarDangerPath, MouseAttackPath, DodgeKeyPath };

        // 적용가이드 좌표(화면 왼쪽 위 기준 px)
        public static readonly Rect RoseRect = new(36f, 31f, 100f, 100f);
        public static readonly Rect BarRect = new(120f, 69f, 468f, 36f);
        public static readonly Rect FillRect = new(128f, 80f, 420f, 14f);
        public static readonly Vector2 OctagonCenter = new(89f, 87f);
        /// <summary>시계 능력 아이콘 자리의 빈 어두운 원(미리보기와 같은 반지름 34). 아이콘은 넣지 않는다.</summary>
        public const float CenterDiscSize = 68f;
        /// <summary>HP 숫자: 가로 바 아래, 장미 프레임 오른쪽(아트와 겹치지 않음).</summary>
        public static readonly Rect LabelRect = new(144f, 106f, 260f, 30f);
        public const float LabelSize = 22f;

        public static readonly Color BackgroundColor = Hex(0x1A1212);
        public static readonly Color TrailColor = Hex(0xD8B76A);
        public static readonly Color HealthColor = Hex(0xA32020);
        public static readonly Color DiscColor = Hex(0x15130F);

        public const string AttackHintLabel = "공격 (최대 3연속)";
        public const string DodgeHintLabel = "회피";

        static Color Hex(int rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        /// <summary>적용가이드 설정: Sprite(2D and UI)·Single·Alpha Is Transparency·NPOT None·Mip Maps Off(기존 HUD 스프라이트와 같은 압축·필터).</summary>
        public static void ConfigureSprites()
        {
            foreach (var path in Sprites)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Combat HUD sprite missing", path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) throw new IOException("Not a texture: " + path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.spritePixelsPerUnit = 100f;
                importer.SaveAndReimport();
            }
        }

        static Sprite Load(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) throw new FileNotFoundException("Sprite not imported (run ConfigureSprites)", path);
            return s;
        }

        /// <summary>화면 왼쪽 위 기준 px 사각형을 왼쪽 위 앵커 RectTransform으로 둔다.</summary>
        internal static void Place(RectTransform rect, Rect screen)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(screen.x, -screen.y);
            rect.sizeDelta = screen.size;
        }

        static Image AddImage(RectTransform rect, Sprite sprite, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static RectTransform FillLayer(string name, RectTransform area, Color color)
        {
            var r = HudObjectiveUiBuilder.CreateUi(name, area);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            AddImage(r, null, color);
            return r;
        }

        /// <summary>
        /// 체력 HUD(장미 팔각 프레임 + 가로 바 + HP 숫자)를 canvas 아래에 만든다. 그리는 순서: 배경 → 피해 잔상 → 체력 → 중앙 원 → 가로 바 테두리 → 장미 프레임 → 숫자.
        /// runner·fader가 null이면 컷씬·암전 숨김 검사를 하지 않는다(CombatTest).
        /// </summary>
        public static ForestHpHud BuildHpHud(Transform canvas, UiFontSet fontSet, PlayerHealth health, DialogueRunner runner, ScreenFader fader)
        {
            var root = HudObjectiveUiBuilder.CreateUi("HpHud", canvas);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(BarRect.xMax, Mathf.Max(RoseRect.yMax, LabelRect.yMax));
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var area = HudObjectiveUiBuilder.CreateUi("FillArea", root);
            Place(area, FillRect);
            FillLayer("Background", area, BackgroundColor);
            var trail = FillLayer("Trail", area, TrailColor);
            var fill = FillLayer("Fill", area, HealthColor);

            var disc = HudObjectiveUiBuilder.CreateUi("CenterDisc", root);
            Place(disc, new Rect(OctagonCenter.x - CenterDiscSize * 0.5f, OctagonCenter.y - CenterDiscSize * 0.5f, CenterDiscSize, CenterDiscSize));
            AddImage(disc, AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"), DiscColor);

            var barRect = HudObjectiveUiBuilder.CreateUi("BarFrame", root);
            Place(barRect, BarRect);
            var bar = AddImage(barRect, Load(BarNormalPath), Color.white);

            var frameRect = HudObjectiveUiBuilder.CreateUi("RoseFrame", root);
            Place(frameRect, RoseRect);
            var frame = AddImage(frameRect, Load(RoseNormalPath), Color.white);

            var text = HudObjectiveUiBuilder.CreateText("Text", root, fontSet, UiTextRole.Role.Body, LabelSize, GiantRoomInteractionBuilder.Cream);
            Place(text.rectTransform, LabelRect);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.text = "HP 100/100";
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            var view = root.gameObject.AddComponent<ForestHpHud>();
            GiantRoomInteractionBuilder.Set(view, ("group", group), ("fill", fill), ("trail", trail), ("label", text), ("health", health),
                ("frame", frame), ("bar", bar),
                ("frameNormal", Load(RoseNormalPath)), ("frameDanger", Load(RoseDangerPath)),
                ("barNormal", Load(BarNormalPath)), ("barDanger", Load(BarDangerPath)),
                ("dialogueRunner", runner), ("fader", fader));
            return view;
        }

        /// <summary>
        /// 튜토리얼 안내 상자 안에 좌클릭 공격·R 회피 키캡 두 줄을 만든다(안내 문구가 matchText일 때만 보임, DD-122).
        /// 안내 상자 크기(440×120)·위치·표시 시간은 그대로다.
        /// </summary>
        public static HintKeycaps BuildCombatHintKeycaps(StageNoticeView notices, UiFontSet fontSet, string matchText)
        {
            var hintText = notices.HintLabel;
            var hint = (RectTransform)hintText.transform.parent;
            var holder = HudObjectiveUiBuilder.CreateUi("CombatKeycaps", hint);
            HudObjectiveUiBuilder.Stretch(holder);
            var rows = HudObjectiveUiBuilder.CreateUi("Rows", holder);
            HudObjectiveUiBuilder.Stretch(rows);
            Row(rows, fontSet, "Attack", Load(MouseAttackPath), AttackHintLabel, 27f);
            Row(rows, fontSet, "Dodge", Load(DodgeKeyPath), DodgeHintLabel, -27f);
            rows.gameObject.SetActive(false);
            var keys = holder.gameObject.AddComponent<HintKeycaps>();
            GiantRoomInteractionBuilder.Set(keys, ("notices", notices), ("rows", rows.gameObject), ("defaultText", hintText));
            var so = new SerializedObject(keys);
            so.FindProperty("matchText").stringValue = matchText;
            so.ApplyModifiedPropertiesWithoutUndo();
            return keys;
        }

        const float KeySize = 52f;

        static void Row(RectTransform parent, UiFontSet fontSet, string name, Sprite key, string label, float y)
        {
            var icon = HudObjectiveUiBuilder.CreateUi(name + "Key", parent);
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(24f, y);
            icon.sizeDelta = new Vector2(KeySize, KeySize);
            var image = AddImage(icon, key, Color.white);
            image.preserveAspect = true;
            var text = HudObjectiveUiBuilder.CreateText(name + "Text", parent, fontSet, UiTextRole.Role.Body, 26f, GiantRoomInteractionBuilder.Cream);
            var r = text.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f);
            r.pivot = new Vector2(0f, 0.5f);
            r.anchoredPosition = new Vector2(24f + KeySize + 16f, y);
            r.sizeDelta = new Vector2(440f - (24f + KeySize + 16f) - 20f, KeySize);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.text = label;
        }
    }
}
