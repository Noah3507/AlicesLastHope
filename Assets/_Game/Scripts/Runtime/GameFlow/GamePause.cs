using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 게임 일시 정지(Step 18-1, DD-170). <see cref="Time.timeScale"/>을 바꾸는 곳은 여기 하나다.
    /// 첫 소유자가 멈추고, 마지막 소유자가 놓으면 멈추기 전 값으로 되돌린다. 소유자가 놓지 않고 파괴되거나 씬이 바뀌어도 되돌린다.
    /// 입력 제한(<see cref="GameplayInputGate"/>)·커서(<see cref="CursorClaim"/>)·ESC(<see cref="EscapeKeyClaim"/>)는 메뉴가 각각 자기 이름으로 잡는다.
    /// </summary>
    public static class GamePause
    {
        static readonly OwnerSet owners = new();
        static float previousScale = 1f;

        public static bool IsPaused
        {
            get
            {
                Prune();
                return owners.IsActive;
            }
        }

        /// <summary>멈춘 동안 0인 unscaled 프레임 시간. 메뉴가 열린 동안 흐르면 안 되는 표시·연출 시간에 쓴다.</summary>
        public static float UnscaledDeltaTime => IsPaused ? 0f : Time.unscaledDeltaTime;

        /// <summary>멈춘다. 이미 멈춰 있으면 소유자만 더한다. 등록하지 못했으면(null·중복) false.</summary>
        public static bool Acquire(Object owner)
        {
            Prune();
            bool first = !owners.IsActive;
            if (!owners.Add(owner)) return false;
            if (!first) return true;
            previousScale = Time.timeScale;
            Time.timeScale = 0f;
            return true;
        }

        public static bool Release(Object owner)
        {
            if (!owners.Remove(owner)) return false;
            RestoreIfFree();
            return true;
        }

        public static bool IsHeldBy(Object owner) => owners.Contains(owner);

        static void Prune()
        {
            if (owners.PruneDestroyed() > 0) RestoreIfFree();
        }

        static void RestoreIfFree()
        {
            if (!owners.IsActive) Time.timeScale = previousScale;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetForTests()
        {
            if (owners.IsActive) Time.timeScale = previousScale;
            owners.Clear();
            previousScale = 1f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene _, LoadSceneMode __) => Prune();
    }
}
