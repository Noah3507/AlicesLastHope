using AlicesLastHope.GameFlow;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 커서 처리: 시작 시 커서를 숨기고 가운데 고정, Esc로 해제, 게임 화면 클릭으로 다시 잠근다.
    /// 최종 게임의 커서 규칙이 아니다(Q-013).
    /// </summary>
    public sealed class DevCursorLock : MonoBehaviour
    {
        void Start() => Lock();

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            // 인벤토리 등 게임 UI가 ESC를 쓰는 동안(닫은 그 프레임 포함)은 커서를 풀지 않는다(7-2, 실행 순서 무관).
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { if (EscapeKeyClaim.IsFreeThisFrame) Unlock(); }
            else if (Cursor.lockState != CursorLockMode.Locked && Application.isFocused &&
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
