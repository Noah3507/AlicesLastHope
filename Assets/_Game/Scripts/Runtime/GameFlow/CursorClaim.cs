using System;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 커서가 필요한 게임 UI(인벤토리)의 커서 소유 표시(Step 15, DD-139). <see cref="EscapeKeyClaim"/>과 같은 방식이다.
    /// 소유하는 동안 커서를 풀고 보이며, <c>DevCursorLock</c>은 클릭해도 다시 잠그지 않는다.
    /// 마지막 소유자가 놓으면 게임 기본 상태(잠금·숨김)로 돌린다. 창 포커스가 없으면 잠그지 않는다(다음 클릭에서 잠긴다).
    /// </summary>
    public static class CursorClaim
    {
        static readonly OwnerSet owners = new();

        public static int LastReleaseFrame { get; private set; } = -1;
        /// <summary>테스트: 창 포커스 대신 이 값을 쓴다.</summary>
        internal static bool? FocusOverride { get; set; }

        public static bool IsClaimed
        {
            get
            {
                owners.PruneDestroyed();
                return owners.Count > 0;
            }
        }

        /// <summary>이번 프레임의 클릭으로 커서를 잠가도 되는지(놓은 그 프레임은 제외).</summary>
        public static bool IsFreeThisFrame => !IsClaimed && LastReleaseFrame != Time.frameCount;

        public static void Claim(object owner)
        {
            if (!owners.Add(owner)) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <param name="relock">false면 표시만 지운다(씬 전환·비활성화: 다음 씬이 스스로 잠근다).</param>
        public static void Release(object owner, bool relock = true)
        {
            if (!owners.Remove(owner)) return;
            LastReleaseFrame = Time.frameCount;
            if (!relock || IsClaimed || !(FocusOverride ?? Application.isFocused)) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetForTests()
        {
            owners.Clear();
            LastReleaseFrame = -1;
            FocusOverride = null;
        }
    }
}
