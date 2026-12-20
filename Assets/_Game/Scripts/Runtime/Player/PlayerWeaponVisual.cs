using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Inventory;
using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 무기(티스푼) 렌더러 표시를 한 곳에서 정한다(단일 권한). 아이템 보유(<see cref="PlayerInventory"/>)와 표시는 별개다.
    /// <para>
    /// Step 9 정책(Q-104 최신 합의, 2026-12-21): 평소 숨기고, 티스푼을 가진 상태로 공격 1·2·3타가 진행 중일 때만 손에 보인다
    /// (<see cref="PlayerCombat.WeaponVisible"/>). 마무리 경직·예약 없이 끝난 공격·회피·피격·회복·사망·취소·컷씬·인벤토리·낙하 복구·로딩·재시작·새 게임에서는
    /// 전투 행동이 공격이 아니게 되므로 같은 프레임의 LateUpdate에서 숨긴다. 등 부착·공중 부양 연출은 만들지 않는다.
    /// </para>
    /// 애니메이션의 weapon 뼈 크기 곡선(공격 3종만 1)에 기대지 않는다: 곡선이 없는 상태·바인드 포즈·블렌딩 중에도 숨김이 유지되도록 렌더러를 직접 끈다(forceRenderingOff, 그림자 포함).
    /// 공격 상태에서는 곡선이 1이라 손에 보이고, 들어가는 블렌딩 동안 0에서 커진다(손에 소환되는 모습).
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class PlayerWeaponVisual : MonoBehaviour
    {
        [Tooltip("무기 렌더러(앨리스 모델의 Teaspoon).")]
        [SerializeField] Renderer[] weaponRenderers;
        [Tooltip("현재 표시 상태(실행 중 정책이 매 프레임 정한다). 빌더는 꺼짐으로 둔다.")]
        [SerializeField] bool visible;

        PlayerInventory inventory;
        PlayerCombat combat;
        bool lookedUp;

        public bool Visible => visible;
        public IReadOnlyList<Renderer> Renderers => weaponRenderers;

        /// <summary>무기 아이템(티스푼)을 가지고 있는지. 표시 정책의 입력이다.</summary>
        public bool HasWeaponItem
        {
            get
            {
                if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
                return inventory != null && inventory.FirstOfKind(ItemKind.Weapon) != null;
            }
        }

        /// <summary>지금 정책상 보여야 하는지: 티스푼 보유 + 공격 1~3타 진행 중.</summary>
        public bool ShouldShow
        {
            get
            {
                if (!lookedUp || combat == null) { combat = GetComponentInParent<PlayerCombat>(); lookedUp = true; }
                return combat != null && combat.isActiveAndEnabled && combat.WeaponVisible && HasWeaponItem;
            }
        }

        /// <summary>표시를 직접 정한다(테스트·진단용). 실행 중에는 다음 LateUpdate에서 정책 값으로 돌아간다.</summary>
        public void SetVisible(bool value)
        {
            visible = value;
            Apply();
        }

        void Awake()
        {
            visible = false;
            Apply();
        }

        void OnEnable() => Apply();

        void OnDisable()
        {
            visible = false;
            Apply();
        }

        void LateUpdate()
        {
            bool show = ShouldShow;
            if (show == visible) return;
            visible = show;
            Apply();
        }

        void Apply()
        {
            if (weaponRenderers == null) return;
            foreach (var r in weaponRenderers)
                if (r != null) r.forceRenderingOff = !visible;
        }
    }
}
