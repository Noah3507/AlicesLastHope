using AlicesLastHope.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace AlicesLastHope.ScreenEffects
{
    /// <summary>
    /// <see cref="SlowLens"/>의 일렁임과 줌인을 메인 카메라 화면에 그린다. URP Renderer 에셋을 바꾸지 않고 필요한 프레임에만 패스를 넣는다.
    /// </summary>
    static class SlowLensRenderer
    {
        static LensPass pass;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            SlowLens.Clear();
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.beginCameraRendering += Begin;
        }

        static void Begin(ScriptableRenderContext context, Camera cam)
        {
            if (!(SlowLens.Amount > 0f) || cam.cameraType != CameraType.Game || cam != Camera.main) return;
            if (SlowLens.Shader == null || !SlowLens.Shader.isSupported) return;
            pass ??= new LensPass();
            if (pass.Prepare(cam)) cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        sealed class LensPass : ScriptableRenderPass
        {
            static readonly int LensId = Shader.PropertyToID("_Lens"), WaveId = Shader.PropertyToID("_Wave"), RingId = Shader.PropertyToID("_Ring");
            Material material;

            public LensPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public bool Prepare(Camera cam)
            {
                if (material == null || material.shader != SlowLens.Shader)
                {
                    CoreUtils.Destroy(material);
                    material = CoreUtils.CreateEngineMaterial(SlowLens.Shader);
                }
                if (material == null) return false;
                var p = SlowLens.Preset;
                float amount = SlowLens.Amount;
                material.SetVector(LensId, new Vector4(SlowLens.Focus.x, SlowLens.Focus.y, 1f / (1f + p.zoom * amount), cam.aspect));
                material.SetVector(WaveId, new Vector4(p.wave * amount, p.waveCount * 2f * Mathf.PI, SlowLens.Seconds * p.waveSpeed * 2f * Mathf.PI, p.edgeOnly));
                material.SetVector(RingId, new Vector4(p.ring * amount, SlowLens.Seconds * p.ringSpeed, Mathf.Max(p.ringWidth, 0.01f), 0f));
                return true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var source = resources.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                desc.name = "_SlowLensColor";
                desc.clearBuffer = false;
                var target = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, target, material, 0), "Slow Lens");
                resources.cameraColor = target;
            }
        }
    }
}
