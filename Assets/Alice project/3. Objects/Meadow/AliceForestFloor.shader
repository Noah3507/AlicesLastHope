// 숲 바닥: 초원 땅 위에 한 번 더 그려서, 숲 경계선부터 안쪽을 흙(낙엽 흙)으로 덮음. 원래 땅 재질은 그대로.
Shader "Alice/ForestFloorOverlay"
{
    Properties
    {
        _DirtMap ("Dirt (world XZ)", 2D) = "white" {}
        _DirtScale ("Dirt Tile Size (m)", Float) = 3
        _Tint ("Dirt Tint", Color) = (0.78, 0.68, 0.56, 1)
        _Tint2 ("Dirt Tint (dark patches)", Color) = (0.48, 0.40, 0.31, 1)
        _MaskMap ("Forest Mask (top-down)", 2D) = "black" {}
        _MaskRect ("Mask Rect (minX, minZ, sizeX, sizeZ)", Vector) = (0,0,1,1)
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
        Tags { "RenderType"="Transparent" "Queue"="Transparent-60" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_DirtMap); SAMPLER(sampler_DirtMap);
        TEXTURE2D(_MossNoise); SAMPLER(sampler_MossNoise);
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _DirtMap_ST, _MaskRect; half4 _Tint, _Tint2; float _DirtScale; half _Smoothness;
            half4 _MossColor, _MossColor2; float4 _MossCenter; half _MossAmount; CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float fog : TEXCOORD2; };
            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 muv = (i.positionWS.xz - _MaskRect.xy) / _MaskRect.zw;
                half m = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, muv).r;
                if (any(muv < 0) || any(muv > 1)) m = 0;
                clip(m - 0.003);
                half3 d = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, i.positionWS.xz / _DirtScale).rgb;
                half big = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, i.positionWS.xz / (_DirtScale * 7.3) + 0.31).g;
                half3 albedo = d * lerp(_Tint.rgb, _Tint2.rgb, saturate((big - 0.35) * 2.5));
                if (_MossAmount > 0.001)   // 고목 둘레 이끼(덩어리로 드문드문)
                {
                    float md = distance(i.positionWS.xz, _MossCenter.xy);
                    float rad = 1 - saturate((md - _MossCenter.z) / max(0.1, _MossCenter.w));
                    half bigN = SAMPLE_TEXTURE2D(_MossNoise, sampler_MossNoise, i.positionWS.xz / 4.0).r;
                    half fineN = SAMPLE_TEXTURE2D(_MossNoise, sampler_MossNoise, i.positionWS.xz / 0.8).g;
                    float mm = saturate((bigN + rad * 0.35 - 0.62) * 5.0) * rad * _MossAmount * saturate(0.55 + fineN * 0.9) ;
                    albedo = lerp(albedo, lerp(_MossColor.rgb, _MossColor2.rgb, fineN), mm);
                }
                float3 n = normalize(i.normalWS);
                InputData inp = (InputData)0;
                inp.positionWS = i.positionWS; inp.normalWS = n;
                inp.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inp.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inp.fogCoord = i.fog; inp.bakedGI = SampleSH(n); inp.shadowMask = half4(1,1,1,1);
                inp.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData sd = (SurfaceData)0;
                sd.albedo = albedo; sd.alpha = m; sd.smoothness = _Smoothness; sd.occlusion = 1; sd.specular = 0;
                half4 c = UniversalFragmentPBR(inp, sd);
                return half4(MixFog(c.rgb, i.fog), m);
            }
            ENDHLSL
        }
    }
}
