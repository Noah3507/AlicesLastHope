// 마력숲 지형: 블렌더 outdoor_terrain_mat_DirtSouth 와 같은 방식
// 정점색 R = 흙길, G = 개울 바닥, B = 남쪽 흙산. 텍스처는 월드 좌표로 깔린다.
Shader "Alice/MagicForestTerrain"
{
    Properties
    {
        _GroundMap ("숲바닥", 2D) = "white" {}
        _PathMap ("흙길", 2D) = "white" {}
        _StreamMap ("개울 바닥", 2D) = "white" {}
        _DirtMap ("흙산", 2D) = "white" {}
        [Normal] _GroundNormal ("숲바닥 노멀", 2D) = "bump" {}
        [Normal] _DirtNormal ("흙산 노멀", 2D) = "bump" {}
        _NoiseMap ("노이즈 (R=경계, G=결)", 2D) = "gray" {}
        _TileMeters ("타일 크기 m (숲바닥, 길, 개울, 흙산)", Vector) = (48, 16, 12, 45)
        _MaskOn ("정점색 마스크 사용", Range(0,1)) = 1
        _NormalStrength ("노멀 세기", Range(0,3)) = 1
        _WaterY ("호수 수면 높이", Float) = -7.82
        _LakeBedColor ("호수 바닥색", Color) = (0.221, 0.198, 0.160, 1)
        _Smoothness ("매끄러움", Range(0,1)) = 0.06
        _WetSmoothness ("젖은 흙 매끄러움", Range(0,1)) = 0.3
        [Header(New Forest Floor)]
        _FloorMix ("새 바닥 사용 (0 = 예전 바닥)", Range(0,1)) = 1
        _MossMap ("이끼·풀 (A=높이)", 2D) = "gray" {}
        [Normal] _MossNormal ("이끼·풀 노멀", 2D) = "bump" {}
        _LitterMap ("낙엽 흙 (A=높이)", 2D) = "gray" {}
        [Normal] _LitterNormal ("낙엽 흙 노멀", 2D) = "bump" {}
        _PathSoilMap ("흙길 (A=높이)", 2D) = "gray" {}
        [Normal] _PathSoilNormal ("흙길 노멀", 2D) = "bump" {}
        _PebbleMap ("개울 조약돌 (A=높이)", 2D) = "gray" {}
        [Normal] _PebbleNormal ("개울 조약돌 노멀", 2D) = "bump" {}
        _FloorTile ("새 바닥 타일 크기 m (풀, 낙엽, 길, 조약돌)", Vector) = (3.2, 4, 4, 3)
        _MossAmount ("풀 비율", Range(0,1)) = 0.5
        _FloorTint ("새 바닥 색조", Color) = (1, 1, 1, 1)
        _FloorNormal ("새 바닥 노멀 세기", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _GroundMap_ST; float4 _PathMap_ST; float4 _StreamMap_ST; float4 _DirtMap_ST;
            float4 _GroundNormal_ST; float4 _DirtNormal_ST; float4 _NoiseMap_ST;
            float4 _TileMeters; float4 _LakeBedColor;
            float _MaskOn, _NormalStrength, _WaterY, _Smoothness, _WetSmoothness;
            float4 _FloorTile, _FloorTint; float _FloorMix, _MossAmount, _FloorNormal;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_GroundMap); SAMPLER(sampler_GroundMap);
            TEXTURE2D(_PathMap); TEXTURE2D(_StreamMap); TEXTURE2D(_DirtMap);
            TEXTURE2D(_GroundNormal); SAMPLER(sampler_GroundNormal);
            TEXTURE2D(_DirtNormal);
            TEXTURE2D(_NoiseMap); SAMPLER(sampler_NoiseMap);
            TEXTURE2D(_MossMap); TEXTURE2D(_MossNormal); TEXTURE2D(_LitterMap); TEXTURE2D(_LitterNormal);
            TEXTURE2D(_PathSoilMap); TEXTURE2D(_PathSoilNormal); TEXTURE2D(_PebbleMap); TEXTURE2D(_PebbleNormal);
            // 같은 타일을 돌려서 한 번 더 깔고 얼룩덜룩 섞어 반복 무늬를 감춘다 (k = 섞는 비율)
            void Tile2(TEXTURE2D_PARAM(m, sm), TEXTURE2D(nm), float2 b, float2 bx, float2 by, float size, half k, out half4 c, out half2 n)
            {
                const float2x2 M = float2x2(0.7986, -0.6018, 0.6018, 0.7986); float s1 = size * 1.23;
                float2 u0 = b / size, dx0 = bx / size, dy0 = by / size, u1 = mul(M, b) / s1 + 0.37, dx1 = mul(M, bx) / s1, dy1 = mul(M, by) / s1;
                half4 c0 = SAMPLE_TEXTURE2D_GRAD(m, sm, u0, dx0, dy0), c1 = SAMPLE_TEXTURE2D_GRAD(m, sm, u1, dx1, dy1);
                half w = saturate((k - 0.5 + (c1.a - c0.a) * 0.35) / 0.18 + 0.5);
                half2 n0 = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(nm, sampler_GroundNormal, u0, dx0, dy0)).xy, n1 = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(nm, sampler_GroundNormal, u1, dx1, dy1)).xy;
                n1 = mul(n1, (half2x2)M);
                c = lerp(c0, c1, w); n = lerp(n0, n1, w);
            }
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half3 mask : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.mask = i.color.rgb * _MaskOn; o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                // 블렌더 좌표: x = -Ux, y = -Uz.  분기 안에서 텍스처를 읽으므로 미분값(bx, by)을 먼저 구해 둔다
                float2 b = float2(-i.positionWS.x, -i.positionWS.z), bx = ddx(b), by = ddy(b);
                half3 ground = SAMPLE_TEXTURE2D(_GroundMap, sampler_GroundMap, b / _TileMeters.x).rgb;
                half2 nz = SAMPLE_TEXTURE2D(_NoiseMap, sampler_NoiseMap, b / 3.7).rg; half edge = nz.r;
                half streamM = saturate(i.mask.g), dirtM = saturate(i.mask.b), lakeM = saturate((_WaterY - i.positionWS.y) / 0.1);
                half keep = (1 - lakeM) * (1 - dirtM) * _FloorMix, rough = 0, occ = 1;
                half3 albedo = ground; half2 nxy = 0;
                [branch] if (_FloorMix < 0.999)      // ---- 예전 바닥
                {
                    half pathM = saturate((i.mask.r + edge * 0.6 - 0.3 - 0.42) / 0.13) * step(0.02, i.mask.r);
                    half grain = SAMPLE_TEXTURE2D_GRAD(_NoiseMap, sampler_NoiseMap, b / 2.3, bx / 2.3, by / 2.3).g;
                    albedo = ground * (0.75 + grain * 0.5);
                    albedo = lerp(albedo, SAMPLE_TEXTURE2D_GRAD(_PathMap, sampler_GroundMap, b / _TileMeters.y, bx / _TileMeters.y, by / _TileMeters.y).rgb, pathM);
                    albedo = lerp(albedo, SAMPLE_TEXTURE2D_GRAD(_StreamMap, sampler_GroundMap, b / _TileMeters.z, bx / _TileMeters.z, by / _TileMeters.z).rgb, streamM);
                    float gs = _TileMeters.x / 3; nxy = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_GroundNormal, sampler_GroundNormal, b / gs, bx / gs, by / gs)).xy * _NormalStrength;
                }
                albedo = lerp(albedo, _LakeBedColor.rgb, lakeM);
                [branch] if (dirtM > 0.001)          // ---- 흙산
                {
                    float ds = _TileMeters.w; albedo = lerp(albedo, SAMPLE_TEXTURE2D_GRAD(_DirtMap, sampler_GroundMap, b / ds, bx / ds, by / ds).rgb, dirtM);
                    nxy = lerp(nxy, UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_DirtNormal, sampler_GroundNormal, b / ds, bx / ds, by / ds)).xy * _NormalStrength, dirtM);
                }
                [branch] if (keep > 0.001)           // ---- 새 바닥: 예전 바닥 그림의 초록/갈색 얼룩을 풀/낙엽 배치로 쓴다
                {
                    half m1 = SAMPLE_TEXTURE2D_GRAD(_NoiseMap, sampler_NoiseMap, b / 23.0, bx / 23.0, by / 23.0).r, m2 = SAMPLE_TEXTURE2D_GRAD(_NoiseMap, sampler_NoiseMap, b / 61.0 + 0.3, bx / 61.0, by / 61.0).g;
                    half green = saturate((ground.g - ground.r + 0.016) / 0.044);
                    half slope = saturate((0.86 - normalize(i.normalWS).y) / 0.2);             // 가파른 곳은 흙
                    half base = green * 0.75 + (m1 - 0.5) * 0.7 + (_MossAmount - 0.5) * 1.4 - 0.37 - slope * 0.6;
                    half4 cM = 0, cL = 0; half2 nM = 0, nL = 0;                                // 높이 차(±0.22)를 더해도 결과가 정해진 곳은 한쪽만 읽는다
                    [branch] if (base > -0.31) Tile2(TEXTURE2D_ARGS(_MossMap, sampler_GroundMap), _MossNormal, b, bx, by, _FloorTile.x, saturate((m1 - 0.5) * 2.2 + 0.5), cM, nM);
                    [branch] if (base < 0.31) Tile2(TEXTURE2D_ARGS(_LitterMap, sampler_GroundMap), _LitterNormal, b, bx, by, _FloorTile.y, saturate((m2 - 0.5) * 2.2 + 0.5), cL, nL);
                    half wM = base <= -0.31 ? 0 : base >= 0.31 ? 1 : saturate((base + (cM.a - cL.a) * 0.22) / 0.16 + 0.5);
                    half4 f = lerp(cL, cM, wM); half2 fn = lerp(nL, nM, wM);
                    f.rgb *= lerp(0.78, 1.22, m2) * lerp(half3(1.06, 1.0, 0.92), half3(0.94, 1.0, 1.06), m1);   // 넓은 명암·색 변화
                    [branch] if (i.mask.r > 0.02)
                    {
                        float s = _FloorTile.z; half4 cP = SAMPLE_TEXTURE2D_GRAD(_PathSoilMap, sampler_GroundMap, b / s, bx / s, by / s); half2 nP = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_PathSoilNormal, sampler_GroundNormal, b / s, bx / s, by / s)).xy;
                        half wP = saturate((i.mask.r + edge * 0.6 - 0.72 - (f.a - cP.a) * 0.22) / 0.16); f = lerp(f, cP, wP); fn = lerp(fn, nP, wP);
                    }
                    half wS = 0;
                    [branch] if (streamM > 0.1)
                    {
                        float s = _FloorTile.w; half4 cS = SAMPLE_TEXTURE2D_GRAD(_PebbleMap, sampler_GroundMap, b / s, bx / s, by / s); half2 nS = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_PebbleNormal, sampler_GroundNormal, b / s, bx / s, by / s)).xy;
                        wS = saturate((streamM + (cS.a - f.a) * 0.25 + (edge - 0.5) * 0.3 - 0.62) / 0.2); f = lerp(f, cS * half4(0.72, 0.76, 0.76, 1), wS); fn = lerp(fn, nS, wS);
                    }
                    albedo = lerp(albedo, f.rgb * _FloorTint.rgb, keep); nxy = lerp(nxy, fn * _FloorNormal, keep);
                    rough = keep * (1 - wS); occ = lerp(1, lerp(0.6, 1, saturate(f.a * 1.5)), keep);
                }
                float3 N = normalize(normalize(i.normalWS) + float3(-nxy.x, 0, -nxy.y));

                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.normalWS = N;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fog; d.bakedGI = SampleSH(N); d.shadowMask = half4(1,1,1,1);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.alpha = 1; s.metallic = 0; s.occlusion = occ; s.normalTS = half3(0,0,1);
                s.smoothness = lerp(lerp(_Smoothness, _WetSmoothness, streamM), _Smoothness, dirtM);
                s.smoothness = lerp(s.smoothness, 0.04, rough);
                half4 c = UniversalFragmentPBR(d, s);
                return half4(MixFog(c.rgb, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert(A i) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(i.positionOS.xyz); float3 n = TransformObjectToWorldNormal(i.normalOS);
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 frag() : SV_Target { return 0; }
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
            struct A { float4 positionOS : POSITION; };
            float4 vert(A i) : SV_POSITION { return TransformObjectToHClip(i.positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct V { float4 positionCS : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A i) { V o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.n = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
