using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using AliceUISystem;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>Step 18-1 정식 UI: 일시 정지 소유권, 프리팹 Variant 구성, 아이템과 표시 데이터 연결, 네 씬 공통 설치(DD-168~DD-171).</summary>
    public sealed class OfficialUiTests
    {
        float scale;

        [SetUp]
        public void SetUp()
        {
            scale = Time.timeScale;
            GamePause.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            GamePause.ResetForTests();
            Time.timeScale = scale;
        }

        [Test]
        public void GamePause_FirstStops_LastRestoresPreviousScale_DestroyedOwnerFrees()
        {
            var a = new GameObject("PauseA");
            var b = new GameObject("PauseB");
            try
            {
                Time.timeScale = 0.5f;
                Assert.That(GamePause.Acquire(a), Is.True);
                Assert.That(GamePause.IsPaused && Time.timeScale == 0f && GamePause.UnscaledDeltaTime == 0f, Is.True);
                Assert.That(GamePause.Acquire(a), Is.False, "registered once");
                Assert.That(GamePause.Acquire(b), Is.True);
                Assert.That(GamePause.Release(a), Is.True);
                Assert.That(Time.timeScale, Is.Zero, "still held by B");
                Assert.That(GamePause.Release(a), Is.False);
                Assert.That(GamePause.Release(b), Is.True);
                Assert.That(Time.timeScale, Is.EqualTo(0.5f), "previous value, not 1");
                Assert.That(GamePause.IsPaused, Is.False);

                GamePause.Acquire(b);
                Object.DestroyImmediate(b);
                Assert.That(GamePause.IsPaused, Is.False, "a destroyed owner does not keep the game stopped");
                Assert.That(Time.timeScale, Is.EqualTo(0.5f));

                GamePause.Acquire(a);
                GamePause.ResetForTests(); // Play 재진입과 같은 경로
                Assert.That(GamePause.IsPaused || Time.timeScale != 0.5f, Is.False);
            }
            finally
            {
                if (a != null) Object.DestroyImmediate(a);
                if (b != null) Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void Variant_OfOriginal_GameFlagsOff_Canvases_MouseOnlyEventSystem()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OfficialUiBuilder.VariantPath);
            Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
            Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(prefab)), Is.EqualTo(OfficialUiBuilder.SourcePrefabPath));
            var ui = prefab.GetComponent<AliceUI>();
            Assert.That(ui.keepBetweenScenes || ui.pauseOnMenu || ui.controlCursor || ui.combatHud, Is.False, "the game owns pause, cursor and scene lifetime");
            Assert.That(ui.GetComponent<AliceUIInput>().enabled, Is.False);
            Assert.That(ui.inventoryScreen.gameControlled, Is.True);
            Assert.That(prefab.GetComponent<Canvas>().sortingOrder, Is.EqualTo(99));
            Assert.That(prefab.GetComponent<GraphicRaycaster>().enabled, Is.False);
            var menu = new SerializedObject(ui.inventoryScreen.GetComponent<Canvas>());
            Assert.That(menu.FindProperty("m_OverrideSorting").boolValue, Is.True);
            Assert.That(menu.FindProperty("m_SortingOrder").intValue, Is.EqualTo(120));
            Assert.That(ui.inventoryScreen.GetComponent<GraphicRaycaster>().enabled, Is.True);
            Assert.That(prefab.GetComponentsInChildren<EventSystem>(true).Length, Is.EqualTo(1));
            var module = prefab.GetComponentInChildren<InputSystemUIInputModule>(true);
            Assert.That(module.point != null && module.leftClick != null, Is.True);
            Assert.That(module.move == null && module.submit == null && module.cancel == null, Is.True, "keys are read by the game only");
            foreach (var (part, order) in new (Component, int)[] { (ui.pauseMenu, 120), (ui.titleMenu, 120), (ui.dialogue, 101) })
            {
                var canvas = new SerializedObject(part.GetComponent<Canvas>());
                Assert.That(canvas.FindProperty("m_OverrideSorting").boolValue, Is.True, part.name);
                Assert.That(canvas.FindProperty("m_SortingOrder").intValue, Is.EqualTo(order), part.name);
            }
            Assert.That(ui.pauseMenu.enabled || ui.titleMenu.enabled, Is.False, "ESC, quit and scene changes are handled by the game");
            var dodge = ui.texts.guideCombat.rows.Single(r => r.text == "회피");
            Assert.That(dodge.keys, Is.EqualTo("R"));
        }

        [Test]
        public void TitleScene_FirstInBuild_OnlyUi_NoGameplay()
        {
            Assert.That(EditorBuildSettings.scenes[0].path, Is.EqualTo(OfficialPauseMenu.TitleScenePath));
            Assert.That(EditorBuildSettings.scenes[0].enabled, Is.True);
            var scene = EditorSceneManager.OpenScene(OfficialPauseMenu.TitleScenePath, OpenSceneMode.Additive);
            try
            {
                Assert.That(All<OfficialTitleScreen>(scene).Single().NewGameScenePath, Is.EqualTo(Chapter01SceneBuilder.GameScenePath));
                Assert.That(All<OfficialTitleScreen>(scene).Single().CanContinue, Is.False, "no save feature yet");
                Assert.That(All<EventSystem>(scene).Length, Is.EqualTo(1));
                Assert.That(All<AudioListener>(scene).Length, Is.EqualTo(1));
                Assert.That(All<Player.PlayerController>(scene).Length + All<Chapter0Director>(scene).Length + All<DialogueRunner>(scene).Length + All<Enemies.EncounterEnemy>(scene).Length, Is.Zero);
                Assert.That(All<OfficialPauseMenu>(scene).Single().enabled, Is.False);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void GameSettings_StepsClampAndPersist_InvalidValuesFallBack_NewGameKeepsThem()
        {
            var keys = new[] { GameSettings.VolumeKey, GameSettings.LookKey };
            var saved = keys.Select(k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetFloat(k) : (float?)null).ToArray();
            float listener = AudioListener.volume;
            try
            {
                foreach (var k in keys) PlayerPrefs.DeleteKey(k);
                Assert.That((GameSettings.Volume, GameSettings.Look), Is.EqualTo((1f, 1f)), "missing");
                foreach (float bad in new[] { float.NaN, -1f, 99f })
                {
                    foreach (var k in keys) PlayerPrefs.SetFloat(k, bad);
                    Assert.That((GameSettings.Volume, GameSettings.Look), Is.EqualTo((1f, 1f)), bad.ToString());
                }
                GameSettings.StepVolume(-3);
                GameSettings.StepLook(5);
                Assert.That(PlayerPrefs.GetFloat(GameSettings.VolumeKey), Is.EqualTo(0.7f).Within(0.001f));
                Assert.That(GameSettings.Look, Is.EqualTo(1.5f).Within(0.001f));
                Assert.That(AudioListener.volume, Is.EqualTo(0.7f).Within(0.001f), "real output volume");
                GameSessionState.StartNewGame();
                Assert.That(GameSettings.Look, Is.EqualTo(1.5f).Within(0.001f));
                GameSettings.StepVolume(-99);
                GameSettings.StepLook(99);
                Assert.That((GameSettings.Volume, GameSettings.Look), Is.EqualTo((0f, 3f)));
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (saved[i] is { } v) PlayerPrefs.SetFloat(keys[i], v); else PlayerPrefs.DeleteKey(keys[i]);
                PlayerPrefs.Save();
                AudioListener.volume = listener;
                GameSessionState.ResetForTests();
            }
        }

        /// <summary>
        /// 그림이 표시 크기보다 작은 밉 단계를 늘려 그려 흐려지지 않게 한다(DD-173). 밉 단계는 반올림으로 정해지므로 -0.5를 더하면 늘 표시 크기 이상을 쓴다.
        /// </summary>
        [Test]
        public void Images_WithMips_NeverUseALevelSmallerThanShown()
        {
            var importers = AssetDatabase.FindAssets("t:Texture2D", new[] { OfficialUiBuilder.PackageFolder + "/Images" })
                .Select(g => (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            Assert.That(importers.Length, Is.EqualTo(40));
            var mipped = importers.Where(i => i.mipmapEnabled).ToArray();
            Assert.That(mipped, Is.Not.Empty);
            foreach (var i in mipped) Assert.That(i.mipMapBias, Is.EqualTo(-0.5f), i.assetPath);
        }

        [Test]
        public void Items_EveryDefinitionHasDisplay_KindsAndHealAmountAgree()
        {
            var mirror = AssetDatabase.LoadAssetAtPath<GameObject>(OfficialUiBuilder.VariantPath).GetComponent<OfficialInventoryMirror>();
            var catalog = GiantRoomDataBuilder.LoadCatalog();
            Assert.That(mirror.Links.Select(l => l.item), Is.EquivalentTo(catalog));
            foreach (var item in catalog)
            {
                var d = mirror.Display(item.id);
                Assert.That(d != null && d.icon != null, Is.True, item.id);
                Assert.That(mirror.IdOf(d), Is.EqualTo(item.id));
                Assert.That(d.displayName, Is.EqualTo(item.displayName), item.id);
                Assert.That(d.kind, Is.EqualTo(item.kind switch
                {
                    ItemKind.Consumable => AliceItemKind.Consumable,
                    ItemKind.Weapon => AliceItemKind.Equipment,
                    _ => AliceItemKind.Keepsake,
                }), item.id);
            }
            Assert.That(mirror.Display(ItemIds.HealPotion).amount, Is.EqualTo(catalog.Single(i => i.id == ItemIds.HealPotion).healAmount), "the text and the effect say the same amount");
        }

        [TestCase(Chapter01SceneBuilder.GameScenePath, false)]
        [TestCase(GiantRoomSceneBuilder.GameScenePath, true)]
        [TestCase("Assets/_Game/Scenes/Levels/Chapter1-1_MagicForest.unity", true)]
        [TestCase("Assets/_Game/Scenes/Dev/CombatTest.unity", true)]
        public void Scene_OneOfficialUi_Linked(string path, bool hasInventory)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var official = All<OfficialUi>(scene).Single();
                Assert.That(PrefabUtility.GetPrefabInstanceStatus(official.gameObject), Is.EqualTo(PrefabInstanceStatus.Connected));
                Assert.That(All<EventSystem>(scene).Length, Is.EqualTo(1));
                Assert.That(official.GetComponent<OfficialCombatHud>().Health, Is.Not.Null);
                Assert.That(official.GetComponent<OfficialInventoryMirror>().Source != null, Is.EqualTo(hasInventory));
                Assert.That(All<OfficialPauseMenu>(scene).Single().isActiveAndEnabled, Is.True);
                foreach (var v in All<DialogueView>(scene)) Assert.That(v.Official, Is.SameAs(official));
                foreach (var v in All<ObjectiveView>(scene)) Assert.That(v.Official, Is.SameAs(official));
                foreach (var v in All<MovementTutorialView>(scene)) Assert.That(v.Official, Is.SameAs(official));
                foreach (var v in All<InteractPromptView>(scene)) Assert.That(v.Official, Is.SameAs(official));
                foreach (var v in All<StageNoticeView>(scene)) Assert.That(v.Official, Is.SameAs(official));
                foreach (var c in All<InventoryController>(scene)) Assert.That(c.View.Official, Is.SameAs(official));
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    }
}
