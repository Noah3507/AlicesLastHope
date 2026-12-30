using System;
using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using AliceUISystem;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 정식 HUD의 체력 표시(Step 18-1, DD-168)를 실제 CombatTest 씬에서 확인한다: 캔버스·EventSystem 하나씩, 로컬 해금 표시, 피해 잔상·붉은 가장자리,
    /// 회복, 사망 뒤 재시작(Restored). 체력 숫자와 30% 위험 깜빡임은 없앴다(DD-168이 DD-119~DD-121의 그 부분을 대체).
    /// </summary>
    public sealed class CombatHudSceneTests
    {
        const string CombatTestPath = "Assets/_Game/Scenes/Dev/CombatTest.unity";
        const float Eps = 0.01f;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.ResetForTests();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSessionState.ResetForTests();
            var temp = SceneManager.CreateScene("CombatHudSceneTests_Empty_" + Time.frameCount);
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

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        static IEnumerator WaitUntil(Func<bool> cond, float seconds, string what)
        {
            float end = Time.unscaledTime + seconds;
            while (!cond())
            {
                if (Time.unscaledTime > end) Assert.Fail("timed out: " + what);
                yield return null;
            }
        }

        static IEnumerator Hit(PlayerHealth health, DevCombatTestTools tools, int amount)
        {
            yield return WaitUntil(() => !health.IsHitInvulnerable, 5f, "hit i-frames over");
            Assert.That(tools.DealDamage(amount), Is.EqualTo(DamageResult.Applied), "damage " + amount);
        }

        [UnityTest]
        public IEnumerator CombatTest_OfficialHud_Canvas_Visibility_Trail_Hurt_Heal_Death_Reset()
        {
            yield return Load(CombatTestPath);
            yield return Frames(10);
            var huds = Object.FindObjectsByType<OfficialCombatHud>(FindObjectsSortMode.None);
            Assert.That(huds.Length, Is.EqualTo(1), "one HP HUD");
            var hud = huds[0];
            var ui = hud.GetComponent<AliceUI>();
            var tools = Object.FindAnyObjectByType<DevCombatTestTools>();
            var health = Object.FindAnyObjectByType<PlayerCombat>().Health;
            Assert.That(hud.Health, Is.SameAs(health));

            // 캔버스: HUD 99(마우스를 받지 않음), 1920×1080 기준, UI·EventSystem 하나씩
            var canvas = hud.GetComponent<Canvas>();
            Assert.That(canvas.sortingOrder, Is.EqualTo(99));
            Assert.That(canvas.GetComponent<GraphicRaycaster>().enabled, Is.False, "the HUD takes no clicks");
            Assert.That(canvas.GetComponent<CanvasScaler>().referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(Object.FindObjectsByType<AliceUI>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1), "one EventSystem");
            Assert.That(Object.FindObjectsByType<ForestHpHud>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty, "the old HUD is gone from the scene");

            // 로컬 해금에 따라 표시
            Assert.That(CombatScenePolicy.CombatAllowedNow, Is.True);
            Assert.That(hud.Visible && ui.combat.Shown, Is.True, "shown with the local unlock");
            Assert.That(hud.FillRatio, Is.EqualTo(1f).Within(Eps));
            tools.ToggleUnlock();
            yield return Frames(2);
            Assert.That(CombatScenePolicy.CombatAllowedNow || hud.Visible || ui.combat.Shown, Is.False, "hidden when combat is not allowed");
            tools.ToggleUnlock();
            yield return Frames(2);
            Assert.That(hud.Visible && ui.combat.Shown, Is.True);

            // 피해 15 → 85: 막대가 내려가고 잔상이 잠깐 남는다. 가장자리가 붉어졌다가 사라진다
            yield return Hit(health, tools, 15);
            Assert.That(health.Current, Is.EqualTo(85));
            Assert.That(hud.TargetRatio, Is.EqualTo(0.85f).Within(0.001f), "follows the real HP at once");
            Assert.That(hud.TrailRatio, Is.EqualTo(1f).Within(Eps), "trail at the old value");
            Assert.That(hud.HurtAlpha, Is.GreaterThan(0.3f), "hurt edge");
            yield return WaitUntil(() => Mathf.Abs(hud.FillRatio - 0.85f) < 0.001f, 2f, "bar reaches the real HP");
            yield return WaitUntil(() => Mathf.Abs(hud.TrailRatio - 0.85f) < 0.001f, 3f, "trail follows");
            yield return WaitUntil(() => hud.HurtAlpha <= 0f, 2f, "hurt edge fades");

            // 회복 40: 붉어지지 않고 뒤로 가지 않으며 차오른다
            yield return Hit(health, tools, 55);
            yield return WaitUntil(() => hud.HurtAlpha <= 0f && Mathf.Abs(hud.FillRatio - 0.30f) < 0.001f, 4f, "settled at 30%");
            Assert.That(health.TryHeal(40), Is.EqualTo(40));
            Assert.That(hud.TargetRatio, Is.EqualTo(0.70f).Within(0.001f));
            float last = hud.FillRatio;
            bool sawMiddle = false;
            float end = Time.unscaledTime + 3f;
            while (hud.FillRatio < 0.699f && Time.unscaledTime < end)
            {
                yield return null;
                Assert.That(hud.FillRatio, Is.GreaterThanOrEqualTo(last - 0.0001f).And.LessThanOrEqualTo(0.7001f));
                if (hud.FillRatio > 0.32f && hud.FillRatio < 0.68f) sawMiddle = true;
                last = hud.FillRatio;
            }
            Assert.That(hud.FillRatio, Is.EqualTo(0.70f).Within(Eps));
            Assert.That(sawMiddle, Is.True, "bar animates (not a jump)");
            Assert.That(hud.HurtAlpha, Is.Zero, "healing does not flash");

            // 사망: 0 → 씬 안 재시작(Restored): Max/Max, 잔상·붉은 가장자리 없음
            tools.Kill();
            yield return null;
            Assert.That(health.Current == 0 && hud.TargetRatio == 0f, Is.True);
            yield return WaitUntil(() => health.IsAlive && health.Current == health.Max, 15f, "restart after death");
            yield return null;
            Assert.That(hud.Visible, Is.True);
            Assert.That(hud.FillRatio, Is.EqualTo(1f).Within(Eps));
            Assert.That(hud.TrailRatio, Is.EqualTo(1f).Within(Eps), "no leftover trail");
            Assert.That(hud.HurtAlpha, Is.Zero, "no leftover hurt edge");
        }
    }
}
