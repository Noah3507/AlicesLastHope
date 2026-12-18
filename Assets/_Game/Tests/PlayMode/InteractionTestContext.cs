using AlicesLastHope.Interaction;
using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>테스트용 상호작용 공급자: 허용 여부와 최초 튜토리얼 상태를 직접 정하고 성공 알림을 센다.</summary>
    public sealed class InteractionTestContext : MonoBehaviour, IInteractionContext
    {
        public bool allow = true;
        public bool tutorialDone;
        public int notifyCount;
        public Interactable lastNotified;
        public System.Action<Interactable> onNotify;

        public bool CanInteract => allow;
        public bool ShowFirstUseTutorial => !tutorialDone;

        public void NotifyInteractionSucceeded(Interactable target)
        {
            notifyCount++;
            lastNotified = target;
            tutorialDone = true;
            onNotify?.Invoke(target);
        }
    }
}
