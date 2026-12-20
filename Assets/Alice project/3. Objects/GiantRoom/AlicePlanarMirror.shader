// 거울 유리: AlicePlanarMirror 가 그린 반사 이미지를 화면 좌표로 읽어 비춤 (오래된 거울 느낌의 약한 색/어두움)
Shader "Alice/PlanarMirror"
{
    Properties
    {
        _ReflectionTex ("Reflection (스크립트가 채움)", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.86, 0.84, 0.80, 1)
        _EdgeDarken ("Edge Darken", Range(0, 1)) = 0.25
        _Fallback ("반사 없을 때 색", Color) = (0.12, 0.11, 0.10, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Mirror"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            float4 _ReflectionTex_TexelSize;
            float4 _ReflectionRect;   // 반사 이미지가 담당하는 화면 영역 (xy 시작, zw 크기). 스크립트가 채움, 0 이면 화면 전체
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint, _Fallback; half _EdgeDarken;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct V { float4 positionCS : SV_POSITION; float4 screenPos : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            V vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS); o.normalWS = TransformObjectToWorldNormal(i.normalOS); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                uv.x = 1.0 - uv.x;                                      // 반사 카메라 이미지는 좌우가 뒤집혀 있음
                float4 rr = _ReflectionRect.z > 0 ? _ReflectionRect : float4(0, 0, 1, 1);
                uv = (uv - rr.xy) / rr.zw;
                half3 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, uv).rgb;
                half has = _ReflectionTex_TexelSize.z > 16 ? 1 : 0;
                half3 c = lerp(_Fallback.rgb, refl * _Tint.rgb, has);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half facing = saturate(abs(dot(normalize(i.normalWS), v)));
                c *= lerp(1 - _EdgeDarken, 1, facing);
                return half4(c, 1);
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
