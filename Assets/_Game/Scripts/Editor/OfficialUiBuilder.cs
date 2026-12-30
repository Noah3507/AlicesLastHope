using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using AliceUISystem;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 기획 담당자의 정식 UI를 게임에 붙이는 빌더(Step 18-1, DD-168). 원본 <c>AliceUI.prefab</c>은 그대로 두고 프리팹 Variant에만 연결 부품을 더한다.
    /// 모든 씬 빌더는 <see cref="Install"/>을 불러 같은 방식으로 설치한다(씬마다 하나, DontDestroyOnLoad 없음).
    /// </summary>
    public static class OfficialUiBuilder
    {
        public const string PackageFolder = "Assets/Alice project/Alice UI";
        public const string SourcePrefabPath = PackageFolder + "/AliceUI.prefab";
        public const string VariantPath = "Assets/_Game/Prefabs/UI/AliceUI_Game.prefab";
        public const string MushroomDisplayPath = "Assets/_Game/Data/UI/OfficialItems/AliceItem_Mushroom.asset";
        /// <summary>정식 HUD·피격 가장자리. 암전(100)·대사(101)보다 아래.</summary>
        public const int HudSortingOrder = 99;
        /// <summary>전체 화면 메뉴(인벤토리). 완료 화면(110)보다 위.</summary>
        public const int MenuSortingOrder = 120;
        const string ContentsName = "Contents (1920x1080)";

        [MenuItem("AlicesLastHope/UI/Build Official UI Variant (Step 18-1)")]
        public static void BuildVariant()
        {
            GiantRoomDataBuilder.BuildItems();
            var mushroom = EnsureMushroomDisplay();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath) ?? throw new FileNotFoundException("Missing " + SourcePrefabPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath) == null)
            {
                PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(VariantPath));
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
                PrefabUtility.SaveAsPrefabAsset(instance, VariantPath);
                Object.DestroyImmediate(instance);
            }
            var root = PrefabUtility.LoadPrefabContents(VariantPath);
            try
            {
                Configure(root, mushroom);
                PrefabUtility.SaveAsPrefabAsset(root, VariantPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("[OfficialUiBuilder] built " + VariantPath);
        }

        static void Configure(GameObject root, AliceItem mushroom)
        {
            root.name = Path.GetFileNameWithoutExtension(VariantPath);
            var ui = root.GetComponent<AliceUI>();
            // 멈춤·커서·씬 유지는 게임 쪽(GamePause·CursorClaim·씬 빌더)이 맡는다.
            ui.keepBetweenScenes = false;
            ui.pauseOnMenu = false;
            ui.controlCursor = false;
            ui.combatHud = false;
            ui.inventoryScreen.gameControlled = true;
            root.GetComponent<AliceUIInput>().enabled = false;

            root.GetComponent<Canvas>().sortingOrder = HudSortingOrder;
            root.GetComponent<GraphicRaycaster>().enabled = false; // HUD는 마우스를 받지 않는다
            Menu(ui.inventoryScreen.gameObject);
            foreach (var g in ui.inventoryScreen.tip.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false; // 안내 줄이 칸을 가리지 않게

            var mirror = Ensure<OfficialInventoryMirror>(root);
            var official = Ensure<OfficialUi>(root);
            var view = Ensure<OfficialInventoryView>(root);
            var combat = Ensure<OfficialCombatHud>(root);
            GiantRoomInteractionBuilder.Set(official, ("ui", ui), ("items", mirror));
            GiantRoomInteractionBuilder.Set(view, ("official", official));
            GiantRoomInteractionBuilder.Set(combat, ("ui", ui));
            GiantRoomInteractionBuilder.Set(mirror, ("target", ui.inventory));

            var so = new SerializedObject(official);
            var contents = root.GetComponentsInChildren<RectTransform>(true).Where(t => t.name == ContentsName).ToArray();
            if (contents.Length == 0) throw new System.InvalidOperationException("no '" + ContentsName + "' in " + SourcePrefabPath);
            var list = so.FindProperty("scaledContents");
            list.arraySize = contents.Length;
            for (int i = 0; i < contents.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = contents[i];
            var routes = new (string text, OfficialUi.GuideKind guide, bool compact)[]
            {
                (GiantRoomFlow.TutorialOpenHint, OfficialUi.GuideKind.Inventory, false),
                (GiantRoomFlow.TutorialInfoHint, OfficialUi.GuideKind.InventoryTip1, false),
                (GiantRoomFlow.TutorialCloseHint, OfficialUi.GuideKind.InventoryTip2, false),
                (ForestFlow.CombatTutorialText, OfficialUi.GuideKind.Combat, true),
                (ForestFlow.PotionHintText, OfficialUi.GuideKind.Hotkey, true),
            };
            var hints = so.FindProperty("hintRoutes");
            hints.arraySize = routes.Length;
            for (int i = 0; i < routes.Length; i++)
            {
                var e = hints.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("text").stringValue = routes[i].text;
                e.FindPropertyRelative("guide").enumValueIndex = (int)routes[i].guide;
                e.FindPropertyRelative("compact").boolValue = routes[i].compact;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            var links = new List<(ItemDefinition item, AliceItem display)>();
            foreach (var item in GiantRoomDataBuilder.LoadCatalog())
                links.Add((item, item.id == ItemIds.Mushroom ? mushroom : LoadDisplay(item.id switch
                {
                    ItemIds.FoldingRuler => "Item_FoldingRuler",
                    ItemIds.Teaspoon => "Item_Teaspoon",
                    ItemIds.HealPotion => "Item_HeartPotion",
                    _ => throw new System.InvalidOperationException("no display data for " + item.id),
                })));
            var ms = new SerializedObject(mirror);
            var linkList = ms.FindProperty("links");
            linkList.arraySize = links.Count;
            for (int i = 0; i < links.Count; i++)
            {
                linkList.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue = links[i].item;
                linkList.GetArrayElementAtIndex(i).FindPropertyRelative("display").objectReferenceValue = links[i].display;
            }
            ms.ApplyModifiedPropertiesWithoutUndo();

            EnsureEventSystem(root.transform);
        }

        /// <summary>전체 화면 메뉴를 자기 캔버스에 올리고 마우스를 받게 한다. 꺼진 오브젝트의 overrideSorting은 직렬화 값으로만 저장된다.</summary>
        static void Menu(GameObject menu)
        {
            var canvas = Ensure<Canvas>(menu);
            var so = new SerializedObject(canvas);
            so.FindProperty("m_OverrideSorting").boolValue = true;
            so.FindProperty("m_SortingOrder").intValue = MenuSortingOrder;
            so.FindProperty("m_AdditionalShaderChannelsFlag").intValue = (int)menu.transform.root.GetComponent<Canvas>().additionalShaderChannels;
            so.ApplyModifiedPropertiesWithoutUndo();
            Ensure<GraphicRaycaster>(menu);
        }

        /// <summary>마우스 전용 EventSystem 하나. 키보드 이동·확인·취소는 연결하지 않아 게임 쪽 키 처리와 겹치지 않는다.</summary>
        static void EnsureEventSystem(Transform root)
        {
            var existing = root.Find("EventSystem");
            var go = existing != null ? existing.gameObject : new GameObject("EventSystem");
            go.transform.SetParent(root, false);
            Ensure<EventSystem>(go).sendNavigationEvents = false;
            var module = Ensure<InputSystemUIInputModule>(go);
            var refs = AssetDatabase.LoadAllAssetsAtPath("Assets/InputSystem_Actions.inputactions").OfType<InputActionReference>().ToArray();
            InputActionReference Find(string name) =>
                refs.FirstOrDefault(r => r.action != null && r.action.actionMap.name == "UI" && r.action.name == name) ?? throw new System.InvalidOperationException("no UI/" + name);
            // 프로퍼티로 넣으면 꺼진 모듈에서는 참조가 저장되지 않아 직렬화 값으로 쓴다.
            var so = new SerializedObject(module);
            so.FindProperty("m_ActionsAsset").objectReferenceValue = refs[0].asset;
            foreach (var (field, action) in new[]
            {
                ("m_PointAction", Find("Point")), ("m_LeftClickAction", Find("Click")), ("m_MoveAction", null), ("m_SubmitAction", null), ("m_CancelAction", null),
                ("m_MiddleClickAction", null), ("m_RightClickAction", null), ("m_ScrollWheelAction", null),
                ("m_TrackedDevicePositionAction", null), ("m_TrackedDeviceOrientationAction", null),
            }) so.FindProperty(field).objectReferenceValue = action;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static T Ensure<T>(GameObject go) where T : Component => go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        static AliceItem LoadDisplay(string name) =>
            AssetDatabase.LoadAssetAtPath<AliceItem>(PackageFolder + "/Items/" + name + ".asset") ?? throw new FileNotFoundException("Missing display data " + name);

        /// <summary>정식 UI 자료에 없는 버섯의 표시 데이터(프로젝트에서 추가, 문구·그림은 기존 아이템 정의를 따른다).</summary>
        static AliceItem EnsureMushroomDisplay()
        {
            var item = AssetDatabase.LoadAssetAtPath<AliceItem>(MushroomDisplayPath);
            if (item == null)
            {
                PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(MushroomDisplayPath));
                item = ScriptableObject.CreateInstance<AliceItem>();
                AssetDatabase.CreateAsset(item, MushroomDisplayPath);
            }
            var source = GiantRoomDataBuilder.LoadCatalog().Single(i => i.id == ItemIds.Mushroom);
            item.icon = source.icon;
            item.displayName = source.displayName;
            item.description = source.description;
            item.effect = source.effect;
            item.kind = AliceItemKind.Keepsake;
            item.glow = new Color(0.55f, 0.38f, 0.16f, 0.12f);
            EditorUtility.SetDirty(item);
            return item;
        }

        /// <summary>
        /// 씬에 정식 UI를 설치하고 기존 표시 클래스와 연결한다. 없는 장치는 null로 둔다(초원: 인벤토리·알림 없음, CombatTest: 공통 HUD 없음).
        /// </summary>
        public static OfficialUi Install(Scene scene, GameHud hud, StageNoticeView notices, PlayerHealth health, PlayerInventory inventory, PlayerItemUse itemUse, DialogueRunner runner)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath);
            if (prefab == null) { BuildVariant(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VariantPath); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var official = go.GetComponent<OfficialUi>();
            GiantRoomInteractionBuilder.Set(go.GetComponent<OfficialInventoryMirror>(), ("source", inventory));
            GiantRoomInteractionBuilder.Set(go.GetComponent<OfficialCombatHud>(), ("health", health), ("itemUse", itemUse), ("dialogueRunner", runner),
                ("fader", hud != null ? hud.ScreenFader : null));
            if (hud != null)
            {
                GiantRoomInteractionBuilder.Set(hud.ObjectiveView, ("official", official));
                GiantRoomInteractionBuilder.Set(hud.TutorialView, ("official", official));
                GiantRoomInteractionBuilder.Set(hud.InteractPromptView, ("official", official));
            }
            if (notices != null) GiantRoomInteractionBuilder.Set(notices, ("official", official));
            return official;
        }

        /// <summary>제공된 동적 글꼴 에셋의 실행 중 생성 데이터(글자·아틀라스)를 비운다. 커밋 전에 실행한다. 글자는 실행 중 다시 만들어진다.</summary>
        [MenuItem("AlicesLastHope/UI/Clear Official Font Dynamic Data")]
        public static void ClearFontData()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { PackageFolder + "/Fonts" }))
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
                font.ClearFontAssetData(true);
                EditorUtility.SetDirty(font);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>명령줄: -executeMethod AlicesLastHope.Editor.OfficialUiBuilder.BuildFromCommandLine</summary>
        public static void BuildFromCommandLine() { BuildVariant(); ClearFontData(); }

        /// <summary>명령줄: Variant를 다시 만들고 정식 UI를 쓰는 네 씬(초원·거인의 방·마력숲·CombatTest)을 모두 재생성한다.</summary>
        public static void RebuildAllScenesFromCommandLine()
        {
            BuildVariant();
            var log = new System.Text.StringBuilder();
            Chapter01SceneBuilder.Build(true, log);
            GiantRoomSceneBuilder.Build(log);
            MagicForestSceneBuilder.Build(log);
            log.AppendLine(CombatTestBuilder.Build(true));
            AssetDatabase.SaveAssets();
            Debug.Log("[OfficialUiBuilder] scenes rebuilt\n" + log);
        }
    }
}
