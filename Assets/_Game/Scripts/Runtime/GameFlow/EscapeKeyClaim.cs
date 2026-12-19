namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// ESC 키를 게임 UI(인벤토리 등)가 쓰는 동안 개발용 커서 해제(<c>DevCursorLock</c>)가 같은 누름을 처리하지 않게 하는 공유 표시(7-2).
    /// 같은 프레임 안에서는 실행 순서와 관계없이 막는다: 소유 중이면 <see cref="IsClaimed"/>, 이번 프레임에 풀었으면 <see cref="ReleasedThisFrame"/>.
    /// </summary>
    public static class EscapeKeyClaim
    {
        static readonly OwnerSet owners = new();

        public static int LastReleaseFrame { get; private set; } = -1;
        public static bool IsClaimed
        {
            get
            {
                owners.PruneDestroyed();
                return owners.Count > 0;
            }
        }
        public static bool ReleasedThisFrame => LastReleaseFrame == UnityEngine.Time.frameCount;

        /// <summary>이번 프레임의 ESC를 다른 처리기가 써도 되는지.</summary>
        public static bool IsFreeThisFrame => !IsClaimed && !ReleasedThisFrame;

        public static void Claim(object owner) => owners.Add(owner);

        public static void Release(object owner)
        {
            if (owners.Remove(owner)) LastReleaseFrame = UnityEngine.Time.frameCount;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetForTests()
        {
            owners.Clear();
            LastReleaseFrame = -1;
        }
    }
}
