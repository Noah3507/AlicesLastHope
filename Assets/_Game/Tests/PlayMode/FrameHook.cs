using System;
using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>지정한 실행 순서로 다음 Update에서 한 번 동작을 실행하는 테스트용 컴포넌트(-300: 입력 제한 게이트·입력 판독 앞, -75: 입력 판독과 이동 사이, -45: 이동과 카메라 사이, 100: 카메라 뒤).</summary>
    public abstract class FrameHook : MonoBehaviour
    {
        Action action;

        public static FrameHook Create(int executionOrder, Action action)
        {
            var go = new GameObject("FrameHook_" + executionOrder);
            go.SetActive(false);
            FrameHook hook = executionOrder < -100 ? go.AddComponent<FrameHookEarly>()
                : executionOrder < -50 ? go.AddComponent<FrameHookMiddle>()
                : executionOrder < -40 ? go.AddComponent<FrameHookBeforeCamera>()
                : (FrameHook)go.AddComponent<FrameHookLate>();
            hook.action = action;
            go.SetActive(true);
            return hook;
        }

        protected void Update()
        {
            var a = action;
            action = null;
            a?.Invoke();
        }
    }
}
