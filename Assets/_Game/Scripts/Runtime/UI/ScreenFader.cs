using System.Collections;
using UnityEngine;

namespace AlicesLastHope.UI
{
    public enum FadeStatus
    {
        Running = 0,
        /// <summary>목표 알파에 도달했다.</summary>
        Completed = 1,
        /// <summary>다른 요청(FadeOut·FadeIn·SetAlpha)이 이 요청을 대체했다. 화면은 새 요청이 맡는다.</summary>
        Replaced = 2,
        /// <summary>요청자가 취소했거나 페이더가 비활성화됐다.</summary>
        Cancelled = 3,
    }

    /// <summary>
    /// 페이드 요청 하나. 기다리는 쪽은 <see cref="Wait"/>를 yield하면 완료·대체·취소 중 하나로 반드시 끝난다(무한 대기 없음).
    /// </summary>
    public sealed class FadeHandle
    {
        internal FadeHandle(int id, float target)
        {
            Id = id;
            TargetAlpha = target;
        }

        public int Id { get; }
        public float TargetAlpha { get; }
        public FadeStatus Status { get; internal set; }
        public bool IsDone => Status != FadeStatus.Running;

        public IEnumerator Wait()
        {
            while (Status == FadeStatus.Running) yield return null;
        }
    }

    /// <summary>
    /// 공통 화면 페이드(TD-05). 알파 1 = 화면이 완전히 검다, 0 = 투명(게임 화면이 보인다).
    /// FadeOut = 0→1(암전), FadeIn = 1→0(복원). 시간은 unscaled time이라 Time.timeScale = 0에서도 멈추지 않는다.
    ///
    /// 단일 실행 정책: 한 번에 하나의 요청만 화면을 맡는다. 새 요청은 현재 알파에서 이어서 시작하고, 이전 요청은 Replaced로 끝난다.
    /// 오래된 요청의 정리 코드는 <see cref="ReleaseIfCurrent"/>로, 자기 요청이 아직 현재일 때만 화면을 되돌린다(다른 소유자의 새 암전을 풀지 않음).
    /// 비활성화되면 진행 중인 요청을 Cancelled로 끝내고 화면을 투명하게 되돌린다(검은 화면이 남지 않음).
    /// 대사 진행·스테이지 전환·낙하 복구의 규칙은 이 컴포넌트가 아니라 호출자가 가진다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenFader : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;

        FadeHandle current;
        float from;
        float duration;
        float elapsed;
        int nextId;

        public float Alpha => group != null ? group.alpha : 0f;
        public bool IsFading => current != null && current.Status == FadeStatus.Running;
        /// <summary>마지막 요청(진행 중이거나 끝난). 없으면 null.</summary>
        public FadeHandle Current => current;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group != null)
            {
                group.interactable = false;
                group.blocksRaycasts = false;
            }
        }

        public FadeHandle FadeOut(float seconds) => StartFade(1f, seconds);
        public FadeHandle FadeIn(float seconds) => StartFade(0f, seconds);

        /// <summary>즉시 알파를 정한다. 진행 중인 요청은 Replaced로 끝난다. 돌려주는 요청은 이미 Completed다.</summary>
        public FadeHandle SetAlpha(float alpha)
        {
            var handle = Begin(Clamp01(alpha));
            ApplyAlpha(handle.TargetAlpha);
            Finish(FadeStatus.Completed);
            return handle;
        }

        /// <summary>handle이 아직 현재 요청이면 취소한다(알파는 그대로). 대체된 요청이면 아무 일도 하지 않고 false.</summary>
        public bool Cancel(FadeHandle handle)
        {
            if (handle == null || handle != current || handle.IsDone) return false;
            Finish(FadeStatus.Cancelled);
            return true;
        }

        /// <summary>
        /// 요청자의 정리용: handle이 아직 마지막 요청이면(진행 중이든 끝났든) 화면을 투명하게 되돌린다(seconds 동안 페이드 인, 0이면 즉시).
        /// 그 사이 다른 요청이 화면을 맡았으면 아무것도 하지 않고 null.
        /// </summary>
        public FadeHandle ReleaseIfCurrent(FadeHandle handle, float seconds = 0f)
        {
            if (handle == null || handle != current) return null;
            return seconds > 0f && isActiveAndEnabled ? FadeIn(seconds) : SetAlpha(0f);
        }

        FadeHandle StartFade(float target, float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0f) seconds = 0f;
            var handle = Begin(target);
            from = Alpha;
            duration = seconds;
            elapsed = 0f;
            if (seconds <= 0f || Mathf.Approximately(from, target) || !isActiveAndEnabled)
            {
                ApplyAlpha(target);
                Finish(FadeStatus.Completed);
            }
            return handle;
        }

        FadeHandle Begin(float target)
        {
            if (current != null && current.Status == FadeStatus.Running) current.Status = FadeStatus.Replaced;
            current = new FadeHandle(++nextId, target);
            return current;
        }

        void Finish(FadeStatus status)
        {
            if (current != null && current.Status == FadeStatus.Running) current.Status = status;
        }

        void Update()
        {
            if (!IsFading) return;
            elapsed += Time.unscaledDeltaTime;
            float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
            ApplyAlpha(Mathf.Lerp(from, current.TargetAlpha, t));
            if (t >= 1f) Finish(FadeStatus.Completed);
        }

        void OnDisable()
        {
            Finish(FadeStatus.Cancelled);
            ApplyAlpha(0f);
        }

        void ApplyAlpha(float alpha)
        {
            if (group != null) group.alpha = alpha;
        }

        static float Clamp01(float v) => float.IsNaN(v) ? 0f : Mathf.Clamp01(v);
    }
}
