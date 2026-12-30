using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 커서 처리: 시작 시 커서를 숨기고 가운데 고정, Esc로 해제, 게임 화면 클릭으로 다시 잠근다.
    /// 일시 정지 메뉴가 있는 씬에서는 ESC가 그 메뉴의 키이므로 커서를 풀지 않는다(Step 18-2).
    /// 인벤토리처럼 커서가 필요한 UI가 <see cref="CursorClaim"/>으로 커서를 가진 동안에는 잠그지 않는다(Step 15, DD-139). 닫을 때의 재잠금은 CursorClaim이 한다.
    /// </summary>
    public sealed class DevCursorLock : MonoBehaviour
    {
        bool escapeUnlocks;

        void Start()
        {
            escapeUnlocks = FindAnyObjectByType<OfficialPauseMenu>() == null;
            if (!CursorClaim.IsClaimed) Lock();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // 인벤토리 등 게임 UI가 ESC를 쓰는 동안(닫은 그 프레임 포함)은 커서를 풀지 않는다(7-2, 실행 순서 무관).
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { if (escapeUnlocks && EscapeKeyClaim.IsFreeThisFrame) Unlock(); }
            else if (Cursor.lockState != CursorLockMode.Locked && Application.isFocused && CursorClaim.IsFreeThisFrame &&
                     mouse != null && mouse.leftButton.wasPressedThisFrame) Lock();
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) Unlock();
        }

        void OnDisable() => Unlock();

        static void Lock()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        static void Unlock()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
