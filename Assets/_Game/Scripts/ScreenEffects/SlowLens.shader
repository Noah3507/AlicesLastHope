// 패링 슬로우모션 중 화면을 살짝 일렁이게 하고 살짝 줌인한다. 세기가 0이면 이 패스는 실행되지 않는다.
Shader "Hidden/AlicesLastHope/SlowLens"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "SlowLens"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            SAMPLER(s_linear_clamp_sampler);
            float4 _Lens; // xy: 중심, z: 줌인 배율의 역수, w: 화면 가로세로 비율
            float4 _Wave; // x: 크기, y: 화면 높이당 물결 수, z: 흐른 정도, w: 1이면 가장자리만
            float4 _Ring; // x: 크기, y: 퍼진 거리, z: 두께

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.texcoord;
                float2 p = (uv - _Lens.xy) * float2(_Lens.w, 1);
                float r = length(p);
                float2 wave = float2(sin(p.y * _Wave.y + _Wave.z), sin(p.x * _Wave.y * 0.8 - _Wave.z * 1.1));
                float2 move = wave * (_Wave.x * lerp(1, smoothstep(0.15, 0.6, r), _Wave.w));
                float x = (r - _Ring.y) / _Ring.z;
                move += p / max(r, 1e-4) * (_Ring.x * sin(x * 3.14159265) * exp(-x * x) * saturate(r * 10));
                // 화면 끝에서는 밀지 않아 바깥이 늘어져 보이지 않게 한다.
                float2 edge = smoothstep(0, 0.06, min(uv, 1 - uv));
                float2 from = _Lens.xy + (uv - _Lens.xy) * _Lens.z + move * float2(1 / _Lens.w, 1) * (edge.x * edge.y);
                return SAMPLE_TEXTURE2D_X(_BlitTexture, s_linear_clamp_sampler, from);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
