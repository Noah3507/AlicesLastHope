using UnityEngine;
using UnityEngine.InputSystem;

namespace AliceUISystem
{
    /// <summary>
    /// UI 키: I 소지품, 1~4 단축 칸, T 목표 다시 보기, ESC 일시 정지. 게임 쪽에서 입력을 직접 다루고 싶으면 이 부품만 끄고 AliceUI 의 함수를 부르세요.
    /// </summary>
    public class AliceUIInput : MonoBehaviour
    {
        public AliceUI ui; [Tooltip("컷씬·대사 중처럼 창을 열면 안 될 때 true")] public bool locked; public bool escPauses = true;
        int closedFrame = -10; bool was;
        void LateUpdate() { if (was && !ui.MenuOpen) closedFrame = Time.frameCount; was = ui.MenuOpen; }
        void Update()
        {
            var k = Keyboard.current; if (k == null || ui.MenuOpen || Time.frameCount - closedFrame < 2) return;
            if (escPauses && k.escapeKey.wasPressedThisFrame) { ui.OpenPause(); return; } if (locked) return;
            if (k.iKey.wasPressedThisFrame) { ui.OpenInventory(); return; } if (k.tKey.wasPressedThisFrame) ui.ShowObjectiveAgain();
            for (int i = 0; i < 4; i++) if (k[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) ui.UseHotkey(i);
        }
    }
}
