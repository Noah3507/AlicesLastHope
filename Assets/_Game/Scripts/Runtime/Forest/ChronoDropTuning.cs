using AlicesLastHope.Enemies;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>크로노 드롭 수치(Step 15, DD-143). 수량은 기획 확정 전 임시값이다(Q-137).</summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Forest/Chrono Drop Tuning", fileName = "ChronoDropTuning")]
    public sealed class ChronoDropTuning : ScriptableObject
    {
        [Tooltip("아기 인형 처치 크로노 [임시].")]
        [Min(0)] public int babyDollAmount = 10;
        [Tooltip("비눗방울 오뚝이 처치 크로노 [임시].")]
        [Min(0)] public int tumblerAmount = 15;
        [Tooltip("거대 아기 인형 처치 크로노 [임시 Q-137].")]
        [Min(0)] public int giantBabyDollAmount = 30;
        [Tooltip("개발 도구로 만드는 검수용 드롭 크로노.")]
        [Min(1)] public int devAmount = 10;
        [Tooltip("F로 주울 수 있는 거리 m.")]
        [Min(0.5f)] public float pickupRadius = 1.8f;
        [Tooltip("처치 위치와 드롭 지면의 최대 높이 차 m.")]
        [Min(0.1f)] public float maxHeightDelta = 1.5f;

        public int AmountFor(EncounterEnemy enemy) => enemy switch
        {
            TumblerController => tumblerAmount,
            BabyDollController baby => baby.Tuning != null && baby.Tuning.kind == BabyDollKind.Giant ? giantBabyDollAmount : babyDollAmount,
            _ => 0,
        };
    }
}
