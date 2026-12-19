// 거인방 상태 전환 (게임 중에도 사용): 침수 전/후, 접이식 자 다리 설치 여부.
// - 침수 전: 방이 닫혀 있으니 햇빛·하늘(스카이박스) 끔 → 가볍게. 방 안은 난로 불 + 샹들리에만.
// - 침수 후: 햇빛·하늘 켬 (대문 틈으로 빛이 새어 들어옴). 난로 불/연기는 DryState 안에 있어서 자동으로 꺼짐.
// 개발 쪽에서는 GiantRoomState.SetState(flooded, bridgePlaced) 만 부르면 됨.
using UnityEngine;

namespace AliceGiantRoom
{
    [ExecuteAlways]
    public class GiantRoomState : MonoBehaviour
    {
        public bool flooded;
        public bool bridgePlaced;

        [Header("그룹")]
        public GameObject dryState, floodedState, bridgeBefore, bridgeAfter;
        [Header("바깥 빛")]
        public Light sun;
        public Material skybox;
        [Header("바깥(숲·지형·경기장 등): 침수 전엔 방이 닫혀 있어 안 보이므로 꺼서 안 그림")]
        public GameObject[] outdoorOnly;
        [Header("침수 후엔 끄는 것: 물속에 완전히 잠겨 안 보이는 물체 + 침대방 가구(침수 후엔 안 감)")]
        public GameObject[] dryOnly;

        public void SetState(bool isFlooded, bool isBridgePlaced)
        {
            flooded = isFlooded; bridgePlaced = isBridgePlaced; Apply();
        }

        // 초원 씬(챕터 0-1)용 BackdropBlur 렌더러 기능은 모든 씬에 걸려 있어서,
        // 거인방에서는 꺼 둠 (방 안쪽 끝이 살짝 흐려지던 문제). 거인방 바깥 흐림은 AliceOutsideBlur 가 담당.
        static readonly int NoBackdropBlur = Shader.PropertyToID("_AliceNoBackdropBlur");
        // 레벨 이벤트(UnityEvent)에서 부르기 쉬운 단축 함수
        public void PlaceBridge() { SetState(flooded, true); }   // 접이식 자 다리 설치 (원형 탁자 투명벽도 같이 꺼짐)
        public void Flood() { SetState(true, bridgePlaced); }     // 침수 후로 전환

        void OnEnable() { Shader.SetGlobalFloat(NoBackdropBlur, 1f); Apply(); }
        void OnDisable() { Shader.SetGlobalFloat(NoBackdropBlur, 0f); }
        void OnValidate() { Apply(); }

        public void Apply()
        {
            if (dryState) dryState.SetActive(!flooded);
            if (floodedState) floodedState.SetActive(flooded);
            if (bridgeBefore) bridgeBefore.SetActive(!flooded && !bridgePlaced);
            if (bridgeAfter) bridgeAfter.SetActive(flooded || bridgePlaced);
            if (sun) sun.enabled = flooded;
            if (outdoorOnly != null) foreach (var g in outdoorOnly) if (g) g.SetActive(flooded);
            if (dryOnly != null) foreach (var g in dryOnly) if (g) g.SetActive(!flooded);
            var amb = GetComponent<GiantRoomAmbient>(); if (amb) amb.ApplyState(flooded);   // 간접광: 침수 전엔 난로 불빛 기준
            RenderSettings.skybox = flooded ? skybox : null;
            if (flooded && sun) RenderSettings.sun = sun;
        }
    }
}
