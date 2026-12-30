using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AliceUISystem
{
    /// <summary>타이틀 화면과 일시 정지 화면 (설정 포함). 고른 결과는 onNewGame / onContinue / onTitle 로 나감</summary>
    public class AliceSystemMenu : MonoBehaviour
    {
        public AliceUI ui; public AliceMenuList menu; public bool isTitle; [Tooltip("이어 할 기록이 있는지. 없으면 '이어 하기'가 흐려짐")] public bool hasSave;
        bool settings; float openedAt;
        const string KVol = "AliceUI.Volume", KLook = "AliceUI.Look";
        public static float Volume { get { return PlayerPrefs.GetFloat(KVol, 1f); } }
        /// <summary>시점 감도 (1 = 보통). 카메라 쪽에서 곱해 쓰세요</summary>
        public static float Look { get { return PlayerPrefs.GetFloat(KLook, 1f); } }

        void OnEnable() { openedAt = Time.unscaledTime; menu.onChoose = Choose; menu.onAdjust = Adjust; Main(0); }
        void Main(int at)
        {
            settings = false; var t = ui.texts;
            if (isTitle) menu.Show(new[] { t.titleContinue, t.titleNew, t.titleSettings, t.titleQuit }, hasSave ? at : Mathf.Max(1, at), new[] { !hasSave, false, false, false });
            else menu.Show(new[] { t.pauseResume, t.titleSettings, t.pauseTitleScreen }, at);
        }
        void Settings() { settings = true; menu.Show(Labels(), 0); }
        string[] Labels() { return new[] { ui.texts.settingVolume + "   ‹ " + Mathf.RoundToInt(Volume * 100) + " ›", ui.texts.settingLook + "   ‹ " + Mathf.RoundToInt(Look * 100) + " ›", ui.texts.settingBack }; }
        void Adjust(int i, int d)
        {
            if (!settings || i > 1) return;
            if (i == 0) { PlayerPrefs.SetFloat(KVol, Mathf.Clamp01(Mathf.Round(Volume * 10 + d) / 10f)); AudioListener.volume = Volume; } else PlayerPrefs.SetFloat(KLook, Mathf.Clamp(Mathf.Round(Look * 10 + d) / 10f, .2f, 3f));
            var l = Labels(); menu.SetLabel(0, l[0]); menu.SetLabel(1, l[1]);
        }
        void Choose(int i)
        {
            if (settings) { if (i == 2) Main(isTitle ? 2 : 1); else Adjust(i, 1); return; }
            if (isTitle) { if (i == 0) ui.onContinue.Invoke(); else if (i == 1) ui.onNewGame.Invoke(); else if (i == 2) Settings(); else Quit(); }
            else if (i == 0) ui.CloseMenu(); else if (i == 1) Settings(); else { ui.CloseMenu(); ui.onTitle.Invoke(); }
        }
        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        void Update()
        {
            var k = Keyboard.current; if (k == null || Time.unscaledTime - openedAt < .1f || !k.escapeKey.wasPressedThisFrame) return;
            if (settings) Main(isTitle ? 2 : 1); else if (!isTitle) ui.CloseMenu();
        }
    }
}
