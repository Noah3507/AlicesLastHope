// 유니콘 보스가 노리는 대상(앨리스)에 붙이는 연결 부품.
// 보스는 앨리스의 이동·체력 코드를 전혀 모른다. 이 부품을 통해서만 위치를 보고, 피해와 밀려남을 알려 준다.
using UnityEngine;
using UnityEngine.Events;

namespace AliceProto
{
    public class UnicornBossTarget : MonoBehaviour
    {
        [System.Serializable] public class IntEvent : UnityEvent<int> { }
        [System.Serializable] public class VectorEvent : UnityEvent<Vector3> { }

        [Tooltip("회피(구르기) 무적 중일 때 true 로 바꿔 주세요. true 인 동안 맞으면 '회피 성공'으로 칩니다")] public bool invincible;
        [Tooltip("앨리스가 맞았을 때. 숫자 = 피해량 → 앨리스 체력 깎는 함수를 연결")] public IntEvent onDamaged = new IntEvent();
        [Tooltip("켜면 이 부품이 앨리스를 직접 밀어냄 (CharacterController 가 있으면 그것으로)")] public bool applyKnockback = true;
        [Tooltip("밀려나는 이동량(매 프레임). 직접 처리하려면 위를 끄고 여기에 연결")] public VectorEvent onKnockback = new VectorEvent();

        /// <summary>직접 판정하고 싶을 때: 피해량을 받아 실제로 맞았으면 true, 피했으면 false</summary>
        public System.Func<int, bool> customHit;
        CharacterController cc;

        void Awake() { cc = GetComponent<CharacterController>(); }

        /// <summary>보스가 부름. 맞았으면 true</summary>
        public bool TryHit(int damage) { if (customHit != null) return customHit(damage); if (invincible) return false; onDamaged.Invoke(damage); return true; }
        /// <summary>보스가 부름. 밀어내기</summary>
        public void Push(Vector3 delta) { onKnockback.Invoke(delta); if (!applyKnockback) return; if (cc != null && cc.enabled) cc.Move(delta); else transform.position += delta; }
    }
}
