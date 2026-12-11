#if UNITY_EDITOR
using System.Collections;
using System.Text.RegularExpressions;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// ScreenFader 요청 정책과 낙하 복구 페이드(FallRecoveryFade) 통합. 실제 Player 프리팹과 GameHud 프리팹을 쓴다.
    /// 페이드는 unscaled time(실시간)이라 Time.captureDeltaTime의 영향을 받지 않는다. 그래서 페이드 시간은 프레임 수가 아니라 Time.unscaledTime으로 잰다.
    /// </summary>
    public sealed class ScreenFadeTests : LockOnFixture
    {
        GameplayInputGate gate;
        FallRecovery recovery;
        FallRecoverySettings settings;
        FallRecoveryFade adapter;
        FadeTuning tuning;
        ScreenFader fader;
        Transform spawn;
        static readonly Vector3 Void = new(150f, 2f, 0f);

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SetUpWorld();
            gate = player.AddComponent<GameplayInputGate>();
            reader.Gate = gate;
            var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
            extras.Add(hudGo);
            fader = hudGo.GetComponent<GameHud>().ScreenFader;
            settings = ScriptableObject.CreateInstance<FallRecoverySettings>();
            tuning = FadeTuning.CreateDefault();
            extras.Add(settings);
            extras.Add(tuning);
            spawn = new GameObject("Spawn").transform;
            spawn.position = new Vector3(0f, 0f, -5f);
            extras.Add(spawn.gameObject);
            var go = new GameObject("FallRecovery");
            go.SetActive(false);
            recovery = go.AddComponent<FallRecovery>();
            recovery.Configure(pc, cam, spawn, settings);
            adapter = go.AddComponent<FallRecoveryFade>();
            adapter.Fader = fader;
            adapter.Recovery = recovery;
            go.SetActive(true);
            extras.Add(go);
            pc.ManualSimulation = false;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            TearDownWorld();
            yield return null;
        }

        static IEnumerator Realtime(float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (Time.unscaledTime < end) yield return null;
            yield return null;
        }

        static IEnumerator Frames60(float seconds)
        {
            int n = Mathf.RoundToInt(seconds * 60f);
            for (int i = 0; i < n; i++) yield return null;
        }

        IEnumerator StandAt(Vector3 feet)
        {
            pc.Teleport(feet, 0f);
            pc.SetCommand(default);
            yield return Frames60(0.6f);
        }

        // ------------------------------------------------------------------ ScreenFader

        [UnityTest]
        public IEnumerator Fader_FadesWithUnscaledTime_AndZeroIsInstant()
        {
            Assert.That(fader.Alpha, Is.Zero, "starts transparent");
            Time.timeScale = 0f; // unscaled: 일시정지 중에도 진행
            float start = Time.unscaledTime;
            var h = fader.FadeOut(0.5f);
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Running));
            while (Time.unscaledTime - start < 0.25f) yield return null;
            float expected = (Time.unscaledTime - start) / 0.5f;
            Assert.That(fader.Alpha, Is.EqualTo(expected).Within(0.12f), "alpha follows unscaled time while timeScale = 0");
            yield return h.Wait();
            float took = Time.unscaledTime - start;
            Assert.That(took, Is.EqualTo(0.5f).Within(0.1f), "completes after its unscaled duration");
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.EqualTo(1f));
            Time.timeScale = 1f;
            var instant = fader.FadeIn(0f);
            Assert.That(instant.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.Zero);
            var neg = fader.FadeOut(-3f);
            Assert.That(neg.Status, Is.EqualTo(FadeStatus.Completed), "negative duration is treated as instant");
            fader.SetAlpha(0f);
        }

        [UnityTest]
        public IEnumerator Fader_Replacement_ContinuesFromCurrentAlpha_StaleOwnerCannotClear()
        {
            var a = fader.FadeOut(1f);
            yield return Realtime(0.4f);
            float mid = fader.Alpha;
            Assert.That(mid, Is.InRange(0.2f, 0.8f));
            var b = fader.FadeIn(1f);
            Assert.That(a.Status, Is.EqualTo(FadeStatus.Replaced));
            Assert.That(fader.Alpha, Is.EqualTo(mid), "a new request starts from the current alpha");
            yield return null;
            Assert.That(fader.Alpha, Is.LessThanOrEqualTo(mid).And.GreaterThan(mid - 0.15f), "reversal continues from the current alpha (no jump)");
            Assert.That(fader.Cancel(a), Is.False, "a replaced request cannot cancel the new one");
            Assert.That(fader.ReleaseIfCurrent(a), Is.Null, "a replaced request cannot clear the screen");
            var c = fader.FadeOut(0f); // 다른 소유자가 화면을 검게 함
            Assert.That(fader.ReleaseIfCurrent(b), Is.Null);
            Assert.That(fader.Alpha, Is.EqualTo(1f), "another owner's black stays");
            Assert.That(fader.ReleaseIfCurrent(c), Is.Not.Null);
            Assert.That(fader.Alpha, Is.Zero);
            var d = fader.FadeOut(1f);
            Assert.That(fader.Cancel(d), Is.True);
            Assert.That(d.Status, Is.EqualTo(FadeStatus.Cancelled));
            yield return d.Wait(); // 취소된 대기자는 바로 끝난다
            fader.SetAlpha(0f);
        }

        [UnityTest]
        public IEnumerator Fader_Disable_CancelsAndClears()
        {
            var h = fader.FadeOut(1f);
            yield return Realtime(0.3f);
            Assert.That(fader.Alpha, Is.GreaterThan(0f));
            fader.enabled = false;
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Cancelled));
            Assert.That(fader.Alpha, Is.Zero, "disable never leaves the screen black");
            fader.enabled = true;
            yield return Realtime(0.2f);
            Assert.That(fader.Alpha, Is.Zero, "no resume after re-enable");
        }

        // ------------------------------------------------------------------ 비활성 페이더 요청(R-2)

        [UnityTest]
        public IEnumerator InactiveFader_ComponentDisabled_FadeOutIsCancelled_AndNeverBlackens()
        {
            fader.enabled = false;
            var h = fader.FadeOut(0.25f);
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Cancelled), "a darkening request is refused while inactive");
            Assert.That(fader.Alpha, Is.Zero);
            yield return h.Wait(); // 거부된 요청의 Wait는 바로 끝난다
            fader.enabled = true;
            yield return Realtime(0.35f);
            Assert.That(fader.Alpha, Is.Zero, "the refused request does not resume on re-enable");
            Assert.That(fader.IsFading, Is.False);
        }

        [UnityTest]
        public IEnumerator InactiveFader_ComponentDisabled_SetAlphaOneIsCancelled()
        {
            fader.enabled = false;
            var h = fader.SetAlpha(1f);
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Cancelled));
            Assert.That(fader.Alpha, Is.Zero);
            fader.enabled = true;
            yield return null;
            Assert.That(fader.Alpha, Is.Zero);
        }

        [UnityTest]
        public IEnumerator InactiveFader_GameObjectInactive_SetAlphaOneIsCancelled_ClearAfterReactivate()
        {
            fader.gameObject.SetActive(false);
            var h = fader.SetAlpha(1f);
            Assert.That(h.Status, Is.EqualTo(FadeStatus.Cancelled));
            Assert.That(fader.Alpha, Is.Zero);
            fader.gameObject.SetActive(true);
            yield return null;
            Assert.That(fader.Alpha, Is.Zero, "no black screen appears on reactivation");
        }

        [UnityTest]
        public IEnumerator InactiveFader_ClearingRequestsComplete()
        {
            fader.enabled = false;
            var a = fader.SetAlpha(0f);
            Assert.That(a.Status, Is.EqualTo(FadeStatus.Completed));
            var b = fader.FadeIn(0.25f);
            Assert.That(b.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.Zero);
            yield return b.Wait();
            fader.enabled = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator InactiveFader_AfterReactivation_NormalFadesWork()
        {
            fader.enabled = false;
            fader.FadeOut(0.25f);
            fader.enabled = true;
            var o = fader.FadeOut(0.2f);
            Assert.That(o.Status, Is.EqualTo(FadeStatus.Running));
            yield return o.Wait();
            Assert.That(o.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.EqualTo(1f));
            var i = fader.FadeIn(0.2f);
            yield return i.Wait();
            Assert.That(i.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.Zero);
        }

        // ------------------------------------------------------------------ 낙하 복구 페이드

        [UnityTest]
        public IEnumerator Recovery_FadesOut_TeleportsWhenBlack_FadesIn_ThenHolds()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            Assert.That(recovery.Transition, Is.SameAs(adapter));
            // 시각: 페이드는 실시간(unscaled), 복구 유지 시간은 기존대로 scaled(WaitForSeconds)다.
            float alphaAtTeleport = -1f, teleportReal = -1f, clearReal = -1f, clearScaled = -1f, releaseScaled = -1f, startReal = -1f;
            bool blockedWhileFadingIn = false;
            recovery.RecoveryStarted += r => startReal = Time.unscaledTime;
            recovery.RecoveryTeleported += p => { alphaAtTeleport = fader.Alpha; teleportReal = Time.unscaledTime; };
            recovery.RecoveryFinished += () => releaseScaled = Time.time;
            pc.Teleport(Void, 0f);
            float limit = Time.unscaledTime + 8f;
            while (releaseScaled < 0f && Time.unscaledTime < limit)
            {
                yield return null;
                if (teleportReal > 0f && clearReal < 0f)
                {
                    if (fader.Alpha <= 0f) { clearReal = Time.unscaledTime; clearScaled = Time.time; }
                    else blockedWhileFadingIn |= gate.IsBlockedBy(recovery);
                }
            }
            Assert.That(startReal, Is.GreaterThan(0f), "recovery started");
            Assert.That(alphaAtTeleport, Is.EqualTo(1f), "teleport happens only when the screen is fully black");
            Assert.That(fader.Alpha, Is.Zero, "screen restored after recovery");
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(blockedWhileFadingIn, Is.True, "input stays blocked while the screen fades back in");
            TestContext.WriteLine($"fade-out {teleportReal - startReal:F2}s real, fade-in {clearReal - teleportReal:F2}s real, hold after clear {releaseScaled - clearScaled:F2}s scaled");
            Assert.That(teleportReal - startReal, Is.EqualTo(0.25f).Within(0.1f), "fade-out 0.25 s (unscaled) before the teleport");
            Assert.That(clearReal - teleportReal, Is.EqualTo(0.25f).Within(0.1f), "fade-in 0.25 s (unscaled)");
            Assert.That(releaseScaled - clearScaled, Is.EqualTo(0.2f).Within(0.04f), "then the existing 0.2 s input hold");
        }

        [UnityTest]
        public IEnumerator Recovery_DisabledWhileBlack_ClearsScreen()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return Realtime(0.1f);
            Assert.That(fader.Alpha, Is.GreaterThan(0.1f));
            recovery.enabled = false; // 복구 취소(순간 이동 전)
            yield return Realtime(0.4f);
            Assert.That(fader.Alpha, Is.Zero, "a cancelled recovery does not leave the screen black");
            Assert.That(gate.IsBlocked, Is.False);
            recovery.enabled = true;
        }

        [UnityTest]
        public IEnumerator Recovery_DisabledAfterTeleport_ClearsScreen()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            bool teleported = false;
            recovery.RecoveryTeleported += p => teleported = true;
            Assert.That(recovery.RequestRecovery(), Is.True);
            float limit = Time.unscaledTime + 3f;
            while (!teleported && Time.unscaledTime < limit) yield return null;
            Assert.That(teleported, Is.True);
            Assert.That(fader.Alpha, Is.GreaterThan(0.5f), "still mostly black right after the teleport");
            recovery.enabled = false; // 복원(페이드 인) 중 취소
            yield return Realtime(0.4f);
            Assert.That(fader.Alpha, Is.Zero);
            recovery.enabled = true;
        }

        [UnityTest]
        public IEnumerator AdapterDisabled_MidFade_ClearsOwnFade_RecoveryStillCompletes()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return Realtime(0.1f);
            Assert.That(fader.Alpha, Is.GreaterThan(0f));
            adapter.enabled = false;
            Assert.That(fader.Alpha, Is.Zero, "adapter disable clears its own fade at once");
            float t = 0f;
            while (recovery.IsRecovering && t < 3f) { t += 1f / 60f; yield return null; }
            Assert.That(recovery.IsRecovering, Is.False, "the running recovery is not stuck waiting");
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(recovery.Transition, Is.Null, "disabled adapter unregisters itself");
            Assert.That(recovery.RequestRecovery(), Is.True, "recovery works without a transition");
            t = 0f;
            while (recovery.IsRecovering && t < 3f) { t += 1f / 60f; yield return null; }
            Assert.That(recovery.RecoveryCount, Is.GreaterThanOrEqualTo(1));
            adapter.enabled = true;
            Assert.That(recovery.Transition, Is.SameAs(adapter));
        }

        [UnityTest]
        public IEnumerator Recovery_OtherOwnerTakesFader_IsNotCleared()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return Realtime(0.1f);
            var other = fader.FadeOut(0f); // 예: 스테이지 전환이 화면을 맡음
            float t = 0f;
            while (recovery.IsRecovering && t < 3f) { t += 1f / 60f; yield return null; }
            Assert.That(recovery.IsRecovering, Is.False, "replaced fade ends the wait (no hang)");
            Assert.That(fader.Alpha, Is.EqualTo(1f), "the other owner's black is kept");
            Assert.That(fader.Current, Is.SameAs(other));
            fader.SetAlpha(0f);
        }

        [UnityTest]
        public IEnumerator RecoveryFailure_ClearsScreen()
        {
            Wall(spawn.position + Vector3.up, new Vector3(1.5f, 2f, 1.5f));
            recovery.ClearSafePosition();
            LogAssert.Expect(LogType.Error, new Regex("No usable recovery position"));
            pc.Teleport(Void, 0f);
            // 낙하는 논리 시간, 페이드아웃은 실시간이라 고정 프레임 수 대신 실패 판정을 기다린다. 상한은 실제 시간이다.
            float start = Time.realtimeSinceStartup;
            int frames = 0;
            while (!recovery.HasFailed && Time.realtimeSinceStartup - start < 4f) { frames++; yield return null; }
            string state = $"recovering={recovery.IsRecovering}, failed={recovery.HasFailed} ({recovery.LastFailure}), gate owners=[{gate.DescribeOwners()}], " +
                           $"fader alpha={fader.Alpha:F3}, fade={(fader.Current != null ? $"#{fader.Current.Id}->{fader.Current.TargetAlpha} {fader.Current.Status}" : "none")}";
            TestContext.WriteLine($"recovery failure after {Time.realtimeSinceStartup - start:F3}s real / {frames} frames: {state}");
            if (!recovery.HasFailed) Assert.Fail($"recovery failure was not reached within 4 s real time ({frames} frames): {state}");
            Assert.That(recovery.HasFailed, Is.True);
            yield return Realtime(0.4f);
            Assert.That(fader.Alpha, Is.Zero, "failure (no AfterTeleport) does not leave the screen black");
            Assert.That(gate.IsBlocked, Is.False);
        }
        // ------------------------------------------------------------------ 비활성 페이더와 낙하 복구(기술 부채 C)

        IEnumerator RecoverWithInactiveFader(System.Action deactivate, System.Action reactivate, string label)
        {
            yield return StandAt(new Vector3(2f, 0f, 1f));
            Assert.That(recovery.HasSafePosition, Is.True, "a safe position is recorded before the fall");
            Vector3 safe = recovery.SafePosition;
            var other = new object();
            gate.Block(other);
            deactivate();
            Assert.That(fader.isActiveAndEnabled, Is.False, label + ": fader is inactive");
            bool teleported = false;
            Vector3 teleportedTo = default;
            recovery.RecoveryTeleported += p => { teleported = true; teleportedTo = p; };
            Assert.That(recovery.RequestRecovery(), Is.True);
            Assert.That(gate.IsBlockedBy(recovery), Is.True);
            float start = Time.realtimeSinceStartup;
            while (recovery.IsRecovering && Time.realtimeSinceStartup - start < 5f) yield return null;
            string state = $"{label}: recovering={recovery.IsRecovering}, count={recovery.RecoveryCount}, failed={recovery.HasFailed}, teleported={teleported}, " +
                           $"alpha={fader.Alpha:F3}, gate owners=[{gate.DescribeOwners()}], real {Time.realtimeSinceStartup - start:F2}s";
            if (recovery.IsRecovering) Assert.Fail("recovery with an inactive fader did not finish within 5 s real time: " + state);
            Assert.That(recovery.HasFailed, Is.False, state);
            Assert.That(teleported, Is.True, state);
            Assert.That(Vector3.Distance(teleportedTo, safe), Is.LessThan(0.05f), "teleported to the safe position: " + state);
            Assert.That(Vector3.Distance(pc.transform.position, safe), Is.LessThan(0.3f), state);
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1), state);
            Assert.That(fader.Alpha, Is.Zero, state);
            Assert.That(gate.IsBlockedBy(recovery), Is.False, "the recovery's block is released: " + state);
            Assert.That(gate.IsBlockedBy(other), Is.True, "another owner's block is kept: " + state);
            reactivate();
            yield return null;
            Assert.That(fader.isActiveAndEnabled, Is.True);
            Assert.That(fader.Alpha, Is.Zero, "re-enabling the fader does not bring back a black screen: " + state);
            yield return Realtime(0.3f);
            Assert.That(fader.Alpha, Is.Zero);
            gate.Unblock(other);
        }

        [UnityTest]
        public IEnumerator Recovery_WithFaderComponentDisabled_CompletesAndScreenStaysClear() =>
            RecoverWithInactiveFader(() => fader.enabled = false, () => fader.enabled = true, "component disabled");

        [UnityTest]
        public IEnumerator Recovery_WithFaderGameObjectInactive_CompletesAndScreenStaysClear() =>
            RecoverWithInactiveFader(() => fader.gameObject.SetActive(false), () => fader.gameObject.SetActive(true), "GameObject inactive");
    }
}
#endif
