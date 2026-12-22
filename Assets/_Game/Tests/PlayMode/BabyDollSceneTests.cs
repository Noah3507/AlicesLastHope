using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 10 CombatTest 아기 구역: 배치·개발 재생성(Ctrl+Shift+0/8 경로)·AI 정지 훅, 시작 지점과 떨어진 배치.</summary>
    public sealed class BabyDollSceneTests
    {
        const string CombatTestPath = "Assets/_Game/Scenes/Dev/CombatTest.unity";

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.ResetForTests();
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameSessionState.ResetForTests();
            var temp = SceneManager.CreateScene("BabyDollSceneTests_Empty_" + Time.frameCount);
            SceneManager.SetActiveScene(temp);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != temp) yield return SceneManager.UnloadSceneAsync(s);
            }
        }

        [UnityTest]
        public IEnumerator CombatTest_BabyZone_ResetRespawnsFullHpIdle_PauseHookToggles()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(CombatTestPath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            yield return null;
            var tools = Object.FindAnyObjectByType<DevBabyDollTools>();
            var combatTools = Object.FindAnyObjectByType<DevCombatTestTools>();
            Assert.That(tools, Is.Not.Null);
            Assert.That(tools.Babies.Count, Is.EqualTo(8), "flat 1, pair 2, wall, ledge, slope, mixed zone 2 (Step 14)");
            var spawn = combatTools.Combat.transform.position;
            foreach (var b in tools.Babies)
            {
                Assert.That(b.Health.Current, Is.EqualTo(40));
                Assert.That(CombatMath.HorizontalDistance(b.transform.position, spawn), Is.GreaterThan(b.Tuning.loseRange), b.name + " far from the start point");
            }
            yield return new WaitForSeconds(0.5f);
            Assert.That(tools.Babies.All(b => b.Brain.State == BabyDollState.Idle), "nobody chases at the start point");
            var names = tools.Babies.Select(b => b.name).OrderBy(n => n).ToArray();
            var positions = tools.Babies.Select(b => b.transform.position).ToArray();

            var hurt = tools.Babies[0];
            hurt.Health.TryApplyDamage(new DamageInfo(10, null, hurt.transform.position, AttackIds.Next()));
            var killed = tools.Babies[1];
            killed.Health.TryApplyDamage(new DamageInfo(40, null, killed.transform.position, AttackIds.Next()));
            Assert.That(killed.Brain.IsDead);
            combatTools.ResetAll(); // Ctrl+Shift+8·사망 뒤 재시작 경로
            yield return null;
            Assert.That(hurt == null && killed == null, "old instances removed");
            Assert.That(tools.Babies.Count, Is.EqualTo(8));
            Assert.That(tools.Babies.Select(b => b.name).OrderBy(n => n).ToArray(), Is.EqualTo(names));
            foreach (var b in tools.Babies)
            {
                Assert.That(b.Health.Current, Is.EqualTo(40));
                Assert.That(b.Brain.State, Is.EqualTo(BabyDollState.Idle));
                Assert.That(positions.Any(p => (p - b.transform.position).sqrMagnitude < 0.05f), b.name + " back at its spawn");
            }
            Assert.That(tools.RespawnCount, Is.EqualTo(1));

            tools.TogglePause();
            Assert.That(EnemyActivity.IsSuspended);
            tools.TogglePause();
            Assert.That(EnemyActivity.IsSuspended, Is.False);
            Assert.That(GameSessionState.CombatUnlocked, Is.False, "dev scene does not set the story unlock");
        }
    }
}
