#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 15 정식 인벤토리·물약·퀵슬롯·크로노를 실제 마력숲 플레이 씬에서 가상 키보드·마우스로 확인한다(DD-138~DD-143).
    /// </summary>
    public sealed class MagicForestInventoryTests : MagicForestFixture
    {
        const string Potion = ItemIds.HealPotion;

        InventoryController ic;
        AliceUISystem.AliceUI ui;
        PlayerCombat combat;
        static InventoryModel Session => GameSessionState.Inventory;

        IEnumerator LoadReady(int potions)
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            if (potions > 0) Session.Add(Potion, potions);
            yield return LoadForest();
            Bind();
            yield return Frames(5);
        }

        void Bind()
        {
            ic = flow.InventoryController;
            ui = ic.View.Official.Ui;
            combat = player.GetComponent<PlayerCombat>();
            combat.RequireCursorLockForAttack = false;
        }

        void Damage(int amount) =>
            Assert.That(flow.Health.TryApplyDamage(new DamageInfo(amount, flow.gameObject, player.transform.position + Vector3.forward, AttackIds.Next(), 0f)), Is.EqualTo(DamageResult.Applied));

        IEnumerator Settle() => WaitUntil(() => !combat.IsActionActive && !flow.Health.IsHitInvulnerable, 10f, "hit reaction over");

        IEnumerator OpenByKey()
        {
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen && ic.View.IsVisible, Is.True, "I opens: " + ic.InputDiag);
            Assert.That(GamePause.IsPaused && Time.timeScale == 0f, Is.True, "the open inventory pauses the game");
        }

        string SlotId(int i) => ic.View.Official.Items.IdOf(ui.hotkeys[i].Item);
        string SlotCount(int i) => ui.hotkeys[i].count.gameObject.activeSelf ? ui.hotkeys[i].count.text : string.Empty;

        Vector2 CenterOf(string id)
        {
            var slot = ic.View.Screen.slots.Single(s => s.Item != null && ic.View.Official.Items.IdOf(s.Item) == id);
            return CenterOf((RectTransform)slot.transform);
        }

        static Vector2 CenterOf(RectTransform rt)
        {
            Canvas.ForceUpdateCanvases();
            return RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
        }

        IEnumerator ClickAt(Vector2 at)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return null;
        }

        static string PointerDiag(Vector2 at)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = at }, hits);
            var m = (UnityEngine.InputSystem.UI.InputSystemUIInputModule)es.currentInputModule;
            return $"at={at} screen={Screen.width}x{Screen.height} focused={es.isFocused} lock={Cursor.lockState} module={(m != null ? $"{m.point?.action?.enabled}/{m.point?.action?.ReadValue<Vector2>()} last={m.GetLastRaycastResult(Pointer.current != null ? Pointer.current.deviceId : 0).gameObject}" : "none")} hits=[{string.Join(",", hits.Select(h => h.gameObject.name))}]";
        }

        /// <summary>마시는 중인지 확인하고 끝날 때까지 기다린다: 0.70초에 회복과 1개 차감이 같은 프레임에 일어난다.</summary>
        IEnumerator DrinkToEnd(string how)
        {
            int hp = flow.Health.Current, count = Session.CountOf(Potion);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Heal), how + ": " + combat.LastRejectReason);
            Assert.That(combat.Visual.state, Is.EqualTo(CombatStates.Heal), how);
            Assert.That(ic.IsOpen, Is.False, how);
            float before = combat.ActionElapsed;
            while (combat.State == CombatAction.Heal && combat.ItemHealPending)
            {
                Assert.That(flow.Health.Current == hp && Session.CountOf(Potion) == count, Is.True, how + ": nothing before the heal time");
                before = combat.ActionElapsed;
                yield return null;
            }
            Assert.That(combat.State, Is.EqualTo(CombatAction.Heal), how + ": still drinking when it applies");
            Assert.That(before < 0.70f && combat.ActionElapsed >= 0.70f, Is.True, $"{how}: applied between {before:F3} and {combat.ActionElapsed:F3}");
            Assert.That(flow.Health.Current, Is.EqualTo(Mathf.Min(flow.Health.Max, hp + 40)), how);
            Assert.That(Session.CountOf(Potion), Is.EqualTo(count - 1), how);
            yield return WaitUntil(() => combat.State == CombatAction.None, 3f, how + " end");
        }

        // ------------------------------------------------------------------ 열기·커서·클릭·사용·등록

        [UnityTest]
        public IEnumerator I_Esc_Modifiers_Pause_Mouse_Keyboard_Use_Digits()
        {
            yield return LoadReady(5);
            Assert.That(hpHud.Visible, Is.True);
            Assert.That((SlotId(0), SlotCount(0), hpHud.ChronoText), Is.EqualTo((Potion, "5", "0")));

            foreach (var mod in new[] { Key.LeftAlt, Key.LeftCtrl })
            {
                Press(mod);
                yield return null;
                yield return Tap(Key.I);
                Release(mod);
                yield return Frames(3);
                Assert.That(ic.IsOpen, Is.False, mod + "+I ignored");
            }
            yield return Tap(Key.Tab);
            Assert.That(ic.IsOpen, Is.False, "Tab no longer opens (Step 18-1)");

            Damage(75);
            yield return Settle();
            yield return OpenByKey();
            Assert.That(CursorClaim.IsClaimed && EscapeKeyClaim.IsClaimed && gate.IsBlocked && GamePause.IsHeldBy(ic), Is.True);
            Assert.That(ui.hud.Shown, Is.False, "full screen menu hides the HUD");
            Assert.That(ic.SelectedId == Potion && ic.View.SelectedId == Potion, Is.True);

            // 빈 곳 클릭: 커서가 다시 잠기지 않고 선택도 그대로다
            yield return ClickAt(new Vector2(Screen.width * 0.98f, Screen.height * 0.98f));
            Assert.That(CursorClaim.IsClaimed && !CursorClaim.IsFreeThisFrame, Is.True);
            Assert.That(Cursor.lockState, Is.Not.EqualTo(CursorLockMode.Locked), "click does not lock the cursor");
            Assert.That(ic.IsOpen && ic.SelectedId == Potion && !combat.IsActionActive, Is.True, "no attack from the click");

            // 마우스: 클릭은 고르기만 한다. 두 번 눌러도 쓰지 않는다. 단축 칸 클릭 = 등록·이동
            yield return ClickAt(CenterOf(TeaspoonId));
            Assert.That(ic.SelectedId, Is.EqualTo(TeaspoonId), "mouse click: " + PointerDiag(CenterOf(TeaspoonId)));
            Vector2 at = CenterOf(Potion);
            yield return ClickAt(at);
            yield return ClickAt(at);
            Assert.That(ic.SelectedId, Is.EqualTo(Potion));
            Assert.That(ic.IsOpen && Session.CountOf(Potion) == 5, Is.True, "double click never uses (Step 18-1)");
            yield return ClickAt(CenterOf((RectTransform)ic.View.Screen.hotSlots[2].transform));
            Assert.That(Session.SlotOf(Potion), Is.EqualTo(2), "hot slot click moves the registration");
            yield return ClickAt(CenterOf((RectTransform)ic.View.Screen.hotSlots[0].transform));
            Assert.That(Session.SlotOf(Potion), Is.Zero);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero });
            yield return null;

            // 키보드 선택: D·A, 방향키(한 번 눌러 한 칸)
            yield return Tap(Key.D);
            Assert.That(ic.SelectedId, Is.EqualTo(TeaspoonId));
            yield return Tap(Key.RightArrow);
            Assert.That(ic.SelectedId, Is.EqualTo(RulerId));
            yield return Tap(Key.A);
            yield return Tap(Key.LeftArrow);
            Assert.That(ic.SelectedId, Is.EqualTo(Potion));

            // Enter로 사용: 닫히고, 시간·커서·입력이 돌아온 뒤 0.70초에 회복·차감
            yield return Tap(Key.Enter);
            Assert.That(ic.IsOpen || CursorClaim.IsClaimed || EscapeKeyClaim.IsClaimed || gate.IsBlocked || GamePause.IsPaused, Is.False, "use closes and gives everything back");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return DrinkToEnd("Enter");
            Assert.That(SlotCount(0), Is.EqualTo("4"), "HUD follows");
            Assert.That(hpHud.TargetRatio, Is.EqualTo(flow.Health.Current / (float)flow.Health.Max).Within(0.001f));
            yield return WaitUntil(() => Mathf.Abs(hpHud.FillRatio - hpHud.TargetRatio) < 0.01f, 5f, "HP bar fills up");

            // F: 남은 만큼만 회복, 최대 체력에서는 닫지도 소비하지도 않고 이유 표시
            yield return OpenByKey();
            yield return Tap(Key.F);
            yield return DrinkToEnd("F");
            Assert.That(flow.Health.Current, Is.EqualTo(flow.Health.Max));
            Assert.That(Session.CountOf(Potion), Is.EqualTo(3));
            yield return OpenByKey();
            yield return Tap(Key.F);
            Assert.That(ic.IsOpen && !combat.IsActionActive, Is.True, "full HP keeps the inventory open");
            Assert.That(Session.CountOf(Potion), Is.EqualTo(3), "full HP: nothing used");
            Assert.That(ic.View.FailureText, Is.EqualTo(ItemUseTexts.FullHealth));
            Assert.That(ic.View.Screen.tipText.text == ItemUseTexts.FullHealth && ic.View.Screen.tip.Shown, Is.True, "reason on the help line");

            // 숫자키: 이동 → 해제 → 등록. 등록할 수 없는 것은 거부
            yield return Tap(Key.Digit2);
            Assert.That(Session.SlotOf(Potion), Is.EqualTo(1));
            Assert.That(SlotId(1) == Potion && SlotId(0) == null, Is.True);
            yield return Tap(Key.Digit2);
            Assert.That(Session.SlotOf(Potion), Is.EqualTo(-1));
            yield return Tap(Key.Digit1);
            Assert.That(Session.SlotOf(Potion), Is.Zero);
            Assert.That(Session.CountOf(Potion), Is.EqualTo(3), "digits never use items while open");
            yield return Tap(Key.D);
            yield return Tap(Key.Digit3);
            Assert.That(ic.View.FailureText, Is.EqualTo(ItemUseTexts.PotionOnly));

            // 빈 분류에서는 고른 것이 없다: F·숫자키가 아무것도 하지 않는다
            int kept = Session.CountOf(Potion);
            for (int i = 0; i < 4 && ic.View.Screen.Current != null; i++) yield return Tap(Key.E);
            yield return Tap(Key.F);
            Assert.That(ic.IsOpen && Session.CountOf(Potion) == kept, Is.True);
            while (ic.View.Screen.Tab != 0) yield return Tap(Key.Q);
            yield return Tap(Key.D);

            yield return Tap(Key.Escape);
            Assert.That(ic.IsOpen || CursorClaim.IsClaimed || EscapeKeyClaim.IsClaimed || gate.IsBlocked || GamePause.IsPaused, Is.False, "ESC closes and gives everything back");
            yield return Frames(3);
            yield return OpenByKey();
            Assert.That(ic.SelectedId == TeaspoonId && ic.View.SelectedId == TeaspoonId, Is.True, "last selection kept");
            Assert.That(ic.View.FailureText, Is.Empty, "old failure message does not come back");
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen || Time.timeScale != 1f, Is.False, "I closes");
        }

        [UnityTest]
        public IEnumerator Close_HeldKeysNeedRelease_QuickSlotUse_CtrlShiftDigit_NoUse()
        {
            yield return LoadReady(3);
            Damage(60);
            yield return Settle();
            yield return OpenByKey();
            yield return Tap(Key.Digit1); // 해제. 다음에 누르고 있을 1이 다시 등록한다
            Press(Key.W, Key.Digit1);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return Frames(3);
            Assert.That(ic.IsOpen && Session.SlotOf(Potion) == 0, Is.True);
            int potions = Session.CountOf(Potion), hp = flow.Health.Current;
            Vector3 from = player.transform.position;
            Press(Key.I);
            yield return null;
            Release(Key.I);
            yield return Frames(20);
            Assert.That(ic.IsOpen, Is.False);
            Vector3 moved = player.transform.position - from; moved.y = 0f;
            Assert.That(moved.magnitude, Is.LessThan(0.05f), "W held through the close does not move");
            Assert.That(combat.IsActionActive, Is.False, "held click does not attack");
            Assert.That(reader.MoveReleaseRequired, Is.True);
            float yaw = player.FacingYaw;
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            Assert.That(combat.Visual.state, Is.EqualTo(CombatStates.DodgeB), "W held through the close does not steer the dodge");
            Assert.That(Mathf.DeltaAngle(yaw, player.FacingYaw), Is.EqualTo(0f).Within(1f));
            yield return WaitUntil(() => !combat.IsActionActive, 5f, "dodge end");
            yield return Frames(5);
            from = player.transform.position;
            Assert.That(Session.CountOf(Potion) == potions && flow.Health.Current == hp, Is.True, "held 1 does not use a potion");
            Release(Key.W, Key.Digit1);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Frames(2);
            Press(Key.W);
            yield return Frames(20);
            moved = player.transform.position - from; moved.y = 0f;
            Assert.That(moved.magnitude, Is.GreaterThan(0.1f), "pressing W again moves");
            Release(Key.W);
            yield return Frames(20);

            Press(Key.LeftCtrl, Key.LeftShift);
            yield return null;
            yield return Tap(Key.Digit1);
            Release(Key.LeftCtrl, Key.LeftShift);
            yield return Frames(2);
            Assert.That(Session.CountOf(Potion), Is.EqualTo(potions), "Ctrl+Shift+1 is a dev shortcut, not a potion");

            yield return Tap(Key.Digit1);
            yield return DrinkToEnd("quick slot, last refusal " + player.GetComponent<PlayerItemUse>().LastRefusal);
            Assert.That(Session.CountOf(Potion), Is.EqualTo(potions - 1));
            Assert.That(SlotCount(0), Is.EqualTo((potions - 1).ToString()));
            yield return Tap(Key.Digit3);
            Assert.That(Session.CountOf(Potion) == potions - 1 && !combat.IsActionActive, Is.True, "empty slot does nothing");
        }

        // ------------------------------------------------------------------ 마시는 행동(DD-145)

        [UnityTest]
        public IEnumerator Drink_RepeatInput_HitBefore_HitAfter_Block_StunInInventory_HeldF_DevDemo_DeathAndRestart()
        {
            yield return LoadReady(5);
            Damage(75);
            yield return Settle();

            // 마시는 동안의 숫자키·공격·회피·Tab·F는 모두 무시하고 한 번만 회복·차감한다
            yield return Tap(Key.Digit1);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Heal), combat.LastRejectReason);
            Vector3 from = player.transform.position;
            Press(Key.W);
            for (int i = 0; combat.State == CombatAction.Heal && i < 200; i++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return Tap(Key.Digit1);
                InputSystem.QueueStateEvent(mouse, new MouseState());
                if (combat.State != CombatAction.Heal || combat.ActionElapsed > 0.9f) break; // 끝난 뒤의 새 입력이 되지 않게
                yield return Tap(Key.R);
                yield return Tap(Key.I);
                yield return Tap(Key.F);
                Assert.That(ic.IsOpen, Is.False, "no inventory while drinking");
            }
            Vector3 moved = player.transform.position - from; moved.y = 0f;
            Assert.That(moved.magnitude, Is.LessThan(0.05f), "no walking while drinking");
            yield return WaitUntil(() => combat.State != CombatAction.Heal, 3f, "drink end");
            Assert.That((combat.LastEndedAction, combat.LastEndReason), Is.EqualTo((CombatAction.Heal, CombatEndReason.Completed)));
            yield return Frames(20);
            moved = player.transform.position - from; moved.y = 0f;
            Assert.That(moved.magnitude, Is.GreaterThan(0.1f), "walks again after drinking");
            Release(Key.W);
            yield return Settle();
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((65, 4)), "one heal, one potion");

            // 0.70초 전 피격: 취소, 회복·차감 없음. 누르고 있는 동안 칸이 눌린 모양이다
            Press(Key.Digit1);
            yield return Frames(3);
            Assert.That(combat.ItemHealPending && hpHud.SlotShowsPressed(0), Is.True, "pressed frame while the key is held");
            Release(Key.Digit1);
            yield return Frames(3);
            Assert.That(hpHud.SlotShowsPressed(0), Is.False);
            yield return WaitUntil(() => combat.ActionElapsed > 0.3f, 3f, "mid drink");
            Assert.That(combat.ItemHealPending, Is.True);
            Damage(5);
            yield return null;
            Assert.That(combat.State == CombatAction.HitStun && !combat.ItemHealPending, Is.True);
            yield return new WaitForSeconds(1f);
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((60, 4)), "hit before the heal time");

            // 입력 제한(컷씬 등)으로 취소: 회복·차감 없음
            yield return Settle();
            yield return Tap(Key.Digit1);
            Assert.That(combat.ItemHealPending, Is.True, combat.LastRejectReason);
            gate.Block(this);
            yield return new WaitForSeconds(0.9f);
            gate.Unblock(this);
            Assert.That(combat.State == CombatAction.None && !combat.ItemHealPending, Is.True);
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((60, 4)), "blocked before the heal time");

            // 순간 이동(낙하 복구 등)으로 취소
            yield return Frames(3);
            yield return Tap(Key.Digit1);
            Assert.That(combat.ItemHealPending, Is.True, combat.LastRejectReason);
            player.Teleport(player.transform.position, player.FacingYaw);
            Assert.That(combat.State == CombatAction.None && !combat.ItemHealPending, Is.True);
            yield return new WaitForSeconds(0.9f);
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((60, 4)), "teleported before the heal time");

            // 0.70초 뒤 피격: 회복과 차감 유지
            yield return Frames(3);
            yield return Tap(Key.Digit1);
            yield return WaitUntil(() => !combat.ItemHealPending, 3f, "applied");
            Assert.That(combat.State, Is.EqualTo(CombatAction.Heal));
            Damage(50);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            yield return Settle();
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((50, 3)), "hit after the heal time");

            // 인벤토리: 경직 중 사용은 닫지 않고 이유 표시(멈춘 동안에는 경직도 흐르지 않는다). 닫고 경직이 끝난 뒤 F·1·R·W를 누른 채 닫혀도 한 번만 쓴다
            yield return OpenByKey();
            Damage(5);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            yield return Tap(Key.F);
            Assert.That(ic.IsOpen, Is.True, "hit stun keeps the inventory open");
            Assert.That(ic.View.FailureText, Is.EqualTo(ItemUseTexts.NotNow));
            Assert.That(Session.CountOf(Potion), Is.EqualTo(3));
            yield return Tap(Key.Escape);
            yield return Settle();
            yield return OpenByKey();
            from = player.transform.position;
            Press(Key.F, Key.Digit1, Key.R, Key.W);
            yield return Frames(2);
            yield return DrinkToEnd("held keys");
            yield return Frames(10);
            Assert.That(combat.IsActionActive || ic.IsOpen, Is.False, "held keys do nothing more");
            moved = player.transform.position - from; moved.y = 0f;
            Assert.That(moved.magnitude, Is.LessThan(0.05f), "held W does not walk");
            Release(Key.F, Key.Digit1, Key.R, Key.W);
            yield return Frames(2);
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((85, 2)));

            // 개발 시연은 물약을 쓰지 않는다
            Assert.That(combat.TryStartHealDemo(), Is.True, combat.LastRejectReason);
            Assert.That(combat.ItemHealPending, Is.False);
            yield return WaitUntil(() => combat.State == CombatAction.None, 3f, "demo end");
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((100, 2)), "the dev demo never consumes");

            // 마시다가 사망 → 재시작: 회복·차감이 남지 않는다
            Damage(50);
            yield return Settle();
            yield return Tap(Key.Digit1);
            Assert.That(combat.ItemHealPending, Is.True, combat.LastRejectReason);
            int before = loads;
            Assert.That(flow.Health.Kill(flow.gameObject), Is.True);
            Assert.That(combat.IsDead && !combat.ItemHealPending, Is.True);
            yield return new WaitForSeconds(1f);
            Assert.That(flow.Health.Current == 0 && Session.CountOf(Potion) == 2, Is.True, "nothing after death");
            yield return WaitUntil(() => loads > before, 90f, "restart after death");
            yield return WaitFreeControl();
            Bind();
            yield return new WaitForSeconds(1f);
            Assert.That(combat.State == CombatAction.None && !combat.ItemHealPending, Is.True);
            Assert.That((flow.Health.Current, Session.CountOf(Potion)), Is.EqualTo((flow.Health.Max, 2)));

            // 0개: 닫지 않고 이유 표시
            Session.TryConsume(Potion, 2);
            Damage(20);
            yield return Settle();
            yield return Tap(Key.Digit1);
            Assert.That(combat.IsActionActive, Is.False, "no potion, no animation");
            Assert.That(SlotId(0) == Potion && SlotCount(0) == "0", Is.True, "registration stays with 0");
            yield return OpenByKey();
            Assert.That(ic.View.Screen.slots.Any(s => s.Item != null && ic.View.Official.Items.IdOf(s.Item) == Potion), Is.False, "0 potions are not listed");
            Assert.That(flow.Health.Current, Is.EqualTo(flow.Health.Max - 20));
            yield return Tap(Key.Escape);
        }

        [UnityTest]
        public IEnumerator Open_RefusedDuringAttack_Dodge_HitStun_Dialogue_HudHiddenInCutsceneAndBlackout()
        {
            yield return LoadReady(1);
            IEnumerator Refused(string what, string reason)
            {
                yield return Tap(Key.I);
                Assert.That(ic.IsOpen, Is.False, what);
                Assert.That(ic.LastRefusal, Is.EqualTo(reason), what);
            }
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(combat.IsAttacking, Is.True, combat.LastRejectReason);
            yield return Refused("attack", "combat action");
            yield return Settle();
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge), combat.LastRejectReason);
            yield return Refused("dodge", "combat action");
            yield return Settle();
            Damage(10);
            yield return null;
            Assert.That(combat.State, Is.EqualTo(CombatAction.HitStun));
            yield return Refused("hit stun", "combat action");
            yield return Settle();

            Assert.That(runner.Play(flow.Dialogues.chase, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Refused("gameplay dialogue", "dialogue");
            Assert.That(hpHud.Visible, Is.True, "HP, quick slots and chrono stay during gameplay dialogue");
            runner.Interrupt();
            yield return Frames(2);
            Assert.That(runner.Play(flow.Dialogues.npcMeet, DialoguePlayMode.Cutscene), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(hpHud.Visible, Is.False, "hidden in cutscene dialogue");
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen, Is.False, "cutscene dialogue");
            runner.Interrupt();
            yield return Frames(3);
            Assert.That(hpHud.Visible, Is.True);

            // 열린 채 컷씬 대사가 시작되면 강제로 닫힌다
            yield return OpenByKey();
            Assert.That(runner.Play(flow.Dialogues.npcMeet, DialoguePlayMode.Cutscene), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(ic.IsOpen, Is.False);
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Forced));
            Assert.That(GamePause.IsPaused || Time.timeScale != 1f, Is.False, "forced close restores the game time");
            runner.Interrupt();
        }

        // ------------------------------------------------------------------ 보상·안내·보류

        [UnityTest]
        public IEnumerator Encounter3_Reward_Notice_Hint_HeldWhileOpen_ThenResume()
        {
            yield return LoadReady(0);
            Assert.That(SlotId(0), Is.Null, "no potion yet");
            yield return OpenByKey();
            Assert.That(ui.inventory.items.Select(e => ic.View.Official.Items.IdOf(e.item)), Is.EqualTo(new[] { TeaspoonId, RulerId }), "no potion before the first acquisition (test session still has the ruler)");
            yield return Tap(Key.I);
            yield return Frames(3);

            var e3 = flow.Encounters[ForestFlow.RewardEncounterIndex];
            yield return EnterEncounter(e3);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "encounter line done");
            yield return ClearEncounter(e3);
            yield return Frames(2);
            Assert.That(Session.CountOf(Potion), Is.EqualTo(5));
            Assert.That(Session.SlotOf(Potion), Is.Zero);
            Assert.That(flow.Notices.NoticeText, Is.EqualTo("하트 물약 5개를 획득하였습니다."));
            Assert.That(flow.Notices.HintText, Is.EqualTo(ForestFlow.PotionHintText));
            Assert.That(ic.View.Official.ShownGuide, Is.SameAs(ui.texts.guideHotkey), "quick slot guide window");
            Assert.That(ui.noticeIcon.sprite, Is.SameAs(ic.View.Official.Items.Icon(Potion)));

            yield return Settle();
            var presenter = InScene<Chapter0HudPresenter>(flow.gameObject.scene);
            yield return Tap(Key.T);
            yield return WaitUntil(() => presenter.Timeline.IsShowing && presenter.ObjectiveView.Alpha > 0.9f, 5f, "objective shown");
            yield return OpenByKey();
            float objective = presenter.Timeline.Remaining;
            yield return new WaitForSecondsRealtime(14f); // 안내 12초·알림 3초보다 길게 열어 둔다
            Assert.That(ic.IsOpen, Is.True);
            Assert.That(presenter.ObjectiveView.Alpha == 0f && flow.Notices.NoticeAlpha == 0f && flow.Notices.HintAlpha == 0f, Is.True, "covered texts are hidden");
            Assert.That(presenter.Timeline.Remaining, Is.EqualTo(objective).Within(0.001f), "objective time kept");
            yield return Tap(Key.I);
            yield return Frames(20);
            Assert.That(flow.Notices.NoticeActive && flow.Notices.HintActive, Is.True, "remaining time kept");
            Assert.That(flow.Notices.HintAlpha > 0f && presenter.ObjectiveView.Alpha > 0f, Is.True, "shown again");
        }

        // ------------------------------------------------------------------ 크로노·사망 재시작

        IEnumerator PickUp(ChronoDrop drop)
        {
            var target = drop.Target;
            yield return StandAt(target);
            yield return Tap(Key.F);
            yield return WaitUntil(() => drop == null, 3f, "picked up");
        }

        [UnityTest]
        public IEnumerator Chrono_DropFadePickup_Death_ForceClose_Restart_KeepsUsed_RestoresPending_NoDuplicate()
        {
            yield return LoadReady(5);
            Assert.That(Session.ToggleQuickSlot(Potion, 0), Is.EqualTo(QuickSlotChange.Unregistered));
            int babyAmount = flow.ChronoDrops.Tuning.babyDollAmount, tumblerAmount = flow.ChronoDrops.Tuning.tumblerAmount;

            // 조우 1 정리 → 적마다 하나, 적이 사라진 뒤에도 남아 있다. 하나만 줍는다
            var e1 = flow.Encounters[0];
            yield return EnterEncounter(e1);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "line done");
            yield return ClearEncounter(e1);
            Assert.That(flow.ChronoDrops.Live.Count, Is.EqualTo(e1.EnemyCount));
            yield return WaitUntil(() => e1.Enemies.All(b => b == null || !b.gameObject.activeInHierarchy), 20f, "defeated enemies faded");
            Assert.That(flow.ChronoDrops.Live.Count, Is.EqualTo(e1.EnemyCount), "drops outlive the enemies");
            yield return Settle();
            var picked = flow.ChronoDrops.Live[0];
            string pickedId = picked.DropId;
            int amount = picked.Amount;
            yield return PickUp(picked);
            Assert.That(Session.Chrono, Is.EqualTo(amount));
            Assert.That(hpHud.ChronoText, Is.EqualTo(amount.ToString("N0")));
            Assert.That(flow.Notices.NoticeText, Is.EqualTo($"{amount} 크로노를 획득하였습니다."));
            var left = flow.ChronoDrops.Live.Single();
            string leftId = left.DropId;
            Vector3 leftAt = left.transform.position;

            // 오뚝이가 있는 조우에서 하나만 처치하고 줍는다(정리 전)
            var e = flow.Encounters.First(x => x != e1 && x.Enemies.Any(b => b is TumblerController));
            yield return EnterEncounter(e);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "line done");
            int ti = e.Enemies.ToList().FindIndex(b => b is TumblerController);
            e.Enemies[ti].Health.TryApplyDamage(new DamageInfo(1000, player.gameObject, player.transform.position, 9001, 0f));
            yield return Frames(2);
            string tumblerId = ChronoLedger.IdOf(e.Id, ti);
            var tumblerDrop = flow.ChronoDrops.Live.Single(d => d.DropId == tumblerId);
            Assert.That(tumblerDrop.Amount, Is.EqualTo(tumblerAmount));
            Assert.That(Session.CollectDrop(tumblerId), Is.EqualTo(tumblerAmount));
            int other = Enumerable.Range(0, e.EnemyCount).First(i => i != ti);
            string otherId = ChronoLedger.IdOf(e.Id, other);
            e.Enemies[other].Health.TryApplyDamage(new DamageInfo(1000, player.gameObject, player.transform.position, 9002, 0f));
            yield return Frames(2);
            bool uncleared = !e.IsCleared;
            int chrono = Session.Chrono;
            Assert.That(chrono, Is.EqualTo(amount + tumblerAmount));

            // 물약을 쓰고, 연 채로 사망 → 강제 종료, 사망 입력 제한 유지
            yield return Settle();
            if (flow.Health.Current > 60) { Damage(40); yield return Settle(); }
            yield return OpenByKey();
            yield return Tap(Key.F);
            yield return DrinkToEnd("before death");
            Assert.That(Session.CountOf(Potion), Is.EqualTo(4));
            yield return OpenByKey();
            Assert.That(flow.Health.Kill(flow.gameObject), Is.True);
            yield return Frames(2);
            Assert.That(ic.IsOpen || CursorClaim.IsClaimed, Is.False, "death closes the inventory");
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Forced));
            Assert.That(combat.IsDead, Is.True);
            yield return Tap(Key.I);
            yield return Tap(Key.Digit1);
            Assert.That(ic.IsOpen || Session.CountOf(Potion) != 4 || flow.Health.IsAlive, Is.False, "no inventory or potion while dead");

            int before = loads;
            yield return WaitUntil(() => loads > before, 90f, "restart after death");
            yield return WaitFreeControl();
            Bind();
            Assert.That(Session.CountOf(Potion), Is.EqualTo(4), "used potion does not come back");
            Assert.That(flow.PlayerInventory.CountOf(Potion), Is.EqualTo(4));
            Assert.That(Session.SlotOf(Potion), Is.EqualTo(-1), "unregistered slot kept");
            Assert.That(Session.Chrono, Is.EqualTo(chrono));
            var restored = flow.ChronoDrops.Live.Single(d => d.DropId == leftId);
            Assert.That(Vector3.Distance(restored.transform.position, leftAt), Is.LessThan(0.01f), "uncollected drop of the cleared encounter restored in place");
            Assert.That(flow.ChronoDrops.Live.Any(d => d.DropId == pickedId || d.DropId == tumblerId), Is.False, "collected drops never return");
            if (uncleared)
            {
                Assert.That(flow.ChronoDrops.Live.Any(d => d.DropId == otherId), Is.False, "uncleared encounter starts over");
                var again = flow.Encounters.Single(x => x.Id == e.Id);
                yield return EnterEncounter(again);
                yield return ClearEncounter(again);
                yield return Frames(2);
                Assert.That(flow.ChronoDrops.Live.Any(d => d.DropId == tumblerId), Is.False, "same enemy pays once");
                Assert.That(flow.ChronoDrops.Live.Count(d => d.DropId == otherId), Is.EqualTo(1), "uncollected one can fall again");
            }

            // 새 게임: 세션의 모든 기록이 비고, 이전 씬 모델은 새 세션과 끊긴다
            GameSessionState.StartNewGame();
            Assert.That(Session.Chrono == 0 && Session.CountOf(Potion) == 0 && !Session.IsUnlocked && !Session.Drops.IsCollected(pickedId) && Session.Drops.Pending.Count == 0, Is.True);
            Assert.That(babyAmount, Is.EqualTo(10));
        }

        /// <summary>Step 20: 마지막 조우는 다섯 모두 쓰러져야 끝난다. 거대 인형 30을 줍고 죽으면 다섯이 다시 나오고, 이미 준 크로노는 다시 주지 않는다.</summary>
        [UnityTest]
        public IEnumerator LastEncounter_AllFiveMustFall_GiantPays30Once_DeathRestoresFive()
        {
            yield return LoadReady(0);
            var e = flow.Encounters[4];
            Assert.That(e.EnemyCount, Is.EqualTo(5));
            void Kill(int i, int serial) => e.Enemies[i].Health.TryApplyDamage(new DamageInfo(1000, player.gameObject, player.transform.position, serial, 0f));
            yield return EnterEncounter(e);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "line done");
            Assert.That(flow.Health.SuppressDamage(this), Is.True);

            // 거대 인형만 처치 → 30, 줍는다
            const int giant = 4;
            Kill(giant, 9101);
            yield return Frames(2);
            string giantId = ChronoLedger.IdOf(e.Id, giant);
            Assert.That(flow.ChronoDrops.Live.Single().DropId, Is.EqualTo(giantId));
            Assert.That(flow.ChronoDrops.Live.Single().Amount, Is.EqualTo(30));
            yield return Settle();
            yield return PickUp(flow.ChronoDrops.Live.Single());
            Assert.That(Session.Chrono, Is.EqualTo(30));

            // 하나(두 번째 오뚝이)가 남아 있으면 끝나지 않는다
            for (int i = 0; i < 3; i++) Kill(i, 9102 + i);
            yield return new WaitForSeconds(1f);
            Assert.That(e.IsCleared, Is.False, "one enemy is still alive");
            Assert.That(GameSessionState.IsEncounterCleared(e.Id), Is.False);
            Assert.That(flow.ChronoDrops.Live.Select(d => d.Amount), Is.EquivalentTo(new[] { 10, 10, 15 }));

            // 사망 → 체크포인트에서 다섯이 다시 나온다
            flow.Health.ReleaseDamageSuppression(this);
            Vector3 checkpoint = e.Checkpoint.position;
            int before = loads;
            Assert.That(flow.Health.Kill(flow.gameObject), Is.True);
            yield return WaitUntil(() => loads > before, 90f, "restart after death");
            yield return WaitFreeControl();
            Bind();
            e = flow.Encounters[4];
            Assert.That(Vector3.Distance(player.transform.position, checkpoint), Is.LessThan(0.6f), "restart at the last checkpoint");
            Assert.That(flow.ChronoDrops.Live, Is.Empty, "drops of the uncleared encounter are gone");
            Assert.That(Session.Chrono, Is.EqualTo(30));
            yield return EnterEncounter(e);
            Assert.That(e.Enemies.Count(x => x != null && x.gameObject.activeInHierarchy && x.Health.Current == x.Health.Max), Is.EqualTo(5), "all five are back with full HP");

            // 전원 처치 → 정리, 이미 주운 거대 인형 몫은 다시 주지 않는다
            yield return ClearEncounter(e);
            yield return Frames(2);
            Assert.That(GameSessionState.IsEncounterCleared(e.Id), Is.True);
            Assert.That(flow.ChronoDrops.Live.Select(d => d.Amount), Is.EquivalentTo(new[] { 10, 10, 15, 15 }), "the giant pays once per game");
            Assert.That(flow.ChronoDrops.Live.Select(d => d.DropId).Distinct().Count(), Is.EqualTo(4));
        }
    }
}
#endif
