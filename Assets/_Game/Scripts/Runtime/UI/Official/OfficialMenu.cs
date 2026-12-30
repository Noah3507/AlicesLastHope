using AlicesLastHope.GameFlow;
using AliceUISystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 정식 UI의 타이틀·일시 정지 화면이 함께 쓰는 메뉴 동작(Step 18-2, DD-176): 줄 목록과 설정 화면.
    /// 그림·글꼴·선택 표시·키와 마우스 선택은 제공된 <see cref="AliceMenuList"/>가 그대로 맡는다.
    /// 제공된 <see cref="AliceSystemMenu"/>는 게임의 멈춤·씬 전환·ESC 규칙과 겹치므로 꺼 두고, 고른 결과를 여기서 처리한다.
    /// </summary>
    public abstract class OfficialMenu : MonoBehaviour
    {
        [SerializeField] protected AliceUI ui;

        protected abstract AliceMenuList List { get; }
        protected bool InSettings { get; private set; }
        public int Selected => List.Index;

        protected void Bind()
        {
            List.onChoose = OnChoose;
            List.onAdjust = OnAdjust;
        }

        protected void Unbind()
        {
            List.onChoose = null;
            List.onAdjust = null;
        }

        protected void ShowRows(string[] labels, int start, bool[] off = null)
        {
            InSettings = false;
            List.Show(labels, start, off);
        }

        protected void ShowSettings()
        {
            InSettings = true;
            List.Show(SettingLabels(), 0);
        }

        protected abstract void Choose(int row);
        protected abstract void LeaveSettings();

        protected static bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        void OnChoose(int row)
        {
            if (!InSettings) Choose(row);
            else if (row == 2) LeaveSettings();
            else OnAdjust(row, ClickedLeftHalf(row) ? -1 : 1);
        }

        /// <summary>설정 줄 "‹ 100 ›"은 마우스로 왼쪽 절반을 누르면 줄이고 오른쪽 절반을 누르면 늘린다.</summary>
        bool ClickedLeftHalf(int row)
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasReleasedThisFrame) return false;
            var rect = List.rows[row].rectTransform;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, mouse.position.ReadValue(), List.rows[row].canvas.rootCanvas.worldCamera, out var p)
                && p.x < rect.rect.center.x;
        }

        void OnAdjust(int row, int direction)
        {
            if (!InSettings || row > 1) return;
            if (row == 0) GameSettings.StepVolume(direction);
            else GameSettings.StepLook(direction);
            var labels = SettingLabels();
            List.SetLabel(0, labels[0]);
            List.SetLabel(1, labels[1]);
        }

        string[] SettingLabels() => new[]
        {
            SettingLabel(ui.texts.settingVolume, GameSettings.Volume),
            SettingLabel(ui.texts.settingLook, GameSettings.Look),
            ui.texts.settingBack,
        };

        static string SettingLabel(string name, float value) => $"{name}   ‹ {Mathf.RoundToInt(value * 100f)} ›";
    }
}
