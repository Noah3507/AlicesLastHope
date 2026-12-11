using System.Collections.Generic;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 여러 시스템이 같은 상태(입력 제한, 자동 복구 중단 등)를 동시에 요청할 때 쓰는 소유자 목록.
    /// 소유자가 하나라도 있으면 활성이다. 같은 소유자는 한 번만 등록되고, 등록되지 않은 소유자의 해제는 무시한다.
    /// null 소유자와 이미 파괴된 UnityEngine.Object 소유자는 등록하지 않는다. 등록 뒤 파괴된 UnityEngine.Object 소유자는
    /// <see cref="PruneDestroyed"/>에서 제거한다(영구 활성 방지). 순수 C#이며 정상 프레임에서 GC 할당이 없다.
    /// </summary>
    public sealed class OwnerSet
    {
        readonly List<object> owners = new(4);

        public bool IsActive => owners.Count > 0;
        public int Count => owners.Count;

        /// <summary>진단용: index번째 소유자(0 ~ Count-1).</summary>
        public object this[int index] => owners[index];

        /// <summary>등록했으면 true. null·파괴된 소유자·이미 등록된 소유자는 false.</summary>
        public bool Add(object owner)
        {
            if (!IsAlive(owner)) return false;
            for (int i = 0; i < owners.Count; i++)
                if (ReferenceEquals(owners[i], owner)) return false;
            owners.Add(owner);
            return true;
        }

        /// <summary>제거했으면 true. 등록되지 않은 소유자(null 포함)는 false.</summary>
        public bool Remove(object owner)
        {
            if (owner is null) return false;
            for (int i = 0; i < owners.Count; i++)
            {
                if (!ReferenceEquals(owners[i], owner)) continue;
                owners.RemoveAt(i);
                return true;
            }
            return false;
        }

        public bool Contains(object owner)
        {
            for (int i = 0; i < owners.Count; i++)
                if (ReferenceEquals(owners[i], owner)) return true;
            return false;
        }

        /// <summary>파괴된 UnityEngine.Object 소유자를 지운다. 지운 개수를 돌려준다.</summary>
        public int PruneDestroyed()
        {
            int removed = 0;
            for (int i = owners.Count - 1; i >= 0; i--)
            {
                if (IsAlive(owners[i])) continue;
                owners.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        public void Clear() => owners.Clear();

        /// <summary>null이 아니고, UnityEngine.Object라면 아직 파괴되지 않았다.</summary>
        public static bool IsAlive(object owner)
        {
            if (owner is null) return false;
            if (owner is UnityEngine.Object unityObject) return unityObject != null;
            return true;
        }

        /// <summary>진단 표시용 이름. GC 할당이 있으므로 매 프레임 호출하지 않는다.</summary>
        public static string Describe(object owner) => owner switch
        {
            null => "(null)",
            UnityEngine.Object o when o == null => "(destroyed)",
            UnityEngine.Component c => $"{c.GetType().Name}({c.gameObject.name})",
            UnityEngine.Object o => $"{o.GetType().Name}({o.name})",
            _ => owner.ToString(),
        };
    }
}
