// 거인방 바깥 하늘 (침수 후)
// 원본 그림(GR_sky_forest, 1376x768)은 360° 파노라마가 아니라 한 장짜리 풍경화라서
// 기본 Skybox/Panoramic 으로 감싸면 (1) 좌우 끝이 만나는 곳에 세로 이음선이 생기고
// (2) 그림 아래쪽 숲·산 능선이 지평선 아래로 내려가 보이지 않고 구름이 지평선까지 늘어져 보였음.
// → 그림을 앞쪽 180°에 펼치고 뒤쪽은 거울처럼 이어 붙여 이음선 없앰,
//   그림 속 산 능선(_HorizonV)을 실제 지평선(고도 0°)에 맞추고, 그림 위쪽 끝 너머는 하늘색으로 자연스럽게 이어 줌.
Shader "Alice/SkyPanorama"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Panorama (one painting)", 2D) = "grey" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Exposure ("Exposure", Range(0, 4)) = 1
        _Rotation ("Rotation (그림 가운데가 향하는 방향, deg)", Range(0, 360)) = 180
        _HorizonV ("Horizon line in image (0 = bottom)", Range(0, 0.5)) = 0.156
        _TopElevation ("Image top elevation (deg)", Range(20, 90)) = 72
        _ZenithColor ("Zenith Color", Color) = (0.66, 0.56, 0.59, 1)
        _GroundColor ("Below Horizon Color", Color) = (0.18, 0.25, 0.24, 1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half4 _Tint, _ZenithColor, _GroundColor;
            half _Exposure;
            float _Rotation, _HorizonV, _TopElevation;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float a = radians(_Rotation), s = sin(a), c = cos(a);
                float3 d = v.vertex.xyz;
                o.dir = float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float el = degrees(asin(clamp(d.y, -1, 1)));              // 고도 (-90..90)
                float az = atan2(d.x, d.z) / UNITY_PI;                     // -1..1, 0 = 그림 가운데
                float u = az + 0.5;                                        // 앞쪽 180° = 0..1
                u = u < 0 ? -u : (u > 1 ? 2 - u : u);                      // 뒤쪽은 거울로 이어 붙임 (이음선 없음)
                float vScale = (1 - _HorizonV) / _TopElevation;            // 1도당 그림 세로 비율
                float v = _HorizonV + el * vScale;
                half3 col = tex2Dlod(_MainTex, float4(u, clamp(v, 0.003, 0.997), 0, 0)).rgb;
                // 그림 위쪽 끝 너머: 하늘색으로
                col = lerp(col, _ZenithColor.rgb, smoothstep(_TopElevation - 14, _TopElevation + 12, el));
                // 그림 아래쪽 끝 아래: 어두운 숲색으로
                float bottomEl = -_HorizonV / vScale;
                col = lerp(col, _GroundColor.rgb, smoothstep(bottomEl + 3, bottomEl - 6, el));
                return half4(col * _Tint.rgb * _Exposure, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
