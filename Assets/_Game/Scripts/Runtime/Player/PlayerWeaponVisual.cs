using System.Collections.Generic;
using AlicesLastHope.Inventory;
using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 무기(티스푼) 렌더러 표시를 한 곳에서 정한다. 아이템 보유(<see cref="PlayerInventory"/>)와 표시는 별개다.
    /// Step 8은 항상 숨긴다(사용자 승인, DD-086). 애니메이션의 weapon 뼈 크기 곡선(공격 3종만 1)에 기대지 않는다:
    /// 곡선이 없는 상태·바인드 포즈·블렌딩 중에도 숨김이 유지되도록 렌더러를 직접 끈다(forceRenderingOff, 그림자 포함).
    /// Step 9에서 보유·전투 허용·공격 상태에 따른 표시 정책을 이 컴포넌트에 더한다.
    /// </summary>
    public sealed class PlayerWeaponVisual : MonoBehaviour
    {
        [Tooltip("무기 렌더러(앨리스 모델의 Teaspoon).")]
        [SerializeField] Renderer[] weaponRenderers;
        [Tooltip("Step 8: 꺼짐(항상 숨김). Step 9 전투 표시 정책을 연결할 때까지 켜지 않는다.")]
        [SerializeField] bool visible;

        PlayerInventory inventory;

        public bool Visible => visible;
        public IReadOnlyList<Renderer> Renderers => weaponRenderers;

        /// <summary>무기 아이템(티스푼)을 가지고 있는지. 표시 여부와 무관하며 Step 9 표시 정책의 입력으로 쓴다.</summary>
        public bool HasWeaponItem
        {
            get
            {
                if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
                return inventory != null && inventory.FirstOfKind(ItemKind.Weapon) != null;
            }
        }

        public void SetVisible(bool value)
        {
            visible = value;
            Apply();
        }

        void Awake() => Apply();
        void OnEnable() => Apply();

        void Apply()
        {
            if (weaponRenderers == null) return;
            foreach (var r in weaponRenderers)
                if (r != null) r.forceRenderingOff = !visible;
        }
    }
}
