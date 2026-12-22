#if UNITY_EDITOR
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
    /// <summary>Step 14 CombatTest 오뚝이 구역: 기존 구역과의 거리, 재생성, AI 정지, 배치가 지면 위인지.</summary>
    public sealed class TumblerSceneTests
    {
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
            var temp = SceneManager.CreateScene("TumblerSceneTests_Empty_" + Time.frameCount);
            SceneManager.SetActiveScene(temp);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != temp) yield return SceneManager.UnloadSceneAsync(s);
            }
        }

        [UnityTest]
        public IEnumerator Zone_FarFromOthers_Grounded_Respawns_Pauses()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Dev/CombatTest.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var tools = Object.FindAnyObjectByType<DevTumblerTools>();
            var combatTools = Object.FindAnyObjectByType<DevCombatTestTools>();
            Assert.That(tools.Tumblers.Count, Is.EqualTo(5), "solo, mixed, wall, stairs/slope, ledge");
            var others = Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None).Where(h => h.transform.position.x < 22f).ToList();
            foreach (var t in tools.Tumblers)
            {
                Assert.That(others.Min(o => CombatMath.HorizontalDistance(o.transform.position, t.transform.position)), Is.GreaterThan(15f), t.name + " far from the existing zones");
                Assert.That(tools.Tumblers.Where(o => o != t).Min(o => CombatMath.HorizontalDistance(o.transform.position, t.transform.position)), Is.GreaterThan(14f), t.name + " alone");
            }
            var positions = tools.Tumblers.ToDictionary(t => t.name, t => t.transform.position);
            yield return new WaitForSeconds(0.5f);
            foreach (var t in tools.Tumblers)
            {
                Assert.That(t.Brain.State, Is.EqualTo(TumblerState.Idle), t.name);
                Assert.That(t.Motor.Grounded, t.name + " grounded");
                Assert.That(Vector3.Distance(t.transform.position, positions[t.name]), Is.LessThan(0.1f), t.name + " stays put");
            }
            var killed = tools.Tumblers[0];
            killed.Health.TryApplyDamage(new DamageInfo(40, null, Vector3.zero, AttackIds.Next()));
            Assert.That(tools.DefeatedCount, Is.EqualTo(1));
            combatTools.ResetAll();
            yield return null;
            Assert.That(killed == null);
            Assert.That(tools.Tumblers.Count, Is.EqualTo(5));
            Assert.That(tools.Tumblers.All(t => t.Health.Current == 40 && t.Brain.State == TumblerState.Idle));
            tools.TogglePause();
            Assert.That(EnemyActivity.IsSuspended);
            tools.TogglePause();
            Assert.That(EnemyActivity.IsSuspended, Is.False);
        }
    }
}
#endif
