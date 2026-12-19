// F 키 상호작용 지점. 플레이어가 radius 안에 오면 상호작용 가능 (requires 가 모두 끝나 있어야 함).
// 상호작용하면: hideOnInteract 끄기(주운 물건 등) → showOnInteract 켜기 → onInteract 이벤트 → AliceLevelEvents.OnTriggered.
// 대사/안내 문구는 개발 쪽에서 OnTriggered 나 onInteract 에 연결해서 출력.
using UnityEngine;
using UnityEngine.Events;

namespace AliceLevel
{
    public class AliceInteractable : AliceProgressNode
    {
        [Tooltip("상호작용 키가 뜨는 거리 (m)")]
        public float radius = 2f;
        public bool oneShot = true;
        [Tooltip("상호작용하면 맵에서 사라지는 오브젝트 (주운 물건 등)")]
        public GameObject[] hideOnInteract;
        public GameObject[] showOnInteract;
        public UnityEvent onInteract = new UnityEvent();

        public bool CanInteract => isActiveAndEnabled && !(oneShot && Done) && RequirementsMet;

        public bool InRange(Vector3 playerPos) => (playerPos - transform.position).sqrMagnitude <= radius * radius;

        public void Interact()
        {
            if (!CanInteract) return;
            Done = true;
            if (hideOnInteract != null) foreach (var g in hideOnInteract) if (g) g.SetActive(false);
            if (showOnInteract != null) foreach (var g in showOnInteract) if (g) g.SetActive(true);
            onInteract?.Invoke();
            AliceLevelEvents.Raise(this);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
