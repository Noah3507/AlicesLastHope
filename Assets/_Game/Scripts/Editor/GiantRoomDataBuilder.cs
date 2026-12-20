using System.Collections.Generic;
using System.IO;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Inventory;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 거인의 방 7-2 데이터: 대사(C0-GR-*)·아이템 정의·인벤토리 UI 스프라이트 가져오기 설정. 같은 에셋을 갱신한다(GUID 유지).
    /// 표시 문장은 요청서 Appendix A 승인 문구(U-13)와 DD-072 표기 정책, 원문은 originalText에 그대로 둔다(최신 기획, U-3·U-4·U-14).
    /// </summary>
    public static class GiantRoomDataBuilder
    {
        public const string Folder = DialogueUiBuilder.DialogueDataFolder + "/GiantRoom";
        public const string ItemFolder = "Assets/_Game/Data/Items";
        public const string RulerItemPath = ItemFolder + "/Item_FoldingRuler.asset";
        public const string TeaspoonItemPath = ItemFolder + "/Item_Teaspoon.asset";
        public const string InventorySpriteFolder = HudObjectiveUiBuilder.SpriteRoot + "/Inventory";
        public const string PanelSpritePath = InventorySpriteFolder + "/UI_InvPanel_02.png";
        public const string DividerSpritePath = InventorySpriteFolder + "/UI_InvDivider_02.png";
        public const string NewSpritePath = InventorySpriteFolder + "/UI_InvNew_02.png";
        /// <summary>선택 줄 이미지. 선택 기능이 없어 쓰지 않지만(가짜 선택 금지) 제공 에셋으로 함께 가져온다.</summary>
        public const string SelectedRowSpritePath = InventorySpriteFolder + "/UI_InvSelectedRow_02.png";
        public static readonly string[] InventorySprites = { PanelSpritePath, DividerSpritePath, NewSpritePath, SelectedRowSpritePath };

        const string Alice = "앨리스";
        const DialogueAdvanceMode A = DialogueAdvanceMode.Auto;
        const DialogueAdvanceMode M = DialogueAdvanceMode.Manual;

        static string P(string name) => Folder + "/Chapter0_GR_" + name + ".asset";

        [MenuItem("AlicesLastHope/Levels/Build Chapter 0-2 Giant Room Data (7-2)")]
        public static void BuildMenu() => BuildAll();

        public static GiantRoomDialogues BuildAll()
        {
            ConfigureInventorySprites();
            BuildItems();
            var d = BuildDialogues();
            AssetDatabase.SaveAssets();
            return d;
        }

        public static GiantRoomDialogues BuildDialogues()
        {
            PlayerPrototypeBuilder.EnsureFolder(Folder);
            DialogueSequence Cut(string name, string id, params DialogueLine[] lines) =>
                Chapter0OpeningDataBuilder.BuildSequence(P(name), id, DialoguePlayMode.Cutscene, new List<DialogueLine>(lines));
            DialogueSequence Play(string name, string id, params DialogueLine[] lines) =>
                Chapter0OpeningDataBuilder.BuildSequence(P(name), id, DialoguePlayMode.Gameplay, new List<DialogueLine>(lines));
            DialogueLine L(string id, string original, string display, string direction = "", DialogueAdvanceMode mode = A, bool hint = false) =>
                Chapter0OpeningDataBuilder.Line(id, Alice, original, display, mode, hint, direction);

            var d = new GiantRoomDialogues
            {
                doorBig = Cut("DoorBig", "C0-GR-DOOR-BIG",
                    L("C0-GR-DOOR-BIG-01", "앨리스: 문고리가 저 위에 있잖아? 손이 닿질 않아…. 내 키가 거인처럼 컸다면 좋았을텐데.. (자동)",
                        "문고리가 저 위에 있잖아? 손이 닿질 않아… 내 키가 거인처럼 컸다면 좋았을 텐데…", "조작 중지, 큰 문 조사(F). 대사 종료 후 조작 복구")),
                doorSmall = Cut("DoorSmall", "C0-GR-DOOR-SMALL",
                    L("C0-GR-DOOR-SMALL-01", "앨리스: 문이 잠겨있어…. (자동)", "문이 잠겨 있어…", "조작 중지, 작은 문 조사(F). 대사 종료 후 조작 복구")),
                afterDoors = Play("AfterDoors", "C0-GR-AFTERDOORS",
                    L("C0-GR-AFTERDOORS-01", "앨리스: 다른 방법을 찾아보자. (자동)", "다른 방법을 찾아보자.", "두 문 조사 완료: 투명벽 해제, 목표 '문을 열 방법을 찾아보자' 3초"),
                    L("C0-GR-AFTERDOORS-02", "앨리스: 이 방에는 온통 커다란 것들뿐인걸? 나만 빼고 말이야! (자동)", "이 방에는 온통 커다란 것들뿐인걸? 나만 빼고 말이야!"),
                    L("C0-GR-AFTERDOORS-03", "앨리스: 우선, 높은 곳에 올라가서 둘러봐야할 것 같아(자동)", "우선, 높은 곳에 올라가서 둘러봐야 할 것 같아.")),
                tableNoRuler = Play("TableNoRuler", "C0-GR-TABLE-NORULER",
                    L("C0-GR-TABLE-NORULER-01", "앨리스: 기다란 무언가가 있어야 건널 수 있을 것 같아…. (자동)", "기다란 무언가가 있어야 건널 수 있을 것 같아…", "분기 1: 원형 탁자 앞(자 없음, 자를 보기 전)"),
                    L("C0-GR-TABLE-NORULER-02", "앨리스: 다리로 쓸만한 것을 찾아보자. (자동)", "다리로 쓸 만한 것을 찾아보자.", "목표 '다리로 쓸 만한 물체를 찾자' 3초")),
                tableNoRulerSeen = Play("TableNoRulerSeen", "C0-GR-TABLE-NORULER-SEEN",
                    L("C0-GR-TABLE-NORULER-SEEN-01", "앨리스: 너무 멀어서 건널 수가 없네…. 어떡하지… (자동)", "너무 멀어서 건널 수가 없네… 어떡하지…", "분기 3: 책상에서 자를 보고 챙기지 않은 채 원형 탁자 앞"),
                    L("C0-GR-TABLE-NORULER-SEEN-02", "앨리스: 이!! 아까 책상 위에 있던 그 자를 이용하면…. (자동)", "아! 아까 책상 위에 있던 그 자를 이용하면…", "목표 '접이식 자를 챙기자' 3초. 원문 '이!!'는 기획서 오기로 보고 '아!'로 교정(Q-097 해소, 7-2 사용자 검수)")),
                tableRuler = Play("TableRuler", "C0-GR-TABLE-RULER",
                    L("C0-GR-TABLE-RULER-01", "앨리스: 아까 챙긴 자로 건널 수 있을 것 같아. (자동)", "아까 챙긴 자로 건널 수 있을 것 같아.", "분기 합류: 원형 탁자 앞(자 있음) 대사 + 상호작용 키 표시")),
                tableRulerFirst = Play("TableRulerFirst", "C0-GR-TABLE-RULER-FIRST",
                    L("C0-GR-TABLE-RULER-FIRST-01", "앨리스: 너무 멀어서 건널 수가 없네…. 어떡하지… (자동)", "너무 멀어서 건널 수가 없네… 어떡하지…", "분기 2: 자를 먼저 챙기고 원형 탁자 앞 첫 도착"),
                    L("C0-GR-TABLE-RULER-FIRST-02", "앨리스: 이!! 아까 챙겼던 자를 이용하면…? (자동)", "아! 아까 챙겼던 자를 이용하면…?", "원문 '이!!'는 기획서 오기로 보고 '아!'로 교정(Q-097 해소)"),
                    L("C0-GR-TABLE-RULER-FIRST-03", "앨리스: 아까 챙긴 자로 건널 수 있을 것 같아. (자동)", "아까 챙긴 자로 건널 수 있을 것 같아.", "분기 합류 대사")),
                tableRulerLate = Play("TableRulerLate", "C0-GR-TABLE-RULER-LATE",
                    L("C0-GR-TABLE-RULER-LATE-01", "앨리스: 휴 미리 챙겨 놓을걸! (자동)", "휴, 미리 챙겨 놓을걸!", "분기 3: 자를 챙겨 다시 원형 탁자 앞"),
                    L("C0-GR-TABLE-RULER-LATE-02", "앨리스: 아까 챙긴 자로 건널 수 있을 것 같아. (자동)", "아까 챙긴 자로 건널 수 있을 것 같아.", "분기 합류 대사")),
                desk = Play("Desk", "C0-GR-DESK",
                    L("C0-GR-DESK-01", "앨리스: 여기에 있으려나….. (자동)", "여기에 있으려나…", "분기 1: 탁자를 본 뒤 작업책상 목표 지점")),
                deskKey = Play("DeskKey", "C0-GR-DESK-KEY",
                    L("C0-GR-DESK-KEY-01", "앨리스: 열쇠 같은게 여기에 있으려나… (자동)", "열쇠 같은 게 여기에 있으려나…", "분기 2·3: 탁자 전 작업책상 목표 지점")),
                rulerNear = Play("RulerNear", "C0-GR-RULER-NEAR",
                    L("C0-GR-RULER-NEAR-01", "앨리스: 이거면 건널 수 있을 것 같아!", "이거면 건널 수 있을 것 같아!", "분기 1: 접이식 자 근처(진행 표기 없음 → 자동, U-14)")),
                rulerNearUseful = Play("RulerNearUseful", "C0-GR-RULER-NEAR-USEFUL",
                    L("C0-GR-RULER-NEAR-USEFUL-01", "앨리스: 음…? 어딘가에 쓸모가 있을지도 몰라. 일단 챙기자.", "음…? 어딘가에 쓸모가 있을지도 몰라. 일단 챙기자.", "분기 2·3: 접이식 자 근처(진행 표기 없음 → 자동, U-14)")),
                bridge = Cut("Bridge", "C0-GR-BRIDGE",
                    L("C0-GR-BRIDGE-01", "앨리스: 읏챠! (자동)", "읏챠!", "F → 암전 중 대사, 인벤토리에서 접이식 자 삭제, 다리 설치(위치·각도 변화 없음)")),
                bridgeAfter = Play("BridgeAfter", "C0-GR-BRIDGE-AFTER",
                    L("C0-GR-BRIDGE-AFTER-01", "앨리스: 이제 건널 수 있어! (자동)", "이제 건널 수 있어!", "페이드 인 뒤 조작 복구와 함께")),
                despairA = Cut("DespairA", "C0-GR-DESPAIR-A",
                    L("C0-GR-DESPAIR-A-01", "앨리스: 휴..일단 건너긴 했는데 열쇠 같은건 없어… (자동)", "휴… 일단 건너긴 했는데 열쇠 같은 건 없어…", "1인칭 시점으로 탁자 위를 둘러본다(임시: 3인칭 유지, 연출 자리)"),
                    L("C0-GR-DESPAIR-A-02", "앨리스: 다른 나갈 수 있는 곳도 안 보여…. (자동)", "다른 나갈 수 있는 곳도 안 보여…", "1인칭 시점으로 방 전체를 둘러본다(연출 자리)"),
                    L("C0-GR-DESPAIR-A-03", "앨리스: 나 이 곳에 갇혀버린거야…? ", "나 이곳에 갇혀 버린 거야…?", "진행 표기 없음 → 자동(U-14)")),
                despairCry = Cut("DespairCry", "C0-GR-DESPAIR-CRY",
                    L("C0-GR-DESPAIR-CRY-01", "앨리스: 어떡해…. (엉엉 우는 소리)(자동)", "어떡해…", "(엉엉 우는 소리) 눈이 감기는 연출과 동시에 완전 암전")),
                despairB = Cut("DespairB", "C0-GR-DESPAIR-B",
                    L("C0-GR-DESPAIR-B-01", "앨리스: 후…아니야….나갈 방법은 있을거야…. (자동)", "후… 아니야… 나갈 방법은 있을 거야…", "3초 암전 뒤 눈을 뜨는 연출(임시: 페이드 인)"),
                    L("C0-GR-DESPAIR-B-02", "앨리스: 배가 너무 고프네… 일단 먹을거 뭐 없을까…(자동)", "배가 너무 고프네… 일단 먹을 거 뭐 없을까…", "이후 목표 '배를 채우자' 3초")),
                cookie = Cut("Cookie", "C0-GR-COOKIE",
                    L("C0-GR-COOKIE-01", "앨리스: 냠냠…그래도 맛있네.  (자동)", "냠냠… 그래도 맛있네.", "쿠키를 주워 먹는 모션 뒤(U-4: 원문에서는 쿠키 상호작용 앞 위치)"),
                    L("C0-GR-COOKIE-02", "앨리스: 윽,,, 배불러,,, 목도 너무 말라,,, (자동)", "윽… 배불러… 목도 너무 말라…", "이후 목표 '음료수를 마시자' 3초")),
                potion = Cut("Potion", "C0-GR-POTION",
                    L("C0-GR-POTION-01", "앨리스: (꿀꺽꿀꺽) 캬아~ 이제 살 것 같아! (자동)", "(꿀꺽꿀꺽) 캬아, 이제 살 것 같아!", "물약을 마시는 모션 뒤(U-5: 크기 변화 없음)"),
                    L("C0-GR-POTION-02", "앨리스: 이제 다시 나갈 방법을 찾ㅇ….어? (자동)", "이제 다시 나갈 방법을 찾… 어?", "말이 끊기는 연출. 원문의 낱자모 'ㅇ'은 오타처럼 보여 빼고 말줄임표로 끊김만 남김(7-2 사용자 검수)")),
                floodA = Cut("FloodA", "C0-GR-FLOOD-A",
                    L("C0-GR-FLOOD-A-01", "앨리스: 내 눈이 왜 이러지?? 너무 따가워!! 으앙!! (자동)", "내 눈이 왜 이러지? 너무 따가워! 으앙!", "3인칭으로 눈을 비비는 앨리스(연출 자리) → 갑작스러운 암전")),
                floodB = Cut("FloodB", "C0-GR-FLOOD-B",
                    L("C0-GR-FLOOD-B-01", "앨리스: 으… 드디어 눈물이 멈췄어…(자동)", "으… 드디어 눈물이 멈췄어…", "3초 뒤 암전 풀림, 침수된 방"),
                    L("C0-GR-FLOOD-B-02", "앨리스: 뭐야… 내가 울어서 방이 잠긴거야…?(자동)", "뭐야… 내가 울어서 방이 잠긴 거야…?", "주변을 두리번거리는 앨리스(연출 자리)"),
                    L("C0-GR-FLOOD-B-03", "앨리스: 도대체 얼마나 운거야…. (자동)", "도대체 얼마나 운 거야…")),
                floodC = Cut("FloodC", "C0-GR-FLOOD-C",
                    L("C0-GR-FLOOD-C-01", "앨리스: 어라..? 닫혀 있던 문이 열렸어! (자동)", "어라…? 닫혀 있던 문이 열렸어!", "카메라가 살짝 열린 대문 쪽을 본다"),
                    L("C0-GR-FLOOD-C-02", "앨리스: 어떻게 보면 다행인걸까…?(자동)", "어떻게 보면 다행인 걸까…?", "이후 목표 '문 밖으로 나갈 방법을 찾아보자' 3초")),
                teaspoon = Cut("Teaspoon", "C0-GR-TEASPOON",
                    L("C0-GR-TEASPOON-01", "앨리스: 이걸로 노를 저어서 나갈 수 있을 것 같아…. (자동)", "이걸로 노를 저어서 나갈 수 있을 것 같아…", "티스푼 F"),
                    L("C0-GR-TEASPOON-02", "앨리스: 떠내려가기 전에 얼른 챙기자 (자동)", "떠내려가기 전에 얼른 챙기자.", "이후 '무기: 티스푼을 획득하였습니다.' 3초. 등에 메고 공격 시 손에 소환(전투 단계)")),
                teacup = Cut("Teacup", "C0-GR-TEACUP",
                    L("C0-GR-TEACUP-01", "앨리스: 이걸 타고 나가면 될 것 같아! 다행이야! 나갈 방법을 찾다니! (자동)", "이걸 타고 나가면 될 것 같아! 다행이야! 나갈 방법을 찾다니!", "티컵 F → 컵에 올라타 티스푼으로 노를 저어 대문으로(U-8 자동 이동)")),
                escape = Cut("Escape", "C0-GR-ESCAPE",
                    L("C0-GR-ESCAPE-01", "앨리스: 으으….눈부셔라… (자동)", "으으… 눈부셔라…", "새하얀 화면에서 블러 처리된 숲이 보이는 화면(임시: 흰 화면)"),
                    L("C0-GR-ESCAPE-02", "앨리스: 저기에 누군가가 있는 것 같아! 저쪽으로 가보자. (SPACE)", "저기에 누군가가 있는 것 같아! 저쪽으로 가 보자.", "이후 암전 → 다음 스테이지(없음: 임시 완료 화면, U-9)", M, true)),
            };
            return d;
        }

        public static void BuildItems()
        {
            PlayerPrototypeBuilder.EnsureFolder(ItemFolder);
            Item(RulerItemPath, "item.folding_ruler", "접이식 자", "책상 위에서 찾은 기다란 접이식 자. 펼치면 다리로 쓸 수 있을 것 같다.", ItemKind.KeyItem);
            Item(TeaspoonItemPath, "item.teaspoon", "티스푼", "몸만 한 티스푼. 노처럼 저을 수 있고 무기로도 쓸 수 있을 것 같다.", ItemKind.Weapon);
        }

        static ItemDefinition Item(string path, string id, string name, string description, ItemKind kind)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(item, path);
            }
            item.id = id;
            item.displayName = name;
            item.description = description;
            item.icon = null; // 아이콘 미제작(요청서 3.2: 만들지 않음). UI는 이름 문구로 표시
            item.kind = kind;
            EditorUtility.SetDirty(item);
            return item;
        }

        public static ItemDefinition LoadRuler() => AssetDatabase.LoadAssetAtPath<ItemDefinition>(RulerItemPath);
        public static ItemDefinition LoadTeaspoon() => AssetDatabase.LoadAssetAtPath<ItemDefinition>(TeaspoonItemPath);

        /// <summary>인벤토리 PNG를 HUD 스프라이트와 같은 설정으로 가져온다(Sprite·Single·밉맵 없음·축소 없음·고품질 압축).</summary>
        public static void ConfigureInventorySprites()
        {
            foreach (var path in InventorySprites)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("Inventory sprite missing", path);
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
    }
}
