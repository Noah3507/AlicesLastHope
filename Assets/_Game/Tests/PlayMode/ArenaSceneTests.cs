#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 19-2: 마력숲 입구 → 경기장 이월, 경기장 이동·벽·카메라, HUD·메뉴·물약·공격, 사망·낙하, 임시 완료와 새 게임을 실제 씬에서 확인한다.</summary>
    public sealed class ArenaSceneTests : MagicForestFixture
    {
        OfficialPauseMenu Menu => Object.FindAnyObjectByType<OfficialPauseMenu>();

        static void ReadySession()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            GameSessionState.MarkCombatTutorialShown();
            GameSessionState.Inventory.Add(ItemIds.HealPotion, 5);
            GameSessionState.Inventory.AddChrono(40);
        }

        IEnumerator WaitArenaControl()
        {
            yield return WaitUntil(() => arena != null && arena.InFreePlay && !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 30f, "arena control");
            player.GetComponent<PlayerCombat>().RequireCursorLockForAttack = false;
            yield return Frames(5);
        }

        IEnumerator LoadArena()
        {
            ReadySession();
            GameSessionState.MarkForestCompleted();
            int expected = arenaLoads + 1;
            SceneManager.LoadSceneAsync(ArenaPath, LoadSceneMode.Single);
            yield return WaitUntil(() => arenaLoads >= expected, 180f, "arena load");
            yield return WaitArenaControl();
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>실제 이동 입력(Shift+W)으로 목표를 향해 달린다. 도착하면 true.</summary>
        IEnumerator RunTo(Vector3 goal, float seconds, System.Action<bool> done, float within = 1f)
        {
            Press(Key.W, Key.LeftShift);
            float t = 0f;
            while (t < seconds && Flat(player.transform.position, goal) > within)
            {
                camCtl.SnapBehind(YawTo(player.transform.position, goal));
                yield return null;
                t += Time.deltaTime;
            }
            Release(Key.W, Key.LeftShift);
            yield return Frames(2);
            done?.Invoke(Flat(player.transform.position, goal) <= within + 0.5f);
        }

        [UnityTest]
        public IEnumerator ForestEntrance_LoadsArena_CarriesSession_HudMenuPotionAttackWork()
        {
            ReadySession();
            yield return LoadForest();
            flow.Health.TryApplyDamage(new DamageInfo(30, flow.gameObject, player.transform.position, 1, 0f));
            StandIn(flow.FinaleZone);
            yield return WaitUntil(() => arenaLoads > 0, 150f, "arena after the entrance dialogue", () =>
            {
                if (Time.frameCount % 20 == 0) Press(Key.Space); else if (Time.frameCount % 20 == 5) Release(Key.Space);
            });
            Release(Key.Space);
            Assert.That(firstFrameAlpha, Is.EqualTo(1f).Within(0.001f), "black from the first frame");
            Assert.That(firstFrameGateBlocked && arena.Health.IsDamageSuppressed, Is.True);
            yield return WaitArenaControl();
            Assert.That(meadowLoads, Is.Zero);
            Assert.That(arenaLoads, Is.EqualTo(1));

            // 도착: 외부, HP 가득, 세션 유지
            Assert.That(Flat(player.transform.position, arena.ArrivalSpawn.position), Is.LessThan(0.3f));
            Assert.That(arena.Health.Current, Is.EqualTo(arena.Health.Max));
            Assert.That(GameSessionState.ForestCompleted && !GameSessionState.ArenaEntered, Is.True);
            Assert.That(arena.PlayerInventory.Items.Any(i => i.id == TeaspoonId), Is.True);
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono, CombatScenePolicy.CombatAllowedNow), Is.EqualTo((5, 40, true)));
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ForestChaseHorse));
            Assert.That(hpHud.Visible, Is.True, "HP HUD");
            Assert.That(Object.FindObjectsByType<OfficialUi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // ESC 메뉴·인벤토리
            yield return Tap(Key.Escape);
            Assert.That(Menu.IsOpen, Is.True, Menu.LastRefusal);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Tap(Key.Escape);
            Assert.That(Menu.IsOpen, Is.False);
            yield return Frames(5);
            yield return Tap(Key.I);
            Assert.That(arena.InventoryController.IsOpen, Is.True);
            yield return Tap(Key.I);
            Assert.That(arena.InventoryController.IsOpen, Is.False);
            yield return Frames(10);

            // 피해 → 퀵슬롯 물약
            Assert.That(arena.Health.TryApplyDamage(new DamageInfo(40, arena.gameObject, player.transform.position, 2, 0f)), Is.EqualTo(DamageResult.Applied));
            int hurt = arena.Health.Current;
            yield return new WaitForSeconds(1.5f);
            yield return Tap(Key.Digit1);
            yield return WaitUntil(() => arena.Health.Current > hurt, 5f, "potion heals");
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(4));

            // 공격(좌클릭)
            var combat = player.GetComponent<PlayerCombat>();
            yield return WaitUntil(() => combat.State == CombatAction.None, 5f, "ready to attack");
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return Frames(2);
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
            yield return WaitUntil(() => combat.State != CombatAction.None, 2f, "attack starts");
        }

        [UnityTest]
        public IEnumerator RunIntoArena_WallsHold_CameraStaysInside()
        {
            yield return LoadArena();
            bool ok = false;
            Vector3 center = arena.ArenaCenter.position;
            Vector3 outward = (arena.InsideSpawn.position - center).normalized;
            // 관문 앞(중심에서 60m) → 관문 안쪽 → 중앙: 순간이동 없이 실제로 달린다
            yield return RunTo(center + outward * 60f, 15f, r => ok = r, 1.5f);
            Assert.That(ok, Is.True, "front of the gate: " + Diag());
            yield return RunTo(arena.InsideSpawn.position, 15f, r => ok = r);
            Assert.That(ok, Is.True, "through the gate and up the stairs: " + Diag());
            Assert.That(GameSessionState.ArenaEntered, Is.True);
            Assert.That(player.transform.position.y, Is.EqualTo(arena.InsideSpawn.position.y).Within(0.15f), "on the arena floor");
            yield return Frames(3);
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ArenaNorthExitTemporary));
            yield return RunTo(center, 15f, r => ok = r);
            Assert.That(ok, Is.True, "centre: " + Diag());

            // 둘레 8방향: 벽으로 달려도 나가지 않고, 벽을 등지면 카메라가 벽 안쪽에 머문다
            float baseYaw = YawTo(center, arena.InsideSpawn.position);
            for (int i = 0; i < 8; i++)
            {
                float yaw = baseYaw + 22.5f + i * 45f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Teleport(center + dir * 39f, yaw);
                yield return RunTo(center + dir * 60f, 1.6f, null);
                float r = Flat(player.transform.position, center);
                Assert.That(r, Is.InRange(40f, 44.5f), $"wall {i} holds: {Diag()}");
                Assert.That(player.transform.position.y, Is.GreaterThan(center.y - 0.5f));
                camCtl.SnapBehind(yaw + 180f);
                yield return Frames(30);
                Vector3 cam = Camera.main.transform.position;
                Assert.That(Flat(cam, center), Is.LessThan(45f), $"camera inside the wall {i}: {cam:F2}");
            }
        }

        [UnityTest]
        public IEnumerator Death_OutsideThenInside_RestartsInArena_KeepsItems_FallRecovers()
        {
            yield return LoadArena();
            // 들어가기 전 사망: 외부 도착 지점
            arena.Health.Kill();
            yield return WaitUntil(() => arenaLoads == 2, 90f, "restart outside");
            yield return WaitArenaControl();
            Assert.That(Flat(player.transform.position, arena.ArrivalSpawn.position), Is.LessThan(0.3f));

            // 낙하: 마지막 안전 위치로
            Vector3 before = player.transform.position;
            player.Teleport(new Vector3(before.x, -60f, before.z), 0f);
            yield return WaitUntil(() => recovery.RecoveryCount > 0 && !recovery.IsRecovering, 15f, "fall recovery");
            Assert.That(Vector3.Distance(player.transform.position, before), Is.LessThan(1.5f));

            // 들어간 뒤 사망: 관문 안쪽
            yield return WaitUntil(() => arena.InFreePlay && !gate.IsBlocked, 10f, "control after the fall");
            arena.PlaceAt(arena.ArenaCenter);
            yield return Frames(5);
            Assert.That(GameSessionState.ArenaEntered, Is.True);
            // 개발용 피해 단축키(Ctrl+Shift+-)를 되풀이해 사망한다. 피격 무적 1초 안의 입력만 무시된다.
            yield return PressDamageShortcut();
            Assert.That(arena.Health.Current, Is.EqualTo(70));
            yield return PressDamageShortcut();
            Assert.That((arena.Health.Current, arena.Health.LastResult), Is.EqualTo((70, DamageResult.IgnoredInvulnerable)));
            foreach (int hp in new[] { 40, 10, 0 })
            {
                yield return new WaitForSeconds(1.1f);
                yield return PressDamageShortcut();
                Assert.That(arena.Health.Current, Is.EqualTo(hp));
            }
            yield return Frames(3);
            Assert.That(arena.Cutscenes.TryRun(new CutsceneScript("WHILE-DEAD")), Is.False);
            yield return WaitUntil(() => arenaLoads == 3, 90f, "restart inside");
            yield return WaitArenaControl();
            Assert.That(loads + meadowLoads, Is.Zero, "never leaves the arena");
            Assert.That(Flat(player.transform.position, arena.InsideSpawn.position), Is.LessThan(0.3f));
            Assert.That(arena.Health.Current, Is.EqualTo(arena.Health.Max));
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono, GameSessionState.CombatUnlocked), Is.EqualTo((5, 40, true)));
            Assert.That(arena.PlayerInventory.Items.Any(i => i.id == TeaspoonId), Is.True);
        }

        IEnumerator PressDamageShortcut()
        {
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Minus);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Death_RestartFails_WaitsForEnter_KeepsSession()
        {
            yield return LoadArena();
            int serial = GameSessionState.SessionSerial, attempts = 0;
            director.SceneLoaderForTests = _ => { attempts++; return null; };
            for (int i = 0; i < 2; i++)
            {
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Restart failed"));
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("death restart failed"));
            }
            arena.Health.Kill();
            yield return WaitUntil(() => arena.WaitingForRestartRetry, 60f, "retry screen");
            Assert.That(attempts, Is.EqualTo(2));
            Assert.That(arena.Completion.Prompt, Is.EqualTo(ForestFlow.ArenaLoadFailedPrompt));
            director.SceneLoaderForTests = null;
            yield return Frames(5);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => arenaLoads == 2, 90f, "restart after Enter");
            yield return WaitArenaControl();
            Assert.That((GameSessionState.SessionSerial, GameSessionState.Inventory.Chrono), Is.EqualTo((serial, 40)));
        }

        [UnityTest]
        public IEnumerator TemporaryFinish_OnlyByF_NoRewards_EnterStartsFreshMeadow()
        {
            yield return LoadArena();
            Vector3 finish = arena.FinishTarget.transform.position;
            Teleport(finish, YawTo(finish, arena.FinishTarget.LookPoint));
            yield return WaitUntil(() => interactor.DisplayedTarget == arena.FinishTarget, 5f, "finish prompt");
            Assert.That(arena.FinishTarget.PromptText, Is.EqualTo("프로토타입 마치기"));
            yield return Frames(30);
            Assert.That(arena.Cutscenes.IsRunning || arena.Completion.CompletionVisible, Is.False, "nothing starts by itself");
            yield return Tap(Key.F);
            yield return WaitUntil(() => arena.WaitingForNewGame && arena.Completion.CompletionVisible, 15f, "completion screen");
            Assert.That(arena.Completion.TitleLabel.text, Is.EqualTo("프로토타입 완료"));
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono, GameSessionState.CarriedItemIds.Count), Is.EqualTo((5, 40, 3)), "no reward");
            yield return Tap(Key.Escape);
            Assert.That(Menu.IsOpen, Is.False);
            yield return Frames(5);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => meadowLoads > 0, 120f, "meadow new game");
            Assert.That(GameSessionState.CombatUnlocked || GameSessionState.ForestCompleted || GameSessionState.ArenaEntered || GameSessionState.HasCarriedInventory, Is.False, "fresh session");
            Assert.That((GameSessionState.HeartPotionCount, GameSessionState.Inventory.Chrono), Is.EqualTo((0, 0)));
            yield return Frames(5);
            Assert.That(CombatScenePolicy.CombatAllowedNow, Is.False);
        }
    }
}
#endif
