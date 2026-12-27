using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>패링 성공 슬로우모션 후보 하나.</summary>
    [Serializable]
    public struct ParrySlowPreset
    {
        public string label;
        [Tooltip("슬로우모션 중 게임 속도(1 = 원래 속도).")]
        [Range(0.01f, 1f)] public float timeScale;
        [Tooltip("슬로우모션 길이 s. 게임 속 시간이 아니라 실제 시간이다.")]
        [Min(0f)] public float realDuration;
        [Tooltip("성공 불꽃 크기 배율.")]
        [Min(0f)] public float burstScale;

        public ParrySlowPreset(string label, float timeScale, float realDuration, float burstScale)
        {
            this.label = label;
            this.timeScale = timeScale;
            this.realDuration = realDuration;
            this.burstScale = burstScale;
        }
    }

    /// <summary>섬광 모양 후보 하나.</summary>
    [Serializable]
    public struct ParryFlashPreset
    {
        public string label;
        public ParticleSystem prefab;
    }

    /// <summary>두 층위의 시간 폭 후보 하나. 우클릭을 누른 때부터 타격이 닿을 때까지의 시간으로 정한다.</summary>
    [Serializable]
    public struct ParryWindowPreset
    {
        public string label;
        [Tooltip("이 시간 안에 닿으면 퍼펙트 패링 s.")]
        [Min(0f)] public float perfect;
        [Tooltip("퍼펙트를 놓쳤을 때 이 시간 안에 닿으면 일반 패링 s. 다시 누르기 대기 시간보다 짧게 둔다.")]
        [Min(0f)] public float normal;
    }

    /// <summary>두 층위의 이펙트 색 후보 하나.</summary>
    [Serializable]
    public struct ParryColorPreset
    {
        public string label;
        public ParticleSystem normal, perfect;
    }

    /// <summary>
    /// 패링 시험 조정 데이터. 모든 값은 [초안]이며 시험 씬에서 플레이한 뒤 정한다. <see cref="PlayerParry"/>가 없는 씬에는 영향이 없다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Combat/Parry Tuning", fileName = "ParryTuning")]
    public sealed class ParryTuning : ScriptableObject
    {
        [Header("판정 [초안]")]
        public ParryWindowPreset[] windows =
        {
            new ParryWindowPreset { label = "가. 퍼펙트 0.1초, 일반 0.2초까지", perfect = 0.1f, normal = 0.2f },
            new ParryWindowPreset { label = "나. 퍼펙트 0.2초, 일반 0.35초까지", perfect = 0.2f, normal = 0.35f },
            new ParryWindowPreset { label = "다. 퍼펙트 0.13초, 일반 0.3초까지", perfect = 0.13f, normal = 0.3f },
        };
        [Min(0)] public int defaultWindow = 1;
        [Tooltip("일반 패링이 줄이는 피해 비율 후보. 0.5면 절반만 받는다.")]
        [Range(0f, 1f)] public float[] reductions = { 0.3f, 0.5f, 0.7f };
        [Min(0)] public int defaultReduction = 1;
        [Tooltip("다시 누를 수 있을 때까지의 시간 s(연타 방지). 성공하면 바로 풀린다.")]
        [Min(0f)] public float retryDelay = 0.5f;
        [Tooltip("퍼펙트 패링에 적이 무방비로 멈추는 시간 s. 일반 패링은 적의 공격을 끊지 않는다.")]
        [Min(0f)] public float guardBreak = 1.5f;

        [Header("노란 섬광 [초안]")]
        [Tooltip("1타: 타격 판정이 켜지기 몇 초 전에 켤지.")]
        [Min(0f)] public float firstFlashLead = 0.4f;
        [Tooltip("2·3타: 타격 판정이 켜지기 몇 초 전에 켤지.")]
        [Min(0f)] public float nextFlashLead = 0.2f;
        [Min(0f)] public float firstFlashScale = 1f;
        [Min(0f)] public float nextFlashScale = 0.7f;
        [Tooltip("2·3타 섬광 재생 배속. 클수록 짧게 보인다.")]
        [Min(0.1f)] public float nextFlashPlayback = 1.6f;
        [Tooltip("앨리스가 맞은 뒤 무적인 동안 섬광을 켜지 않는다(눌러도 패링할 수 없으므로).")]
        public bool hideFlashWhileInvulnerable = true;
        public ParryFlashPreset[] flashPresets = Array.Empty<ParryFlashPreset>();
        [Min(0)] public int defaultFlash;

        [Header("성공 연출 [초안]")]
        [Tooltip("색 후보가 비어 있을 때 쓰는 퍼펙트 불꽃.")]
        public ParticleSystem successEffect;
        [Tooltip("두 층위의 불꽃(사용자 선택: 일반 작은 노랑, 퍼펙트 큰 노란 십자). 시험 씬 갱신 메뉴가 채운다.")]
        public ParryColorPreset[] colors = Array.Empty<ParryColorPreset>();
        [Min(0)] public int defaultColor;
        public ParrySlowPreset[] slowPresets =
        {
            new ParrySlowPreset("가. 가볍고 빠르게", 0.3f, 0.15f, 0.7f),
            new ParrySlowPreset("나. 묵직하게", 0.1f, 0.25f, 1.2f),
            new ParrySlowPreset("다. 동화처럼 길게", 0.2f, 0.4f, 1f),
            new ParrySlowPreset("라. 길고 확실하게", 0.15f, 0.6f, 1.2f),
        };
        [Min(0)] [Tooltip("사용자 선택: 나는 약해서 라. 길고 확실하게 [초안].")] public int defaultSlow = 3;
    }
}
