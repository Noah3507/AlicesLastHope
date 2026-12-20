// 마력숲 시냇물 (URP). 메시 UV 를 따라 흐른다: u = 물폭(0~1), v = 물길(하류로 증가).
// 가운데는 빠르고 가장자리는 느리게 흐르고, 얕은 곳은 바닥 조약돌이 비치며, 물가에는 거품이 생긴다.
// URP 에셋의 Depth Texture / Opaque Texture 가 켜져 있어야 한다 (이 프로젝트는 켜져 있음).
Shader "Alice/MagicForestStream"
{
    Properties
    {
        [Normal] _NormalMap ("물결 노멀", 2D) = "bump" {}
        _FoamNoise ("거품 노이즈 (R)", 2D) = "gray" {}
        _MetersPerUV ("UV 1 당 미터 (폭, 길이)", Vector) = (4.8, 4.6, 0, 0)
        _FlowSpeed ("흐르는 속도 m/s", Range(0, 4)) = 0.9
        _EdgeSpeed ("가장자리 속도 비율", Range(0, 1)) = 0.35
        _RippleSize ("물결 크기 m", Float) = 2.2
        _NormalScale ("물결 세기", Range(0, 1.5)) = 0.5
        _ShallowColor ("얕은 물 색", Color) = (0.72, 0.92, 0.90, 1)
        _DeepColor ("깊은 물 색", Color) = (0.05, 0.24, 0.27, 1)
        _DepthMax ("탁해지는 깊이 m", Float) = 1.1
        _Refraction ("굴절", Range(0, 0.2)) = 0.035
        _Reflection ("반사 세기", Range(0, 1.5)) = 0.8
        _SpecPower ("햇빛 반짝임 날카로움", Float) = 260
        _SpecStrength ("햇빛 반짝임 세기", Float) = 1.6
        _FoamColor ("거품 색", Color) = (0.80, 0.90, 0.92, 1)
        _FoamEdge ("물가 거품 폭(깊이 m)", Float) = 0.12
        _FoamStreak ("물살 거품 줄기", Range(0, 1)) = 0.35
        _EndFade ("호수로 스며드는 구간 (v 시작, v 끝)", Vector) = (1000, 1001, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-99" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Stream"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_FoamNoise); SAMPLER(sampler_FoamNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST, _FoamNoise_ST, _MetersPerUV, _EndFade;
                float _FlowSpeed, _EdgeSpeed, _RippleSize, _NormalScale, _DepthMax, _Refraction, _Reflection, _SpecPower, _SpecStrength, _FoamEdge, _FoamStreak;
                half4 _ShallowColor, _DeepColor, _FoamColor;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; float fog : TEXCOORD2; };
            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = i.uv; o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }
            // 물결 한 장: 두 크기를 겹친다 (p = 물길 좌표 m)
            half2 Ripple(float2 p)
            {
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p / _RippleSize));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, p.yx / (_RippleSize * 0.43) + 0.37));
                return a.xy + b.yx * 0.6;
            }
            half4 frag(V i) : SV_Target
            {
                // ---- 흐름: 위상을 반씩 어긋나게 두 번 흘려 섞으면 가운데/가장자리 속도가 달라도 늘어지지 않는다
                float2 p = i.uv * _MetersPerUV.xy;
                float mid = saturate(4 * i.uv.x * (1 - i.uv.x));
                float spd = _FlowSpeed * lerp(_EdgeSpeed, 1, mid);
                float cyc = 3.0, t = _Time.y / cyc + SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, i.positionWS.xz / 31).r * 0.8;
                float f0 = frac(t), f1 = frac(t + 0.5), w = abs(f0 * 2 - 1);
                float2 p0 = p - float2(0, spd * cyc * f0), p1 = p - float2(0, spd * cyc * f1) + float2(1.7, 5.3);
                half2 nt = lerp(Ripple(p0), Ripple(p1), w) * _NormalScale;

                // UV 방향을 월드 방향으로
                float3 dx = ddx(i.positionWS), dy = ddy(i.positionWS); float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float det = ux.x * uy.y - ux.y * uy.x; float sgn = det < 0 ? -1 : 1;
                float3 Tu = (dx * uy.y - dy * ux.y) * sgn, Tv = (dy * ux.x - dx * uy.x) * sgn;
                Tu = Tu / max(length(Tu), 1e-6); Tv = Tv / max(length(Tv), 1e-6);
                float3 n = normalize(float3(0, 1, 0) + Tu * nt.x + Tv * nt.y);

                float3 Vd = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                // ---- 깊이: 시선 거리를 수직 깊이로 바꿔 쓴다
                float surfEye = LinearEyeDepth(i.positionWS, GetWorldToViewMatrix());
                float toV = saturate(Vd.y) / max(dot(-Vd, -GetViewToWorldMatrix()._m02_m12_m22), 0.05);
                float depth0 = max(0, LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams) - surfEye), depth = depth0;
                float2 ruv = suv + n.xz * _Refraction * saturate(depth0);
                float rEye = LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams);
                if (rEye < surfEye) ruv = suv; else depth = rEye - surfEye;
                half3 under = SampleSceneColor(ruv);
                float vert0 = depth0 * toV, vertD = depth * toV;

                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sun = L.color * L.shadowAttenuation; half3 amb = SampleSH(half3(0, 1, 0));
                float k = 1 - exp(-2.2 * (vertD + depth * 0.12) / _DepthMax);
                half3 col = lerp(under * lerp(half3(1, 1, 1), _ShallowColor.rgb, saturate(vertD * 5)), _DeepColor.rgb * (amb * 1.4 + sun * 0.6), k);

                // ---- 반사
                half fres = 0.02 + 0.98 * pow(1 - saturate(dot(n, Vd)), 5);
                half3 refl = GlossyEnvironmentReflection(reflect(-Vd, normalize(lerp(float3(0, 1, 0), n, 0.6))), i.positionWS, 0.12h, 1.0h, suv);
                col = lerp(col, refl * _Reflection, fres * saturate(vert0 * 12));
                col += sun * pow(saturate(dot(n, normalize(L.direction + Vd))), _SpecPower) * _SpecStrength;

                // ---- 거품: 물가/바위 둘레 + 물살을 따라 늘어진 줄기
                float2 fs = float2(1 / 1.5, 1 / 5.5);
                half st = lerp(SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, p0 * fs).r, SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, p1 * fs).r, w);
                half fine = lerp(SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, p0 * 0.9).g, SAMPLE_TEXTURE2D(_FoamNoise, sampler_FoamNoise, p1 * 0.9).g, w);
                half edge = saturate(1 - vert0 / _FoamEdge) * smoothstep(0.35, 0.62, fine * 0.6 + st * 0.5);
                half streak = smoothstep(0.60, 0.80, st * 0.75 + fine * 0.35) * _FoamStreak * (1.15 - mid * 0.6);
                half foam = saturate(edge * 0.8 + streak);
                col = lerp(col, _FoamColor.rgb * (amb + sun * 0.55), foam);

                col = lerp(under, MixFog(col, i.fog), saturate(vert0 / 0.03));   // 물가 선이 칼같이 잘리지 않게
                return half4(col, 1 - smoothstep(_EndFade.x, _EndFade.y, i.uv.y));
            }
            ENDHLSL
        }
    }
}
