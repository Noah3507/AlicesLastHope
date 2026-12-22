using System.IO;
using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 15 정식 인벤토리(B안)와 퀵슬롯·재화 HUD 생성 코드(DD-140·DD-142·DD-143). 거인의 방과 마력숲 빌더가 함께 쓴다.
    /// 좌표는 명세서·적용가이드의 1920×1080 화면 왼쪽 위 기준 px 그대로다. 스프라이트 가져오기 설정, 전용 글꼴, 크로노 드롭 프리팹도 여기서 만든다.
    /// </summary>
    public static class InventoryUiBuilder
    {
        public const string ItemSpriteFolder = HudObjectiveUiBuilder.SpriteRoot + "/Items";
        public const string CurrencySpriteFolder = HudObjectiveUiBuilder.SpriteRoot + "/Currency";
        public const string PotionIconPath = ItemSpriteFolder + "/UI_Potion_01.png";
        public const string RulerIconPath = ItemSpriteFolder + "/UI_Item_Ruler_01.png";
        public const string TeaspoonIconPath = ItemSpriteFolder + "/UI_Item_Teaspoon_01.png";
        public const string MushroomIconPath = ItemSpriteFolder + "/UI_Item_Mushroom_01.png";
        public const string SlotNormalPath = ItemSpriteFolder + "/UI_ItemSlot_01.png";
        public const string SlotLargePath = ItemSpriteFolder + "/UI_ItemSlot_02.png";
        public const string SlotPressedPath = ItemSpriteFolder + "/UI_ItemSlot_03.png";
        public const string CurrencyBandPath = CurrencySpriteFolder + "/UI_Currency_01.png";
        public const string CoinPath = CurrencySpriteFolder + "/UI_Currency_02.png";
        public const string KeyCapPath = CombatHudBuilder.ControlsSpriteFolder + "/UI_BlankKey_01.png";
        public const string WideKeyCapPath = CombatHudBuilder.ControlsSpriteFolder + "/UI_BlankKey_02.png";
        public static string SlotKeyPath(int slot) => CombatHudBuilder.ControlsSpriteFolder + "/UI_QuickSlotKey_0" + (slot + 1) + ".png";

        /// <summary>경로와 9-slice 여백(왼쪽, 아래, 오른쪽, 위).</summary>
        static readonly (string path, Vector4 border)[] Sprites =
        {
            (GiantRoomDataBuilder.PanelSpritePath, new Vector4(144f, 144f, 144f, 144f)),
            (GiantRoomDataBuilder.DividerSpritePath, Vector4.zero), (GiantRoomDataBuilder.NewSpritePath, Vector4.zero),
            (GiantRoomDataBuilder.SelectedRowSpritePath, Vector4.zero),
            (PotionIconPath, Vector4.zero), (RulerIconPath, Vector4.zero), (TeaspoonIconPath, Vector4.zero), (MushroomIconPath, Vector4.zero),
            (SlotNormalPath, Vector4.zero), (SlotLargePath, Vector4.zero), (SlotPressedPath, Vector4.zero),
            (CurrencyBandPath, new Vector4(48f, 0f, 32f, 0f)), (CoinPath, Vector4.zero),
            (KeyCapPath, Vector4.zero), (WideKeyCapPath, new Vector4(24f, 0f, 24f, 0f)),
            (SlotKeyPath(0), Vector4.zero), (SlotKeyPath(1), Vector4.zero), (SlotKeyPath(2), Vector4.zero), (SlotKeyPath(3), Vector4.zero),
        };
        public static string[] SpritePaths => Sprites.Select(s => s.path).ToArray();
        const float PanelBorderScale = 3.2f;

        public const string FontFolder = "Assets/_Game/UI/Fonts/Inventory";
        public const string MaruRegularPath = FontFolder + "/MaruBuri-Regular.ttf";
        public const string MaruBoldPath = FontFolder + "/MaruBuri-Bold.ttf";
        public const string CinzelPath = FontFolder + "/Cinzel-SemiBold.ttf";
        public const string FontSetPath = "Assets/_Game/Data/UI/InventoryFontSet.asset";

        public const string ChronoTuningPath = "Assets/_Game/Data/Items/ChronoDropTuning.asset";
        public const string ChronoPrefabPath = "Assets/_Game/Prefabs/Items/ChronoDrop.prefab";
        public const string ChronoMaterialPath = "Assets/_Game/Art/Forest/M_ForestPlaceholder_Chrono.mat";

        // ------------------------------------------------------------------ 에셋

        /// <summary>적용가이드 설정: Sprite·Single·Alpha Is Transparency·NPOT None·Mip Maps Off.</summary>
        public static void ConfigureSprites()
        {
            foreach (var (path, border) in Sprites)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Inventory UI sprite missing", path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) throw new IOException("Not a texture: " + path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = border;
                importer.alphaIsTransparency = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = path == GiantRoomDataBuilder.DividerSpritePath ? 512 : 2048; // 구분선(522px로 표시)은 미리 줄여야 작은 화면에서 얇은 선이 사라지지 않는다
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.spritePixelsPerUnit = 100f;
                importer.SaveAndReimport();
            }
        }

        /// <summary>전용 글꼴 에셋. 글꼴 파일이 없으면 그 칸을 비워 두고 기존 Noto Sans KR로 보인다. 없는 글자는 Noto Sans KR로 대체한다.</summary>
        public static InventoryFontSet EnsureFonts(UiFontSet fallback)
        {
            var set = DialogueUiBuilder.LoadOrCreate<InventoryFontSet>(FontSetPath);
            set.bodyFont = Font(MaruRegularPath, fallback != null ? fallback.bodyFont : null);
            set.titleFont = Font(MaruBoldPath, fallback != null ? fallback.titleFont : null);
            set.keyFont = Font(CinzelPath, fallback != null ? fallback.titleFont : null);
            EditorUtility.SetDirty(set);
            return set;
        }

        static TMP_FontAsset Font(string source, TMP_FontAsset fallback)
        {
            if (!File.Exists(source)) return null;
            DialogueUiBuilder.ConfigureFontImporter(source);
            var asset = DialogueUiBuilder.BuildFontAsset(source, FontFolder + "/" + Path.GetFileNameWithoutExtension(source) + " SDF.asset");
            asset.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            if (fallback != null) asset.fallbackFontAssetTable.Add(fallback);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        static Sprite Load(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            return s != null ? s : throw new FileNotFoundException("Sprite not imported (run ConfigureSprites)", path);
        }

        // ------------------------------------------------------------------ 인벤토리(B안)

        internal static InventoryView BuildInventoryView(Transform canvas, UiFontSet fontSet)
        {
            ConfigureSprites();
            var fonts = EnsureFonts(fontSet);
            var root = HudObjectiveUiBuilder.CreateUi("InventoryView", canvas);
            HudObjectiveUiBuilder.Stretch(root);
            var group = Group(root, 0f);

            // DIM: 전체 30% + 왼쪽 45%(x 660→1020에서 0%). 패널 묶음이 줄어도 전체 화면을 덮는다.
            var dim = HudObjectiveUiBuilder.CreateUi("Dim", root);
            HudObjectiveUiBuilder.Stretch(dim);
            AddImage(dim, null, new Color(0f, 0f, 0f, 0.3f));
            var left = HudObjectiveUiBuilder.CreateUi("LeftDim", root);
            left.anchorMin = Vector2.zero;
            left.anchorMax = new Vector2(0f, 1f);
            left.pivot = new Vector2(0f, 0.5f);
            left.sizeDelta = new Vector2(1020f, 0f);
            left.anchoredPosition = Vector2.zero;
            var fade = left.gameObject.AddComponent<LeftFadeGraphic>();
            fade.color = new Color(0f, 0f, 0f, 0.45f);
            fade.raycastTarget = false;

            var panel = HudObjectiveUiBuilder.CreateUi("Panel", root);
            CombatHudBuilder.Place(panel, new Rect(InventoryView.PanelPosition, InventoryView.PanelSize));
            var panelImage = AddImage(panel, Load(GiantRoomDataBuilder.PanelSpritePath), Color.white);
            panelImage.type = Image.Type.Sliced;
            panelImage.pixelsPerUnitMultiplier = PanelBorderScale;

            var title = Text("Title", panel, fontSet, InventoryTextRole.Role.Title, 33f, InventoryRowView.SelectedNameColor, 93f, 188f, 400f, 44f, InventoryView.TitleText);
            Text("EquippedHeading", panel, fontSet, InventoryTextRole.Role.Title, 18f, InventoryRowView.GoldColor, 93f, 262f, 300f, 26f, InventoryView.EquippedText);
            var equip = Row("EquipRow", panel, fontSet);
            CombatHudBuilder.Place((RectTransform)equip.transform, Local(75f, 291f, 558f, InventoryRowView.RowHeight));

            var upper = Divider("DividerUpper", panel, InventoryView.UpperDividerTop);
            var held = Text("HeldHeading", panel, fontSet, InventoryTextRole.Role.Title, 18f, InventoryRowView.GoldColor, 93f, InventoryView.HeldHeadingTop, 300f, 26f, InventoryView.HeldText);
            var viewport = HudObjectiveUiBuilder.CreateUi("Rows", panel);
            CombatHudBuilder.Place(viewport, Local(75f, InventoryView.ListTop, 558f, InventoryView.ListHeight));
            viewport.gameObject.AddComponent<RectMask2D>();
            var rowRoot = HudObjectiveUiBuilder.CreateUi("Content", viewport);
            CombatHudBuilder.Place(rowRoot, new Rect(0f, 0f, 558f, InventoryView.ListHeight));
            var row = Row("RowTemplate", rowRoot, fontSet);
            CombatHudBuilder.Place((RectTransform)row.transform, new Rect(0f, 0f, 558f, InventoryRowView.RowHeight));
            row.gameObject.SetActive(false);
            var empty = Text("Empty", viewport, fontSet, InventoryTextRole.Role.Body, 20f, InventoryRowView.StoryColor, 0f, 0f, 500f, 30f, InventoryView.EmptyText);
            CombatHudBuilder.Place(empty.rectTransform, new Rect(18f, 24f, 500f, 30f));
            Divider("DividerLower", panel, 822f);

            // 조작 안내(시안 좌표: F 93, 1~4 212, Esc 444).
            var use = Guide("UseGuide", panel, fontSet, 93f, 40f, "F", KeyCapPath, InventoryView.UseGuideText);
            var slot = Guide("SlotGuide", panel, fontSet, 212f, 64f, "1~4", WideKeyCapPath, InventoryView.SlotGuideText);
            var close = Guide("CloseGuide", panel, fontSet, 444f, 56f, "Esc", WideKeyCapPath, InventoryView.CloseGuideText);

            var view = root.gameObject.AddComponent<InventoryView>();
            GiantRoomInteractionBuilder.Set(view, ("group", group), ("panel", panel), ("titleText", title), ("emptyText", empty), ("equipRow", equip),
                ("upperDivider", upper), ("heldHeading", held.rectTransform), ("viewport", viewport), ("rowRoot", rowRoot), ("rowTemplate", row),
                ("useGuide", use), ("slotGuide", slot), ("closeGuide", close), ("fonts", fonts));
            return view;
        }

        /// <summary>화면 좌표 → 패널 안 좌표.</summary>
        static Rect Local(float x, float y, float w, float h) => new(x - InventoryView.PanelPosition.x, y - InventoryView.PanelPosition.y, w, h);

        static RectTransform Divider(string name, RectTransform panel, float y)
        {
            var holder = HudObjectiveUiBuilder.CreateUi(name, panel);
            CombatHudBuilder.Place(holder, Local(93f, y, 522f, 24f));
            var art = HudObjectiveUiBuilder.CreateUi("Art", holder);
            GiantRoomInteractionBuilder.Center(art, Vector2.zero, new Vector2(522f, 348f)); // 원본 1500×1000(선은 가운데 높이 21px)의 비율 그대로: 마름모가 찌그러지지 않는다
            AddImage(art, Load(GiantRoomDataBuilder.DividerSpritePath), Color.white);
            return holder;
        }

        static InventoryRowView Row(string name, RectTransform parent, UiFontSet fontSet)
        {
            var root = HudObjectiveUiBuilder.CreateUi(name, parent);
            var group = Group(root, 1f);
            var details = HudObjectiveUiBuilder.CreateUi("Details", root);
            CombatHudBuilder.Place(details, new Rect(0f, InventoryRowView.RowHeight, 558f, InventoryRowView.DescriptionHeight));
            var gold = InventoryRowView.GoldColor;
            AddImage(details, null, new Color(gold.r, gold.g, gold.b, 0.06f));
            details.gameObject.AddComponent<RectMask2D>();
            var effect = RowText("Effect", details, fontSet, InventoryTextRole.Role.Body, 20f, InventoryRowView.NameColor, new Rect(95f, 12f, 445f, 28f));
            var story = RowText("Description", details, fontSet, InventoryTextRole.Role.Body, 18f, InventoryRowView.StoryColor, new Rect(95f, 50f, 445f, 56f));
            var info = RowText("Info", details, fontSet, InventoryTextRole.Role.Title, 18f, gold, new Rect(95f, 116f, 445f, 28f));

            var body = HudObjectiveUiBuilder.CreateUi("Body", root);
            CombatHudBuilder.Place(body, new Rect(0f, 0f, 558f, InventoryRowView.RowHeight));
            var background = AddImage(body, null, new Color(gold.r, gold.g, gold.b, 0f));
            var bar = HudObjectiveUiBuilder.CreateUi("Bar", body);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0f, 0.5f);
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(InventoryRowView.BarWidth, 0f);
            AddImage(bar, null, gold);
            var icon = HudObjectiveUiBuilder.CreateUi("Icon", body);
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 1f);
            icon.pivot = new Vector2(0.5f, 0.5f); // 사용 성공 연출이 가운데서 커진다
            icon.anchoredPosition = new Vector2(22f + 27f, -(10f + 27f));
            icon.sizeDelta = new Vector2(54f, 54f);
            var iconImage = AddImage(icon, null, Color.white);
            iconImage.preserveAspect = true;
            var name1 = RowText("Name", body, fontSet, InventoryTextRole.Role.Body, 24f, InventoryRowView.NameColor, new Rect(94f, 0f, 300f, InventoryRowView.RowHeight));
            name1.alignment = TextAlignmentOptions.MidlineLeft;
            var count = RowText("Count", body, fontSet, InventoryTextRole.Role.Body, 21f, InventoryRowView.NameColor, new Rect(558f - 18f - 200f, 0f, 200f, InventoryRowView.RowHeight));
            count.alignment = TextAlignmentOptions.MidlineRight;
            var badge = HudObjectiveUiBuilder.CreateUi("SlotBadge", body);
            badge.anchorMin = badge.anchorMax = new Vector2(1f, 0.5f);
            badge.pivot = new Vector2(0.5f, 0.5f);
            badge.sizeDelta = new Vector2(27f, 27f);
            var badgeImage = AddImage(badge, Load(SlotKeyPath(0)), Color.white);
            badge.gameObject.SetActive(false);
            var mark = HudObjectiveUiBuilder.CreateUi("NewBadge", body);
            mark.anchorMin = mark.anchorMax = new Vector2(0f, 0.5f);
            mark.pivot = new Vector2(0f, 0.5f);
            mark.anchoredPosition = new Vector2(94f, 0f);
            mark.sizeDelta = new Vector2(18f, 18f); // 원본 24px 안의 마름모가 16px: 보이는 크기 12px
            var markImage = AddImage(mark, Load(GiantRoomDataBuilder.NewSpritePath), Color.white);
            mark.gameObject.SetActive(false);

            var row = root.gameObject.AddComponent<InventoryRowView>();
            GiantRoomInteractionBuilder.Set(row, ("group", group), ("body", body), ("background", background), ("bar", bar), ("icon", iconImage),
                ("nameText", name1), ("countText", count), ("badge", badgeImage), ("newBadge", markImage), ("details", details),
                ("effectText", effect), ("descriptionText", story), ("infoText", info));
            var so = new SerializedObject(row);
            var sprites = so.FindProperty("badgeSprites");
            sprites.arraySize = InventoryModel.QuickSlotCount;
            for (int i = 0; i < InventoryModel.QuickSlotCount; i++) sprites.GetArrayElementAtIndex(i).objectReferenceValue = Load(SlotKeyPath(i));
            so.ApplyModifiedPropertiesWithoutUndo();
            return row;
        }

        static CanvasGroup Guide(string name, RectTransform panel, UiFontSet fontSet, float x, float keyWidth, string key, string sprite, string label)
        {
            var root = HudObjectiveUiBuilder.CreateUi(name, panel);
            CombatHudBuilder.Place(root, Local(x, 918f, 230f, 40f));
            var group = Group(root, 1f);
            Key(root, fontSet, key, sprite, new Rect(0f, 0f, keyWidth, 40f), 18f);
            var text = RowText("Label", root, fontSet, InventoryTextRole.Role.Body, 20f, InventoryRowView.NameColor, new Rect(keyWidth + 11f, 0f, 180f, 40f));
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.text = label;
            return group;
        }

        /// <summary>빈 키캡 위에 글자를 올린다. 긴 키캡은 9-slice라 폭이 달라도 모서리가 유지된다.</summary>
        static RectTransform Key(RectTransform parent, UiFontSet fontSet, string key, string sprite, Rect rect, float size)
        {
            var cap = HudObjectiveUiBuilder.CreateUi("Key", parent);
            CombatHudBuilder.Place(cap, rect);
            var image = AddImage(cap, Load(sprite), Color.white);
            if (sprite == WideKeyCapPath)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 64f / rect.height;
            }
            var text = RowText("KeyText", cap, fontSet, InventoryTextRole.Role.Key, size, InventoryRowView.NameColor, new Rect(0f, 0f, rect.width, rect.height));
            text.alignment = TextAlignmentOptions.Center;
            text.text = key;
            return cap;
        }

        static TMP_Text Text(string name, RectTransform panel, UiFontSet fontSet, InventoryTextRole.Role role, float size, Color color, float x, float y, float w, float h, string value)
        {
            var text = RowText(name, panel, fontSet, role, size, color, Local(x, y, w, h));
            text.text = value;
            return text;
        }

        /// <summary>씬에는 기존 Noto 글꼴로 저장하고 실행 때 InventoryFontSet이 바꾼다(전용 글꼴 파일이 빠져도 화면이 깨지지 않게).</summary>
        static TMP_Text RowText(string name, RectTransform parent, UiFontSet fontSet, InventoryTextRole.Role role, float size, Color color, Rect rect)
        {
            var text = HudObjectiveUiBuilder.CreateText(name, parent, fontSet, role == InventoryTextRole.Role.Body ? UiTextRole.Role.Body : UiTextRole.Role.Title, size, color);
            Object.DestroyImmediate(text.GetComponent<UiTextRole>()); // UiFontSet의 관리 대상이 아니다
            text.gameObject.AddComponent<InventoryTextRole>().role = role;
            CombatHudBuilder.Place(text.rectTransform, rect);
            text.alignment = TextAlignmentOptions.TopLeft;
            return text;
        }

        static Image AddImage(RectTransform rect, Sprite sprite, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static CanvasGroup Group(RectTransform rect, float alpha)
        {
            var g = rect.gameObject.AddComponent<CanvasGroup>();
            g.alpha = alpha;
            g.interactable = false;
            g.blocksRaycasts = false;
            return g;
        }

        // ------------------------------------------------------------------ 퀵슬롯·재화 HUD

        /// <summary>칸 중심, 칸 크기, 키캡 왼쪽 위, 수량 중심(적용가이드). 2~4번 수량 자리는 가이드에 없어 1번과 같은 방향으로 맞췄다.</summary>
        static readonly (Vector2 center, float size, Vector2 key, Vector2 count)[] SlotLayout =
        {
            (new Vector2(1762f, 910f), 105f, new Vector2(1686f, 927f), new Vector2(1808f, 942f)),
            (new Vector2(1703f, 850f), 91f, new Vector2(1620f, 834f), new Vector2(1727f, 872f)),
            (new Vector2(1762f, 790f), 91f, new Vector2(1746f, 704f), new Vector2(1786f, 812f)),
            (new Vector2(1822f, 850f), 91f, new Vector2(1872f, 834f), new Vector2(1846f, 872f)),
        };

        internal static QuickSlotHud BuildQuickSlotHud(Transform canvas, UiFontSet fontSet, PlayerItemUse itemUse, DialogueRunner runner, ScreenFader fader)
        {
            var fonts = EnsureFonts(fontSet);
            var root = HudObjectiveUiBuilder.CreateUi("QuickSlotHud", canvas);
            HudObjectiveUiBuilder.Stretch(root);
            var slotsRoot = HudObjectiveUiBuilder.CreateUi("QuickSlots", root);
            HudObjectiveUiBuilder.Stretch(slotsRoot);
            slotsRoot.pivot = new Vector2(1f, 0f); // 좁은 화면에서 오른쪽 아래 기준으로 줄인다
            var slotGroup = Group(slotsRoot, 0f);
            var view = root.gameObject.AddComponent<QuickSlotHud>();
            var so = new SerializedObject(view);
            var slots = so.FindProperty("slots");
            slots.arraySize = SlotLayout.Length;
            for (int i = 0; i < SlotLayout.Length; i++)
            {
                var (center, size, key, countCenter) = SlotLayout[i];
                var frame = Corner("Slot" + (i + 1), slotsRoot, Centered(center, size, size));
                var frameImage = AddImage(frame, Load(i == 0 ? SlotLargePath : SlotNormalPath), Color.white);
                var icon = Corner("Icon", slotsRoot, i == 0 ? new Rect(1738f, 880f, 48f, 58f) : Centered(center, 40f, 48f));
                var iconImage = AddImage(icon, null, Color.white);
                iconImage.preserveAspect = true;
                iconImage.enabled = false;
                var cap = Corner("Key", slotsRoot, new Rect(key.x, key.y, 32f, 32f));
                AddImage(cap, Load(SlotKeyPath(i)), Color.white);
                var count = HudText("Count", slotsRoot, fontSet, 22f, Centered(countCenter, 60f, 30f));
                var element = slots.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("frame").objectReferenceValue = frameImage;
                element.FindPropertyRelative("icon").objectReferenceValue = iconImage;
                element.FindPropertyRelative("count").objectReferenceValue = count;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            var label = HudText("ItemName", slotsRoot, fontSet, 20f, Centered(new Vector2(1607f, 910f), 150f, 30f));

            var currency = HudObjectiveUiBuilder.CreateUi("Currency", root);
            HudObjectiveUiBuilder.Stretch(currency);
            currency.pivot = new Vector2(1f, 0f);
            var currencyGroup = Group(currency, 0f);
            var band = AddImage(Corner("Band", currency, new Rect(1644f, 982f, 236f, 44f)), Load(CurrencyBandPath), Color.white);
            band.type = Image.Type.Sliced;
            AddImage(Corner("Coin", currency, new Rect(1666f, 986f, 36f, 36f)), Load(CoinPath), Color.white);
            var amount = HudText("Amount", currency, fontSet, 24f, Centered(new Vector2(1799f, 1004f), 140f, 34f));

            GiantRoomInteractionBuilder.Set(view, ("slotGroup", slotGroup), ("currencyGroup", currencyGroup), ("nameText", label), ("chronoText", amount),
                ("normalSlot", Load(SlotNormalPath)), ("largeSlot", Load(SlotLargePath)), ("pressedSlot", Load(SlotPressedPath)),
                ("itemUse", itemUse), ("dialogueRunner", runner), ("fader", fader), ("fonts", fonts));
            return view;
        }

        static Rect Centered(Vector2 center, float w, float h) => new(center.x - w * 0.5f, center.y - h * 0.5f, w, h);

        /// <summary>1920×1080 화면 좌표를 오른쪽 아래 기준으로 둔다(화면 비율이 달라도 오른쪽 아래에 붙는다).</summary>
        static RectTransform Corner(string name, RectTransform parent, Rect screen)
        {
            var rect = HudObjectiveUiBuilder.CreateUi(name, parent);
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(screen.x - 1920f, 1080f - screen.y);
            rect.sizeDelta = screen.size;
            return rect;
        }

        static TMP_Text HudText(string name, RectTransform parent, UiFontSet fontSet, float size, Rect screen)
        {
            var text = RowText(name, parent, fontSet, InventoryTextRole.Role.Title, size, InventoryRowView.NameColor, new Rect(0f, 0f, 1f, 1f));
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(screen.x - 1920f, 1080f - screen.y);
            rect.sizeDelta = screen.size;
            text.alignment = TextAlignmentOptions.Center;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        /// <summary>첫 물약 획득 뒤 사용 안내를 키캡 두 줄로 보인다(기존 전투 조작 안내와 같은 방식).</summary>
        internal static HintKeycaps BuildPotionHintKeycaps(StageNoticeView notices, UiFontSet fontSet)
        {
            var hintText = notices.HintLabel;
            var holder = HudObjectiveUiBuilder.CreateUi("PotionKeycaps", hintText.transform.parent);
            HudObjectiveUiBuilder.Stretch(holder);
            var rows = HudObjectiveUiBuilder.CreateUi("Rows", holder);
            HudObjectiveUiBuilder.Stretch(rows);
            HintRow(rows, fontSet, "1", KeyCapPath, 44f, "회복 물약 사용", 11f);
            HintRow(rows, fontSet, "Tab", WideKeyCapPath, 66f, "인벤토리 및 퀵슬롯 변경", 65f);
            rows.gameObject.SetActive(false);
            var keys = holder.gameObject.AddComponent<HintKeycaps>();
            GiantRoomInteractionBuilder.Set(keys, ("notices", notices), ("rows", rows.gameObject), ("defaultText", hintText), ("keyFontSet", EnsureFonts(fontSet)));
            var so = new SerializedObject(keys);
            so.FindProperty("matchText").stringValue = ForestFlow.PotionHintText;
            so.ApplyModifiedPropertiesWithoutUndo();
            return keys;
        }

        static void HintRow(RectTransform rows, UiFontSet fontSet, string key, string sprite, float width, string label, float top)
        {
            var row = HudObjectiveUiBuilder.CreateUi("Row_" + key, rows);
            CombatHudBuilder.Place(row, new Rect(20f, top, 400f, 44f));
            Key(row, fontSet, key, sprite, new Rect((66f - width) * 0.5f, 0f, width, 44f), 19f);
            var text = HudObjectiveUiBuilder.CreateText("Label", row, fontSet, UiTextRole.Role.Body, 26f, GiantRoomInteractionBuilder.Cream);
            CombatHudBuilder.Place(text.rectTransform, new Rect(80f, 0f, 320f, 44f));
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.text = label;
        }

        // ------------------------------------------------------------------ 크로노 드롭

        public static ChronoDropTuning EnsureChronoTuning() => DialogueUiBuilder.LoadOrCreate<ChronoDropTuning>(ChronoTuningPath);

        /// <summary>임시 금화 드롭 프리팹. 이미 있으면 그대로 쓴다(실제 모델로 바꾼 뒤 빌더가 되돌리지 않게).</summary>
        public static ChronoDrop EnsureChronoPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<ChronoDrop>(ChronoPrefabPath);
            if (existing != null) return existing;
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Prefabs/Items");
            var root = new GameObject("ChronoDrop");
            root.AddComponent<Interactable>();
            var drop = root.AddComponent<ChronoDrop>();
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            visual.localPosition = new Vector3(0f, 0.45f, 0f);
            var coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = "CoinPlaceholder";
            Object.DestroyImmediate(coin.GetComponent<Collider>());
            coin.transform.SetParent(visual, false);
            coin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            coin.transform.localScale = new Vector3(0.42f, 0.025f, 0.42f);
            coin.GetComponent<Renderer>().sharedMaterial = MagicForestSceneBuilder.EnsureMaterial(ChronoMaterialPath, new Color(0.98f, 0.76f, 0.24f));
            coin.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GiantRoomInteractionBuilder.Set(drop, ("visual", visual));
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, ChronoPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<ChronoDrop>();
        }
    }
}
