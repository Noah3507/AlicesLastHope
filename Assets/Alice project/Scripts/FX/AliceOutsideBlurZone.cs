// 집 밖 흐림 구역: 이 컴포넌트가 켜져 있을 때만 AliceOutsideBlurFeature 가 동작함.
// 상자(boxMin~boxMax) = 방 안. 상자 밖에 있는 것(숲, 하늘, 바깥 물)이 카메라에서 멀수록 흐려짐.
// 거인방에서는 FloodedState 아래에 두어 침수 후(대문이 열려 바깥이 보일 때)만 켜짐.
using UnityEngine;

namespace AliceFX
{
    [ExecuteAlways]
    public class AliceOutsideBlurZone : MonoBehaviour
    {
        public static AliceOutsideBlurZone Active;

        [Tooltip("방 안 상자 (월드 좌표). 이 밖이 흐려짐")]
        public Vector3 boxMin = new Vector3(-56f, -14.3f, -9f);
        public Vector3 boxMax = new Vector3(20f, 17.7f, 51.75f);
        [Tooltip("상자 밖으로 이 거리(m)에 걸쳐 서서히 흐려짐")]
        public float edgeFade = 6f;
        [Tooltip("카메라에서 이 거리(m)부터 흐려지기 시작")]
        public float blurStart = 8f;
        [Tooltip("카메라에서 이 거리(m)부터 완전히 흐림")]
        public float blurFull = 28f;
        [Range(0, 1)] public float strength = 1f;
        [Tooltip("흐림 정도 (클수록 더 뭉개짐)")]
        [Range(0.5f, 4f)] public float spread = 1.25f;
        [Range(1, 4)] public int iterations = 4;
        [Tooltip("흐림을 계산하는 해상도 (화면의 1/N). 클수록 더 넓게 뭉개지고 가벼움")]
        [Range(2, 16)] public int resolutionDivider = 8;

        void OnEnable() { Active = this; }
        void OnDisable() { if (Active == this) Active = null; }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.5f);
            Gizmos.DrawWireCube((boxMin + boxMax) * 0.5f, boxMax - boxMin);
        }
    }
}
