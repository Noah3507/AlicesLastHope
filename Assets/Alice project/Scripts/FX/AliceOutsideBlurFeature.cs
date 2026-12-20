// URP 렌더러 기능: 집 밖(방 상자 밖) 흐림. 씬에 AliceOutsideBlurZone 이 켜져 있을 때만 동작 (다른 씬엔 영향 없음).
// 순서: 화면 1/8 크기(resolutionDivider)로 '바깥 픽셀만' 모으기 → 가로/세로 가우시안 흐림 반복 → 원본 위에 바깥 부분만 흐린 것으로 합성.
// 후처리(톤매핑, 블룸) 직전에 들어감. 거울/수면 반사 카메라(후처리 꺼짐)에는 적용 안 함.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

namespace AliceFX
{
    public class AliceOutsideBlurFeature : ScriptableRendererFeature
    {
        public Shader shader;
        Material matMask, matH, matV;
        BlurPass pass;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find("Hidden/Alice/OutsideBlur");
            pass = new BlurPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(matMask); CoreUtils.Destroy(matH); CoreUtils.Destroy(matV);
            matMask = matH = matV = null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var zone = AliceOutsideBlurZone.Active;
            if (zone == null || !zone.isActiveAndEnabled || zone.strength <= 0f || shader == null) return;
            var cam = renderingData.cameraData;
            if (!cam.postProcessEnabled) return;
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            if (matMask == null) matMask = CoreUtils.CreateEngineMaterial(shader);
            if (matH == null) matH = CoreUtils.CreateEngineMaterial(shader);
            if (matV == null) matV = CoreUtils.CreateEngineMaterial(shader);
            pass.zone = zone; pass.matMask = matMask; pass.matH = matH; pass.matV = matV;
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            pass.requiresIntermediateTexture = true;
            renderer.EnqueuePass(pass);
        }

        class BlurPass : ScriptableRenderPass
        {
            public AliceOutsideBlurZone zone;
            public Material matMask, matH, matV;
            static readonly int BoxMin = Shader.PropertyToID("_AliceBoxMin"), BoxMax = Shader.PropertyToID("_AliceBoxMax"),
                Params = Shader.PropertyToID("_AliceParams"), SrcTexel = Shader.PropertyToID("_AliceSrcTexel"),
                Step = Shader.PropertyToID("_AliceStep"), BlurTex = Shader.PropertyToID("_AliceBlurTex");

            class PassData { public TextureHandle src; public Material mat; public int pass; }

            void AddBlit(RenderGraph rg, string name, TextureHandle src, TextureHandle dst, Material mat, int p, bool publishAsBlurTex, bool readBlurTex)
            {
                using (var builder = rg.AddRasterRenderPass<PassData>(name, out var data))
                {
                    data.src = src; data.mat = mat; data.pass = p;
                    builder.UseTexture(src);
                    builder.SetRenderAttachment(dst, 0);
                    builder.UseAllGlobalTextures(true);
                    if (publishAsBlurTex) builder.SetGlobalTextureAfterPass(dst, BlurTex);
                    builder.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, d.pass));
                }
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var res = frameData.Get<UniversalResourceData>();
                var camData = frameData.Get<UniversalCameraData>();
                if (res.isActiveTargetBackBuffer || zone == null) return;
                var src = res.activeColorTexture;

                var full = camData.cameraTargetDescriptor; full.msaaSamples = 1; full.depthBufferBits = 0; full.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
                int div = Mathf.Clamp(zone.resolutionDivider, 2, 16);
                var small = full; small.width = Mathf.Max(1, full.width / div); small.height = Mathf.Max(1, full.height / div);
                small.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
                var a = UniversalRenderer.CreateRenderGraphTexture(renderGraph, small, "_AliceOutsideBlurA", false, FilterMode.Bilinear, TextureWrapMode.Clamp);
                var b = UniversalRenderer.CreateRenderGraphTexture(renderGraph, small, "_AliceOutsideBlurB", false, FilterMode.Bilinear, TextureWrapMode.Clamp);
                var dst = UniversalRenderer.CreateRenderGraphTexture(renderGraph, full, "_AliceOutsideBlurOut", false, FilterMode.Bilinear, TextureWrapMode.Clamp);

                var pr = new Vector4(Mathf.Max(0.01f, zone.edgeFade), zone.blurStart, Mathf.Max(zone.blurStart + 0.01f, zone.blurFull), zone.strength);
                foreach (var m in new[] { matMask, matH, matV })
                {
                    m.SetVector(BoxMin, zone.boxMin); m.SetVector(BoxMax, zone.boxMax); m.SetVector(Params, pr);
                    m.SetVector(SrcTexel, new Vector4(div * 0.25f / full.width, div * 0.25f / full.height, 0, 0));
                }
                matH.SetVector(Step, new Vector4(zone.spread / small.width, 0, 0, 0));
                matV.SetVector(Step, new Vector4(0, zone.spread / small.height, 0, 0));

                AddBlit(renderGraph, "Alice Outside Blur Mask", src, a, matMask, 0, false, false);
                int it = Mathf.Clamp(zone.iterations, 1, 4);
                for (int i = 0; i < it; i++)
                {
                    AddBlit(renderGraph, "Alice Outside Blur H", a, b, matH, 1, false, false);
                    AddBlit(renderGraph, "Alice Outside Blur V", b, a, matV, 1, i == it - 1, false);
                }
                AddBlit(renderGraph, "Alice Outside Blur Composite", src, dst, matMask, 2, false, true);
                res.cameraColor = dst;
            }
        }
    }
}
