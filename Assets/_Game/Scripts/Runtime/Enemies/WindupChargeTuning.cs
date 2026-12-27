using System;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>돌진 느낌 후보 하나. 모든 값은 [초안]이다.</summary>
    [Serializable]
    public struct WindupChargePreset
    {
        public string label;
        [Tooltip("돌진 자세 Animator 상태 이름.")]
        public string dashState;
        [Tooltip("태엽을 감는 시간 s(돌진 예고).")]
        [Min(0.05f)] public float windTime;
        [Tooltip("돌진 최고 속도 m/s.")]
        [Min(0.1f)] public float dashSpeed;
        [Tooltip("최고 속도까지 걸리는 시간 s.")]
        [Min(0f)] public float accelTime;
        [Tooltip("돌진 중 앨리스 쪽으로 방향을 트는 속도 °/s. 0이면 출발 방향으로만 간다.")]
        [Min(0f)] public float steer;
        [Tooltip("돌진 한 번의 최대 거리 m.")]
        [Min(0.1f)] public float dashDistance;
        [Tooltip("앨리스를 지나친 뒤에도 더 달려가는 거리 m(미끄러지는 거리는 따로). 0이면 지나치자마자 멈춘다.")]
        [Min(0f)] public float overshoot;
        [Tooltip("한 번 감고 이어서 돌진하는 횟수.")]
        [Min(1)] public int bursts;
        [Tooltip("이어지는 돌진 사이에 멈춰서 다시 겨누는 시간 s.")]
        [Min(0f)] public float burstPause;
        [Tooltip("미끄러지며 멈추는 거리 m.")]
        [Min(0.05f)] public float brakeDistance;
        [Tooltip("빗나간 뒤 어지러워하는 시간 s(때릴 기회).")]
        [Min(0f)] public float dizzyTime;
        [Tooltip("좌우로 흔들리는 각도 °. 0이면 똑바로 간다.")]
        [Range(0f, 60f)] public float wobbleAngle;
        [Tooltip("좌우로 한 번 오가는 시간 s.")]
        [Min(0.1f)] public float wobblePeriod;
    }

    /// <summary>
    /// 태엽 인형 돌진 이동 조정 데이터. 공격(예고, 3연속 휘두르기, 피해, 쉬는 시간)은 <see cref="BabyDollTuning"/>을 그대로 쓰고 여기서는 다루지 않는다.
    /// 모든 값은 [초안]이며 시험 씬에서 플레이한 뒤 정한다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Enemies/Windup Charge Tuning", fileName = "WindupChargeTuning")]
    public sealed class WindupChargeTuning : ScriptableObject
    {
        [Header("공통 [초안]")]
        [Tooltip("이 거리보다 가까우면 돌진하지 않고 원래처럼 걸어온다 m(중심 거리).")]
        [Min(0f)] public float minChargeDistance = 2.5f;
        [Tooltip("앨리스 앞에서 멈추려는 거리 m(중심 거리). 공격 시작 거리 1.5m보다 작아야 바로 공격이 이어진다.")]
        [Min(0.5f)] public float stopDistance = 1.25f;
        [Tooltip("감는 동안 앨리스 쪽으로 도는 속도 °/s.")]
        [Min(0f)] public float aimTurnSpeed = 360f;
        [Tooltip("감기가 끝나기 직전 방향을 고정하는 시간 s. 이때 옆으로 피하면 빗나간다.")]
        [Min(0f)] public float aimLockTime = 0.15f;
        [Tooltip("가려고 한 거리의 이 비율보다 적게 움직이면 벽에 막힌 것으로 본다.")]
        [Range(0f, 1f)] public float blockedRatio = 0.3f;
        [Tooltip("막힌 채 이 시간이 지나면 어지러움으로 넘어간다 s.")]
        [Min(0f)] public float blockedTime = 0.08f;

        [Header("부딪힘 [초안]")]
        [Tooltip("돌진에 부딪힌 피해 후보. 0이면 부딪히지 않고 앨리스 앞에서 멈춘다.")]
        public int[] impactDamages = { 10, 15, 20 };
        [Min(0)] public int defaultImpactDamage = 2;
        [Tooltip("두 몸 표면 사이가 이보다 가까우면 부딪힌 것으로 본다 m.")]
        [Min(0.1f)] public float impactGap = 0.15f;
        [Tooltip("부딪힌 뒤 공격을 준비하기 전까지 멈칫하는 시간 s. 0.52초보다 짧으면 앨리스의 피격 무적 1초 때문에 다음 1타의 패링 섬광이 꺼진다.")]
        [Min(0f)] public float impactPause = 0.6f;

        [Header("느낌 후보 [초안]")]
        public WindupChargePreset[] presets =
        {
            new WindupChargePreset
            {
                label = "가. 한 번에 돌진", dashState = "ChargeRush", windTime = 0.7f, dashSpeed = 6.5f, accelTime = 0.1f, steer = 20f,
                dashDistance = 12f, overshoot = 2.5f, bursts = 1, burstPause = 0f, brakeDistance = 0.9f, dizzyTime = 1f, wobbleAngle = 0f, wobblePeriod = 1f,
            },
            new WindupChargePreset
            {
                label = "나. 톡톡 끊어 돌진", dashState = "ChargeHop", windTime = 0.5f, dashSpeed = 6f, accelTime = 0.04f, steer = 0f,
                dashDistance = 2f, bursts = 3, burstPause = 0.28f, brakeDistance = 0.35f, dizzyTime = 0.8f, wobbleAngle = 0f, wobblePeriod = 1f,
            },
            new WindupChargePreset
            {
                label = "다. 비틀비틀 돌진", dashState = "ChargeWobble", windTime = 0.6f, dashSpeed = 4.8f, accelTime = 0.25f, steer = 70f,
                dashDistance = 8f, bursts = 1, burstPause = 0f, brakeDistance = 0.6f, dizzyTime = 1.2f, wobbleAngle = 28f, wobblePeriod = 0.6f,
            },
        };
        [Min(0)] public int defaultPreset;

        [Header("동작 길이 (클립 원본 s)")]
        [Min(0.1f)] public float windClipLength = 0.8f;
        [Min(0.1f)] public float brakeClipLength = 0.3f;
    }
}
