using System;
using AlicesLastHope.Enemies;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>패링당한 인형의 휘청임 후보 하나.</summary>
    [Serializable]
    public struct GuardBreakPreset
    {
        public string label;
        public GuardBreakStyle style;
        [Tooltip("기울기 배율. 1이 기본.")]
        [Range(0f, 2f)] public float strength;
    }

    /// <summary>패링 성공 화면 흔들림 후보 하나. 시간은 모두 실제 시간이다.</summary>
    [Serializable]
    public struct ParryShakePreset
    {
        public string label;
        [Tooltip("흔들림 크기 m.")]
        [Range(0f, 0.3f)] public float size;
        [Range(0f, 1f)] public float time;
        [Tooltip("1초에 흔들리는 횟수.")]
        [Range(1f, 60f)] public float frequency;
        [Tooltip("화면이 적 쪽으로 다가갔다가 돌아오는 거리 m.")]
        [Range(0f, 1f)] public float push;
        [Range(0f, 1f)] public float pushTime;
    }

    /// <summary>패링 슬로우모션 중 화면 일렁임과 줌인 후보 하나. 크기는 화면 높이에 대한 비율이고 시간은 실제 시간이다.</summary>
    [Serializable]
    public struct ParryLensPreset
    {
        public string label;
        [Tooltip("줌인 정도. 0.04면 4% 크게 보인다.")]
        [Range(0f, 0.2f)] public float zoom;
        [Tooltip("물결 크기.")]
        [Range(0f, 0.03f)] public float wave;
        [Tooltip("화면 높이 안에 들어가는 물결 수.")]
        [Range(0f, 10f)] public float waveCount;
        [Tooltip("1초에 물결이 지나가는 횟수.")]
        [Range(0f, 5f)] public float waveSpeed;
        [Tooltip("1이면 가운데는 두고 가장자리만 일렁인다.")]
        [Range(0f, 1f)] public float edgeOnly;
        [Tooltip("앨리스에게서 퍼지는 고리 물결의 크기.")]
        [Range(0f, 0.03f)] public float ring;
        [Tooltip("고리가 1초에 퍼지는 거리.")]
        [Range(0f, 5f)] public float ringSpeed;
        [Range(0f, 0.5f)] public float ringWidth;
        [Range(0f, 0.5f)] public float easeIn;
        [Tooltip("슬로우모션이 끝나는 순간 원래 화면이 되도록 이 시간만큼 먼저 줄어든다.")]
        [Range(0f, 0.5f)] public float easeOut;
    }

    /// <summary>고른 모양은 그대로 두고 세기만 함께 올리는 단계 하나. 1이 처음 만든 세기다.</summary>
    [Serializable]
    public struct ReactionLevel
    {
        public string label;
        [Tooltip("일렁임과 줌인 배율.")]
        [Range(0f, 4f)] public float lens;
        [Tooltip("화면 흔들림 배율.")]
        [Range(0f, 4f)] public float shake;
        [Tooltip("인형 휘청임 각도 배율.")]
        [Range(0f, 2f)] public float guardBreak;
    }

    /// <summary>
    /// 패링 성공 반응 시험 데이터: 인형 휘청임, 화면 흔들림, 슬로우모션 중 일렁임과 줌인. 모든 값은 [초안]이다.
    /// 무방비 시간, 섬광, 슬로우모션은 <see cref="ParryTuning"/>이 정하며 여기서는 바꾸지 않는다.
    /// </summary>
    public sealed class ParryReactionTuning : ScriptableObject
    {
        public GuardBreakPreset[] guardBreaks =
        {
            new GuardBreakPreset { label = "가. 뒤로 크게 휘청", style = GuardBreakStyle.Reel, strength = 1f },
            new GuardBreakPreset { label = "나. 빙글빙글 비틀", style = GuardBreakStyle.Dizzy, strength = 1f },
            new GuardBreakPreset { label = "다. 실 끊긴 인형", style = GuardBreakStyle.Limp, strength = 1f },
            new GuardBreakPreset { label = "끔 (지금 맞는 동작 그대로)", style = GuardBreakStyle.None },
        };
        [Min(0)] [Tooltip("사용자 선택: 가. 뒤로 크게 휘청.")] public int defaultGuardBreak;

        public ParryShakePreset[] shakes =
        {
            new ParryShakePreset { label = "가. 짧게 탁", size = 0.035f, time = 0.14f, frequency = 32f },
            new ParryShakePreset { label = "나. 묵직하게 쿵", size = 0.09f, time = 0.3f, frequency = 20f },
            new ParryShakePreset { label = "다. 화면이 훅 다가감", size = 0.02f, time = 0.12f, frequency = 28f, push = 0.4f, pushTime = 0.45f },
            new ParryShakePreset { label = "끔", frequency = 20f },
        };
        [Min(0)] [Tooltip("사용자 선택: 나. 묵직하게 쿵.")] public int defaultShake = 1;

        [Tooltip("일반 패링 때의 작은 흔들림. 세기 단계의 영향을 받지 않는다.")]
        public ParryShakePreset guardShake = new() { label = "일반 패링", size = 0.03f, time = 0.12f, frequency = 32f };

        public ParryLensPreset[] lenses =
        {
            new ParryLensPreset { label = "가. 잔잔한 물결", zoom = 0.04f, wave = 0.0045f, waveCount = 2.2f, waveSpeed = 1.6f, easeIn = 0.12f, easeOut = 0.22f },
            new ParryLensPreset { label = "나. 퍼지는 파문", zoom = 0.04f, ring = 0.014f, ringSpeed = 1.5f, ringWidth = 0.16f, easeIn = 0.06f, easeOut = 0.22f },
            new ParryLensPreset { label = "다. 가장자리만 꿈결", zoom = 0.06f, wave = 0.008f, waveCount = 1.6f, waveSpeed = 1.4f, edgeOnly = 1f, easeIn = 0.15f, easeOut = 0.25f },
            new ParryLensPreset { label = "끔", easeIn = 0.1f, easeOut = 0.1f },
        };
        [Min(0)] [Tooltip("사용자 선택: 가. 잔잔한 물결.")] public int defaultLens;
        [Tooltip("SlowLens.shader. 비어 있으면 일렁임과 줌인이 나오지 않는다.")]
        public Shader lensShader;

        public ReactionLevel[] levels =
        {
            new ReactionLevel { label = "1단계 처음 세기", lens = 1f, shake = 1f, guardBreak = 1f },
            new ReactionLevel { label = "2단계 강하게", lens = 1.8f, shake = 1.6f, guardBreak = 1.25f },
            new ReactionLevel { label = "3단계 아주 강하게", lens = 2.8f, shake = 2.3f, guardBreak = 1.5f },
        };
        [Min(0)] [Tooltip("사용자 선택: 2단계 강하게.")] public int defaultLevel = 1;
    }
}
