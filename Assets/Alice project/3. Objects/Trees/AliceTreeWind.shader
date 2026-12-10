// 바르코 나무용: 잔디와 같은 바람(같은 위상)으로 수관만 은은하게 흔들림. 밑동은 고정, 위로 갈수록·바깥 잎일수록 조금 더.
Shader "Alice/TreeWind"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _Smoothness ("Smoothness", Range(0,1)) = 0.08
        _WindStrength ("Sway (m at top)", Float) = 0.18
        _LeafFlutter ("Leaf Flutter (m)", Float) = 0.03
        _WindSpeed ("Wind Speed", Float) = 1.6
        _WindScale ("Wind Scale", Float) = 0.12
        _TreeHeight ("Tree Height (object)", Float) = 1
        _BendPower ("Bend Curve (2=끝만, 1=전체)", Float) = 2
        _TrunkRadius ("Trunk Radius (object)", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _BumpScale, _Smoothness, _WindStrength, _LeafFlutter, _WindSpeed, _WindScale, _TreeHeight, _TrunkRadius, _BendPower;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };

        float3 TreeWind(float3 posOS)
        {
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 ws = TransformObjectToWorld(posOS);
            float h = saturate(posOS.y / max(1e-4, _TreeHeight));
            float t = _Time.y * _WindSpeed;
            // 잔디와 같은 식 → 같은 바람에 같이 흔들림
            float w = sin(t + root.x * _WindScale * 6.0 + root.z * _WindScale * 4.0) * 0.65
                    + sin(t * 1.7 + root.x * _WindScale * 13.0 - root.z * _WindScale * 7.0) * 0.35;
            float bend = pow(h, _BendPower) * _WindStrength;
            // 바깥쪽 잎만 살짝 떨림(줄기는 안 떨림)
            float outer = saturate((length(posOS.xz) - _TrunkRadius) / max(1e-4, _TrunkRadius * 3.0)) * smoothstep(0.15, 0.5, h);
            float flutter = sin(t * 2.3 + dot(ws, float3(1.7, 2.3, 1.3))) * _LeafFlutter * outer;
            ws.x += w * bend + flutter;
            ws.z += w * 0.6 * bend - flutter * 0.6;
            ws.y += flutter * 0.4;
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
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 tangentWS : TEXCOORD2; float2 uv : TEXCOORD3; float fog : TEXCOORD4; };
            V vert(Attributes i)
            {
                V o; float3 ws = TreeWind(i.positionOS.xyz);
                o.positionWS = ws; o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.tangentWS = float4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float3 n = normalize(i.normalWS);
                if (dot(i.tangentWS.xyz, i.tangentWS.xyz) > 1e-4)
                {
                    half3 nts = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 tg = normalize(i.tangentWS.xyz); float3 bt = cross(n, tg) * i.tangentWS.w;
                    n = normalize(mul(nts, float3x3(tg, bt, n)));
                }
                InputData inp = (InputData)0;
                inp.positionWS = i.positionWS; inp.normalWS = n;
                inp.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inp.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inp.fogCoord = i.fog; inp.bakedGI = SampleSH(n); inp.shadowMask = half4(1,1,1,1);
                inp.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                SurfaceData sd = (SurfaceData)0;
                sd.albedo = albedo; sd.alpha = 1; sd.smoothness = _Smoothness; sd.occlusion = 1; sd.specular = 0;
                half3 c = UniversalFragmentPBR(inp, sd).rgb;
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            float4 vert(Attributes i) : SV_POSITION
            {
                float3 ws = TreeWind(i.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - ws);
            #else
                float3 ld = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nws, ld));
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
            float4 vert(Attributes i) : SV_POSITION { return TransformWorldToHClip(TreeWind(i.positionOS.xyz)); }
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
            V2 vert(Attributes i) { V2 o; o.positionCS = TransformWorldToHClip(TreeWind(i.positionOS.xyz)); o.n = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(V2 i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
