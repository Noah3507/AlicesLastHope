using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Editor;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>
    /// Step 15 인벤토리 데이터·사용·퀵슬롯·크로노 규칙과 화면 배치(DD-138~DD-143). 순수 로직은 씬 없이, 배치와 연결은 저장된 플레이 씬에서 확인한다.
    /// </summary>
    public sealed class InventoryLogicTests
    {
        const string Potion = ItemIds.HealPotion, Ruler = ItemIds.FoldingRuler, Spoon = ItemIds.Teaspoon, Mushroom = ItemIds.Mushroom;

        [SetUp] public void SetUp() => GameSessionState.ResetForTests();
        [TearDown] public void TearDown() => GameSessionState.ResetForTests();

        // ------------------------------------------------------------------ 모델

        [Test]
        public void UniqueItem_DuplicateRefused_StackableAdds()
        {
            var go = new GameObject("inv");
            try
            {
                var inv = go.AddComponent<PlayerInventory>();
                var items = GiantRoomDataBuilder.LoadCatalog();
                var spoon = items.Single(i => i.id == Spoon);
                var potion = items.Single(i => i.id == Potion);
                Assert.That(inv.Add(spoon), Is.True);
                Assert.That(inv.Add(spoon), Is.False, "unique item twice");
                Assert.That(inv.Add(spoon, 2), Is.False);
                Assert.That(inv.CountOf(Spoon), Is.EqualTo(1));
                Assert.That(inv.Add(potion, 5) && inv.Add(potion), Is.True);
                Assert.That(inv.CountOf(Potion), Is.EqualTo(6), "no carry limit");
                Assert.That(inv.Add(null) || inv.Add(potion, 0) || inv.Add(potion, -1), Is.False);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void Counts_AddConsume_ShortageAndInvalidAmounts_ChangeNothing()
        {
            var m = new InventoryModel();
            int changed = 0;
            m.Changed += () => changed++;
            Assert.That(m.Add(Mushroom, 3), Is.True);
            Assert.That(m.TryConsume(Mushroom, 2), Is.True);
            Assert.That(m.CountOf(Mushroom), Is.EqualTo(1));
            Assert.That(changed, Is.EqualTo(2));
            Assert.That(m.TryConsume(Mushroom, 2), Is.False, "not enough");
            Assert.That(m.TryConsume(Mushroom, 0) || m.TryConsume(Mushroom, -1) || m.TryConsume("nope") || m.TryConsume(null), Is.False);
            Assert.That(m.Add("", 1) || m.Add(null, 1) || m.Add(Mushroom, 0) || m.Add(Mushroom, -5) || m.Add(Mushroom, int.MaxValue), Is.False);
            Assert.That(m.CountOf(Mushroom), Is.EqualTo(1));
            Assert.That(changed, Is.EqualTo(2), "refusals do not notify");
            Assert.That(m.TryConsume(Mushroom), Is.True);
            Assert.That(m.IsListed(Mushroom), Is.False, "other items leave the list at zero");
            m.Add(Potion);
            m.TryConsume(Potion);
            Assert.That(m.IsListed(Potion) && !m.Has(Potion), Is.True, "potion row stays at zero after the first acquisition");
        }

        [Test]
        public void AcquisitionOrder_NewFlagPerItem()
        {
            var m = new InventoryModel();
            m.Add(Ruler); m.Add(Spoon); m.Add(Potion, 5);
            Assert.That(m.ListedIds, Is.EqualTo(new[] { Ruler, Spoon, Potion }));
            Assert.That(m.IsNew(Ruler) && m.IsNew(Spoon) && m.IsNew(Potion), Is.True);
            m.MarkSeen(Spoon);
            Assert.That(m.IsNew(Spoon), Is.False);
            Assert.That(m.IsNew(Ruler) && m.IsNew(Potion) && m.HasUnseen, Is.True, "only the selected item loses the mark");
            m.Add(Potion);
            m.MarkSeen(Potion);
            m.Add(Potion);
            Assert.That(m.IsNew(Potion), Is.False, "more of a known item is not new");
        }

        [Test]
        public void ChangedHandlerException_DoesNotBreakStateOrOtherHandlers()
        {
            var m = new InventoryModel();
            int seen = 0;
            m.Changed += () => throw new System.InvalidOperationException("test handler");
            m.Changed += () => seen = m.CountOf(Potion);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("test handler"));
            Assert.That(m.Add(Potion, 2), Is.True);
            Assert.That(seen, Is.EqualTo(2));
        }

        // ------------------------------------------------------------------ 세션

        [Test]
        public void Session_CopyKeepsEverything_Independent_LastSelectionCleared()
        {
            var stage = new InventoryModel();
            stage.Unlock(); stage.Add(Spoon); stage.Add(Potion, 3); stage.MarkSeen(Spoon);
            stage.ToggleQuickSlot(Potion, 2); stage.AddChrono(25); stage.RememberSelection(Spoon);
            GameSessionState.SaveInventory(stage);
            var s = GameSessionState.Inventory;
            Assert.That(s, Is.Not.SameAs(stage));
            Assert.That(s.CountOf(Potion), Is.EqualTo(3));
            Assert.That(s.IsNew(Potion) && !s.IsNew(Spoon), Is.True);
            Assert.That(s.SlotOf(Potion), Is.EqualTo(2));
            Assert.That(s.Chrono, Is.EqualTo(25));
            Assert.That(s.IsUnlocked && GameSessionState.HasCarriedInventory, Is.True);
            Assert.That(s.LastSelectedId, Is.Null.Or.Empty, "the forest starts from the potion, not the last giant room selection");
            stage.TryConsume(Potion);
            Assert.That(s.CountOf(Potion), Is.EqualTo(3), "copies are independent");
        }

        [Test]
        public void NewGame_ReplacesModel_OldReferenceCannotTouchNewSession()
        {
            var old = GameSessionState.Inventory;
            old.Unlock(); old.Add(Spoon); old.Add(Potion, 5); old.AddChrono(10);
            old.Drops.TryRecord("mf.enc1#0", 10, Vector3.zero);
            old.CollectDrop("mf.enc1#0");
            GameSessionState.StartNewGame();
            var m = GameSessionState.Inventory;
            Assert.That(m, Is.Not.SameAs(old));
            Assert.That(m.ListedIds, Is.Empty);
            Assert.That(m.IsUnlocked || m.PotionEverAcquired || m.PotionAutoRegistered || m.Drops.IsCollected("mf.enc1#0"), Is.False);
            Assert.That(m.Chrono, Is.Zero);
            Assert.That(Enumerable.Range(0, 4).All(i => m.QuickSlot(i) == null), Is.True);
            old.Add(Potion);
            Assert.That(GameSessionState.HeartPotionCount, Is.Zero);
        }

        [Test]
        public void LegacyPotionCount_IsTheRealCount()
        {
            Assert.That(GameSessionState.TryClaimForestReward(5), Is.True);
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(5));
            GameSessionState.Inventory.TryConsume(Potion, 2);
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(3));
            GameSessionState.Inventory.Add(Potion);
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(4));
            Assert.That(GameSessionState.TryClaimForestReward(5), Is.False, "used potions are not given back");
        }

        // ------------------------------------------------------------------ 사용

        sealed class FakeHealth : IHealTarget
        {
            public bool IsAlive { get; set; } = true;
            public int Current { get; set; } = 100;
            public int Max => 100;
            public System.Action onHeal;
            public int TryHeal(int amount)
            {
                int before = Current;
                Current = Mathf.Min(Max, Current + amount);
                onHeal?.Invoke();
                return Current - before;
            }
        }

        InventoryModel model;
        FakeHealth hp;
        int frame;
        System.Func<int> started; // 회복 행동이 받은 처리(회복 시점에 부른다)
        bool canStart;

        ItemUseService Service()
        {
            model = new InventoryModel();
            hp = new FakeHealth();
            frame = 1;
            started = null;
            canStart = true;
            var items = GiantRoomDataBuilder.LoadCatalog().ToDictionary(i => i.id);
            return new ItemUseService(() => model, id => id != null && items.TryGetValue(id, out var d) ? d : null, () => hp,
                apply => { if (!canStart) return false; started = apply; return true; }, () => frame);
        }

        /// <summary>회복 시점: 받은 처리를 한 번 부르고 버린다(PlayerCombat과 같은 규칙).</summary>
        int ReachHealTime()
        {
            var apply = started;
            started = null;
            return apply();
        }

        [Test]
        public void Use_HealsAndConsumesOne_ClampedAtMax()
        {
            var s = Service();
            model.Add(Potion, 2);
            hp.Current = 85;
            Assert.That(s.TryUse(Potion).Success, Is.True);
            Assert.That(hp.Current == 85 && model.CountOf(Potion) == 2 && s.SuccessCount == 0, Is.True, "starting changes nothing");
            Assert.That(ReachHealTime() == 15 && hp.Current == 100, Is.True, "85 + potion = 100");
            Assert.That(model.CountOf(Potion), Is.EqualTo(1));
            frame++;
            hp.Current = 30;
            Assert.That(s.TryUse(Potion).Success, Is.True);
            Assert.That(ReachHealTime(), Is.EqualTo(40));
            Assert.That(hp.Current, Is.EqualTo(70));
            Assert.That(model.CountOf(Potion), Is.Zero);
        }

        [Test]
        public void Use_NotStarted_Cancelled_OrNothingToHealAtTheMoment_ConsumesNothing()
        {
            var s = Service();
            model.Add(Potion, 2);
            hp.Current = 50;
            canStart = false;
            Assert.That(s.TryUse(Potion).failure, Is.EqualTo(ItemUseFailure.NotNow), "the heal action refused");
            canStart = true;
            frame++;
            Assert.That(s.Check(Potion).Success && s.Check(Potion).Success && started == null, Is.True, "checking starts nothing");
            Assert.That(s.TryUse(Potion).Success, Is.True, "checking does not use up the frame");
            started = null; // 회복 시점 전에 취소
            Assert.That(hp.Current == 50 && model.CountOf(Potion) == 2, Is.True, "cancelled");
            frame++;
            Assert.That(s.TryUse(Potion).Success, Is.True);
            hp.Current = 100; // 마시는 동안 다른 경로로 가득 찼다
            Assert.That(ReachHealTime() == 0 && model.CountOf(Potion) == 2 && s.SuccessCount == 0, Is.True);
            hp.Current = 50;
            frame++;
            Assert.That(s.TryUse(Potion).Success, Is.True);
            var old = model;
            model = new InventoryModel(); // 새 게임
            Assert.That(ReachHealTime() == 0 && old.CountOf(Potion) == 2 && hp.Current == 50, Is.True, "a new session drops the old request");
        }

        [Test]
        public void Use_Refusals_NothingConsumed()
        {
            var s = Service();
            model.Add(Potion, 2); model.Add(Ruler); model.Add(Spoon); model.Add(Mushroom);
            void Expect(string id, ItemUseFailure failure, string text, bool allows = true)
            {
                frame++;
                var r = s.TryUse(id, allows);
                Assert.That(r.failure, Is.EqualTo(failure), id);
                Assert.That(r.Message, Is.EqualTo(text));
            }
            Expect(Potion, ItemUseFailure.FullHealth, "체력이 가득 찼음");
            hp.Current = 50;
            Expect(Potion, ItemUseFailure.NotNow, "지금은 사용할 수 없음", false);
            hp.IsAlive = false;
            Expect(Potion, ItemUseFailure.Dead, "지금은 사용할 수 없음");
            hp.IsAlive = true;
            Expect(Ruler, ItemUseFailure.PlaceOnly, "지정 구역에서 F키로 사용 가능");
            Expect(Spoon, ItemUseFailure.AlreadyEquipped, "이미 장착 중");
            Expect(Mushroom, ItemUseFailure.MaterialOnly, "물약 제작용 재료로만 사용 가능");
            Expect("nope", ItemUseFailure.Unknown, "");
            Assert.That(hp.Current, Is.EqualTo(50));
            Assert.That(model.CountOf(Potion) == 2 && model.Has(Ruler) && model.Has(Spoon) && model.Has(Mushroom), Is.True);
            model.TryConsume(Potion, 2);
            Expect(Potion, ItemUseFailure.NoCount, "보유한 물약이 없음");
        }

        [Test]
        public void Use_SameFrameAndReentry_ConsumeOnce()
        {
            var s = Service();
            model.Add(Potion, 5);
            hp.Current = 10;
            ItemUseResult inner = default;
            hp.onHeal = () => { hp.onHeal = null; frame++; inner = s.TryUse(Potion); };
            Assert.That(s.TryUse(Potion).Success, Is.True);
            Assert.That(ReachHealTime(), Is.EqualTo(40));
            Assert.That(inner.failure, Is.EqualTo(ItemUseFailure.Duplicate), "re-entry from the heal event");
            Assert.That(model.CountOf(Potion), Is.EqualTo(4));
            frame++;
            Assert.That(s.TryUse(Potion).Success, Is.True);
            Assert.That(s.TryUse(Potion).failure, Is.EqualTo(ItemUseFailure.Duplicate), "inventory and quick slot in one frame");
            Assert.That(ReachHealTime(), Is.EqualTo(40));
            Assert.That(model.CountOf(Potion), Is.EqualTo(3));
        }

        // ------------------------------------------------------------------ 퀵슬롯

        [Test]
        public void QuickSlot_RegisterMoveUnregister_PotionOnly_KeepsAtZero()
        {
            var m = new InventoryModel();
            m.Add(Spoon); m.Add(Ruler); m.Add(Mushroom);
            Assert.That(m.ToggleQuickSlot(Potion, 0), Is.EqualTo(QuickSlotChange.Refused), "not acquired yet");
            foreach (var id in new[] { Spoon, Ruler, Mushroom }) Assert.That(m.ToggleQuickSlot(id, 0), Is.EqualTo(QuickSlotChange.Refused), id);
            m.Add(Potion, 1);
            Assert.That(m.SlotOf(Potion), Is.Zero, "first potion goes to slot 1");
            Assert.That(m.ToggleQuickSlot(Potion, 2), Is.EqualTo(QuickSlotChange.Moved));
            Assert.That(m.QuickSlot(0), Is.Null);
            Assert.That(m.QuickSlot(2), Is.EqualTo(Potion));
            m.TryConsume(Potion);
            Assert.That(m.QuickSlot(2), Is.EqualTo(Potion), "registration kept at zero");
            Assert.That(m.ToggleQuickSlot(Potion, 2), Is.EqualTo(QuickSlotChange.Unregistered));
            Assert.That(m.SlotOf(Potion), Is.EqualTo(-1));
            Assert.That(m.ToggleQuickSlot(Potion, 3), Is.EqualTo(QuickSlotChange.Registered));
            Assert.That(m.ToggleQuickSlot(Potion, 4) == QuickSlotChange.Refused && m.ToggleQuickSlot(Potion, -1) == QuickSlotChange.Refused, Is.True);
        }

        [Test]
        public void AutoRegister_OnlyOnce_UserUnregisterStays()
        {
            var m = new InventoryModel();
            m.Add(Potion, 5);
            Assert.That(m.PotionAutoRegistered && m.SlotOf(Potion) == 0, Is.True);
            m.ToggleQuickSlot(Potion, 0);
            m.Add(Potion, 5);
            Assert.That(m.SlotOf(Potion), Is.EqualTo(-1), "never registered again by itself");
            var copy = new InventoryModel();
            copy.CopyFrom(m);
            copy.Add(Potion);
            Assert.That(copy.SlotOf(Potion), Is.EqualTo(-1), "the record survives a session copy");
        }

        // ------------------------------------------------------------------ 크로노

        [Test]
        public void Chrono_DropCollectedOnce_NeverRecordedAgain()
        {
            var m = new InventoryModel();
            string id = ChronoLedger.IdOf("mf.enc2", 0);
            Assert.That(m.Drops.TryRecord(id, 10, Vector3.one), Is.True);
            Assert.That(m.Drops.TryRecord(id, 10, Vector3.one), Is.False, "already on the ground");
            Assert.That(m.CollectDrop(id), Is.EqualTo(10));
            Assert.That(m.CollectDrop(id), Is.Zero);
            Assert.That(m.Chrono, Is.EqualTo(10));
            Assert.That(m.Drops.TryRecord(id, 10, Vector3.one), Is.False, "same enemy after a restart");
            Assert.That(m.CollectDrop("never"), Is.Zero);
            Assert.That(m.AddChrono(0) || m.AddChrono(-1) || m.AddChrono(int.MaxValue), Is.False);
        }

        [Test]
        public void Chrono_ClearedKeepsPending_UnclearedDiscards_PrefixIsExact()
        {
            var d = new InventoryModel().Drops;
            d.TryRecord("mf.enc1#0", 10, Vector3.right);
            d.TryRecord("mf.enc1#1", 10, Vector3.zero);
            d.TryRecord("mf.enc10#0", 15, Vector3.zero);
            Assert.That(d.DiscardPending("mf.enc1"), Is.EqualTo(2), "enc10 is another encounter");
            Assert.That(d.Pending.Select(p => p.id), Is.EqualTo(new[] { "mf.enc10#0" }));
            Assert.That(d.Pending[0].amount, Is.EqualTo(15));
            Assert.That(d.TryRecord("mf.enc1#0", 10, Vector3.right), Is.True, "discarded drops can fall again");
            Assert.That(d.Pending.Single(p => p.id == "mf.enc1#0").position, Is.EqualTo(Vector3.right), "restored at the recorded place");
        }

        // ------------------------------------------------------------------ 목록·선택·더블클릭

        [Test]
        public void List_Order_InitialSelection_AfterRemoval()
        {
            var items = GiantRoomDataBuilder.LoadCatalog();
            var rows = InventoryListLogic.Order(items.Reverse().ToList()).Select(i => i.id).ToList();
            Assert.That(rows, Is.EqualTo(new[] { Potion, Ruler, Mushroom }), "weapon is in the equipment row");
            Assert.That(InventoryListLogic.Initial(rows, Spoon, null), Is.EqualTo(Potion));
            Assert.That(InventoryListLogic.Initial(rows, Spoon, Mushroom), Is.EqualTo(Mushroom));
            Assert.That(InventoryListLogic.Initial(rows, Spoon, Spoon), Is.EqualTo(Spoon));
            Assert.That(InventoryListLogic.Initial(rows, Spoon, "gone"), Is.EqualTo(Potion));
            Assert.That(InventoryListLogic.Initial(rows, null, Potion, Ruler), Is.EqualTo(Ruler), "giant room tutorial");
            Assert.That(InventoryListLogic.Initial(new List<string>(), Spoon, null), Is.EqualTo(Spoon));
            Assert.That(InventoryListLogic.Initial(new List<string>(), null, null), Is.Null);
            Assert.That(InventoryListLogic.AfterRemoval(rows, new List<string> { Potion, Ruler }, Mushroom, Spoon), Is.EqualTo(Ruler));
            Assert.That(InventoryListLogic.AfterRemoval(new List<string> { Ruler }, new List<string>(), Ruler, Spoon), Is.EqualTo(Spoon));
            Assert.That(InventoryListLogic.AfterRemoval(new List<string> { Ruler }, new List<string>(), Ruler, null), Is.Null);
        }

        [Test]
        public void DoubleClick_SameRowWithin300ms_Only()
        {
            var c = new RowClickTracker();
            Assert.That(c.Click(Potion, 1f), Is.False);
            Assert.That(c.Click(Potion, 1.29f), Is.True);
            Assert.That(c.Click(Potion, 1.35f), Is.False, "third click starts over");
            Assert.That(c.Click(Potion, 1.8f), Is.False, "too late");
            Assert.That(c.Click(Ruler, 1.85f), Is.False, "other row");
            Assert.That(c.Click(null, 1.9f), Is.False);
            Assert.That(c.Click(Ruler, 1.95f), Is.False, "an empty click breaks the pair");
            c.Clear();
            Assert.That(c.Click(Ruler, 2f), Is.False, "cleared on state change");
            c.Clear();
            var at = new Vector2(300f, 400f);
            Assert.That(c.Click(Potion, 3f, at), Is.False);
            Assert.That(c.Click(null, 3.2f, at + Vector2.one), Is.True, "the row moved away after the first click");
            Assert.That(c.Click(Potion, 4f, at), Is.False);
            Assert.That(c.Click(Ruler, 4.1f, at + Vector2.up * 75f), Is.False, "another row at another place");
        }

        // ------------------------------------------------------------------ 데이터·씬 연결·배치

        [Test]
        public void ItemData_TextsIconsKinds()
        {
            var items = GiantRoomDataBuilder.LoadCatalog();
            Assert.That(items.Select(i => i.id), Is.EquivalentTo(new[] { Ruler, Spoon, Potion, Mushroom }));
            foreach (var i in items)
            {
                Assert.That(i.icon, Is.Not.Null, i.id);
                Assert.That(string.IsNullOrEmpty(i.displayName) || string.IsNullOrEmpty(i.effect) || string.IsNullOrEmpty(i.description) || string.IsNullOrEmpty(i.category), Is.False, i.id);
            }
            var potion = items.Single(i => i.id == Potion);
            Assert.That(potion.displayName, Is.EqualTo("장미 물약"));
            Assert.That(potion.healAmount, Is.EqualTo(40));
            Assert.That(items.Single(i => i.id == Spoon).effect, Is.EqualTo("장착 중인 무기입니다."));
            Assert.That(items.Where(i => i.id != Potion).All(i => i.healAmount == 0), Is.True);
        }

        static T InScene<T>(UnityEngine.SceneManagement.Scene scene) where T : Component =>
            scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<T>(true)).FirstOrDefault(c => c != null);

        [Test]
        public void ForestScene_Wiring_DrawOrder_ChronoTotal()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Levels/Chapter1-1_MagicForest.unity", OpenSceneMode.Additive);
            try
            {
                var controller = InScene<InventoryController>(scene);
                var so = new SerializedObject(controller);
                foreach (var f in new[] { "inventory", "view", "director", "player", "recovery", "dialogueRunner", "fader", "itemUse", "presenter", "notices" })
                    Assert.That(so.FindProperty(f).objectReferenceValue, Is.Not.Null, f);
                var flow = new SerializedObject(InScene<ForestFlow>(scene));
                Assert.That(flow.FindProperty("chronoDrops").objectReferenceValue, Is.Not.Null);
                Assert.That(flow.FindProperty("itemCatalog").arraySize, Is.EqualTo(4));

                var view = InScene<InventoryView>(scene).transform;
                var order = new[] { view, InScene<StageNoticeView>(scene).transform, InScene<ForestHpHud>(scene).transform, InScene<QuickSlotHud>(scene).transform };
                foreach (var t in order) Assert.That(t.parent, Is.EqualTo(view.parent), t.name + " on the stage HUD canvas");
                Assert.That(order.Select(t => t.GetSiblingIndex()), Is.Ordered, "inventory under the notices, HP and quick slots on top");

                var tuning = AssetDatabase.LoadAssetAtPath<ChronoDropTuning>(InventoryUiBuilder.ChronoTuningPath);
                var enemies = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ForestEncounter>(true)).SelectMany(e => e.Enemies).ToList();
                Assert.That(enemies.Count(e => e is BabyDollController), Is.EqualTo(8));
                Assert.That(enemies.Count(e => e is TumblerController), Is.EqualTo(4));
                Assert.That(enemies.Sum(tuning.AmountFor), Is.EqualTo(140), "temporary total (Q-137)");
                var prefab = AssetDatabase.LoadAssetAtPath<ChronoDrop>(InventoryUiBuilder.ChronoPrefabPath);
                Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty, "a drop never blocks movement or lock-on");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        /// <summary>CanvasScaler(1920×1080, 0.5) 계산으로 패널·퀵슬롯·재화가 화면 안에 있고 서로 겹치지 않는지 본다.</summary>
        [TestCase(1920, 1080)]
        [TestCase(1280, 720)]
        [TestCase(1024, 768)]
        [TestCase(2560, 1080)]
        public void Layout_PanelAndHud_InsideScreen_NoOverlap(int w, int h)
        {
            float scale = Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(w / 1920f, 2f), Mathf.Log(h / 1080f, 2f), 0.5f));
            float cw = w / scale, ch = h / scale;
            float fit = Mathf.Min(1f, ch / InventoryView.RequiredHeight);
            // 조작 안내는 패널 아래(y 918~958)에 있다: 묶음 전체를 본다.
            var group = new Rect(InventoryView.PanelPosition * fit, new Vector2(InventoryView.PanelSize.x, 958f - InventoryView.PanelPosition.y) * fit);
            var screen = new Rect(0f, 0f, cw, ch);
            Assert.That(screen.Contains(group.min) && screen.Contains(group.max), Is.True, $"panel {group} in {cw:F0}x{ch:F0}");

            var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Levels/Chapter1-1_MagicForest.unity", OpenSceneMode.Additive);
            try
            {
                foreach (var g in InScene<QuickSlotHud>(scene).GetComponentsInChildren<Graphic>(true))
                {
                    var r = g.rectTransform;
                    Assert.That(r.anchorMin, Is.EqualTo(new Vector2(1f, 0f)), g.name + " sticks to the bottom right");
                    var rect = new Rect(cw + r.anchoredPosition.x, ch - r.anchoredPosition.y, r.sizeDelta.x, r.sizeDelta.y);
                    Assert.That(screen.Contains(rect.min) && screen.Contains(rect.max), Is.True, $"{g.name} {rect} in {cw:F0}x{ch:F0}");
                    Assert.That(rect.Overlaps(group), Is.False, g.name + " beside the panel");
                }
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
