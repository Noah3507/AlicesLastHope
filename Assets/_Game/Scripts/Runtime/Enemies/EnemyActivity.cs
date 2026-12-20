using AlicesLastHope.GameFlow;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 적 활동 중지 훅(Step 10, D6). 플레이어 입력 제한(<see cref="GameplayInputGate"/>)과 분리한다:
    /// 인벤토리·일반 입력 차단·플레이어 경직은 적을 멈추지 않는다. 실제 컷씬·씬 전환 등 적이 멈춰야 하는 연출만 owner 이름으로 등록한다.
    /// 아직 이 훅을 부르는 실제 연출은 없다(마력숲 통합 때 컷씬 실행기 등이 연결한다). 개발 도구의 AI 정지도 이 경로를 쓴다.
    /// </summary>
    public static class EnemyActivity
    {
        static readonly OwnerSet suspensions = new();

        /// <summary>등록된 중지 사유가 하나라도 살아 있으면 true.</summary>
        public static bool IsSuspended
        {
            get
            {
                if (suspensions.Count == 0) return false;
                suspensions.PruneDestroyed();
                return suspensions.IsActive;
            }
        }

        public static bool Suspend(object owner) => OwnerSet.IsAlive(owner) && suspensions.Add(owner);
        public static bool Resume(object owner) => suspensions.Remove(owner);
        public static bool IsSuspendedBy(object owner) => suspensions.Contains(owner);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch() => suspensions.Clear();
    }
}
