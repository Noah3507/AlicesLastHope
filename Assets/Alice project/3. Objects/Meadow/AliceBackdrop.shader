// 원경 배경(숲/언덕/마을): 거리에 따라 하늘색으로 녹아들고, 각진 음영·채도를 눌러 그림 같은 원경으로
Shader "Alice/Backdrop"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _HazeColor ("Haze Color", Color) = (0.74, 0.80, 0.86, 1)
        _HazeStart ("Haze Start (m)", Float) = 15
        _HazeEnd ("Haze End (m)", Float) = 140
        _HazeMax ("Haze Max", Range(0,1)) = 0.8
        _HazeHeight ("Haze Height Boost", Range(0,1)) = 0.25
        _Shading ("Shading Amount", Range(0,1)) = 0.25
        _Saturation ("Saturation", Range(0,1)) = 0.55
        _Smoothness ("Smoothness", Range(0,1)) = 0.05
        [HideInInspector] _GlowFixed ("Glow Fixed", Float) = 0
        [Header(Ground Detail)]
        _DetailMap ("Detail Map (world XZ)", 2D) = "grey" {}
        _DetailAvg ("Detail Average Color", Color) = (0.5,0.5,0.5,1)
        _DetailScale ("Detail Tile Size (m)", Float) = 2.1
        _DetailStrength ("Detail Strength", Range(0,1)) = 0
        _DetailFadeStart ("Detail Fade Start (m)", Float) = 40
        _DetailFadeEnd ("Detail Fade End (m)", Float) = 160
        _DetailBlur ("Detail Blur", Range(0,4)) = 1.5
        [Header(Road Color)]
        _RoadTint ("Road Tint (brown parts)", Color) = (1,1,1,1)
        [Header(Village Cobble Road)]
        _CobbleMap ("Cobble Tile (world XZ)", 2D) = "grey" {}
        _CobbleOn ("Cobble On", Range(0,1)) = 0
        _CobbleScale ("Cobble Tile Size (m)", Float) = 2
        _CobbleTint ("Cobble Tint", Color) = (1,1,1,1)
        _CobbleSide ("Cobble Side: origin xz, dir xz", Vector) = (0,0,1,0)
        _CobbleFade ("Cobble Fade-in (m)", Float) = 8
        [Header(Forest Floor)]
        _FloorOn ("Forest Floor On", Range(0,1)) = 0
        _FloorMap ("Leaf Litter (world XZ)", 2D) = "grey" {}
        _FloorScale ("Leaf Tile Size (m)", Float) = 3
        _FloorMask ("Forest Mask (top-down)", 2D) = "black" {}
        _FloorRect ("Mask Rect (minX, minZ, sizeX, sizeZ)", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
        TEXTURE2D(_CobbleMap); SAMPLER(sampler_CobbleMap);
        TEXTURE2D(_FloorMap); SAMPLER(sampler_FloorMap);
        TEXTURE2D(_FloorMask); SAMPLER(sampler_FloorMask);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _HazeColor, _DetailAvg, _RoadTint, _CobbleTint;
            float4 _CobbleSide; float _CobbleOn, _CobbleScale, _CobbleFade;
            float4 _FloorRect; float _FloorOn, _FloorScale;
            float _HazeStart, _HazeEnd, _HazeMax, _HazeHeight, _Shading, _Saturation, _Smoothness;
            float _DetailScale, _DetailStrength, _DetailFadeStart, _DetailFadeEnd, _DetailBlur;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(Attributes i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                // 흙길(갈색) 부분은 초원 흙길 색에 맞춤
                half grassMask0 = saturate((albedo.g - max(albedo.r, albedo.b) * 1.02) * 12.0);
                albedo = lerp(albedo, albedo * _RoadTint.rgb, 1.0 - grassMask0);
                // 마을 쪽 흙길 → 중세 돌바닥 (초원 가장자리 바깥, 마을 방향만)
                if (_CobbleOn > 0.001)
                {
                    float side = dot(i.positionWS.xz - _CobbleSide.xy, _CobbleSide.zw);
                    float road = saturate((0.75 - grassMask0) / 0.5);
                    float k = road * saturate(side / max(0.1, _CobbleFade)) * _CobbleOn;
                    half3 cob = SAMPLE_TEXTURE2D(_CobbleMap, sampler_CobbleMap, i.positionWS.xz / _CobbleScale).rgb * _CobbleTint.rgb;
                    albedo = lerp(albedo, cob, k);
                }
                // 바닥 결: 잔디 텍스처를 월드 좌표로 반복, 평균색으로 나눠서 원래 색은 유지하고 얼룩만 더함
                float dCam = distance(_WorldSpaceCameraPos, i.positionWS);
                float dFade = 1.0 - saturate((dCam - _DetailFadeStart) / max(1.0, _DetailFadeEnd - _DetailFadeStart));
                float upness = saturate(normalize(i.normalWS).y * 1.5);          // 위를 향한 면(땅)에만
                if (_DetailStrength > 0.001)
                {
                    // 잔디 결: 초원과 같은 크기(꽃 점 크기 그대로)
                    half3 det = SAMPLE_TEXTURE2D_BIAS(_DetailMap, sampler_DetailMap, i.positionWS.xz / _DetailScale, _DetailBlur).rgb; // 살짝 흐리게
                    half3 ratio = det / max(_DetailAvg.rgb, 0.05);
                    // 큰 얼룩은 꽃 점이 안 보이는 흐린 단계(밉맵)에서 밝기 변화만
                    half big = dot(SAMPLE_TEXTURE2D_LOD(_DetailMap, sampler_DetailMap, i.positionWS.xz / (_DetailScale * 9.0) + 0.37, 7).rgb, half3(0.3, 0.6, 0.1));
                    half bigAvg = dot(_DetailAvg.rgb, half3(0.3, 0.6, 0.1));
                    ratio *= lerp(1.0, big / max(bigAvg, 0.05), 0.35);
                    // 흙길(갈색)에는 잔디 결을 넣지 않음
                    half grassMask = saturate((albedo.g - max(albedo.r, albedo.b) * 1.02) * 12.0);
                    albedo = lerp(albedo, albedo * ratio, _DetailStrength * dFade * upness * grassMask);
                }
                // 숲 바닥: 배경 숲 아래 땅은 낙엽 흙으로 (위를 향한 면만)
                if (_FloorOn > 0.001)
                {
                    float2 fuv = (i.positionWS.xz - _FloorRect.xy) / _FloorRect.zw;
                    half fm = SAMPLE_TEXTURE2D(_FloorMask, sampler_FloorMask, fuv).r;
                    fm *= step(0, fuv.x) * step(fuv.x, 1) * step(0, fuv.y) * step(fuv.y, 1);
                    half3 leaf = SAMPLE_TEXTURE2D(_FloorMap, sampler_FloorMap, i.positionWS.xz / _FloorScale).rgb;
                    albedo = lerp(albedo, leaf, fm * upness * _FloorOn);
                }
                // 땅과 같은 표준(PBR) 조명. _Shading이 낮으면 법선을 위쪽으로 눌러 각진 음영을 평평하게(숲 원뿔용)
                float3 nrm = normalize(lerp(float3(0,1,0), normalize(i.normalWS), _Shading));
                InputData inp = (InputData)0;
                inp.positionWS = i.positionWS; inp.normalWS = nrm;
                inp.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inp.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inp.bakedGI = SampleSH(nrm); inp.shadowMask = half4(1,1,1,1);
                inp.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData sd = (SurfaceData)0;
                sd.albedo = albedo; sd.alpha = 1; sd.smoothness = _Smoothness; sd.occlusion = 1;
                half3 c = UniversalFragmentPBR(inp, sd).rgb;
                float d = distance(_WorldSpaceCameraPos, i.positionWS);
                float haze = saturate((d - _HazeStart) / max(1.0, _HazeEnd - _HazeStart));
                haze = haze * haze * (3.0 - 2.0 * haze);                           // 부드러운 시작
                float up = saturate((i.positionWS.y - _WorldSpaceCameraPos.y) / 30.0) * _HazeHeight;
                haze = saturate(haze * _HazeMax + up);
                // 멀수록 채도를 조금씩만 낮추고(회색 대신) 하늘빛 쪽으로 색조를 옮김
                half g = dot(c, half3(0.299, 0.587, 0.114));
                c = lerp(c, lerp(g.xxx, c, _Saturation), haze);
                half3 tint = _HazeColor.rgb * (0.85 + 0.3 * saturate(g * 2.0));   // 밝은 면은 조금 더 밝은 안개
                c = lerp(c, tint, haze);
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
        // 원경 숲·언덕도 그림자를 드리우도록 (주 광원 그림자맵에 그리기)
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            float4 vert(Attributes i) : SV_POSITION
            {
                float3 pws = TransformObjectToWorld(i.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - pws);
            #else
                float3 ld = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pws, nws, ld));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return cs;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes i) : SV_POSITION { return TransformObjectToHClip(i.positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V2 { float4 positionCS : SV_POSITION; float3 n : TEXCOORD0; };
            V2 vert(Attributes i) { V2 o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.n = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(V2 i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
