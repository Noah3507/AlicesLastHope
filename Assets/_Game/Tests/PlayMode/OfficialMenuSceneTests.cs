#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 18-2: 일시 정지 메뉴, 타이틀 복귀와 새 게임, 정식 대사창, 사망 화면을 실제 마력숲·타이틀·초원 씬에서 확인한다(DD-176~DD-180).</summary>
    public sealed class OfficialMenuSceneTests : MagicForestFixture
    {
        OfficialPauseMenu menu;
        OfficialUi official;
        PlayerCombat combat;

        IEnumerator LoadReady()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            GameSessionState.MarkCombatTutorialShown();
            GameSessionState.Inventory.Add(ItemIds.HealPotion, 5);
            yield return LoadForest();
            Bind();
            yield return Frames(5);
        }

        void Bind()
        {
            menu = Object.FindAnyObjectByType<OfficialPauseMenu>();
            official = menu.GetComponent<OfficialUi>();
            combat = player.GetComponent<PlayerCombat>();
            combat.RequireCursorLockForAttack = false;
        }

        // 메뉴는 열린 직후 0.15 s 동안 선택을 받지 않는다(제공된 AliceMenuList)
        static IEnumerator Settle() { yield return new WaitForSecondsRealtime(0.25f); }

        IEnumerator OpenMenu()
        {
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen && GamePause.IsHeldBy(menu), Is.True, menu.LastRefusal);
            yield return Settle();
        }

        void Click(bool down) => InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, down));

        [UnityTest]
        public IEnumerator Escape_InventoryFirst_SubPagesBackToMain_ResumeKeyDoesNotLeak()
        {
            yield return LoadReady();
            var ic = flow.InventoryController;
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen, Is.True, ic.LastRefusal);
            yield return Tap(Key.Escape);
            Assert.That(ic.IsOpen || menu.IsOpen || GamePause.IsPaused, Is.False, "ESC closes the inventory only");

            yield return OpenMenu();
            Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(CursorClaim.IsClaimed, Is.True);
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen, Is.False, "inventory refused behind the menu");
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.That(menu.Current, Is.EqualTo(OfficialPauseMenu.Page.Settings));
            yield return Tap(Key.Escape);
            Assert.That(menu.Current, Is.EqualTo(OfficialPauseMenu.Page.Main));
            Assert.That(GamePause.IsHeldBy(menu), Is.True, "still paused between pages");
            yield return Settle();
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.That(menu.Current, Is.EqualTo(OfficialPauseMenu.Page.Confirm));
            Assert.That(menu.ConfirmLabel.gameObject.activeInHierarchy, Is.True);
            yield return Settle();
            yield return Tap(Key.Enter); // 기본 선택은 취소
            Assert.That(menu.Current, Is.EqualTo(OfficialPauseMenu.Page.Main));
            yield return Settle();
            yield return Tap(Key.UpArrow);
            yield return Tap(Key.UpArrow);

            // Space로 계속하기를 고르고 누른 채로 있어도 점프하지 않는다
            float y = player.transform.position.y;
            Press(Key.Space);
            yield return Frames(20);
            Assert.That(menu.IsOpen || GamePause.IsPaused || CursorClaim.IsClaimed || EscapeKeyClaim.IsClaimed, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(player.transform.position.y, Is.EqualTo(y).Within(0.05f), "no jump from the key that chose the row");
            Release(Key.Space);
            yield return Frames(3);
            Press(Key.Space);
            yield return Frames(12);
            Release(Key.Space);
            Assert.That(player.transform.position.y, Is.GreaterThan(y + 0.1f), "a new press jumps again");
        }

        [UnityTest]
        public IEnumerator Pause_DuringAttackDodgePotion_ContinuesTheSameAction_NoExtraInput()
        {
            yield return LoadReady();
            var health = flow.Health;

            Click(true);
            yield return WaitUntil(() => combat.IsAttacking, 2f, "attack");
            Click(false);
            yield return PauseMidAction(CombatAction.Attack1);

            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            yield return PauseMidAction(CombatAction.Dodge);

            health.TryApplyDamage(new DamageInfo(40, null, player.transform.position, AttackIds.Next()));
            yield return WaitUntil(() => !combat.IsActionActive && health.Current < health.Max, 5f, "hurt and recovered");
            int hp = health.Current, potions = GameSessionState.HeartPotionCount;
            if (GameSessionState.Inventory.QuickSlot(0) != ItemIds.HealPotion) GameSessionState.Inventory.ToggleQuickSlot(ItemIds.HealPotion, 0);
            yield return Tap(Key.Digit1);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Heal), Diag());
            yield return PauseMidAction(CombatAction.Heal, () =>
            {
                Assert.That(health.Current, Is.EqualTo(hp), "no healing while paused");
                Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(potions), "not used while paused");
            });
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(potions - 1), "one potion");
            Assert.That(health.Current, Is.GreaterThan(hp), "healed after resuming");
        }

        IEnumerator PauseMidAction(CombatAction action, Action whilePaused = null)
        {
            yield return Frames(3);
            yield return OpenMenu();
            Assert.That(combat.State, Is.EqualTo(action), "opening the menu keeps the action");
            float at = combat.ActionElapsed;
            Vector3 pos = player.transform.position;
            Click(true); // 메뉴 바깥 클릭과 회피 키
            Press(Key.R);
            yield return Frames(3);
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.That(combat.State, Is.EqualTo(action));
            Assert.That(combat.ActionElapsed, Is.EqualTo(at), "no time passed");
            Assert.That(player.transform.position, Is.EqualTo(pos));
            whilePaused?.Invoke();
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen, Is.False);
            Assert.That(combat.State, Is.EqualTo(action), "resumes the same action");
            yield return WaitUntil(() => !combat.IsActionActive, 5f, action + " ends");
            yield return Frames(20);
            Assert.That(combat.State, Is.EqualTo(CombatAction.None), "held click and key from the menu start nothing");
            Click(false);
            Release(Key.R);
            yield return Frames(3);
        }

        [UnityTest]
        public IEnumerator GameplayDialogue_PausesWithTheGame_OfficialBoxShowsTheSameText()
        {
            yield return LoadReady();
            var lines = new List<string>();
            runner.LineStarted += (s, i) => lines.Add(s.lines[i].displayText);
            yield return EnterEncounter(flow.Encounters[0]);
            yield return WaitUntil(() => runner.IsPlaying && runner.VisibleCharacters > 2, 10f, "encounter line");
            Assert.That(official.DialogueShown, Is.True);
            Assert.That(official.DialogueText.Replace('\n', ' '), Is.EqualTo(lines[^1]));
            Assert.That(runner.View.GetComponent<CanvasGroup>().alpha, Is.Zero, "the earlier dialogue box is not drawn");
            yield return OpenMenu();
            int line = runner.LineIndex, chars = runner.VisibleCharacters;
            yield return new WaitForSecondsRealtime(3f);
            Assert.That((runner.IsPlaying, runner.LineIndex, runner.VisibleCharacters), Is.EqualTo((true, line, chars)), "typing and auto advance stopped");
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "line ends after resuming");
            yield return Frames(2);
            Assert.That(official.DialogueShown, Is.False);
        }

        [UnityTest]
        public IEnumerator Refused_InBlackoutCutsceneDeath_DeathScreenShown_ClearedAfterRestart()
        {
            yield return LoadReady();
            hud.ScreenFader.SetAlpha(1f);
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen, Is.False, "blackout");
            hud.ScreenFader.SetAlpha(0f);
            StandIn(flow.FinaleZone);
            yield return WaitUntil(() => flow.Cutscenes.IsRunning, 5f, "finale cutscene");
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen || GamePause.IsPaused, Is.False, "cutscene");
            // Step 19-2: 입구 연출 뒤에는 경기장을 불러온다. 불러오기 실패 안내 화면에서도 메뉴가 열리지 않아야 한다.
            director.SceneLoaderForTests = _ => null;
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Restart failed"));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Restart failed"));
            yield return WaitUntil(() => flow.WaitingForArenaRetry, 60f, "arena load retry screen", () => { if (Time.frameCount % 20 == 0) Press(Key.Space); else if (Time.frameCount % 20 == 5) Release(Key.Space); });
            Release(Key.Space);
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen, Is.False, "retry screen");
        }

        [UnityTest]
        public IEnumerator Death_ShowsOfficialScreen_MenuCloses_RestartsAtCheckpoint_KeepsItems()
        {
            yield return LoadReady();
            var death = official.GetComponent<OfficialDeathScreen>();
            Assert.That(official.Ui.death.gameObject.activeSelf, Is.False, "hidden in normal play");
            GameSessionState.Inventory.AddChrono(30);
            yield return OpenMenu();
            flow.Health.Kill();
            yield return Frames(3);
            Assert.That(menu.IsOpen || GamePause.IsPaused, Is.False, "death closes the menu: " + menu.LastRefusal);
            yield return WaitUntil(() => death.Shown, 10f, "death screen");
            yield return Frames(3);
            Assert.That(official.Ui.death.gameObject.activeInHierarchy && !official.Ui.hud.Shown, Is.True, "HUD hidden behind the death screen");
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen, Is.False, "dead");
            int before = loads;
            yield return WaitUntil(() => loads > before, 90f, "restart");
            yield return WaitFreeControl();
            Bind();
            yield return Frames(5);
            Assert.That(loads, Is.EqualTo(before + 1), "restarted once");
            Assert.That(flow.Health.Current, Is.EqualTo(flow.Health.Max));
            Assert.That(official.Ui.death.gameObject.activeSelf, Is.False);
            Assert.That(official.Ui.hud.Shown, Is.True);
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono), Is.EqualTo((5, 30)), "kept");
        }

        [UnityTest]
        public IEnumerator ReturnToTitle_RefusalRecovers_ThenTitle_NewGameStartsFreshMeadowOnce()
        {
            yield return LoadReady();
            // 로드가 시작되지 못하면 메뉴로 돌아온다
            director.SceneLoaderForTests = _ => null;
            LogAssert.ignoreFailingMessages = true;
            yield return OpenMenu();
            yield return ChooseReturn();
            yield return WaitUntil(() => menu.Current == OfficialPauseMenu.Page.Main, 15f, "back to the menu after a failed load");
            LogAssert.ignoreFailingMessages = false;
            Assert.That(GamePause.IsHeldBy(menu), Is.True);
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 10f, "control back after a failed load");
            Assert.That(menu.IsOpen || GamePause.IsPaused, Is.False);
            director.SceneLoaderForTests = null;

            int serial = GameSessionState.SessionSerial, titles = 0, meadows = meadowLoads;
            void OnLoaded(Scene s, LoadSceneMode _) { if (s.path == OfficialPauseMenu.TitleScenePath) titles++; }
            SceneManager.sceneLoaded += OnLoaded;
            try
            {
                yield return OpenMenu();
                yield return ChooseReturn();
                yield return Tap(Key.Enter);
                yield return Tap(Key.Escape);
                Assert.That(titles > 0 || GamePause.IsPaused, Is.True, "the game stays stopped until the title is loaded");
                yield return WaitUntil(() => titles > 0, 60f, "title");
                yield return Settle();
                Assert.That(titles, Is.EqualTo(1));
            }
            finally { SceneManager.sceneLoaded -= OnLoaded; }

            Assert.That(GamePause.IsPaused || Time.timeScale != 1f, Is.False);
            Assert.That(CursorClaim.IsClaimed, Is.True, "cursor for the title");
            Assert.That(Object.FindAnyObjectByType<PlayerController>() == null && Object.FindAnyObjectByType<Chapter0Director>() == null && Object.FindAnyObjectByType<EncounterEnemy>() == null, Is.True, "no gameplay objects in the title");
            Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            var title = Object.FindAnyObjectByType<OfficialTitleScreen>();
            var list = Object.FindAnyObjectByType<OfficialUi>().Ui.titleMenu.menu;

            // 이어하기는 키보드로도 마우스로도 고를 수 없다
            Assert.That(title.Selected, Is.EqualTo(1));
            for (int i = 0; i < 4; i++)
            {
                yield return Tap(Key.DownArrow);
                Assert.That(title.Selected, Is.Not.Zero);
            }
            list.rows[0].GetComponent<AliceUISystem.AliceMenuRow>().OnPointerClick(new PointerEventData(EventSystem.current));
            yield return Frames(2);
            Assert.That(title.Selected, Is.Not.Zero);
            Assert.That(title.IsStarting, Is.False);

            // 로드 실패는 세션을 지우지 않는다
            title.SceneLoaderForTests = _ => null;
            Assert.That(title.StartNewGame(), Is.False);
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial));
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(5));
            title.SceneLoaderForTests = null;

            Assert.That(title.StartNewGame(), Is.True);
            Assert.That(title.StartNewGame(), Is.False, "no second load");
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial + 1));
            Assert.That(GameSessionState.OpeningSeen || GameSessionState.CombatUnlocked || GameSessionState.ForestNpcMet || GameSessionState.HasCarriedInventory || GameSessionState.InventoryUnlocked, Is.False);
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono, GameSessionState.ForestCheckpoint, GameSessionState.ForestClearedEncounters.Count), Is.EqualTo((0, 0, string.Empty, 0)));
            yield return WaitUntil(() => meadowLoads > meadows, 90f, "meadow");
            var meadowRunner = Object.FindAnyObjectByType<DialogueRunner>();
            yield return WaitUntil(() => meadowRunner.IsPlaying && meadowRunner.VisibleCharacters > 0, 20f, "opening");
            Assert.That(meadowRunner.View.Official.DialogueShown, Is.True, "opening text over the black screen");
            yield return Tap(Key.Escape);
            Assert.That(Object.FindAnyObjectByType<OfficialPauseMenu>().IsOpen, Is.False, "opening cannot be paused");
            Assert.That(meadowLoads, Is.EqualTo(meadows + 1));
        }

        IEnumerator ChooseReturn()
        {
            yield return Tap(Key.UpArrow); // 계속하기 → 맨 아래(타이틀로)
            yield return Tap(Key.Enter);
            Assert.That(menu.Current, Is.EqualTo(OfficialPauseMenu.Page.Confirm));
            yield return Settle();
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
        }

        [UnityTest]
        public IEnumerator Settings_ArrowClicks_FollowTheDrawnArrows_InPauseMenuAndTitle()
        {
            var keys = new[] { GameSettings.VolumeKey, GameSettings.LookKey };
            var before = keys.Select(k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetFloat(k) : (float?)null).ToArray();
            try
            {
                yield return LoadReady();
                yield return OpenMenu();
                yield return Keys(Key.DownArrow, Key.Enter);
                yield return ClickArrows(official.Ui.pauseMenu.menu, "pause");

                yield return SceneManager.LoadSceneAsync(OfficialPauseMenu.TitleScenePath);
                yield return Keys(Key.DownArrow, Key.Enter);
                yield return ClickArrows(Object.FindAnyObjectByType<OfficialUi>().Ui.titleMenu.menu, "title");
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (before[i].HasValue) PlayerPrefs.SetFloat(keys[i], before[i].Value);
                    else PlayerPrefs.DeleteKey(keys[i]);
                PlayerPrefs.Save();
                GameSettings.ApplyVolume();
            }
        }

        /// <summary>두 설정 줄에서 그려진 화살표를 실제 마우스로 누른다. 이름을 누르면 바뀌지 않고, 키보드는 그대로다.</summary>
        IEnumerator ClickArrows(AliceUISystem.AliceMenuList list, string where)
        {
            yield return Settle();
            GameSettings.StepVolume(-99);
            GameSettings.StepVolume(5);
            GameSettings.StepLook(-99);
            GameSettings.StepLook(8);
            for (int row = 0; row < 2; row++)
            {
                Func<float> value = row == 0 ? () => GameSettings.Volume : () => GameSettings.Look;
                var label = list.rows[row];
                float start = value();
                foreach (var (target, step) in new[] { ('‹', -1), ('‹', -1), ('›', 1), ('›', 1), ('›', 1), (label.text[0], 0) })
                {
                    float expected = value() + step * GameSettings.Step;
                    yield return ClickAt(GlyphCenter(label, target, null));
                    Assert.That(value(), Is.EqualTo(expected).Within(0.001f), $"{where} row {row} '{target}' {label.text}");
                    Assert.That(label.text, Does.Contain($"‹ {Mathf.RoundToInt(expected * 100f)} ›"));
                }
                Assert.That(value(), Is.EqualTo(start + GameSettings.Step).Within(0.001f));
                Assert.That(list.Index, Is.EqualTo(row));
                yield return Tap(Key.LeftArrow);
                Assert.That(value(), Is.EqualTo(start).Within(0.001f), "left key");
                yield return Tap(Key.RightArrow);
                yield return Tap(Key.Enter);
                Assert.That(value(), Is.EqualTo(start + 2 * GameSettings.Step).Within(0.001f), "right key and Enter");
            }
        }

        IEnumerator ClickAt(Vector2 at)
        {
            foreach (bool down in new[] { false, true, false })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left, down));
                yield return Frames(2);
            }
        }

        /// <summary>그려진 글자의 가운데(화면 좌표).</summary>
        static Vector2 GlyphCenter(TMPro.TMP_Text label, char c, Camera cam)
        {
            label.ForceMeshUpdate();
            var g = label.textInfo.characterInfo.Take(label.textInfo.characterCount).First(x => x.character == c);
            return RectTransformUtility.WorldToScreenPoint(cam, label.transform.TransformPoint((g.bottomLeft + g.topRight) * 0.5f));
        }

        static void CheckArrows(AliceUISystem.AliceMenuList list, Camera cam, string where, List<string> problems)
        {
            for (int row = 0; row < 2; row++)
            {
                var label = list.rows[row];
                foreach (var (c, want) in new[] { ('‹', -1), ('›', 1), (label.text[0], 0) })
                {
                    var at = GlyphCenter(label, c, cam);
                    int got = OfficialMenu.ArrowAt(label, at, cam);
                    if (got != want) problems.Add($"{where} row {row} '{c}': direction {got}");
                    if (!RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, at, cam)) problems.Add($"{where} row {row} '{c}' is outside the clickable row");
                }
            }
        }

        [UnityTest]
        public IEnumerator Layout_FourResolutions_MenuDialogueDeathTitle()
        {
            yield return LoadReady();
            var ui = official.Ui;
            var longest = AllLines().OrderByDescending(l => l.displayText.Length).First();
            var problems = new List<string>();
            yield return Capture(problems, new (string, Func<Transform>, Func<IEnumerator>)[]
            {
                ("dialogue", () => ui.dialogue.transform, () => ShowLine(longest.speakerDisplayName, longest.displayText, true)),
                ("dialogue_short", () => ui.dialogue.transform, () => ShowLine("앨리스", "토끼야!", false)),
                ("dialogue_all", () => ui.dialogue.transform, () => ShowEveryLine(problems)),
                ("pause", () => ui.pauseMenu.transform, () => { hud.DialogueView.Hide(); official.GetComponent<OfficialCombatHud>().enabled = true; return OpenMenu(); }),
                ("settings", () => ui.pauseMenu.transform, () => Keys(Key.DownArrow, Key.Enter)),
                ("confirm", () => ui.pauseMenu.transform, () => Keys(Key.Escape, Key.DownArrow, Key.Enter)),
                ("death", () => ui.death.transform, ShowDeath),
                ("after", () => ui.hud.transform, HideDeath),
            });

            yield return SceneManager.LoadSceneAsync(OfficialPauseMenu.TitleScenePath);
            yield return Settle();
            var title = Object.FindAnyObjectByType<OfficialTitleScreen>();
            var tui = Object.FindAnyObjectByType<OfficialUi>().Ui;
            yield return Capture(problems, new (string, Func<Transform>, Func<IEnumerator>)[]
            {
                ("title", () => tui.titleMenu.transform, () => Keys()),
                ("title_settings", () => tui.titleMenu.transform, () => Keys(Key.DownArrow, Key.Enter)),
                ("title_back", () => tui.titleMenu.transform, () => Keys(Key.Escape, Key.UpArrow)),
            });
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        static IEnumerable<DialogueLine> AllLines() => UnityEditor.AssetDatabase.FindAssets("t:DialogueSequence", new[] { "Assets/_Game/Data/Dialogue" })
            .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<DialogueSequence>(UnityEditor.AssetDatabase.GUIDToAssetPath(g))).SelectMany(s => s.lines);

        IEnumerator ShowLine(string who, string text, bool hint)
        {
            official.GetComponent<OfficialCombatHud>().enabled = false; // 직접 넘기는 줄은 컷씬에만 있고, 컷씬에서는 전투 HUD가 숨는다
            hud.DialogueView.ShowLine(who, text, true, hint);
            hud.DialogueView.SetVisibleCharacters(text.Length);
            hud.DialogueView.SetLineComplete(true);
            Assert.That(official.DialogueText.Replace('\n', ' '), Is.EqualTo(text));
            yield break;
        }

        /// <summary>실제 대사 전부: 원문과 같고, 정식 글꼴에 글자가 있고, 두 줄 안에 들어간다.</summary>
        IEnumerator ShowEveryLine(List<string> problems)
        {
            foreach (var l in AllLines())
            {
                yield return ShowLine(l.speakerDisplayName, l.displayText, false);
                var label = official.Ui.dialogue.line;
                label.ForceMeshUpdate();
                if (label.textInfo.lineCount > 2 || label.isTextTruncated) problems.Add($"'{l.displayText}' takes {label.textInfo.lineCount} lines");
                foreach (var c in l.displayText + l.speakerDisplayName)
                    if (!char.IsWhiteSpace(c) && !label.font.HasCharacter(c, true, true)) problems.Add($"no glyph for '{c}' in '{l.displayText}'");
            }
        }

        IEnumerator Keys(params Key[] keys)
        {
            foreach (var k in keys) { yield return Settle(); yield return Tap(k); }
        }

        IEnumerator ShowDeath()
        {
            yield return Keys(Key.Escape, Key.Escape);
            Assert.That(menu.IsOpen, Is.False);
            official.Ui.SetHudVisible(false); // 실제 사망과 같은 화면
            official.Ui.death.Show();
        }

        IEnumerator HideDeath()
        {
            official.Ui.death.Hide(true);
            official.Ui.SetHudVisible(true);
            yield break;
        }

        /// <summary>네 해상도로 그려 화면 밖·잘림·빠진 글자를 보고 검토용 PNG를 남긴다.</summary>
        static IEnumerator Capture(List<string> problems, (string name, Func<Transform> root, Func<IEnumerator> show)[] pages)
        {
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../_Verification/Step18_2/shots"));
            System.IO.Directory.CreateDirectory(dir);
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
            var main = Camera.main;
            var cam = new GameObject("Test_CaptureCamera").AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.cullingMask = -1;
            cam.enabled = false;
            try
            {
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
                foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (1024, 768), (2560, 1080) })
                {
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                    yield return Frames(3);
                    foreach (var (name, root, show) in pages)
                    {
                        yield return show();
                        yield return new WaitForSecondsRealtime(0.6f);
                        OfficialUiSceneTests.Check(root(), cam, $"{name} {w}x{h}", problems);
                        if (name.EndsWith("settings")) CheckArrows(root().GetComponentInChildren<AliceUISystem.AliceMenuList>(), cam, $"{name} {w}x{h}", problems);
                        OfficialUiSceneTests.Save(cam, rt, $"{dir}/{name}_{w}x{h}.png");
                    }
                    cam.targetTexture = null;
                    rt.Release();
                    Object.Destroy(rt);
                }
            }
            finally
            {
                foreach (var c in canvases) if (c != null) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
                if (cam != null) Object.Destroy(cam.gameObject);
            }
        }
    }
}
#endif
