// 덤불: 잔디와 같은 바람(같은 위상)으로 윗부분만 살짝 흔들림 (URP Lit 간이)
Shader "Alice/BushWind"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _WindStrength ("Wind Strength", Float) = 0.06
        _WindSpeed ("Wind Speed", Float) = 1.6
        _WindScale ("Wind Scale", Float) = 0.12
        _BushBaseY ("Bush Base Y (object)", Float) = 0
        _BushHeight ("Bush Height (object)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _WindStrength, _WindSpeed, _WindScale, _BushBaseY, _BushHeight;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };

        float3 BushWind(float3 posOS)
        {
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 ws = TransformObjectToWorld(posOS);
            float h = saturate((posOS.y - _BushBaseY) / max(1e-4, _BushHeight));
            float t = _Time.y * _WindSpeed;
            // 잔디와 같은 식 → 같은 바람에 같이 흔들림
            float w = sin(t + root.x * _WindScale * 6.0 + root.z * _WindScale * 4.0) * 0.65
                    + sin(t * 1.7 + root.x * _WindScale * 13.0 - root.z * _WindScale * 7.0) * 0.35;
            // 잎마다 약간 다른 떨림
            float flutter = sin(t * 3.1 + dot(ws, float3(3.7, 2.3, 4.1))) * 0.25;
            float bend = h * h * _WindStrength;
            ws.x += (w + flutter) * bend;
            ws.z += (w * 0.6 - flutter * 0.5) * bend;
            return ws;
        }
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
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float fog : TEXCOORD3; };
            V vert(Attributes i)
            {
                V o; float3 ws = BushWind(i.positionOS.xyz);
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float3 n = normalize(i.normalWS);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(n, L.direction)) * 0.75 + 0.25;
                half3 c = albedo * (L.color * ndl * L.shadowAttenuation + SampleSH(n));
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float4 vert(Attributes i) : SV_POSITION
            {
                float3 ws = BushWind(i.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nws, _LightDirection));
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
            float4 vert(Attributes i) : SV_POSITION { return TransformWorldToHClip(BushWind(i.positionOS.xyz)); }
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
            V2 vert(Attributes i) { V2 o; o.positionCS = TransformWorldToHClip(BushWind(i.positionOS.xyz)); o.n = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(V2 i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
