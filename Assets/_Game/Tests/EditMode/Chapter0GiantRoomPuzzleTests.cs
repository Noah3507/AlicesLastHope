using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>7-2 거인의 방 진행 규칙·목표·인벤토리·데이터·플레이 씬 연결(요청서 6.1 EditMode).</summary>
    public sealed class Chapter0GiantRoomPuzzleTests
    {
        // ------------------------------------------------------------------ 진행·목표

        static GiantRoomProgress Doors()
        {
            var p = new GiantRoomProgress();
            p.MarkBigDoor();
            p.MarkSmallDoor();
            return p;
        }

        [Test]
        public void Objectives_FollowStages_InOrder()
        {
            var p = new GiantRoomProgress();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            p.MarkSmallDoor();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor), "one door is not enough");
            p.MarkBigDoor();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindWay));
            p.MarkTableVisited();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindBridge));
            p.MarkRulerAcquired();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomReturnToTable));
            p.MarkBridgePlaced();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.None), "Q-096 temporary gap");
            p.MarkDespairDone();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomEat));
            p.MarkCookieEaten();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomDrink));
            p.MarkFlooded();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomGetOut));
            p.MarkTeaspoonAcquired();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomGetOut));
            p.MarkEscaped();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.None));
        }

        [Test]
        public void Branches_TableFirst_RulerFirst_SeenNotTaken()
        {
            var b1 = Doors();
            b1.MarkTableVisited();
            Assert.That(b1.TableBranch, Is.EqualTo(GiantRoomTableBranch.FindBridge));

            var b2 = Doors();
            b2.MarkRulerNearLine();
            b2.MarkRulerAcquired();
            Assert.That(b2.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindCrossing), "ruler before the table");
            Assert.That(b2.WantsTableNoRulerLines, Is.False);
            Assert.That(b2.WantsTableRulerLines, Is.True);

            var b3 = Doors();
            b3.MarkRulerNearLine();
            b3.MarkTableVisited();
            Assert.That(b3.TableBranch, Is.EqualTo(GiantRoomTableBranch.TakeRuler));
            Assert.That(b3.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomTakeRuler));
            b3.MarkRulerAcquired();
            Assert.That(b3.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindCrossing));
        }

        [Test]
        public void InteractionConditions_GateEachStep()
        {
            var p = new GiantRoomProgress();
            Assert.That(p.CanTakeRuler || p.CanPlaceBridge || p.CanEatCookie || p.CanDrinkPotion || p.CanTakeTeaspoon || p.CanBoardTeacup, Is.False);
            Assert.That(p.WantsDeskLine || p.WantsRulerNearLine || p.WantsTableNoRulerLines, Is.False, "zone lines wait for both doors");
            p.MarkBigDoor();
            Assert.That(p.CanInspectBigDoor, Is.False);
            Assert.That(p.CanTakeRuler, Is.False);
            p.MarkSmallDoor();
            Assert.That(p.CanTakeRuler, Is.True);
            Assert.That(p.CanPlaceBridge, Is.False);
            p.MarkRulerAcquired();
            Assert.That(p.CanPlaceBridge && !p.CanTakeRuler, Is.True);
            p.MarkBridgePlaced();
            Assert.That(p.CanEatCookie, Is.False, "cookie waits for despair");
            Assert.That(p.WantsDespair, Is.True);
            p.MarkDespairDone();
            Assert.That(p.CanEatCookie && !p.CanDrinkPotion, Is.True);
            p.MarkCookieEaten();
            Assert.That(p.CanDrinkPotion && !p.CanTakeTeaspoon && !p.CanBoardTeacup, Is.True, "teacup locked before flood");
            p.MarkFlooded();
            Assert.That(p.CanTakeTeaspoon && !p.CanBoardTeacup, Is.True, "teacup locked before the teaspoon");
            p.MarkTeaspoonAcquired();
            Assert.That(p.CanBoardTeacup, Is.True);
            p.MarkEscaped();
            Assert.That(p.CanBoardTeacup, Is.False);
        }

        [Test]
        public void Marks_AreIdempotent_RaiseChangedOnce()
        {
            var p = new GiantRoomProgress();
            var changes = new List<string>();
            p.Changed += changes.Add;
            Assert.That(p.MarkBigDoor(), Is.True);
            Assert.That(p.MarkBigDoor(), Is.False);
            Assert.That(changes.Count, Is.EqualTo(1));
            var v = Doors();
            v.MarkRulerAcquired();
            v.MarkCookieEaten();
            var state = v.ToViewState();
            Assert.That(state.DoorPathOpen && state.RulerTaken && state.CookieEaten && !state.TeaspoonTaken && !state.Flooded, Is.True);
        }

        // ------------------------------------------------------------------ 인벤토리

        [Test]
        public void PlayerInventory_AddRemove_Duplicates_NewFlags_WeaponHookup()
        {
            var go = new GameObject("inv");
            var ruler = ScriptableObject.CreateInstance<ItemDefinition>();
            var copy = ScriptableObject.CreateInstance<ItemDefinition>();
            var spoon = ScriptableObject.CreateInstance<ItemDefinition>();
            try
            {
                ruler.id = "item.folding_ruler"; ruler.kind = ItemKind.KeyItem;
                copy.id = "item.folding_ruler";
                spoon.id = "item.teaspoon"; spoon.kind = ItemKind.Weapon;
                var inv = go.AddComponent<PlayerInventory>();
                int changed = 0;
                inv.Changed += () => changed++;
                Assert.That(inv.IsUnlocked, Is.False);
                Assert.That(inv.Add(null), Is.False);
                Assert.That(inv.Add(ruler), Is.True);
                Assert.That(inv.Add(ruler), Is.False, "same definition");
                Assert.That(inv.Add(copy), Is.False, "same id");
                Assert.That(inv.IsNew(ruler) && inv.HasUnseen, Is.True);
                inv.MarkAllSeen();
                Assert.That(inv.IsNew(ruler) || inv.HasUnseen, Is.False);
                Assert.That(inv.Add(spoon), Is.True);
                Assert.That(inv.FirstOfKind(ItemKind.Weapon), Is.EqualTo(spoon));
                Assert.That(inv.Remove(ruler), Is.True);
                Assert.That(inv.Remove(ruler), Is.False);
                Assert.That(inv.Has("item.teaspoon") && !inv.Has(ruler), Is.True);
                Assert.That(changed, Is.EqualTo(4), "add, seen, add, remove");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(ruler);
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(spoon);
            }
        }

        [Test]
        public void EscapeKeyClaim_OwnerSet_ReleasesFrame()
        {
            EscapeKeyClaim.ResetForTests();
            var a = new object();
            Assert.That(EscapeKeyClaim.IsFreeThisFrame, Is.True);
            EscapeKeyClaim.Claim(a);
            Assert.That(EscapeKeyClaim.IsClaimed && !EscapeKeyClaim.IsFreeThisFrame, Is.True);
            EscapeKeyClaim.Release(a);
            Assert.That(EscapeKeyClaim.IsClaimed, Is.False);
            Assert.That(EscapeKeyClaim.ReleasedThisFrame && !EscapeKeyClaim.IsFreeThisFrame, Is.True, "the ESC that closed it is not reused this frame");
            EscapeKeyClaim.ResetForTests();
        }

        // ------------------------------------------------------------------ 데이터

        static readonly (string field, string id, string[] display)[] ExpectedLines =
        {
            ("doorBig", "C0-GR-DOOR-BIG", new[] { "문고리가 저 위에 있잖아? 손이 닿질 않아… 내 키가 거인처럼 컸다면 좋았을 텐데…" }),
            ("doorSmall", "C0-GR-DOOR-SMALL", new[] { "문이 잠겨 있어…" }),
            ("afterDoors", "C0-GR-AFTERDOORS", new[] { "다른 방법을 찾아보자.", "이 방에는 온통 커다란 것들뿐인걸? 나만 빼고 말이야!", "우선, 높은 곳에 올라가서 둘러봐야 할 것 같아." }),
            ("tableNoRuler", "C0-GR-TABLE-NORULER", new[] { "기다란 무언가가 있어야 건널 수 있을 것 같아…", "다리로 쓸 만한 것을 찾아보자." }),
            ("tableNoRulerSeen", "C0-GR-TABLE-NORULER-SEEN", new[] { "너무 멀어서 건널 수가 없네… 어떡하지…", "아! 아까 책상 위에 있던 그 자를 이용하면…" }),
            ("tableRuler", "C0-GR-TABLE-RULER", new[] { "아까 챙긴 자로 건널 수 있을 것 같아." }),
            ("tableRulerFirst", "C0-GR-TABLE-RULER-FIRST", new[] { "너무 멀어서 건널 수가 없네… 어떡하지…", "아! 아까 챙겼던 자를 이용하면…?", "아까 챙긴 자로 건널 수 있을 것 같아." }),
            ("tableRulerLate", "C0-GR-TABLE-RULER-LATE", new[] { "휴, 미리 챙겨 놓을걸!", "아까 챙긴 자로 건널 수 있을 것 같아." }),
            ("desk", "C0-GR-DESK", new[] { "여기에 있으려나…" }),
            ("deskKey", "C0-GR-DESK-KEY", new[] { "열쇠 같은 게 여기에 있으려나…" }),
            ("rulerNear", "C0-GR-RULER-NEAR", new[] { "이거면 건널 수 있을 것 같아!" }),
            ("rulerNearUseful", "C0-GR-RULER-NEAR-USEFUL", new[] { "음…? 어딘가에 쓸모가 있을지도 몰라. 일단 챙기자." }),
            ("bridge", "C0-GR-BRIDGE", new[] { "읏챠!" }),
            ("bridgeAfter", "C0-GR-BRIDGE-AFTER", new[] { "이제 건널 수 있어!" }),
            ("despairA", "C0-GR-DESPAIR-A", new[] { "휴… 일단 건너긴 했는데 열쇠 같은 건 없어…", "다른 나갈 수 있는 곳도 안 보여…", "나 이곳에 갇혀 버린 거야…?" }),
            ("despairCry", "C0-GR-DESPAIR-CRY", new[] { "어떡해…" }),
            ("despairB", "C0-GR-DESPAIR-B", new[] { "후… 아니야… 나갈 방법은 있을 거야…", "배가 너무 고프네… 일단 먹을 거 뭐 없을까…" }),
            ("cookie", "C0-GR-COOKIE", new[] { "냠냠… 그래도 맛있네.", "윽… 배불러… 목도 너무 말라…" }),
            ("potion", "C0-GR-POTION", new[] { "(꿀꺽꿀꺽) 캬아, 이제 살 것 같아!", "이제 다시 나갈 방법을 찾… 어?" }),
            ("floodA", "C0-GR-FLOOD-A", new[] { "내 눈이 왜 이러지? 너무 따가워! 으앙!" }),
            ("floodB", "C0-GR-FLOOD-B", new[] { "으… 드디어 눈물이 멈췄어…", "뭐야… 내가 울어서 방이 잠긴 거야…?", "도대체 얼마나 운 거야…" }),
            ("floodC", "C0-GR-FLOOD-C", new[] { "어라…? 닫혀 있던 문이 열렸어!", "어떻게 보면 다행인 걸까…?" }),
            ("teaspoon", "C0-GR-TEASPOON", new[] { "이걸로 노를 저어서 나갈 수 있을 것 같아…", "떠내려가기 전에 얼른 챙기자." }),
            ("teacup", "C0-GR-TEACUP", new[] { "이걸 타고 나가면 될 것 같아! 다행이야! 나갈 방법을 찾다니!" }),
            ("escape", "C0-GR-ESCAPE", new[] { "으으… 눈부셔라…", "저기에 누군가가 있는 것 같아! 저쪽으로 가 보자." }),
        };

        static readonly HashSet<string> GameplaySequences = new()
        {
            "C0-GR-AFTERDOORS", "C0-GR-TABLE-NORULER", "C0-GR-TABLE-NORULER-SEEN", "C0-GR-TABLE-RULER", "C0-GR-TABLE-RULER-FIRST", "C0-GR-TABLE-RULER-LATE",
            "C0-GR-DESK", "C0-GR-DESK-KEY", "C0-GR-RULER-NEAR", "C0-GR-RULER-NEAR-USEFUL", "C0-GR-BRIDGE-AFTER",
        };

        [Test]
        public void DialogueAssets_ApprovedDisplayText_Modes_OriginalKept()
        {
            var flowSo = LoadFlow(out var scene);
            try
            {
                var ids = new HashSet<string>();
                foreach (var (field, id, display) in ExpectedLines)
                {
                    var seq = flowSo.FindProperty("dialogues." + field).objectReferenceValue as DialogueSequence;
                    Assert.That(seq, Is.Not.Null, field);
                    Assert.That(seq.sequenceId, Is.EqualTo(id), field);
                    Assert.That(ids.Add(id), Is.True, "unique id " + id);
                    Assert.That(seq.lines.Select(l => l.displayText).ToArray(), Is.EqualTo(display), id);
                    Assert.That(seq.lines.All(l => !string.IsNullOrWhiteSpace(l.originalText) && l.speakerDisplayName == "앨리스"), Is.True, id + " original kept");
                    Assert.That(seq.lines.Select(l => l.id).Distinct().Count(), Is.EqualTo(seq.lines.Count), id + " line ids unique");
                    var mode = GameplaySequences.Contains(id) ? DialoguePlayMode.Gameplay : DialoguePlayMode.Cutscene;
                    Assert.That(seq.defaultMode, Is.EqualTo(mode), id + " mode");
                    bool lastManual = id == "C0-GR-ESCAPE";
                    for (int i = 0; i < seq.lines.Count; i++)
                    {
                        bool manual = lastManual && i == seq.lines.Count - 1;
                        Assert.That(seq.lines[i].mode, Is.EqualTo(manual ? DialogueAdvanceMode.Manual : DialogueAdvanceMode.Auto), $"{id}#{i} advance (U-14)");
                    }
                }
                Assert.That(ExpectedLines.Length, Is.EqualTo(typeof(GiantRoomDialogues).GetFields().Length), "every bundle field covered");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void Items_Definitions_Icons_Kinds()
        {
            var ruler = AssetDatabase.LoadAssetAtPath<ItemDefinition>(GiantRoomDataBuilder.RulerItemPath);
            var spoon = AssetDatabase.LoadAssetAtPath<ItemDefinition>(GiantRoomDataBuilder.TeaspoonItemPath);
            Assert.That(ruler.id, Is.EqualTo("item.folding_ruler"));
            Assert.That(ruler.displayName, Is.EqualTo("접이식 자"));
            Assert.That(ruler.kind, Is.EqualTo(ItemKind.KeyItem));
            Assert.That(spoon.id, Is.EqualTo("item.teaspoon"));
            Assert.That(spoon.displayName, Is.EqualTo("티스푼"));
            Assert.That(spoon.kind, Is.EqualTo(ItemKind.Weapon));
            Assert.That(ruler.icon != null && spoon.icon != null, Is.True, "icons provided in step 15");
            foreach (var path in GiantRoomDataBuilder.InventorySprites)
                Assert.That(AssetDatabase.LoadAssetAtPath<Sprite>(path), Is.Not.Null, path);
        }

        // ------------------------------------------------------------------ 플레이 씬 연결

        static SerializedObject LoadFlow(out UnityEngine.SceneManagement.Scene scene)
        {
            scene = EditorSceneManager.OpenScene(GiantRoomSceneBuilder.GameScenePath, OpenSceneMode.Additive);
            var flow = scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<GiantRoomFlow>(true)).FirstOrDefault(f => f != null);
            Assert.That(flow, Is.Not.Null, "GiantRoomFlow in the play scene");
            return new SerializedObject(flow);
        }

        [Test]
        public void PlayScene_Wiring_Targets_Prompts_Zones_Hud()
        {
            var so = LoadFlow(out var scene);
            try
            {
                var expected = new Dictionary<string, string>
                {
                    ["bigDoor"] = "큰 문 조사하기", ["smallDoor"] = "작은 문 조사하기", ["ruler"] = "접이식 자 줍기", ["bridge"] = "자로 다리 놓기",
                    ["cookie"] = "쿠키 먹기", ["potion"] = "물약 마시기", ["teaspoon"] = "티스푼 줍기", ["teacup"] = "티컵 타기",
                };
                foreach (var kv in expected)
                {
                    var target = so.FindProperty("targets." + kv.Key).objectReferenceValue as Interactable;
                    Assert.That(target, Is.Not.Null, kv.Key);
                    Assert.That(target.PromptText, Is.EqualTo(kv.Value), kv.Key + " prompt (U-7)");
                    Assert.That(target.SingleUse, Is.False, kv.Key + " singleUse off (flow decides)");
                }
                foreach (var zone in new[] { "desk", "rulerNear", "table", "bridgeCrossed" })
                {
                    var box = so.FindProperty("zones." + zone).objectReferenceValue as BoxCollider;
                    Assert.That(box != null && box.isTrigger, Is.True, zone);
                }
                foreach (var field in new[] { "director", "cutscenes", "dialogueRunner", "view", "inventory", "inventoryController", "notices", "completion",
                             "recovery", "player", "playerCamera", "fader", "rulerItem", "teaspoonItem", "mainDoor", "floodSafeSpot", "teacup" })
                    Assert.That(so.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
                Assert.That(so.FindProperty("escapeWaypoints").arraySize, Is.GreaterThan(0));
                Assert.That(so.FindProperty("newGameScenePath").stringValue, Is.EqualTo(GiantRoomFlow.MeadowScenePath));

                var hudCanvas = GameObject.Find("GiantRoomHud").GetComponent<Canvas>();
                Assert.That(hudCanvas.sortingOrder, Is.EqualTo(GiantRoomInteractionBuilder.StageHudSortingOrder));
                Assert.That(hudCanvas.sortingOrder, Is.LessThan(GameHud.CanvasSortingOrder), "below the fader and dialogue");
                Assert.That(GameObject.Find("GiantRoomCompletion").GetComponent<Canvas>().sortingOrder, Is.GreaterThan(GameHud.CanvasSortingOrder));
                var panel = (RectTransform)GameObject.Find("GiantRoomHud/InventoryView/Panel").transform;
                Assert.That(panel.sizeDelta, Is.EqualTo(new Vector2(600f, 729f)), "step 15 panel (plan B)");
                Assert.That(panel.anchorMin == new Vector2(0f, 1f) && panel.anchorMax == panel.anchorMin, Is.True, "on the left side");
                Assert.That(panel.anchoredPosition, Is.EqualTo(new Vector2(54f, -165f)));
                var presenter = scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<Chapter0HudPresenter>(true)).First(p => p != null);
                Assert.That(presenter.NoticeView, Is.Not.Null, "notice channel through the presenter");
                Assert.That(PrefabUtility.GetPrefabInstanceStatus(GameObject.Find("GameHud")), Is.EqualTo(PrefabInstanceStatus.Connected), "GameHud prefab untouched (instance)");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        /// <summary>
        /// 인벤토리 창이 16:9·16:10·4:3·21:9에서 화면 안에 들어가고 튜토리얼 안내와 겹치지 않는지(CanvasScaler 0.5 일치 계산).
        /// </summary>
        [TestCase(1920, 1080)]
        [TestCase(1920, 1200)]
        [TestCase(1440, 1080)]
        [TestCase(2560, 1080)]
        public void InventoryPanel_FitsAspect_NoOverlapWithHint(int w, int h)
        {
            float log = Mathf.Lerp(Mathf.Log(w / 1920f, 2f), Mathf.Log(h / 1080f, 2f), 0.5f);
            float scale = Mathf.Pow(2f, log);
            float cw = w / scale, ch = h / scale;
            float fit = Mathf.Min(1f, ch / InventoryView.RequiredHeight);
            var panel = new Rect(InventoryView.PanelPosition * fit, new Vector2(600f, 729f) * fit); // Step 15: 왼쪽 600×729
            var hint = new Rect(cw - 40f - 440f, ch / 2f - 60f, 440f, 120f);
            Assert.That(panel.xMin >= 0f && panel.yMin >= 0f && panel.xMax <= cw && panel.yMax <= ch, Is.True, $"panel inside {cw:F0}x{ch:F0}");
            Assert.That(panel.Overlaps(hint), Is.False, "hint beside the panel");
            Assert.That(hint.xMin, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void WardrobeKnobFix_RenderMeshOnly_KnobsMovedWithinLimit()
        {
            var scene = EditorSceneManager.OpenScene(GiantRoomSceneBuilder.GameScenePath, OpenSceneMode.Additive);
            try
            {
                var wardrobe = GameObject.Find("GiantRoom/CommonEnvironment/ENV_Wardrobe_01");
                Assert.That(wardrobe, Is.Not.Null);
                var fixedMesh = wardrobe.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(AssetDatabase.GetAssetPath(fixedMesh), Is.EqualTo("Assets/_Game/Art/GiantRoom/MeshFixes/ENV_Wardrobe_01_2s_KnobFix.asset"));
                Assert.That(AssetDatabase.GetAssetPath(fixedMesh), Is.EqualTo(GiantRoomArtFixes.WardrobeFixedMeshPath));
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(GiantRoomArtFixes.WardrobeSourceMeshPath);
                Assert.That(original, Is.Not.Null, "source render mesh");
                var collider = wardrobe.GetComponent<MeshCollider>();
                Assert.That(collider.sharedMesh, Is.Not.EqualTo(fixedMesh), "collider keeps the original mesh");
                var a = original.vertices;
                var b = fixedMesh.vertices;
                Assert.That(b.Length, Is.EqualTo(a.Length));
                int moved = 0;
                float max = 0f;
                for (int i = 0; i < a.Length; i++)
                {
                    float dd = (b[i] - a[i]).magnitude;
                    if (dd > 1e-6f) { moved++; max = Mathf.Max(max, dd); }
                }
                Assert.That(moved, Is.EqualTo(492 + 626), "only the two floating knob components move");
                float worldMax = 0f;
                for (int i = 0; i < a.Length; i++) worldMax = Mathf.Max(worldMax, wardrobe.transform.TransformVector(b[i] - a[i]).magnitude);
                Assert.That(worldMax, Is.GreaterThan(0.1f).And.LessThanOrEqualTo(0.3f), "moved onto the door face within the 0.3 m validation limit (world)");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        /// <summary>
        /// 7-2 사용자 검수 교정 회귀 방지: 모든 대사·UI 문구에 떠돌이 자모(예: '찾ㅇ…'), 겹친 띄어쓰기, 앞뒤 공백, 교정 전 문구가 없다.
        /// 예외는 승인된 오프닝 첫 대사의 메아리 자모(DD-072, OP-01)와 같은 문구의 개발용 견본뿐이다.
        /// </summary>
        [Test]
        public void AllDisplayTexts_NoStrayJamo_NoDoubleSpaces_CorrectedLinesStay()
        {
            var texts = new List<(string where, string text)>();
            foreach (var guid in AssetDatabase.FindAssets("t:DialogueSequence", new[] { "Assets/_Game/Data" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(path);
                if (seq == null || seq.lines == null) continue;
                for (int i = 0; i < seq.lines.Count; i++)
                {
                    // 승인된 메아리 자모: 오프닝 첫 대사와 같은 문구를 쓰는 개발용 대사창 견본(DialogueUiBuilder)만.
                    bool approvedEcho = i == 0 && (path.EndsWith("/Chapter0_Opening.asset") || seq.sequenceId == "DEV-C0-OP-SAMPLE");
                    texts.Add(($"{seq.sequenceId}[{i}]{(approvedEcho ? "*" : "")}", seq.lines[i].displayText));
                    texts.Add(($"{seq.sequenceId}[{i}] speaker", seq.lines[i].speakerDisplayName));
                }
            }
            foreach (var kv in Chapter0ObjectiveTexts.All) texts.Add((kv.Key, kv.Value));
            foreach (var (k, v) in new[]
            {
                ("RulerNotice", GiantRoomFlow.RulerNotice), ("TeaspoonNotice", GiantRoomFlow.TeaspoonNotice),
                ("TutorialOpenHint", GiantRoomFlow.TutorialOpenHint), ("TutorialInfoHint", GiantRoomFlow.TutorialInfoHint), ("TutorialCloseHint", GiantRoomFlow.TutorialCloseHint),
                ("RecallHint", Chapter0ObjectiveTexts.RecallHint), ("InventoryTitle", InventoryView.TitleText), ("InventoryEmpty", InventoryView.EmptyText), ("InventoryNoWeapon", InventoryView.NoWeaponText),
                ("InventoryEquipped", InventoryView.EquippedText), ("InventoryHeld", InventoryView.HeldText),
                ("Loading", StageLoadingIndicator.Text), ("CompletionTitle", StageCompletionView.TitleText), ("CompletionBody", StageCompletionView.BodyText),
                ("CompletionPrompt", StageCompletionView.PromptText), ("CompletionLoading", StageCompletionView.LoadingText),
            }) texts.Add((k, v));
            for (int i = 0; i < ItemUseTexts.All.Length; i++) texts.Add(("ItemUseTexts " + i, ItemUseTexts.All[i]));
            foreach (var item in GiantRoomDataBuilder.LoadCatalog())
            {
                Assert.That(item, Is.Not.Null);
                texts.Add((item.id + " name", item.displayName));
                texts.Add((item.id + " description", item.description));
                texts.Add((item.id + " effect", item.effect));
                texts.Add((item.id + " category", item.category));
            }

            var problems = new List<string>();
            foreach (var (where, text) in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                if (!where.Contains("*") && text.Any(c => c >= '\u3131' && c <= '\u318E')) problems.Add($"{where}: stray jamo in '{text}'");
                if (text.Contains("  ")) problems.Add($"{where}: double space in '{text}'");
                if (text != text.Trim()) problems.Add($"{where}: leading/trailing space in '{text}'");
                if (text.Contains("이! 아까") || text.Contains("이!! 아까")) problems.Add($"{where}: uncorrected '이!' in '{text}'");
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(texts.Count, Is.GreaterThan(100), "scanned every dialogue line and UI string");
        }
    }
}
