// 레벨 진행 공통: 상호작용 지점(AliceInteractable) · 대사/이벤트 트리거 구역(AliceTriggerZone) · 진행 관문(AliceProgressGate)의 바탕.
// 맵에서는 "어디서 / 무엇이 끝나야" 만 정해 둠. 대사·UI 출력은 개발 쪽에서 구현:
//   AliceLevelEvents.OnTriggered 로 어떤 지점(오브젝트 이름 = 마커 이름)이 발동했는지 받아서 처리.
// Done = 이 지점이 이미 발동했는지. 다른 지점의 requires(먼저 끝나야 함) 조건으로 씀.
using System;
using UnityEngine;

namespace AliceLevel
{
    public abstract class AliceProgressNode : MonoBehaviour
    {
        public bool Done { get; protected set; }

        [Tooltip("이 지점들이 모두 끝나야 동작함")]
        public AliceProgressNode[] requires;

        public bool RequirementsMet
        {
            get
            {
                if (requires != null) foreach (var r in requires) if (r != null && !r.Done) return false;
                return true;
            }
        }

        public virtual void ResetProgress() { Done = false; }
    }

    public static class AliceLevelEvents
    {
        /// <summary>상호작용/구역/관문이 발동하면 호출됨 (보낸 지점). 개발 쪽 대사·UI 연결용.</summary>
        public static event Action<AliceProgressNode> OnTriggered;
        public static Transform Player;   // 플레이어 (태그 Player 를 자동으로 찾기도 함)

        public static void Raise(AliceProgressNode from)
        {
            Debug.Log("[Level] 발동: " + (from ? from.name : "?"));
            OnTriggered?.Invoke(from);
        }

        public static Transform FindPlayer()
        {
            if (Player == null) { var g = GameObject.FindWithTag("Player"); if (g) Player = g.transform; }
            return Player;
        }
    }
}
