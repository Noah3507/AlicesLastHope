using System;
using AliceUISystem;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 정식 인벤토리 창(<see cref="AliceInventoryScreen"/>)의 표시만 맡는다(Step 18-1, DD-169). 열기·닫기·사용·등록의 판단은
    /// <see cref="AlicesLastHope.Inventory.InventoryController"/>가 한다. 마우스로 고른 물건과 누른 단축 칸은 이벤트로 알린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfficialInventoryView : MonoBehaviour
    {
        public const float FailureSeconds = 2.5f;

        [SerializeField] OfficialUi official;

        /// <summary>사용자가 고른 아이템 식별자(빈 탭이면 null).</summary>
        public event Action<string> Picked;
        /// <summary>창 안의 단축 칸(0~3)을 눌렀다.</summary>
        public event Action<int> SlotClicked;

        public OfficialUi Official => official;
        public AliceInventoryScreen Screen => official.Ui.inventoryScreen;
        public bool IsVisible => official.Ui.Open == AliceUI.Menu.Inventory;
        /// <summary>화면에서 고른 아이템(없으면 null).</summary>
        public string SelectedId => IsVisible ? official.Items.IdOf(Screen.Current) : null;
        /// <summary>마지막에 보인 사용·등록 거부 이유.</summary>
        public string FailureText { get; private set; } = string.Empty;

        public void Open(string selectedId)
        {
            FailureText = string.Empty;
            official.Items.Sync();
            var s = Screen;
            s.onPicked = item => Picked?.Invoke(official.Items.IdOf(item));
            s.onAssign = slot => SlotClicked?.Invoke(slot);
            official.Ui.OpenInventory();
            Select(selectedId);
        }

        public void Close()
        {
            ClearFailure();
            if (IsVisible) official.Ui.CloseMenu();
        }

        /// <summary>보유 정보가 바뀐 뒤 다시 그리고 selectedId를 고른다.</summary>
        public void Refresh(string selectedId)
        {
            official.Items.Sync();
            Select(selectedId);
        }

        public void Select(string id) => Screen.PickItem(official.Items.Display(id));

        public void Move(int dx, int dy) => Screen.Move(dx, dy);
        public void ChangeTab(int delta) => Screen.ChangeTab(delta);

        public void ShowFailure(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            FailureText = message;
            official.ShowFailure(message, FailureSeconds);
        }

        public void ClearFailure()
        {
            FailureText = string.Empty;
            official.ClearFailure();
        }
    }
}
