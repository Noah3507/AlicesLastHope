// 대사/이벤트 트리거 구역 (같은 오브젝트의 BoxCollider 범위, isTrigger).
// 플레이어가 들어오면 onEnter → AliceLevelEvents.OnTriggered. 어떤 대사를 낼지(분기 포함)는 개발 쪽에서 결정.
// oneShot 을 끄면 들어올 때마다 발동. 플레이어 위치를 직접 확인하므로 Rigidbody 없이도 동작.
using UnityEngine;
using UnityEngine.Events;

namespace AliceLevel
{
    [RequireComponent(typeof(BoxCollider))]
    public class AliceTriggerZone : AliceProgressNode
    {
        public bool oneShot = false;
        public UnityEvent onEnter = new UnityEvent();

        BoxCollider box; bool wasInside;

        void Awake() { box = GetComponent<BoxCollider>(); box.isTrigger = true; }

        void Update()
        {
            var p = AliceLevelEvents.FindPlayer(); if (p == null || box == null) return;
            bool inside = Contains(p.position + Vector3.up * 0.3f);
            if (inside && !wasInside) Enter();
            wasInside = inside;
        }

        bool Contains(Vector3 world)
        {
            var l = transform.InverseTransformPoint(world) - box.center; var h = box.size * 0.5f;
            return Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z;
        }

        void Enter()
        {
            if (!RequirementsMet || (oneShot && Done)) return;
            Done = true;
            onEnter?.Invoke();
            AliceLevelEvents.Raise(this);
        }

        public override void ResetProgress() { base.ResetProgress(); wasInside = false; }

        void OnDrawGizmos()
        {
            var b = GetComponent<BoxCollider>(); if (b == null) return;
            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.5f); Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(b.center, b.size);
        }
    }
}
