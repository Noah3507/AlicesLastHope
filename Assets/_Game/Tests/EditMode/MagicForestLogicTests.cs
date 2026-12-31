using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using NUnit.Framework;
using UnityEditor;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>
    /// Step 11 마력숲 순수 로직·데이터: 진행 상태 전이(D2·D3), 세션 초기화·인벤토리 이월(D13)·보상 1회(D7), 대사 데이터(표시 문장은 이 파일에 따로 적은
    /// 교정본과 대조), 씬 경로·Build Settings 등록(D10). 씬 동작은 PlayMode MagicForestSceneTests가 본다.
    /// </summary>
    public sealed class MagicForestLogicTests
    {
        static readonly string[] Ids = { "mf.enc1", "mf.enc2", "mf.enc3", "mf.enc4", "mf.enc5" };

        [SetUp]
        public void SetUp() => GameSessionState.ResetForTests();

        [TearDown]
        public void TearDown() => GameSessionState.ResetForTests();

        // ------------------------------------------------------------------ 진행 상태

        [Test]
        public void Progress_NpcGatesEncounters_ObjectiveFollowsSession()
        {
            var p = new ForestProgress();
            p.Register(Ids);
            Assert.That(p.CanTalkToNpc, Is.True);
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.ForestGetWatch));
            Assert.That(p.CanEnter("mf.enc1"), Is.False, "no encounter before the NPC talk");
            Assert.That(p.CanFinish, Is.False);
            Assert.That(p.BeginEncounter("mf.enc1"), Is.False);

            var changes = new List<string>();
            p.Changed += changes.Add;
            p.MarkNpcMet();
            p.MarkNpcMet();
            Assert.That(changes, Is.EqualTo(new[] { "npc" }), "commit once");
            Assert.That(GameSessionState.ForestNpcMet, Is.True, "session is the source of truth");
            Assert.That(p.CanTalkToNpc, Is.False);
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.ForestChaseHorse));
            Assert.That(p.CanFinish, Is.True, "no kill-all gate (D3)");
            Assert.That(p.CanEnter("mf.enc3"), Is.True, "order not forced (D3)");
            Assert.That(p.CanEnter("unknown"), Is.False);

            p.MarkCompleted();
            Assert.That(p.DeriveObjective(), Is.EqualTo(Chapter0ObjectiveIds.None));
            Assert.That(p.CanEnter("mf.enc1") || p.CanFinish || p.CanTalkToNpc, Is.False, "nothing after completion");
        }

        [Test]
        public void Progress_Restart_KeepsCleared_ResetsPartial_CheckpointIsLastEntered()
        {
            var p = new ForestProgress();
            p.Register(Ids);
            p.MarkNpcMet();
            Assert.That(p.BeginEncounter("mf.enc1"), Is.True);
            Assert.That(p.BeginEncounter("mf.enc1"), Is.False, "enter once");
            Assert.That(GameSessionState.ForestCheckpoint, Is.EqualTo("mf.enc1"));
            Assert.That(p.ClearEncounter("mf.enc1"), Is.True);
            Assert.That(p.ClearEncounter("mf.enc1"), Is.False, "clear once");
            Assert.That(p.BeginEncounter("mf.enc2"), Is.True);
            Assert.That(GameSessionState.ForestCheckpoint, Is.EqualTo("mf.enc2"), "checkpoint = entrance of the last entered encounter (D2)");
            Assert.That(p.StateOf("mf.enc2"), Is.EqualTo(ForestEncounterState.Active));

            // 같은 씬 재시작: 새 진행 객체가 세션에서 다시 만든다.
            var after = new ForestProgress();
            after.Register(Ids);
            Assert.That(after.StateOf("mf.enc1"), Is.EqualTo(ForestEncounterState.Cleared), "cleared stays cleared");
            Assert.That(after.StateOf("mf.enc2"), Is.EqualTo(ForestEncounterState.Pending), "partial encounter resets fully");
            Assert.That(after.CanEnter("mf.enc1"), Is.False, "cleared does not respawn");
            Assert.That(after.CanEnter("mf.enc2"), Is.True);
            Assert.That(after.ClearedCount, Is.EqualTo(1));
            Assert.That(after.Checkpoint, Is.EqualTo("mf.enc2"));
            Assert.That(after.NpcMet, Is.True);
        }

        // ------------------------------------------------------------------ 세션

        [Test]
        public void Session_Inventory_ById_Dedupes_RewardOnce_NewGameClearsEverything()
        {
            int serial = GameSessionState.SessionSerial;
            GameSessionState.SaveInventory(new[] { "item.folding_ruler", "", null, "item.teaspoon", "item.teaspoon" }, true);
            Assert.That(GameSessionState.CarriedItemIds, Is.EqualTo(new[] { "item.folding_ruler", "item.teaspoon" }));
            Assert.That(GameSessionState.InventoryUnlocked && GameSessionState.HasCarriedInventory, Is.True);

            Assert.That(GameSessionState.TryClaimForestReward(5), Is.True);
            Assert.That(GameSessionState.TryClaimForestReward(5), Is.False, "reward once per session (D7)");
            Assert.That(GameSessionState.HeartPotionCount, Is.EqualTo(5));
            Assert.That(GameSessionState.TryMarkEncounterLine("mf.enc1"), Is.True);
            Assert.That(GameSessionState.TryMarkEncounterLine("mf.enc1"), Is.False);

            GameSessionState.UnlockCombat();
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.MarkCombatTutorialShown();
            GameSessionState.SetForestCheckpoint("mf.enc3");
            GameSessionState.MarkEncounterCleared("mf.enc1");
            GameSessionState.MarkForestCompleted();
            GameSessionState.MarkArenaEntered();
            GameSessionState.MarkGiantRoomCompleted();

            GameSessionState.StartNewGame();
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial + 1));
            Assert.That(GameSessionState.CarriedItemIds, Is.Empty);
            Assert.That(GameSessionState.InventoryUnlocked || GameSessionState.HasCarriedInventory, Is.False);
            Assert.That(GameSessionState.CombatUnlocked || GameSessionState.ForestArrivalSeen || GameSessionState.ForestNpcMet
                        || GameSessionState.CombatTutorialShown || GameSessionState.ForestRewardClaimed || GameSessionState.ForestCompleted || GameSessionState.ArenaEntered
                        || GameSessionState.GiantRoomCompleted, Is.False, "no forest/combat state leaks into the meadow (D12)");
            Assert.That(GameSessionState.ForestCheckpoint, Is.Empty);
            Assert.That(GameSessionState.ForestClearedEncounters, Is.Empty);
            Assert.That(GameSessionState.HeartPotionCount, Is.Zero);
            Assert.That(GameSessionState.EncounterLineShown("mf.enc1"), Is.False);
        }

        // ------------------------------------------------------------------ 대사 데이터

        /// <summary>교정 표시문(기획 원문에서 띄어쓰기·맞춤법·말줄임표만 교정, Docs/Levels/Chapter1_MagicForest.md 교정 표).</summary>
        static readonly (string asset, string id, DialoguePlayMode mode, (string speaker, string display)[] lines)[] Expected =
        {
            ("Arrival", "C1-MF-ARRIVAL", DialoguePlayMode.Gameplay, new[] { ("앨리스", "저기 있네. 드디어 잡았다!") }),
            ("NpcMeet", "C1-MF-NPC", DialoguePlayMode.Cutscene, new[]
            {
                ("앨리스", "너어! 내 거 훔치고 어딜 그렇게 도망가!"),
                ("흰 토끼", "헉! 여기까지 쫓아온 거야? 말도 안 돼!"),
                ("흔들말", "에이스, 이 친구는 누구야? 네가 아는 친구야?"),
                ("에이스", "어… 어… 나중에 설명해 줄게! 일단 도망가야 돼!"),
                ("앨리스", "야! 야! 너, 거기 서! 겨우 잡은 줄 알았는데…"),
            }),
            ("Chase", "C1-MF-CHASE", DialoguePlayMode.Gameplay, new[] { ("앨리스", "겨우 따라잡았는데, 또 도망가?! 두고 보자!") }),
            ("Encounter1", "C1-MF-ENC1", DialoguePlayMode.Gameplay, new[] { ("앨리스", "으악! 너희는 어디서 나온 거야? 왜 나를 공격하는 건데!") }),
            ("Encounter2", "C1-MF-ENC2", DialoguePlayMode.Gameplay, new[] { ("앨리스", "도대체 내가 뭘 했다고 이러는 거야!") }),
            ("Encounter3", "C1-MF-ENC3", DialoguePlayMode.Gameplay, new[] { ("앨리스", "제발 그만해! 나도 너흴 해치고 싶지 않아!") }),
            ("Encounter4", "C1-MF-ENC4", DialoguePlayMode.Gameplay, new[] { ("앨리스", "대체 이러는 이유가 뭐야…") }),
            ("Encounter5", "C1-MF-ENC5", DialoguePlayMode.Gameplay, new[] { ("앨리스", "나도 이제 지쳤어… 그만해…") }),
            ("Finale", "C1-MF-FINALE", DialoguePlayMode.Cutscene, new[]
            {
                ("앨리스", "헉… 헉… 너… 너 이 녀석… 거기 멈춰!"),
                ("에이스", "끈질기군… 쳇… 어쩔 수 없어!"),
                ("흔들말", "앗! 차가워! 갑자기 이게 무슨 짓…"),
                ("흔들말", "머리가 너무… 머리가 깨질 듯이 아파! 도대체 뭘 뿌린 거야?"),
                ("에이스", "이래도 쫓아올 수 있는지 두고 보자!"),
                ("앨리스", "이번엔 또 어딜 도망가려고? 거기 안 서!"),
                ("흔들말", "막는다… 너를 막는다… 이 세계를 위해…"),
                ("앨리스", "갑자기 또 왜 나한테 이러는 건데? 나는 너랑 싸울 생각이 없어!"),
            }),
        };

        [Test]
        public void Dialogues_Assets_MatchApprovedDisplayText_AutoAdvance_NoStrayCharacters()
        {
            foreach (var (asset, id, mode, lines) in Expected)
            {
                string path = ForestDataBuilder.Folder + "/Chapter1_MF_" + asset + ".asset";
                var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(path);
                Assert.That(seq, Is.Not.Null, path);
                Assert.That(seq.sequenceId, Is.EqualTo(id));
                Assert.That(seq.defaultMode, Is.EqualTo(mode), id);
                Assert.That(seq.lines.Count, Is.EqualTo(lines.Length), id + " line count");
                for (int i = 0; i < lines.Length; i++)
                {
                    var l = seq.lines[i];
                    Assert.That(l.speakerDisplayName, Is.EqualTo(lines[i].speaker), $"{id}#{i} speaker");
                    Assert.That(l.displayText, Is.EqualTo(lines[i].display), $"{id}#{i} display");
                    Assert.That(l.mode, Is.EqualTo(DialogueAdvanceMode.Auto), $"{id}#{i} auto (원문 '(자동)')");
                    Assert.That(l.originalText, Does.Contain("(자동)"), $"{id}#{i} original kept");
                    foreach (var bad in new[] { "....", "…..", "ㅇ", "(자동)", "(헉헉", "쫒" })
                        Assert.That(l.displayText, Does.Not.Contain(bad), $"{id}#{i} no '{bad}'");
                }
            }
        }

        // ------------------------------------------------------------------ 씬 경로·등록

        [Test]
        public void ForestScene_Exists_RegisteredAfterGiantRoom_EscapeDestinationMatches()
        {
            Assert.That(GiantRoomFlow.ForestScenePath, Is.EqualTo(MagicForestSceneBuilder.GameScenePath));
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(MagicForestSceneBuilder.GameScenePath), Is.Not.Null);
            var scenes = EditorBuildSettings.scenes.Select(s => s.path).ToList();
            int forest = scenes.IndexOf(MagicForestSceneBuilder.GameScenePath);
            int giant = scenes.IndexOf("Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity");
            Assert.That(forest, Is.GreaterThan(giant).And.GreaterThan(-1), "forest registered after the Giant Room");
            Assert.That(EditorBuildSettings.scenes[forest].enabled, Is.True);
            Assert.That(scenes, Does.Not.Contain(MagicForestSceneBuilder.ArtScenePath), "art source scene is not a play scene");
            Assert.That(scenes.IndexOf("Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity"), Is.EqualTo(1), "meadow follows the title (DD-176)");
        }

        [Test]
        public void EncounterPlan_MixesEnemies_Total14_LastHasGiant_AtIncreasingFractions()
        {
            Assert.That(MagicForestSceneBuilder.EncounterPlan.Select(e => e.babies), Is.EqualTo(new[] { 2, 1, 2, 1, 2 }));
            Assert.That(MagicForestSceneBuilder.EncounterPlan.Select(e => e.tumblers), Is.EqualTo(new[] { 0, 1, 1, 1, 2 }));
            Assert.That(MagicForestSceneBuilder.EncounterPlan.Select(e => e.giants), Is.EqualTo(new[] { 0, 0, 0, 0, 1 }), "Step 20 (DD-194)");
            Assert.That(MagicForestSceneBuilder.EncounterPlan.Sum(e => e.babies + e.tumblers + e.giants), Is.EqualTo(14));
            var f = MagicForestSceneBuilder.EncounterPlan.Select(e => e.fraction).ToArray();
            Assert.That(f, Is.EqualTo(new[] { 0.15f, 0.30f, 0.45f, 0.60f, 0.75f }).Within(1e-4f));
        }
    }
}
