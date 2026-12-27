using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>앨리스 공격 한 타의 무게감 연출 값. 피해량, 공격 시간, 넉백과는 무관하다.</summary>
    [Serializable]
    public struct AttackWeightHit
    {
        [Tooltip("맞는 순간 화면이 멈추는 길이 s(실제 시간).")]
        [Range(0f, 0.2f)] public float stop;
        [Tooltip("화면 흔들림 크기 m.")]
        [Range(0f, 0.2f)] public float shake;
        [Tooltip("화면 흔들림 길이 s(실제 시간).")]
        [Range(0f, 0.5f)] public float shakeTime;
        [Tooltip("맞은 적의 모습이 떨리는 크기 m. 실제 위치와 판정은 움직이지 않는다.")]
        [Range(0f, 0.2f)] public float enemyShake;
        [Tooltip("맞은 적이 눌렸다 튀어 오르는 정도(0 = 없음). 모습만 바뀐다.")]
        [Range(0f, 0.5f)] public float enemySquash;
        [Tooltip("불꽃 크기 배율(0 = 없음).")]
        [Range(0f, 3f)] public float spark;

        public AttackWeightHit(float stop, float shake, float shakeTime, float enemyShake, float enemySquash, float spark)
        {
            this.stop = stop;
            this.shake = shake;
            this.shakeTime = shakeTime;
            this.enemyShake = enemyShake;
            this.enemySquash = enemySquash;
            this.spark = spark;
        }
    }

    /// <summary>무게감 후보 하나.</summary>
    [Serializable]
    public struct AttackWeightPreset
    {
        public string label;
        [Tooltip("1·2타.")] public AttackWeightHit light;
        [Tooltip("3타.")] public AttackWeightHit heavy;
        public ParticleSystem effect;
    }

    /// <summary>공격 무게감 시험 데이터. 모든 값은 [초안]이다. <see cref="AttackWeightFeedback"/>이 없는 씬에는 영향이 없다.</summary>
    public sealed class AttackWeightTuning : ScriptableObject
    {
        public AttackWeightPreset[] presets =
        {
            new AttackWeightPreset
            {
                label = "가. 짧고 날카롭게",
                light = new AttackWeightHit(0.03f, 0.015f, 0.08f, 0.02f, 0f, 0.6f),
                heavy = new AttackWeightHit(0.06f, 0.035f, 0.12f, 0.03f, 0f, 1f),
            },
            new AttackWeightPreset
            {
                label = "나. 묵직하게",
                light = new AttackWeightHit(0.05f, 0.03f, 0.12f, 0.04f, 0f, 0.8f),
                heavy = new AttackWeightHit(0.11f, 0.08f, 0.22f, 0.06f, 0f, 1.5f),
            },
            new AttackWeightPreset
            {
                label = "다. 동화처럼 통통",
                light = new AttackWeightHit(0.025f, 0f, 0f, 0f, 0.14f, 0.7f),
                heavy = new AttackWeightHit(0.05f, 0.025f, 0.12f, 0f, 0.26f, 1.2f),
            },
            new AttackWeightPreset { label = "끔 (지금 게임 그대로)" },
        };
        [Min(0)] [Tooltip("사용자 선택: 나. 묵직하게.")] public int defaultPreset = 1;
    }
}
