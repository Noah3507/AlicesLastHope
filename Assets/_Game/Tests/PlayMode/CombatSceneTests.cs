using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 9 씬 단위(요청서 17.2 항목 8·15·16·17): CombatTest 구성·같은 씬 재시작, 개발 상태가 초원·거인의 방으로 새지 않음, 스토리 씬 전투 무반응.
    /// </summary>
    public sealed class CombatSceneTests
    {
        const string CombatTestPath = "Assets/_Game/Scenes/Dev/CombatTest.unity";
        const string MeadowPath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";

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
            var temp = SceneManager.CreateScene("CombatSceneTests_Empty_" + Time.frameCount);
            SceneManager.SetActiveScene(temp);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != temp) yield return SceneManager.UnloadSceneAsync(s);
            }
        }

        static IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator CombatTest_IsWired_LocalUnlockOnly_DeathRestartsInScene()
        {
            yield return Load(CombatTestPath);
            for (int i = 0; i < 10; i++) yield return null;
            var combat = Object.FindAnyObjectByType<PlayerCombat>();
            var tools = Object.FindAnyObjectByType<DevCombatTestTools>();
            var policy = Object.FindAnyObjectByType<CombatScenePolicy>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(tools, Is.Not.Null);
            Assert.That(policy.LocalUnlock, Is.True);
            Assert.That(GameSessionState.CombatUnlocked, Is.False, "CombatTest does not set the story unlock");
            Assert.That(combat.CombatAllowed, Is.True);
            Assert.That(combat.HasWeapon, Is.True, "test teaspoon given in this scene");
            Assert.That(combat.Gate, Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<PlayerLockOn>().IsBlocked, Is.True, "lock-on blocked in the combat scene");
            var dummies = Object.FindObjectsByType<DevCombatDummy>(FindObjectsSortMode.None);
            Assert.That(dummies.Length, Is.GreaterThanOrEqualTo(8));
            Assert.That(dummies.All(d => d.Health.Max == 40), Is.True, "dummies have 40 HP");
            Assert.That(Object.FindAnyObjectByType<DevCombatAttacker>(), Is.Not.Null);

            Assert.That(tools.DealDamage(15), Is.EqualTo(DamageResult.Applied));
            Assert.That(combat.Health.Current, Is.EqualTo(85));
            tools.Kill();
            yield return null;
            Assert.That(combat.IsDead, Is.True);
            float wait = combat.Tuning.deathFallTime + combat.Tuning.deathHoldTime + 1f;
            float t = 0f;
            while (tools.RestartCount == 0 && t < wait) { t += Time.deltaTime; yield return null; }
            Assert.That(tools.RestartCount, Is.EqualTo(1), "restart once, in the same scene");
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
            Assert.That(combat.Health.Current, Is.EqualTo(100));
            Assert.That(combat.Gate.IsBlocked, Is.False);
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(CombatTestPath));
        }

        [UnityTest]
        public IEnumerator StoryScenes_NeverAllowCombat_EvenWithSessionUnlock_AndDevStateDoesNotLeak([Values(MeadowPath, GiantRoomPath)] string path)
        {
            yield return Load(CombatTestPath);
            yield return null;
            yield return Load(path);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(GameSessionState.CombatUnlocked, Is.False, "no unlock leaked from CombatTest");
            var combat = Object.FindAnyObjectByType<PlayerCombat>();
            Assert.That(combat, Is.Not.Null, "story player carries the (inactive) combat component");
            Assert.That(Object.FindAnyObjectByType<CombatScenePolicy>(), Is.Null);
            Assert.That(combat.CombatAllowed, Is.False);
            Assert.That(combat.Health.Current, Is.EqualTo(combat.Health.Max), "fresh HP");
            var inventory = combat.GetComponent<PlayerInventory>();
            if (inventory != null) Assert.That(inventory.FirstOfKind(ItemKind.Weapon), Is.Null, "the dev teaspoon does not leak");
            GameSessionState.UnlockCombat();
            Assert.That(combat.CanStartAttack(out string reason), Is.False, "session unlock alone does not open combat in " + path);
            Assert.That(combat.CanDodge(out _), Is.False);
            TestContext.WriteLine("reason: " + reason);
            Assert.That(combat.State, Is.EqualTo(CombatAction.None));
        }
    }
}
