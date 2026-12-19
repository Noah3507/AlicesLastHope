// 집 밖(숲·하늘·바깥 물) 흐림: 깊이로 각 픽셀의 월드 위치를 구해 '방 상자' 밖이면 흐리게.
// 방 안 물건(문틀, 문짝 등)은 흐린 결과에 섞이지 않도록, 바깥 픽셀만으로 흐림을 만든 뒤 나눠서 씀(번짐 없음).
Shader "Hidden/Alice/OutsideBlur"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        float4 _AliceBoxMin, _AliceBoxMax;   // 방 상자 (월드)
        float4 _AliceParams;                 // x: 상자 밖 페이드 거리, y: 흐림 시작 거리, z: 완전 흐림 거리, w: 세기
        float4 _AliceSrcTexel;               // 줄일 때 4점 샘플 간격 (원본 픽셀 기준)
        float4 _AliceStep;                   // 흐림 방향 * 텍셀
        TEXTURE2D_X(_AliceBlurTex);
        float _AliceBlurDebug;   // 전역, 확인용 (1이면 마스크 표시)

        float OutsideMask(float2 uv)
        {
            float d = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                if (d <= 1e-7) return _AliceParams.w;
            #else
                if (d >= 1 - 1e-7) return _AliceParams.w;
            #endif
            float3 w = ComputeWorldSpacePosition(uv, d, UNITY_MATRIX_I_VP);
            float3 o = max(0, max(_AliceBoxMin.xyz - w, w - _AliceBoxMax.xyz));
            float m = smoothstep(0, _AliceParams.x, length(o));
            m *= smoothstep(_AliceParams.y, _AliceParams.z, distance(w, _WorldSpaceCameraPos));
            return m * _AliceParams.w;
        }

        // 작은 해상도로 줄이면서 바깥 픽셀만 모음 (rgb*m, m)
        float4 FragMask(Varyings i) : SV_Target
        {
            float2 uv = i.texcoord; float2 t = _AliceSrcTexel.xy;
            float4 acc = 0;
            float2 offs[4] = { float2(-t.x, -t.y), float2(t.x, -t.y), float2(-t.x, t.y), float2(t.x, t.y) };
            [unroll] for (int k = 0; k < 4; k++)
            {
                float2 u = uv + offs[k];
                float m = OutsideMask(u);
                float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, u).rgb;
                acc += float4(c * m, m);
            }
            return acc * 0.25;
        }

        float4 FragBlur(Varyings i) : SV_Target
        {
            float2 uv = i.texcoord;
            const float w0 = 0.2270270270, w1 = 0.1945945946, w2 = 0.1216216216, w3 = 0.0540540541, w4 = 0.0162162162;
            float4 s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv) * w0;
            s += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + _AliceStep.xy * 1) + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - _AliceStep.xy * 1)) * w1;
            s += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + _AliceStep.xy * 2) + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - _AliceStep.xy * 2)) * w2;
            s += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + _AliceStep.xy * 3) + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - _AliceStep.xy * 3)) * w3;
            s += (SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + _AliceStep.xy * 4) + SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - _AliceStep.xy * 4)) * w4;
            return s;
        }

        float4 FragComposite(Varyings i) : SV_Target
        {
            float2 uv = i.texcoord;
            float4 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
            float m = OutsideMask(uv);
            float4 b = SAMPLE_TEXTURE2D_X(_AliceBlurTex, sampler_LinearClamp, uv);
            float3 blurred = b.rgb / max(b.a, 1e-4);
            float w = m * saturate(b.a * 3);
            if (_AliceBlurDebug > 0.5) return float4(m, b.a, w, 1);
            c.rgb = lerp(c.rgb, blurred, w);
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "Mask"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragMask
            ENDHLSL
        }
        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlur
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            ENDHLSL
        }
    }
}
