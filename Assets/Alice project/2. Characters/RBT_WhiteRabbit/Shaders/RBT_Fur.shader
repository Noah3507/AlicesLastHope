// 흰토끼 털 셰이더 (URP). 모델에 미리 쌓아 둔 8겹 껍질을 털 가닥 모양으로 잘라 보여 줍니다.
// UV1 = 원위치 xy, UV2 = (원위치 z, 껍질 높이 0~1), UV3 = (털 길이, 귀 앞면 여부)
Shader "RBT/Fur"
{
    Properties
    {
        [MainTexture] _BaseMap("색 텍스처", 2D) = "white" {}
        [MainColor] _FurColor("털 색", Color) = (0.97,0.96,0.945,1)
        _Whiten("털 색 섞기", Range(0,1)) = 0.25
        _Density("털 촘촘함", Float) = 145
        _Thickness("털 굵기", Range(0.3,1.2)) = 0.85
        _RootDark("털 뿌리 밝기", Range(0,1)) = 0.55
        _Wrap("빛 부드러움", Range(0,1)) = 0.35
        [Toggle(_RBT_HEAD)] _Head("머리용 (눈·코·입 비우기)", Float) = 0
        [Toggle(_RBT_EARS)] _Ears("귀용 (분홍 살 비우기)", Float) = 0
        _Eye0("눈 1 (xyz, 반지름)", Vector) = (0,0,0,0)
        _Eye1("눈 2 (xyz, 반지름)", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Cull Back
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _FurColor; float4 _Eye0; float4 _Eye1;
            float _Whiten, _Density, _Thickness, _RootDark, _Wrap, _Head, _Ears;
        CBUFFER_END
        float3 RbtHash(float3 p)
        {
            p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33);
            return frac((p.xxy + p.yxx) * p.zyx);
        }
        float RbtNoise(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            #define H(a) RbtHash(i + a).x
            return lerp(lerp(lerp(H(float3(0,0,0)),H(float3(1,0,0)),f.x),lerp(H(float3(0,1,0)),H(float3(1,1,0)),f.x),f.y),
                        lerp(lerp(H(float3(0,0,1)),H(float3(1,0,1)),f.x),lerp(H(float3(0,1,1)),H(float3(1,1,1)),f.x),f.y),f.z);
            #undef H
        }
        // 가장 가까운 털 가닥까지의 거리(x)와 가닥별 난수(y)
        float2 RbtStrand(float3 p)
        {
            float3 b = floor(p - 0.5); float best = 9; float r = 0;
            [unroll] for (int k = 0; k < 8; k++)
            {
                float3 c = b + float3(k & 1, (k >> 1) & 1, (k >> 2) & 1);
                float3 h = RbtHash(c + 211.0); float3 d = c + 0.1 + h * 0.8 - p; float l = dot(d, d);
                if (l < best) { best = l; r = h.y; }
            }
            return float2(sqrt(best), r);
        }
        // 털이 아닌 곳은 버리고 색을 돌려줌
        half3 RbtFur(float2 uv, float3 bp, float h, float2 fur)
        {
            clip(fur.x - 0.05);
            half3 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb; float keep = 1;
            #if defined(_RBT_HEAD)
                clip(distance(bp, _Eye0.xyz) - _Eye0.w - 0.002); clip(distance(bp, _Eye1.xyz) - _Eye1.w - 0.002);
                float lum = (t.r + t.g + t.b) / 3; clip(lum - 0.10);
                keep = (1 - smoothstep(0.16, 0.36, (t.r - t.g) / max(t.r, 0.01)) * 0.75) * smoothstep(0.10, 0.30, lum);
            #endif
            #if defined(_RBT_EARS)
                clip(0.16 - (t.r - t.g) / max(t.r, 0.01) * fur.y); t = lerp(_FurColor.rgb * 0.95, t, fur.y); // 뒷면은 흰 털
            #endif
            float3 p = bp * _Density; float2 s = RbtStrand(p);
            float len = max(s.y * 0.55 + RbtNoise(bp * 22 + 50) * 0.9, 0.05);
            float foot = length(fwidth(p)); float d = lerp(s.x, 0.30, saturate(foot * 0.42 - 0.42)); // 멀어지면 반짝임 방지
            clip((1 - h / len) * _Thickness - d);
            half3 c = lerp(t, _FurColor.rgb, _Whiten * keep);
            return c * lerp(_RootDark, 1.05, h);
        }
        struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 u1:TEXCOORD1; float2 u2:TEXCOORD2; float2 u3:TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 bh:TEXCOORD1; float2 fl:TEXCOORD2; float3 ws:TEXCOORD3; float3 n:TEXCOORD4; float fog:TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
        V RbtVert(A i)
        {
            V o = (V)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.ws = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n);
            o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.bh = float4(i.u1, i.u2); o.fl = i.u3; o.fog = ComputeFogFactor(o.pos.z); return o;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RbtVert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ _RBT_HEAD _RBT_EARS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half3 Lit(Light l, half3 n, float w) { return l.color * (l.distanceAttenuation * l.shadowAttenuation * saturate((dot(n, l.direction) + w) / (1 + w))); }
            half4 Frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 c = RbtFur(i.uv, i.bh.xyz, i.bh.w, i.fl); half3 n = normalize(i.n);
                InputData inputData = (InputData)0; inputData.positionWS = i.ws; inputData.normalWS = n; inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.ws);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    inputData.shadowCoord = float4(inputData.normalizedScreenSpaceUV, 0, 1);
                #else
                    inputData.shadowCoord = TransformWorldToShadowCoord(i.ws);
                #endif
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
                half3 sum = SampleSH(n) * ao.indirectAmbientOcclusion;
                sum += Lit(GetMainLight(inputData.shadowCoord, i.ws, half4(1,1,1,1)), n, _Wrap) * ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                    uint cnt = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                    UNITY_LOOP for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++) { sum += Lit(GetAdditionalLight(li, i.ws, half4(1,1,1,1)), n, _Wrap); }
                    #endif
                    LIGHT_LOOP_BEGIN(cnt)
                        sum += Lit(GetAdditionalLight(lightIndex, i.ws, half4(1,1,1,1)), n, _Wrap);
                    LIGHT_LOOP_END
                #endif
                return half4(MixFog(c * sum, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RbtVert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ _RBT_HEAD _RBT_EARS
            #pragma multi_compile_instancing
            half4 Frag(V i) : SV_Target { RbtFur(i.uv, i.bh.xyz, i.bh.w, i.fl); return i.pos.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly" Tags { "LightMode"="DepthNormalsOnly" } ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex RbtVert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ _RBT_HEAD _RBT_EARS
            #pragma multi_compile_instancing
            half4 Frag(V i) : SV_Target { RbtFur(i.uv, i.bh.xyz, i.bh.w, i.fl); return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
