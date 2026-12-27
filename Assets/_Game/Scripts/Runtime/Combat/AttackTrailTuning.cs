using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>앨리스 숟가락 잔상 후보 하나.</summary>
    [Serializable]
    public struct AttackTrailPreset
    {
        public string label;
        public Material material;
        [Tooltip("색과 진하기(알파). 1보다 크면 더 밝게 빛난다. 노랑과 빨강은 패링 신호라 쓰지 않는다.")]
        [ColorUsage(true, true)] public Color color;
        [Tooltip("사라지는 데 걸리는 시간 s.")]
        [Range(0.05f, 1f)] public float life;
        [Tooltip("띠가 시작되는 자리(0 = 손, 1 = 숟가락 끝). 클수록 가늘다.")]
        [Range(0f, 0.95f)] public float inner;
        [Tooltip("띠를 따라 뿌리는 반짝임 수(초당). 0이면 없음.")]
        [Min(0f)] public float sparkles;
    }

    /// <summary>적 손 잔상 후보 하나.</summary>
    [Serializable]
    public struct EnemyTrailPreset
    {
        public string label;
        public Material material;
        public Color color;
        [Range(0.05f, 1f)] public float life;
        [Tooltip("띠 폭 m.")]
        [Range(0f, 0.6f)] public float width;
    }

    /// <summary>공격 잔상 시험 데이터. 모든 값은 [초안]이다. 재질이 빈 후보는 아무것도 그리지 않는다.</summary>
    public sealed class AttackTrailTuning : ScriptableObject
    {
        [Header("앨리스")]
        public AttackTrailPreset[] presets =
        {
            new AttackTrailPreset { label = "가. 가는 은빛 선", color = new Color(0.93f, 0.95f, 1f, 0.85f), life = 0.2f, inner = 0.78f },
            new AttackTrailPreset { label = "나. 비단 은빛 띠", color = new Color(1.2f, 1.24f, 1.32f, 0.95f), life = 0.25f, inner = 0.2f },
            new AttackTrailPreset { label = "다. 은빛 별가루", color = new Color(0.9f, 0.93f, 1f, 0.35f), life = 0.22f, inner = 0.45f, sparkles = 220f },
            new AttackTrailPreset { label = "끔 (지금 게임 그대로)", life = 0.2f },
        };
        [Min(0)] [Tooltip("사용자 선택: 나. 비단 은빛 띠.")] public int defaultPreset = 1;
        [Tooltip("숟가락에서 떨어지는 반짝임. 스스로는 뿜지 않는 프리팹이다.")]
        public ParticleSystem sparkleEffect;
        [Tooltip("타격 구간보다 이만큼 먼저 그리기 시작한다 s.")]
        [Range(0f, 0.3f)] public float lead = 0.1f;
        [Tooltip("타격 구간이 끝난 뒤 이만큼 더 그린다 s.")]
        [Range(0f, 0.3f)] public float tail = 0.08f;

        [Header("적")]
        public EnemyTrailPreset[] enemyPresets =
        {
            new EnemyTrailPreset { label = "1. 먹색 그을음", color = new Color(0.13f, 0.12f, 0.17f, 0.7f), life = 0.22f, width = 0.2f },
            new EnemyTrailPreset { label = "2. 분홍 솜사탕", color = new Color(1f, 0.52f, 0.74f, 0.8f), life = 0.22f, width = 0.2f },
            new EnemyTrailPreset { label = "끔", life = 0.2f },
        };
        [Min(0)] [Tooltip("사용자 선택: 2. 분홍 솜사탕.")] public int defaultEnemyPreset = 1;
    }
}
