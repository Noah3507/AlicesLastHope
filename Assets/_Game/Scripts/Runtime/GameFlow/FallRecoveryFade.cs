using System.Collections;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 낙하 복구에 화면 페이드를 끼우는 어댑터(1단계 <see cref="IFallRecoveryTransition"/> 재사용).
    /// 순서: 복구 시작(입력 제한) → 암전(fadeOut) → 완전히 검어진 뒤 순간 이동·카메라 정렬 → 복원(fadeIn) → 기존 입력 제한 유지 시간 → 해제.
    /// 복구 조건·안전 위치·자동 복구 중단 규칙은 FallRecovery 그대로다.
    /// 복구가 실패·취소되거나 이 어댑터가 꺼지면, 자기 페이드 요청이 아직 화면을 맡고 있을 때만 화면을 되돌린다(다른 소유자의 새 암전은 그대로).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FallRecoveryFade : MonoBehaviour, IFallRecoveryTransition
    {
        [SerializeField] FallRecovery recovery;
        [SerializeField] ScreenFader fader;
        [SerializeField] FadeTuning tuning;

        FadeTuning runtimeTuning;
        FadeHandle handle;
        FallRecovery subscribed;

        public FadeTuning Tuning => tuning != null ? tuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = FadeTuning.CreateDefault());
        public ScreenFader Fader { get => fader; set => fader = value; }
        public FallRecovery Recovery { get => recovery; set { if (recovery == value) return; Detach(); recovery = value; if (isActiveAndEnabled) Attach(); } }

        void OnEnable() => Attach();

        void OnDisable()
        {
            Detach();
            ReleaseOwnFade();
        }

        void Attach()
        {
            if (recovery == null || subscribed == recovery) return;
            Detach();
            subscribed = recovery;
            recovery.SetTransition(this);
            recovery.RecoveryFailed += OnRecoveryFailed;
            recovery.RecoveryCancelled += OnRecoveryCancelled;
        }

        void Detach()
        {
            if (subscribed == null) return;
            if (subscribed.Transition == (IFallRecoveryTransition)this) subscribed.SetTransition(null);
            subscribed.RecoveryFailed -= OnRecoveryFailed;
            subscribed.RecoveryCancelled -= OnRecoveryCancelled;
            subscribed = null;
        }

        public IEnumerator BeforeTeleport(FallRecoveryReason reason)
        {
            if (fader == null || !fader.isActiveAndEnabled) yield break;
            handle = fader.FadeOut(Tuning.fadeOutSeconds);
            yield return handle.Wait(); // 완료·대체·취소 중 하나로 반드시 끝난다
        }

        public IEnumerator AfterTeleport()
        {
            if (fader == null || handle == null || handle != fader.Current) { handle = null; yield break; }
            handle = fader.FadeIn(Tuning.fadeInSeconds);
            yield return handle.Wait();
            handle = null;
        }

        void OnRecoveryFailed(string _) => ReleaseOwnFade();
        void OnRecoveryCancelled() => ReleaseOwnFade();

        void ReleaseOwnFade()
        {
            if (fader != null && handle != null) fader.ReleaseIfCurrent(handle, isActiveAndEnabled ? Tuning.fadeInSeconds : 0f);
            handle = null;
        }
    }
}
