// 메쉬 땅 위 인스턴싱 잔디: 바람 흔들림, 뿌리→끝 색 그라데이션, 그림자 받기 (URP)
Shader "Alice/GrassWind"
{
    Properties
    {
        _BaseColor ("Root Color", Color) = (0.27, 0.45, 0.22, 1)
        _TipColor ("Tip Color", Color) = (0.70, 0.82, 0.46, 1)
        _ColorVariation ("Color Variation", Range(0, 0.5)) = 0.15
        _WindStrength ("Wind Strength", Float) = 0.35
        _WindSpeed ("Wind Speed", Float) = 1.6
        _WindScale ("Wind Scale", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _TipColor;
            half _ColorVariation;
            float _WindStrength;
            float _WindSpeed;
            float _WindScale;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float GrassHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

        float3 WindDisplace(float3 positionOS, float h, out float3 root)
        {
            root = TransformObjectToWorld(float3(0, 0, 0));
            float3 ws = TransformObjectToWorld(positionOS);
            float t = _Time.y * _WindSpeed;
            float w = sin(t + root.x * _WindScale * 6.0 + root.z * _WindScale * 4.0) * 0.65
                    + sin(t * 1.7 + root.x * _WindScale * 13.0 - root.z * _WindScale * 7.0) * 0.35;
            float bend = h * h * _WindStrength;
            ws.x += w * bend;
            ws.z += w * bend * 0.6;
            ws.y -= abs(w) * bend * 0.25;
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float h : TEXCOORD1;
                float variation : TEXCOORD2;
                float fog : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 root;
                float3 ws = WindDisplace(i.positionOS.xyz, i.uv.y, root);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.h = i.uv.y;
                o.variation = GrassHash(root.xz);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 col = lerp(_BaseColor.rgb, _TipColor.rgb, saturate(i.h));
                col *= lerp(1.0 - _ColorVariation, 1.0 + _ColorVariation, i.variation);
                // 잎은 얇으니 땅과 같은 위쪽 법선으로 부드럽게 조명
                float3 n = float3(0, 1, 0);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(n, L.direction)) * 0.7 + 0.3;
                half ao = lerp(0.55, 1.0, saturate(i.h));
                half3 lit = col * (L.color * ndl * L.shadowAttenuation + SampleSH(n)) * ao;
                return half4(MixFog(lit, i.fog), 1);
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
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(Attributes i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); float3 r; o.positionCS = TransformWorldToHClip(WindDisplace(i.positionOS.xyz, i.uv.y, r)); return o; }
            half frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(Attributes i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); float3 r; o.positionCS = TransformWorldToHClip(WindDisplace(i.positionOS.xyz, i.uv.y, r)); return o; }
            half4 frag(V i) : SV_Target { return half4(0, 1, 0, 0) * 0.5 + 0.5; }
            ENDHLSL
        }
    }
}
