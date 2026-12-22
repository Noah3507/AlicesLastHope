using System;
using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 조우(<c>ForestEncounter</c>)가 다루는 잡몹의 최소 공통 계약(Step 14). 체력·대상 지정·처치 통지만 가진다. AI·이동·연출은 각 적이 따로 구현한다.
    /// 처치 통지는 적마다 한 번이다. 비활성화·파괴·낙하 복구는 처치가 아니다.
    /// </summary>
    public abstract class EncounterEnemy : MonoBehaviour
    {
        /// <summary>처치됐을 때(HP 0, 쓰러지기 시작한 순간) 한 번.</summary>
        public event Action<EncounterEnemy> Defeated;

        public bool IsDefeated { get; private set; }
        public abstract EnemyHealth Health { get; }
        public abstract void SetTarget(PlayerHealth player);

        protected void RaiseDefeated()
        {
            if (IsDefeated) return;
            IsDefeated = true;
            try { Defeated?.Invoke(this); }
            catch (Exception e) { Debug.LogException(e, this); }
        }
    }
}
