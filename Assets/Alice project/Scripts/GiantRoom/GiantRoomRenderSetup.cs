// 거인방 맵을 다른 프로젝트에서 열어도 원래 화면과 똑같이 보이도록 렌더 설정을 맞춰주는 컴포넌트.
// 씬이 열려 있는 동안만 아래 설정을 이 맵 전용 값으로 바꾸고, 씬을 닫거나 끄면 원래 값으로 되돌림.
//   - 렌더 파이프라인 에셋 (GR_URP_Asset: 그림자/HDR/조명 개수/렌더 레이어, 렌더러 기능 SSAO·창밖 블러 포함)
//   - LOD Bias, 텍스처 비등방성 필터링 (품질 설정)
// 렌더 파이프라인을 이 맵 전용으로 바꾸지 않으려면 overridePipeline 을 끄면 됨 (그 경우 README 의 설정을 프로젝트에 직접 맞춰야 함).
using UnityEngine;
using UnityEngine.Rendering;

namespace AliceGiantRoom
{
    [ExecuteAlways, DefaultExecutionOrder(-1000)]
    public class GiantRoomRenderSetup : MonoBehaviour
    {
        public RenderPipelineAsset pipeline;
        public bool overridePipeline = true;
        [Tooltip("에디터(씬 뷰)에서도 적용")]
        public bool applyInEditor = true;
        public float lodBias = 2f;
        public AnisotropicFiltering anisotropic = AnisotropicFiltering.ForceEnable;

        static GiantRoomRenderSetup active;
        RenderPipelineAsset prevPipeline; float prevLodBias; AnisotropicFiltering prevAniso; bool applied;

        void OnEnable()
        {
            if (!Application.isPlaying && !applyInEditor) return;
            if (active != null && active != this) return;
            active = this;
            prevPipeline = QualitySettings.renderPipeline; prevLodBias = QualitySettings.lodBias; prevAniso = QualitySettings.anisotropicFiltering;
            if (overridePipeline && pipeline != null && QualitySettings.renderPipeline != pipeline) QualitySettings.renderPipeline = pipeline;
            QualitySettings.lodBias = lodBias; QualitySettings.anisotropicFiltering = anisotropic;
            applied = true;
        }

        void OnDisable()
        {
            if (!applied) return;
            if (overridePipeline && pipeline != null && QualitySettings.renderPipeline == pipeline) QualitySettings.renderPipeline = prevPipeline;
            QualitySettings.lodBias = prevLodBias; QualitySettings.anisotropicFiltering = prevAniso;
            applied = false; if (active == this) active = null;
        }
    }
}
