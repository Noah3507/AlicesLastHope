using System;
using AlicesLastHope.Interaction;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 바닥에 떨어진 크로노 하나(Step 15, DD-143). 적과 무관한 별도 오브젝트라 적이 사라져도 남는다. 기존 F 상호작용으로 한 번 줍는다.
    /// 모양은 자식 visual만 바꾸면 된다(지금은 임시 금화).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Interactable))]
    public sealed class ChronoDrop : MonoBehaviour
    {
        public const string Prompt = "크로노 줍기";

        [Tooltip("임시 금화. 실제 모델로 바꿀 때 이 자식만 교체한다.")]
        [SerializeField] Transform visual;
        [SerializeField, Min(0f)] float spinDegreesPerSecond = 90f;

        Interactable target;
        Func<ChronoDrop, bool> collect;

        /// <summary>세션 기록 식별자. 검수용 드롭은 비어 있다(기록을 바꾸지 않는다).</summary>
        public string DropId { get; private set; }
        public int Amount { get; private set; }
        public bool IsDev => string.IsNullOrEmpty(DropId);
        public Interactable Target => target != null ? target : target = GetComponent<Interactable>();

        public void Setup(string id, int amount, float radius, Func<ChronoDrop, bool> onCollect)
        {
            DropId = id;
            Amount = amount;
            collect = onCollect;
            var t = Target;
            t.PromptText = Prompt;
            t.ApproachRadius = radius;
            t.HeightBelow = 1f;
            t.HeightAbove = 1.5f;
            t.RequireCameraAim = false; // 바닥의 작은 물건이라 정확히 겨누지 않아도 된다. 조준 각도 우선순위는 그대로라 바라보는 다른 대상이 먼저다
            t.RequireLineOfSight = false;
            t.SingleUse = true;
            t.RequestHandler = _ => collect != null && collect(this);
            t.SetInteractable(false);
        }

        void Update()
        {
            if (visual != null) visual.Rotate(0f, spinDegreesPerSecond * Time.deltaTime, 0f, Space.World);
        }
    }
}
