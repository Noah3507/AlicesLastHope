using AlicesLastHope.GameFlow;
using AliceUISystem;
using TMPro;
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
        const char ArrowLeft = '‹', ArrowRight = '›';
        const float ArrowMargin = 0.5f; // 화살표 바깥쪽으로 더 받아 주는 너비(글자 크기 배율)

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
            else OnAdjust(row, ChosenDirection(row));
        }

        /// <summary>마우스로 누른 화살표의 방향(화살표 밖이면 0). 키보드로 고른 경우는 기존대로 늘린다.</summary>
        int ChosenDirection(int row)
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasReleasedThisFrame) return 1;
            var label = List.rows[row];
            var canvas = label.canvas.rootCanvas;
            return ArrowAt(label, mouse.position.ReadValue(), canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera);
        }

        /// <summary>
        /// 설정 줄 "이름   ‹ 100 ›"에서 화면 위치가 가리키는 방향: ‹ 쪽 -1, › 쪽 1, 이름이나 줄의 빈 곳 0.
        /// 줄은 이름까지 묶어 가운데 정렬되므로 줄의 가운데가 아니라 그려진 화살표 글자의 위치로 정한다. 두 영역은 숫자 가운데에서 만난다.
        /// </summary>
        internal static int ArrowAt(TMP_Text label, Vector2 screen, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(label.rectTransform, screen, camera, out var p)) return 0;
            label.ForceMeshUpdate();
            var info = label.textInfo;
            int left = -1, right = -1;
            for (int i = 0; i < info.characterCount; i++)
            {
                if (info.characterInfo[i].character == ArrowLeft) left = i;
                else if (info.characterInfo[i].character == ArrowRight) right = i;
            }
            if (left < 0 || right < 0) return 0;
            float from = info.characterInfo[left].bottomLeft.x, to = info.characterInfo[right].topRight.x;
            float margin = label.fontSize * ArrowMargin;
            if (p.x < from - margin || p.x > to + margin) return 0;
            return p.x < (from + to) * 0.5f ? -1 : 1;
        }

        void OnAdjust(int row, int direction)
        {
            if (!InSettings || row > 1 || direction == 0) return;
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

        static string SettingLabel(string name, float value) => $"{name}   {ArrowLeft} {Mathf.RoundToInt(value * 100f)} {ArrowRight}";
    }
}
