// 토끼굴 둘레 흙 둔덕: 숲 바닥 덮개와 같은 텍스처·색(월드 좌표)이라 바닥과 이어져 보임. 불투명.
Shader "Alice/DirtMound"
{
    Properties
    {
        _DirtMap ("Dirt (world XZ)", 2D) = "white" {}
        _DirtScale ("Dirt Tile Size (m)", Float) = 3
        _Tint ("Dirt Tint", Color) = (1,1,1,1)
        _Tint2 ("Dirt Tint (dark patches)", Color) = (0.72, 0.70, 0.68, 1)
        _Fresh ("Fresh Dirt (파낸 흙, 잎 덜 보이게)", Range(0,1)) = 0.35
        _Smoothness ("Smoothness", Range(0,1)) = 0.05
        [Header(Moss)]
        _MossAmount ("Moss Amount", Range(0,1)) = 0
        _MossNoise ("Moss Noise (R=덩어리, G=결)", 2D) = "grey" {}
        _MossColor ("Moss Dark", Color) = (0.17, 0.24, 0.08, 1)
        _MossColor2 ("Moss Light", Color) = (0.33, 0.41, 0.14, 1)
        _MossCenter ("Moss Center (x, z, 꽉 찬 반지름, 사라지는 폭)", Vector) = (0,0,3,3)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_DirtMap); SAMPLER(sampler_DirtMap);
        TEXTURE2D(_MossNoise); SAMPLER(sampler_MossNoise);
        CBUFFER_START(UnityPerMaterial) float4 _DirtMap_ST; half4 _Tint, _Tint2; float _DirtScale; half _Fresh, _Smoothness; half4 _MossColor, _MossColor2; float4 _MossCenter; half _MossAmount; CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half4 color : COLOR; float fog : TEXCOORD2; };
            V vert(A i) { V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.color = i.color; o.fog = ComputeFogFactor(o.positionCS.z); return o; }
            half4 frag(V i) : SV_Target
            {
                half3 d = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, i.positionWS.xz / _DirtScale).rgb;
                half big = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, i.positionWS.xz / (_DirtScale * 7.3) + 0.31).g;
                half3 albedo = d * lerp(_Tint.rgb, _Tint2.rgb, saturate((big - 0.35) * 2.5));
                // 둔덕 위쪽(정점 색 R)은 막 파낸 흙: 잎 색을 눌러 흙빛으로
                half3 soil = half3(0.30, 0.23, 0.16) * (0.85 + 0.3 * d.r);
                albedo = lerp(albedo, soil, _Fresh * i.color.r);
                if (_MossAmount > 0.001)   // 고목 둘레 이끼(덩어리로 드문드문)
                {
                    float md = distance(i.positionWS.xz, _MossCenter.xy);
                    float rad = 1 - saturate((md - _MossCenter.z) / max(0.1, _MossCenter.w));
                    half bigN = SAMPLE_TEXTURE2D(_MossNoise, sampler_MossNoise, i.positionWS.xz / 4.0).r;
                    half fineN = SAMPLE_TEXTURE2D(_MossNoise, sampler_MossNoise, i.positionWS.xz / 0.8).g;
                    float mm = saturate((bigN + rad * 0.35 - 0.62) * 5.0) * rad * _MossAmount * saturate(0.55 + fineN * 0.9) * (1 - 0.75 * i.color.r * _Fresh);
                    albedo = lerp(albedo, lerp(_MossColor.rgb, _MossColor2.rgb, fineN), mm);
                }
                float3 n = normalize(i.normalWS);
                InputData inp = (InputData)0;
                inp.positionWS = i.positionWS; inp.normalWS = n; inp.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inp.shadowCoord = TransformWorldToShadowCoord(i.positionWS); inp.fogCoord = i.fog; inp.bakedGI = SampleSH(n); inp.shadowMask = half4(1,1,1,1);
                inp.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData sd = (SurfaceData)0; sd.albedo = albedo; sd.alpha = 1; sd.smoothness = _Smoothness; sd.occlusion = 1; sd.specular = 0;
                return half4(MixFog(UniversalFragmentPBR(inp, sd).rgb, i.fog), 1);
            }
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
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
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
            V2 vert(float4 p : POSITION, float3 n : NORMAL) { V2 o; o.positionCS = TransformObjectToHClip(p.xyz); o.n = TransformObjectToWorldNormal(n); return o; }
            half4 frag(V2 i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
