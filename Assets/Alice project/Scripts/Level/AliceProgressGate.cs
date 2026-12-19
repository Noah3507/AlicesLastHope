// 진행 관문: requires 가 모두 끝나면 한 번 실행 (예: 큰 문·작은 문 둘 다 확인 → 통로 투명벽 해제).
using UnityEngine;
using UnityEngine.Events;

namespace AliceLevel
{
    public class AliceProgressGate : AliceProgressNode
    {
        [Tooltip("관문이 열리면 꺼지는 오브젝트 (투명벽 등)")]
        public GameObject[] hideOnComplete;
        public GameObject[] showOnComplete;
        public UnityEvent onComplete = new UnityEvent();

        void Update()
        {
            if (Done || requires == null || requires.Length == 0 || !RequirementsMet) return;
            Done = true;
            if (hideOnComplete != null) foreach (var g in hideOnComplete) if (g) g.SetActive(false);
            if (showOnComplete != null) foreach (var g in showOnComplete) if (g) g.SetActive(true);
            onComplete?.Invoke();
            AliceLevelEvents.Raise(this);
        }
    }
}
