// 초원(사각형) 바깥 배경을 화면에서 흐리게: 초원 가장자리에서 시작해서 멀어질수록 더 세게.
// 숲 쪽(스폰 쪽) 한 변은 열어 둬서 나무는 선명하게. 하늘은 흐리지 않음(윤곽만 부드럽게 섞임).
Shader "Alice/BackdropBlur"
{
    Properties
    {
        _RectMin ("Meadow Min (x, z)", Vector) = (-50, -50, 0, 0)
        _RectMax ("Meadow Max (x, z)", Vector) = (50, 50, 0, 0)
        _OpenSide ("Open Side (-X, +X, -Z, +Z) 1=블러 없음", Vector) = (1, 0, 0, 0)
        _BlurStart ("Blur Start (m, 초원 가장자리부터)", Float) = 0
        _BlurEnd ("Blur Full (m)", Float) = 90
        _MaxRadius ("Max Radius (px @1080p)", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "BackdropBlur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            SAMPLER(s_linear_clamp_sampler);
            float4 _RectMin, _RectMax, _OpenSide;
            float _BlurStart, _BlurEnd, _MaxRadius;

            // x: 블러 세기(0~1), y: 하늘이면 1
            float2 Info(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                if (raw <= 1e-6) return float2(0, 1);
            #else
                if (raw >= 1 - 1e-6) return float2(0, 1);
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
            #endif
                float3 w = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float d = 0;
                d = max(d, (_RectMin.x - w.x) * (1 - _OpenSide.x));
                d = max(d, (w.x - _RectMax.x) * (1 - _OpenSide.y));
                d = max(d, (_RectMin.y - w.z) * (1 - _OpenSide.z));
                d = max(d, (w.z - _RectMax.y) * (1 - _OpenSide.w));
                float m = saturate((d - _BlurStart) / max(1.0, _BlurEnd - _BlurStart));
                return float2(m * (2 - m), 0);   // 처음엔 살짝, 갈수록 세게(부드러운 곡선)
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.texcoord;
                half4 c = SAMPLE_TEXTURE2D_X(_BlitTexture, s_linear_clamp_sampler, uv);
                float m = Info(uv).x;
                if (m <= 0.002) return c;
                float2 px = m * _MaxRadius * (_ScreenParams.y / 1080.0) / _ScreenParams.xy;
                half3 acc = c.rgb; half wsum = 1;
                [unroll] for (int k = 0; k < 16; k++)
                {
                    float a = k * 2.39996; float rr = sqrt((k + 0.5) / 16.0);
                    float2 o = uv + float2(cos(a), sin(a)) * rr * px;
                    float2 inf = Info(o);
                    half w = inf.y > 0.5 ? 1 : saturate(inf.x * 4);   // 앞쪽(초원·나무) 색은 안 섞음
                    acc += SAMPLE_TEXTURE2D_X(_BlitTexture, s_linear_clamp_sampler, o).rgb * w; wsum += w;
                }
                return half4(acc / wsum, c.a);
            }
            ENDHLSL
        }
    }
}
