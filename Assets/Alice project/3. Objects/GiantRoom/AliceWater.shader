// 거인방 침수 물(앨리스의 눈물): URP 물 셰이더
// - 두 겹 흐르는 물결 노멀, 깊이에 따라 맑다가 탁해지는 색, 물속 굴절(Opaque Texture), 프레넬 반사
// - 반사: AlicePlanarMirror 가 그려주는 실시간 평면 반사(_ReflectionTex) 또는 반사 프로브
// - 물체와 닿는 곳 거품, 햇빛/조명 반짝임
// URP 에셋의 Depth Texture / Opaque Texture 가 켜져 있어야 굴절·깊이·거품이 동작 (이 프로젝트는 켜져 있음)
Shader "Alice/Water"
{
    Properties
    {
        [Normal] _NormalMap ("Ripple Normal", 2D) = "bump" {}
        _NormalScale ("Ripple Strength", Range(0, 1)) = 0.35
        _Tiling1 ("Tiling A (per m)", Float) = 0.06
        _Tiling2 ("Tiling B (per m)", Float) = 0.11
        _Flow1 ("Flow A (m/s xz)", Vector) = (0.25, 0.12, 0, 0)
        _Flow2 ("Flow B (m/s xz)", Vector) = (-0.15, 0.2, 0, 0)
        _ShallowColor ("Shallow Color", Color) = (0.55, 0.72, 0.70, 1)
        _DeepColor ("Deep Color", Color) = (0.05, 0.17, 0.20, 1)
        _DepthMax ("Depth to Deep (m)", Float) = 4
        _Clarity ("Clarity", Range(0, 1)) = 0.75
        _Refraction ("Refraction", Range(0, 0.2)) = 0.04
        _Reflection ("Reflection Strength", Range(0, 1.5)) = 1
        _ReflDistort ("Reflection Distortion", Range(0, 0.1)) = 0.025
        _SpecPower ("Sun Glint Sharpness", Float) = 900
        _SpecStrength ("Sun Glint Strength", Float) = 3
        _LightGlint ("Lamp Glint Strength", Float) = 0.15
        _FoamColor ("Foam Color", Color) = (0.9, 0.92, 0.9, 1)
        _FoamDistance ("Foam Distance (m)", Float) = 0.35
        [Toggle] _PlanarOn ("Use Planar Reflection", Float) = 1
        _ReflectionTex ("Planar Reflection (스크립트가 채움)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-100" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            float4 _ReflectionTex_TexelSize;
            float4 _ReflectionRect;   // 반사 이미지가 담당하는 화면 영역 (AlicePlanarMirror 가 채움, 0 이면 화면 전체)
            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST;
                half _NormalScale; float _Tiling1, _Tiling2; float4 _Flow1, _Flow2;
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _DepthMax; half _Clarity, _Refraction, _Reflection, _ReflDistort;
                float _SpecPower; half _SpecStrength, _LightGlint; float _FoamDistance; half _PlanarOn;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float fog : TEXCOORD1; };

            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS); o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }

            half3 Ripple(float2 xz, float t)
            {
                half3 a = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, xz * _Tiling1 + _Flow1.xy * _Tiling1 * t), _NormalScale);
                half3 b = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, xz * _Tiling2 + _Flow2.xy * _Tiling2 * t), _NormalScale);
                half3 n = normalize(half3(a.xy + b.xy, a.z * b.z));
                return normalize(half3(n.x, n.z, n.y));              // 접선공간(xy) → 수평면 월드(xz)
            }

            half4 frag(V i) : SV_Target
            {
                float t = _Time.y;
                half3 n = Ripple(i.positionWS.xz, t);
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);

                // 깊이 (물 표면 → 물속 바닥까지 시선 거리)
                float surfEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float depth = max(0, sceneEye - surfEye);

                // 굴절: 물결만큼 어긋나게, 물 위 물체가 끌려오면 원래 위치 사용
                float2 ruv = suv + n.xz * _Refraction * saturate(depth * 0.5);
                float rEye = LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams);
                if (rEye < surfEye) ruv = suv; else depth = max(0, rEye - surfEye);
                half3 under = SampleSceneColor(ruv);

                // 물 색: 얕으면 바닥이 비치고, 깊을수록 물 색이 덮음
                float k = saturate(depth / _DepthMax);
                Light mainL = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 waterLit = _DeepColor.rgb * (ambient + mainL.color * mainL.shadowAttenuation * saturate(mainL.direction.y) * 0.5);
                half3 body = lerp(under * _ShallowColor.rgb, waterLit, saturate(k * (1.15 - _Clarity) + k * k * _Clarity));

                // 반사
                float3 R = reflect(-V, n);
                half3 refl = GlossyEnvironmentReflection(R, i.positionWS, 0.04h, 1.0h, suv);
                if (_PlanarOn > 0.5 && _ReflectionTex_TexelSize.z > 16)
                {
                    float2 puv = float2(1.0 - suv.x, suv.y) + n.xz * _ReflDistort;
                    float4 rr = _ReflectionRect.z > 0 ? _ReflectionRect : float4(0, 0, 1, 1);
                    puv = (puv - rr.xy) / rr.zw;
                    refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, puv).rgb;
                }
                half NoV = saturate(dot(n, V));
                half fres = 0.02 + 0.98 * pow(1 - NoV, 5);
                half3 col = lerp(body, refl * _Reflection, fres);

                // 햇빛/조명 반짝임
                float3 H = normalize(mainL.direction + V);
                col += mainL.color * mainL.shadowAttenuation * pow(saturate(dot(n, H)), _SpecPower) * _SpecStrength;
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0; inputData.positionWS = i.positionWS; inputData.normalizedScreenSpaceUV = suv;
                uint cnt = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(cnt)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    float3 H2 = normalize(l.direction + V);
                    half3 g = l.color * l.distanceAttenuation * l.shadowAttenuation * pow(saturate(dot(n, H2)), _SpecPower * 0.5) * _LightGlint;
                    col += min(g, 2.0h);
                LIGHT_LOOP_END
                #endif

                // 거품: 물체와 맞닿은 얕은 곳
                float foamMask = 1 - saturate(depth / _FoamDistance);
                half foamNoise = saturate(n.x * 4 + n.z * 3 + 0.5);
                half foam = saturate(foamMask * 1.4 - foamNoise * 0.6) * step(0.001, depth);
                col = lerp(col, _FoamColor.rgb * (ambient + mainL.color * 0.6), foam * 0.85);

                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
