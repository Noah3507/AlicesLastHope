using System;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 게임플레이 입력 제한(TD-01). 대사·컷씬·낙하 복구·스테이지 전환 같은 시스템이 소유자 단위로 제한을 요청하고,
    /// 이동·카메라·락온·상호작용 같은 입력 소비자는 <see cref="IsBlocked"/>만 보면 된다(PlayerInputReader 구현을 몰라도 됨).
    /// 마지막 소유자가 해제되거나 파괴되어 사라질 때 <see cref="Released"/>가 한 번 발생한다.
    /// 플레이어 오브젝트에 붙이고 씬과 함께 사라지므로 씬을 다시 불러오면 이전 제한이 남지 않는다.
    ///
    /// 소유자 규칙:
    /// - 소유자는 보통 제한을 요청하는 컴포넌트 자신(this)이다. 파괴되면 다음 프레임 안에 자동으로 빠진다.
    /// - 한 컴포넌트가 서로 다른 이유로 따로 제한해야 하면 이유마다 별도 토큰 객체(readonly object)를 만들어 소유자로 쓴다.
    ///   같은 소유자의 Block은 한 번만 등록되므로 한 번의 Unblock으로 풀린다.
    /// - null과 이미 파괴된 소유자의 Block은 무시하고 경고한다. 등록되지 않은 소유자의 Unblock은 아무 일도 하지 않는다.
    /// - Time.timeScale, Input Actions 전체 비활성화, CharacterController 비활성화로 입력을 막지 않는다(대사 진행 입력은 제한 중에도 동작해야 함).
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class GameplayInputGate : MonoBehaviour
    {
        readonly OwnerSet owners = new();

        /// <summary>제한이 시작될 때(소유자 0 → 1) 발생한다.</summary>
        public event Action BlockStarted;
        /// <summary>마지막 소유자가 해제·파괴되어 제한이 끝날 때 발생한다.</summary>
        public event Action Released;

        /// <summary>제한 중인지. 파괴된 소유자는 여기서도 정리한다.</summary>
        public bool IsBlocked
        {
            get
            {
                Refresh();
                return owners.IsActive;
            }
        }

        /// <summary>진단용 활성 소유자 수.</summary>
        public int OwnerCount => owners.Count;
        /// <summary>진단용 활성 소유자.</summary>
        public object GetOwner(int index) => owners[index];
        /// <summary>마지막으로 제한이 끝난 프레임(Time.frameCount). 진단·테스트용, 없으면 -1.</summary>
        public int LastReleaseFrame { get; private set; } = -1;

        public bool IsBlockedBy(object owner) => owners.Contains(owner);

        /// <summary>owner 이름으로 제한을 건다. 새로 등록했으면 true.</summary>
        public bool Block(object owner)
        {
            Refresh();
            if (!OwnerSet.IsAlive(owner))
            {
                Debug.LogWarning("[GameplayInputGate] Block ignored: owner is null or destroyed.", this);
                return false;
            }
            bool wasBlocked = owners.IsActive;
            if (!owners.Add(owner)) return false;
            if (!wasBlocked) BlockStarted?.Invoke();
            return true;
        }

        /// <summary>owner의 제한을 푼다. 등록돼 있었으면 true. 마지막 소유자였으면 <see cref="Released"/>가 발생한다.</summary>
        public bool Unblock(object owner)
        {
            if (!owners.Remove(owner)) return false;
            if (!owners.IsActive) RaiseReleased();
            return true;
        }

        void Update() => Refresh();

        void Refresh()
        {
            if (owners.Count == 0) return;
            if (owners.PruneDestroyed() > 0 && !owners.IsActive) RaiseReleased();
        }

        void RaiseReleased()
        {
            LastReleaseFrame = Time.frameCount;
            Released?.Invoke();
        }

        void OnDestroy()
        {
            owners.Clear();
            BlockStarted = null;
            Released = null;
        }

        /// <summary>진단 표시용 소유자 목록 문자열(GC 할당 있음).</summary>
        public string DescribeOwners()
        {
            if (owners.Count == 0) return "-";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < owners.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(OwnerSet.Describe(owners[i]));
            }
            return sb.ToString();
        }
    }
}
