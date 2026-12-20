using System;
using System.Collections;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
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
    /// Step 12 체력 HUD(DD-119~DD-121)를 실제 CombatTest 씬에서 확인한다: 배치·캔버스, 로컬 해금 표시, 피해 15 → 85, 잔상 0.5초 유지·0.3초 감소,
    /// 30% 경계 위험 프레임·깜빡임, 회복 0.5초 채움, 사망 0, 사망 뒤 재시작(체크포인트 재시작과 같은 Restored 경로)에서 Max/Max·잔상·위험 해제.
    /// 시간은 HUD와 같은 Time.unscaledTime으로 잰다.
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

        static void AssertPlaced(Transform root, string name, float x, float y, float w, float h)
        {
            var r = (RectTransform)root.Find(name);
            Assert.That(r, Is.Not.Null, name);
            Assert.That(r.anchorMin, Is.EqualTo(new Vector2(0f, 1f)), name + " top-left anchor");
            Assert.That(r.anchoredPosition.x, Is.EqualTo(x).Within(0.01f), name + " x");
            Assert.That(r.anchoredPosition.y, Is.EqualTo(-y).Within(0.01f), name + " y");
            Assert.That(r.sizeDelta, Is.EqualTo(new Vector2(w, h)), name + " size");
        }

        [UnityTest]
        public IEnumerator CombatTest_HpHud_Layout_Visibility_Trail_Danger_Heal_Death_Reset()
        {
            yield return Load(CombatTestPath);
            yield return Frames(10);
            var huds = Object.FindObjectsByType<ForestHpHud>(FindObjectsSortMode.None);
            Assert.That(huds.Length, Is.EqualTo(1), "one HP HUD");
            var hud = huds[0];
            var tools = Object.FindAnyObjectByType<DevCombatTestTools>();
            var health = Object.FindAnyObjectByType<PlayerCombat>().Health;
            Assert.That(hud.Health, Is.SameAs(health));

            // 캔버스·배치(적용가이드 1920×1080 좌표)
            var canvas = hud.GetComponentInParent<Canvas>();
            Assert.That(canvas.sortingOrder, Is.EqualTo(99));
            var scaler = canvas.GetComponent<CanvasScaler>();
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(0.5f));
            Assert.That(Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Count(c => c.GetComponentInChildren<ForestHpHud>() != null), Is.EqualTo(1), "one HUD canvas");
            Assert.That(Object.FindAnyObjectByType<EventSystem>(), Is.Null, "no EventSystem added");
            AssertPlaced(hud.transform, "RoseFrame", 36f, 31f, 100f, 100f);
            AssertPlaced(hud.transform, "BarFrame", 120f, 69f, 468f, 36f);
            AssertPlaced(hud.transform, "FillArea", 128f, 80f, 420f, 14f);
            Assert.That(hud.transform.Find("RoseFrame").GetComponent<Image>().sprite.name, Is.EqualTo("UI_HPRose_01"));
            Assert.That(hud.transform.Find("BarFrame").GetComponent<Image>().sprite.name, Is.EqualTo("UI_HPBar_01"));

            // 로컬 해금에 따라 표시
            Assert.That(CombatScenePolicy.CombatAllowedNow, Is.True);
            Assert.That(hud.Visible, Is.True, "shown with the local unlock");
            Assert.That(hud.Text, Is.EqualTo("HP 100/100"));
            Assert.That(hud.FillRatio, Is.EqualTo(1f).Within(Eps));
            tools.ToggleUnlock();
            yield return Frames(2);
            Assert.That(CombatScenePolicy.CombatAllowedNow || hud.Visible, Is.False, "hidden when combat is not allowed");
            tools.ToggleUnlock();
            yield return Frames(2);
            Assert.That(hud.Visible, Is.True);

            // 피해 15 → 85, 체력 즉시, 잔상 0.5초 유지 뒤 0.3초 감소
            yield return Hit(health, tools, 15);
            float hitAt = Time.unscaledTime; // HUD는 같은 프레임의 unscaledTime으로 잔상을 시작한다
            Assert.That(health.Current, Is.EqualTo(85));
            Assert.That(hud.Text, Is.EqualTo("HP 85/100"));
            Assert.That(hud.FillRatio, Is.EqualTo(0.85f).Within(Eps), "health bar drops at once");
            Assert.That(hud.TrailRatio, Is.EqualTo(1f).Within(Eps), "gold trail at the old value");
            int heldFrames = 0;
            while (Time.unscaledTime - hitAt < 0.45f)
            {
                yield return null;
                if (Time.unscaledTime - hitAt < 0.45f) { Assert.That(hud.TrailRatio, Is.EqualTo(1f).Within(Eps), "trail held for 0.5 s"); heldFrames++; }
            }
            Assert.That(heldFrames, Is.GreaterThan(0), "sampled during the hold");
            yield return WaitUntil(() => Time.unscaledTime - hitAt > 0.85f, 2f, "past 0.8 s");
            yield return null;
            Assert.That(hud.TrailRatio, Is.EqualTo(0.85f).Within(Eps), "trail gone after 0.8 s");
            Assert.That(hud.IsDanger || hud.ShowsDangerArt, Is.False);

            // 30% 경계: 31 정상, 30 위험(위험 아트 + 1초 주기 깜빡임)
            yield return Hit(health, tools, 54);
            Assert.That(health.Current, Is.EqualTo(31));
            yield return null;
            Assert.That(hud.IsDanger || hud.ShowsDangerArt, Is.False, "31% normal");
            Assert.That(hud.FrameAlpha, Is.EqualTo(1f));
            yield return Hit(health, tools, 1);
            Assert.That(health.Current, Is.EqualTo(30));
            yield return null;
            Assert.That(hud.IsDanger && hud.ShowsDangerArt, Is.True, "30% danger frame");
            float minAlpha = 1f, maxAlpha = 0f;
            float end = Time.unscaledTime + 1.05f;
            while (Time.unscaledTime < end) { minAlpha = Mathf.Min(minAlpha, hud.FrameAlpha); maxAlpha = Mathf.Max(maxAlpha, hud.FrameAlpha); yield return null; }
            Assert.That(minAlpha, Is.LessThan(0.6f), "blinks down");
            Assert.That(maxAlpha, Is.GreaterThan(0.95f), "blinks back up within 1 s");

            // 회복 40 → 70: 0.5초 동안 채움, 30% 초과로 정상 복귀
            Assert.That(health.TryHeal(40), Is.EqualTo(40));
            float healAt = Time.unscaledTime;
            Assert.That(hud.Text, Is.EqualTo("HP 70/100"), "number follows the real HP at once");
            Assert.That(hud.FillRatio, Is.EqualTo(0.30f).Within(Eps), "bar starts filling from the old value");
            bool sawMiddle = false;
            float last = hud.FillRatio;
            while (Time.unscaledTime - healAt < 0.6f)
            {
                yield return null;
                float r = hud.FillRatio;
                Assert.That(r, Is.GreaterThanOrEqualTo(last - 0.0001f), "filling never runs backwards");
                Assert.That(r, Is.LessThanOrEqualTo(0.70f + 0.0001f));
                if (r > 0.32f && r < 0.68f) sawMiddle = true;
                last = r;
            }
            yield return null;
            Assert.That(sawMiddle, Is.True, "bar animates (not a jump)");
            Assert.That(hud.FillRatio, Is.EqualTo(0.70f).Within(Eps), "filled after 0.5 s");
            Assert.That(hud.IsDanger || hud.ShowsDangerArt, Is.False, "back to normal above 30%");
            Assert.That(hud.FrameAlpha, Is.EqualTo(1f));

            // 사망: 0 → 씬 안 재시작(Restored): Max/Max, 잔상·위험 없음
            tools.Kill();
            yield return null;
            Assert.That(health.Current, Is.Zero);
            Assert.That(hud.Text, Is.EqualTo("HP 0/100"));
            Assert.That(hud.FillRatio, Is.EqualTo(0f).Within(Eps));
            Assert.That(hud.ShowsDangerArt, Is.True);
            yield return WaitUntil(() => health.IsAlive && health.Current == health.Max, 15f, "restart after death");
            yield return null;
            Assert.That(hud.Visible, Is.True);
            Assert.That(hud.Text, Is.EqualTo($"HP {health.Max}/{health.Max}"), "Max/Max after restart");
            Assert.That(hud.FillRatio, Is.EqualTo(1f).Within(Eps));
            Assert.That(hud.TrailRatio, Is.EqualTo(1f).Within(Eps), "no leftover trail");
            Assert.That(hud.IsDanger || hud.ShowsDangerArt, Is.False, "no leftover danger");
            Assert.That(hud.FrameAlpha, Is.EqualTo(1f));
        }
    }
}
