#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using AliceProto;
using AlicesLastHope.Arena;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 21-2: 걸어 들어가 시작하는 정식 보스전, 사망 재도전, 처치 기록과 보상, 승리 화면, 북쪽 출구와 새 게임. 실제 씬과 입력을 쓴다.</summary>
    public sealed class ArenaBossStageTests : ArenaFixture
    {
        ArenaBossFight Fight => arena.BossFight;
        UnicornBoss Boss => Fight.Boss.Boss;
        OfficialUi Ui => Object.FindAnyObjectByType<OfficialUi>();
        static int Chrono => GameSessionState.Inventory.Chrono;
        string Objective => director.Progress.CurrentObjectiveId;

        /// <summary>관문 안쪽에서 앞으로 달려 시작 구역에 들어간다.</summary>
        IEnumerator WalkIntoZone()
        {
            Press(Key.W, Key.LeftShift);
            camCtl.SnapBehind(YawTo(player.transform.position, arena.ArenaCenter.position));
            yield return WaitUntil(() => arena.Cutscenes.CurrentId == ArenaBossStage.StartId, 10f, "the zone starts the fight");
            Release(Key.W, Key.LeftShift);
        }

        IEnumerator StartOfficial(bool calm)
        {
            yield return WalkIntoZone();
            yield return WaitUntil(() => Fight.IsActive && Boss.Fighting, 5f, "boss appears");
            if (calm) { Boss.specialCooldown = Boss.patternRest = 999f; Boss.chaseSpeed = Boss.farChaseSpeed = Boss.turnSpeed = 0f; Boss.attackGap = -10f; }
            Assert.That(gate.IsBlocked && arena.Health.IsDamageSuppressed, Is.True, "no control during the entrance");
            yield return WaitUntil(() => arena.InFreePlay && !gate.IsBlocked, 6f, "control returns");
        }

        DamageResult HitBoss(int amount) => Fight.Boss.TryApplyDamage(new DamageInfo(amount, player.gameObject, player.transform.position, AttackIds.Next()));

        [UnityTest]
        public IEnumerator EnterZone_StartsOnce_Death_RetryFromInside_KeepsSession_NothingDuplicated()
        {
            yield return LoadArena();
            Assert.That(Objective, Is.EqualTo(Chapter0ObjectiveIds.ForestChaseHorse));
            Vector3 center = arena.ArenaCenter.position, outward = (arena.InsideSpawn.position - center).normalized;
            Teleport(center + outward * 50f, YawTo(center + outward * 50f, center));
            yield return Frames(5);
            Assert.That(Fight.IsActive || arena.Cutscenes.IsRunning, Is.False, "not before the zone");
            int runs = arena.Cutscenes.RunCount;
            float t0 = Time.unscaledTime;
            yield return StartOfficial(false);
            float seconds = Time.unscaledTime - t0;
            TestContext.WriteLine($"from 50 m to control: {seconds:F2} s");
            Assert.That((Fight.IsOfficial, Boss.hp, Ui.BossShown, Ui.BossNameText, Fight.GateWalls.activeSelf, camCtl.DistanceOverride), Is.EqualTo((true, 400, true, "흔들말", true, 5f)));
            yield return Frames(3);
            Assert.That((Objective, Ui.ObjectiveText), Is.EqualTo((Chapter0ObjectiveIds.ArenaCalmUnicorn, "유니콘을 진정시키자")));
            Assert.That(arena.Cutscenes.RunCount - runs, Is.EqualTo(1));

            for (int round = 0; round < 2; round++)
            {
                // 물약 1개를 쓰고 보스를 때린 뒤, 보스의 공격에 쓰러진다
                Assert.That(HitBoss(50), Is.EqualTo(DamageResult.Applied));
                arena.Health.TryApplyDamage(new DamageInfo(60, arena.gameObject, player.transform.position, AttackIds.Next(), 0f));
                yield return new WaitForSeconds(1.5f);
                int hurt = arena.Health.Current;
                yield return Tap(Key.Digit1);
                yield return WaitUntil(() => arena.Health.Current > hurt || !arena.Health.IsAlive, 5f, "potion");
                int loadsBefore = arenaLoads;
                int potions = GameSessionState.HeartPotionCount;
                yield return new WaitForSeconds(1.1f);
                if (arena.Health.IsAlive) arena.Health.Kill();
                Assert.That((Fight.IsActive, Fight.LastEnd, Boss.Fighting, Ui.BossShown, camCtl.DistanceOverride), Is.EqualTo((false, ArenaBossFight.EndReason.PlayerDied, false, false, 0f)));
                yield return WaitUntil(() => arenaLoads == loadsBefore + 1, 90f, "restart");
                yield return WaitArenaControl();
                Assert.That(Flat(player.transform.position, arena.InsideSpawn.position), Is.LessThan(0.3f));
                Assert.That((arena.Health.Current, GameSessionState.HeartPotionCount, Chrono, GameSessionState.CombatUnlocked, GameSessionState.UnicornDefeated),
                    Is.EqualTo((arena.Health.Max, potions, 40, true, false)));
                Assert.That(potions, Is.EqualTo(4 - round), "used potions stay used");
                Assert.That(arena.PlayerInventory.Items.Any(i => i.id == TeaspoonId), Is.True);
                Assert.That(Boss.gameObject.activeSelf || Fight.GateWalls.activeSelf, Is.False);
                Assert.That(Objective, Is.EqualTo(Chapter0ObjectiveIds.ArenaCalmUnicorn));
                yield return Frames(60);
                Assert.That(arena.Cutscenes.IsRunning, Is.False, "waits for the player to step forward");
                yield return StartOfficial(false);
                Assert.That((Boss.hp, Fight.IsOfficial), Is.EqualTo((400, true)), "full reset");
                Assert.That(Object.FindObjectsByType<UnicornBoss>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
                Assert.That(Object.FindObjectsByType<OfficialUi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator Defeat_RecordsAndPaysOnce_VictoryScreen_ExitOpens_NewGameResets()
        {
            yield return LoadArena();
            // 처치 전에는 북쪽 출구를 쓸 수 없다
            Vector3 finish = arena.FinishTarget.transform.position;
            Teleport(finish, YawTo(finish, arena.FinishTarget.LookPoint));
            yield return Frames(30);
            Assert.That(interactor.DisplayedTarget, Is.Null, "locked before the defeat");
            yield return Tap(Key.F);
            Assert.That(arena.Cutscenes.IsRunning, Is.False);

            arena.PlaceAt(arena.InsideSpawn);
            yield return Frames(3);
            yield return StartOfficial(true);
            Teleport(finish, YawTo(finish, arena.FinishTarget.LookPoint));
            yield return Frames(10);
            Assert.That(interactor.DisplayedTarget, Is.Null, "locked during the fight");

            // 실제 휘두르기로 마무리
            Vector3 front = Boss.transform.position + Boss.transform.forward * 3f;
            Teleport(front, YawTo(front, Boss.transform.position));
            yield return Frames(3);
            Assert.That((HitBoss(395), Boss.hp), Is.EqualTo((DamageResult.Applied, 5)));
            yield return WaitUntil(() => player.GetComponent<PlayerCombat>().State == CombatAction.None, 5f, "ready");
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
            yield return WaitUntil(() => player.GetComponent<PlayerCombat>().State == CombatAction.Attack1, 1f, "swing starts");
            yield return WaitUntil(() => Boss.Dead, 5f, "defeated by a real swing");
            Assert.That((GameSessionState.UnicornDefeated, Chrono, Ui.BossShown), Is.EqualTo((true, 140, false)), "recorded at once");
            yield return Frames(3);
            Assert.That((arena.Cutscenes.CurrentId, gate.IsBlocked, arena.Health.IsDamageSuppressed), Is.EqualTo((ArenaBossStage.VictoryId, true, true)));
            Assert.That(HitBoss(10), Is.EqualTo(DamageResult.IgnoredDead));
            Assert.That((Objective, Fight.GateWalls.activeSelf, camCtl.DistanceOverride), Is.EqualTo((Chapter0ObjectiveIds.ArenaCalmUnicorn, true, 5f)), "kept until the victory screen ends");
            float t0 = Time.time;
            yield return WaitUntil(() => Ui.VictoryShown, 12f, "victory screen");
            TestContext.WriteLine($"defeat to victory screen: {Time.time - t0:F2} s");
            Assert.That(Fight.HasCollapsed, Is.True);
            yield return Frames(30);
            Assert.That(Ui.Ui.victory.Shown && Ui.Ui.victory.gameObject.activeInHierarchy, Is.True);
            Assert.That(Ui.Ui.victory.GetComponentsInChildren<TMPro.TMP_Text>().Any(x => x.text == "기억을 되찾았다"), Is.True);
            Assert.That((Ui.Ui.victoryReward.text, Ui.Ui.inventory.chrono), Is.EqualTo(("100 크로노를 획득하였습니다.", 140)), "the screen only shows the amount");
            yield return WaitUntil(() => arena.InFreePlay && !gate.IsBlocked, 8f, "control returns");
            yield return Frames(3);
            Assert.That((Ui.VictoryShown, Fight.GateWalls.activeSelf, camCtl.DistanceOverride, arena.Health.IsDamageSuppressed), Is.EqualTo((false, false, 0f, false)));
            Assert.That((Objective, Chrono, GameSessionState.HeartPotionCount), Is.EqualTo((Chapter0ObjectiveIds.ArenaNorthExitTemporary, 140, 5)));

            // 시작 구역을 지나도 다시 시작하지 않는다. 개발 키 전투로 또 이겨도 보상이 없다.
            arena.PlaceAt(arena.InsideSpawn);
            bool ok = false;
            yield return RunTo(arena.StartZonePoint(), 8f, r => ok = r);
            Assert.That(ok && !arena.Cutscenes.IsRunning && !Fight.IsActive, Is.True);
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevArenaTools.StartBossKey);
            yield return WaitUntil(() => Boss.Fighting, 5f, "test fight");
            HitBoss(400);
            yield return WaitUntil(() => camCtl.DistanceOverride == 0f, 12f, "test fight cleaned up");
            Assert.That((Chrono, Ui.VictoryShown, arena.Cutscenes.IsRunning), Is.EqualTo((140, false, false)));

            // 사망으로 다시 불러와도 처치 상태가 남고 보상은 그대로
            arena.Health.Kill();
            yield return WaitUntil(() => arenaLoads == 2, 90f, "restart after the defeat");
            yield return WaitArenaControl();
            yield return RunTo(arena.StartZonePoint(), 8f, r => ok = r);
            Assert.That((ok, arena.Cutscenes.IsRunning, Boss.gameObject.activeSelf, Chrono), Is.EqualTo((true, false, false, 140)));

            // 북쪽 출구 → 완료 화면 → 새 게임
            Teleport(finish, YawTo(finish, arena.FinishTarget.LookPoint));
            yield return WaitUntil(() => interactor.DisplayedTarget == arena.FinishTarget, 5f, "exit prompt");
            yield return Tap(Key.F);
            yield return WaitUntil(() => arena.WaitingForNewGame && arena.Completion.CompletionVisible, 15f, "completion screen");
            yield return Frames(5);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => meadowLoads > 0, 120f, "new game");
            Assert.That((GameSessionState.UnicornDefeated, GameSessionState.ArenaEntered, Chrono), Is.EqualTo((false, false, 0)));
        }

        [UnityTest]
        public IEnumerator HpKey_TurnsOfficialFightIntoTest_NoRecord_CanStartAgain()
        {
            yield return LoadArena();
            arena.PlaceAt(arena.InsideSpawn);
            yield return Frames(3);
            yield return StartOfficial(true);
            // 강제 그로기는 정식 전투를 유지하고, HP 1 키는 시험 전투로 바꾼다
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.Equals);
            Assert.That((Boss.groggy, Fight.IsOfficial), Is.EqualTo((true, true)));
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.K);
            Assert.That((Boss.hp, Fight.IsOfficial), Is.EqualTo((1, false)));
            HitBoss(10);
            Assert.That(Boss.Dead, Is.True);
            yield return WaitUntil(() => camCtl.DistanceOverride == 0f, 12f, "cleaned up");
            Assert.That((GameSessionState.UnicornDefeated, Chrono, Ui.VictoryShown, Fight.GateWalls.activeSelf, Objective), Is.EqualTo((false, 40, false, false, Chapter0ObjectiveIds.ArenaCalmUnicorn)));
            Assert.That(arena.FinishTarget.IsAvailable, Is.False);
            arena.PlaceAt(arena.InsideSpawn);
            yield return Frames(3);
            yield return StartOfficial(true);
            Assert.That((Boss.hp, Fight.IsOfficial), Is.EqualTo((400, true)));
        }
    }

    static class ArenaBossStageTestExtensions
    {
        public static Vector3 StartZonePoint(this ArenaFlow arena)
        {
            Vector3 p = arena.BossStage.StartZone.transform.position;
            return new Vector3(p.x, arena.InsideSpawn.position.y, p.z);
        }
    }
}
#endif
