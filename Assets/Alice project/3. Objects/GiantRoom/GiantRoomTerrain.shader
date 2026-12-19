// 거인방 바깥 초원 지형: 블렌더 outdoor_terrain_mat 과 같은 방식
// 잔디/흙 타일 텍스처를 월드 좌표로 깔고, (낮은 높이 + 정점색 dirt) 마스크로 섞음.
Shader "Alice/GiantRoomTerrain"
{
    Properties
    {
        _GrassMap ("Grass", 2D) = "white" {}
        _DirtMap ("Dirt", 2D) = "white" {}
        _TileScale ("Tiles per meter (블렌더 3.1888/6)", Float) = 0.53147
        _RoomScale ("Room unscale", Float) = 3.1888
        _FloorZ ("Floor Z", Float) = -14
        _HeightFrom ("Dirt height from (unscaled)", Float) = 15
        _HeightTo ("Dirt height to (unscaled)", Float) = 13.6
        _Smoothness ("Smoothness", Range(0,1)) = 0.1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _GrassMap_ST; float4 _DirtMap_ST;
            float _TileScale, _RoomScale, _FloorZ, _HeightFrom, _HeightTo; half _Smoothness;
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
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_GrassMap); SAMPLER(sampler_GrassMap);
            TEXTURE2D(_DirtMap); SAMPLER(sampler_DirtMap);
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half dirt : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.dirt = i.color.r; o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                // 블렌더 좌표: x=-Ux, y=-Uz, z=Uy
                float2 uv = float2(-i.positionWS.x, -i.positionWS.z) * _TileScale;
                half3 grass = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, uv).rgb;
                half3 dirt = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, uv).rgb;
                float zu = (i.positionWS.y - _FloorZ) * _RoomScale + _FloorZ;
                float hf = saturate((zu - _HeightFrom) / (_HeightTo - _HeightFrom));
                float m = saturate(max(hf, i.dirt));
                half3 albedo = lerp(grass, dirt, m);

                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.normalWS = normalize(i.normalWS);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fog; d.bakedGI = SampleSH(d.normalWS); d.shadowMask = half4(1,1,1,1);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.alpha = 1; s.smoothness = _Smoothness; s.metallic = 0; s.occlusion = 1;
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
}
